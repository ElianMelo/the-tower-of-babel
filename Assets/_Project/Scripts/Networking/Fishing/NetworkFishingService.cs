using System;
using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using TowerOfBabel.Cheats;
using TowerOfBabel.Fishing;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Upgrades;
using UnityEngine;

namespace TowerOfBabel.Networking.Fishing
{
    /// <summary>What a fishing line is doing, replicated so every nearby player sees the same rod, bobber and fish.</summary>
    public enum FishingPhase : byte { None = 0, Cast = 1, Nibble = 2, Bite = 3, Landed = 4, Escaped = 5 }

    /// <summary>A fishing event for one player's line, sent to every client (see <see cref="NetworkFishingService.Broadcast"/>).</summary>
    public readonly struct FishingBroadcast
    {
        public readonly uint PlayerId;
        public readonly FishingPhase Phase;
        public readonly Vector3 Bobber;
        public readonly FishSpecies Species;
        public readonly FishingHit Hit;
        public readonly FishCatch[] Fish;

        public FishingBroadcast(uint playerId, FishingPhase phase, Vector3 bobber, FishSpecies species, FishingHit hit, FishCatch[] fish)
        {
            PlayerId = playerId; Phase = phase; Bobber = bobber; Species = species; Hit = hit; Fish = fish ?? Array.Empty<FishCatch>();
        }
    }

    /// <summary>The local player's result for one bite.</summary>
    public readonly struct FishingResult
    {
        public readonly FishingHit Hit;
        public readonly FishCatch[] Fish;
        public readonly int Points;
        public readonly int TotalPoints, TotalFish, BestValue;

        public FishingResult(FishingHit hit, FishCatch[] fish, int points, int totalPoints, int totalFish, int bestValue)
        {
            Hit = hit; Fish = fish ?? Array.Empty<FishCatch>(); Points = points;
            TotalPoints = totalPoints; TotalFish = totalFish; BestValue = bestValue;
        }
    }

    /// <summary>
    /// Server-authoritative fishing. A cast is validated against the water, then the server picks the fish (rarity
    /// odds from the Fishing tree), waits for the bite and sends the owner the reel: the fish's seeded movement (calmed
    /// by the tree's fish velocity) and the catch bar (grown by its bar size). The owner plays the reel and reports
    /// whether the fish was landed and whether it never slipped the bar; the server checks the claim against its own
    /// clock (no catch faster than the meter can fill, a flawless one only about that fast), rolls each fish's size
    /// (its range opened by the tree's fish size), puts the fish's value in the bag as Fish, grants it as Fishing XP
    /// and tells every nearby client what was landed. See Documentation/Fishing/FISHING.md.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkFishingService : NetworkBehaviour
    {
        private sealed class Session
        {
            public Vector3 Bobber;
            public FishSpecies Species;
            public FishingReel Reel;
            public float ReelSentAt = -1f;
            public bool Resolved;
            public float SizeBonus;
            public System.Random Random;
            public Coroutine Routine;
        }

        private sealed class Journal { public int Points, Fish, Best; }

        public static NetworkFishingService Instance { get; private set; }
        private TowerOfBabel.Networking.Players.NetworkPlayerService players;

        /// <summary>Every client hears every line's events; presenters pick their own player's.</summary>
        public static event Action<FishingBroadcast> Broadcast;

        [Tooltip("Seconds the bobber flies before it lands (matches the throw animation's release and flight).")]
        [SerializeField, Min(0f)] private float castFlightTime = 1.05f;
        [Tooltip("Extra seconds the server waits for the owner's reel result (network latency).")]
        [SerializeField, Min(0f)] private float answerGrace = 1.5f;
        [Tooltip("Seconds of network slack allowed either side of a claimed catch time.")]
        [SerializeField, Min(0f)] private float timingTolerance = .35f;

        private readonly Dictionary<int, Session> sessions = new();
        private readonly Dictionary<int, Journal> journals = new();
        private System.Random seeds = new();

        public event Action<FishingReel> LocalReel;
        public event Action<FishingResult> LocalResult;
        public event Action LocalRejected;

        public bool LocalSessionActive { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("Only one NetworkFishingService can be active at a time.", this);
                enabled = false;
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            seeds = new System.Random(Environment.TickCount);
            ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            StopAllCoroutines();
            sessions.Clear();
            journals.Clear();
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            LocalSessionActive = false;
            base.OnStopClient();
        }

        // ------------------------------------------------------------------ client API

        /// <summary>Casts toward <paramref name="bobber"/> (a point on the water found by <see cref="FishingWater"/>).</summary>
        public bool RequestCast(Vector3 feet, Vector3 bobber)
        {
            if (!InstanceFinder.IsClientStarted || LocalSessionActive) return false;
            LocalSessionActive = true;
            CastServerRpc(feet, bobber);
            return true;
        }

        /// <summary>Reels the line in, ending the cast (and forfeiting a skill check in progress).</summary>
        public void RequestReelIn()
        {
            if (!LocalSessionActive) return;
            LocalSessionActive = false;
            if (InstanceFinder.IsClientStarted) ReelInServerRpc();
        }

        /// <summary>Reports the reel's outcome: landed or not, and whether the fish never left the bar.</summary>
        public void SubmitReel(bool caught, bool flawless)
        {
            if (!LocalSessionActive || !InstanceFinder.IsClientStarted) return;
            AnswerServerRpc(caught, flawless);
        }

        public static uint LocalPlayerId =>
            InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Connection != null &&
            InstanceFinder.ClientManager.Connection.ClientId >= 0
                ? (uint)InstanceFinder.ClientManager.Connection.ClientId : uint.MaxValue;

        // ------------------------------------------------------------------ server

        [ServerRpc(RequireOwnership = false)]
        private void CastServerRpc(Vector3 feet, Vector3 bobber, NetworkConnection sender = null)
        {
            if (sender == null || sender.ClientId < 0) return;
            if (sessions.ContainsKey(sender.ClientId) || !FishingWater.IsFishable(feet, bobber))
            {
                RejectTargetRpc(sender);
                return;
            }

            var session = new Session { Bobber = bobber, Random = new System.Random(seeds.Next()) };
            NetworkUpgradeService upgrades = NetworkUpgradeService.Instance;
            float luck = upgrades != null ? upgrades.GetServerEffect(sender, UpgradeJob.Fish, UpgradeEffectType.FishRarity) : 0f;
            float velocity = upgrades != null ? upgrades.GetServerEffect(sender, UpgradeJob.Fish, UpgradeEffectType.FishVelocity) : 0f;
            float bar = upgrades != null ? upgrades.GetServerEffect(sender, UpgradeJob.Fish, UpgradeEffectType.FishBarSize) : 0f;
            float speed = upgrades != null ? Mathf.Max(.01f, upgrades.GetServerCheatStat(sender, CheatStat.GatherSpeed)) : 1f;
            session.SizeBonus = upgrades != null ? upgrades.GetServerEffect(sender, UpgradeJob.Fish, UpgradeEffectType.FishSize) : 0f;
            session.Species = FishingRules.SpeciesFor(FishingRules.RollRarity(session.Random, luck));
            session.Reel = FishingRules.RollReel(session.Random, FishingRules.Info(session.Species).Rarity, velocity, bar);
            float bite = castFlightTime + FishingRules.RollBiteDelay(session.Random, 0f) / speed;
            sessions[sender.ClientId] = session;
            session.Routine = StartCoroutine(RunSession(sender, session, bite));
            SendBroadcast(sender, FishingPhase.Cast, session);
        }

        private IEnumerator RunSession(NetworkConnection connection, Session session, float biteAfter)
        {
            // One or two false nibbles before the real bite, for everyone watching the bobber.
            float waited = 0f;
            int nibbles = session.Random.Next(1, 3);
            for (int i = 0; i < nibbles; i++)
            {
                float at = Mathf.Lerp(castFlightTime + 1f, biteAfter - .8f, (i + (float)session.Random.NextDouble()) / nibbles);
                if (at <= waited + .3f) continue;
                yield return new WaitForSeconds(at - waited);
                waited = at;
                SendBroadcast(connection, FishingPhase.Nibble, session);
            }
            yield return new WaitForSeconds(Mathf.Max(0f, biteAfter - waited));

            SendBroadcast(connection, FishingPhase.Bite, session);
            session.ReelSentAt = Time.time;
            FishingReel r = session.Reel;
            ReelTargetRpc(connection, r.Seed, r.Agility, r.Speed, r.BarSize, r.WarningDuration, r.TimeLimit, r.ScreenPosition);
            yield return new WaitForSeconds(FishingRules.ReelDuration(r) + answerGrace);
            if (!session.Resolved) Resolve(connection, session, FishingHit.Miss);
        }

        [ServerRpc(RequireOwnership = false)]
        private void AnswerServerRpc(bool caught, bool flawless, NetworkConnection sender = null)
        {
            if (sender == null || !sessions.TryGetValue(sender.ClientId, out Session session) || session.Resolved ||
                session.ReelSentAt < 0f)
                return;
            Resolve(sender, session, JudgeReel(session.Reel, caught, flawless, Time.time - session.ReelSentAt, timingTolerance));
        }

        /// <summary>
        /// The hit for a claimed reel result, <paramref name="serverElapsed"/> seconds after the server sent the reel.
        /// No catch can come before the warning plus <see cref="FishingRules.MinCatchTime"/> (the meter filling
        /// non-stop); a flawless one fills non-stop, so it must come about then (within latency slack), or it counts
        /// as an ordinary catch. A claim after the reel ran out is a miss.
        /// </summary>
        public static FishingHit JudgeReel(FishingReel reel, bool caught, bool flawless, float serverElapsed, float tolerance)
        {
            if (!caught) return FishingHit.Miss;
            float earliest = reel.WarningDuration + FishingRules.MinCatchTime;
            if (serverElapsed + tolerance < earliest) return FishingHit.Miss;
            if (serverElapsed > FishingRules.ReelDuration(reel) + tolerance * 4f) return FishingHit.Miss;
            bool perfectPossible = serverElapsed <= earliest + FlawlessSlack + tolerance * 4f;
            return flawless && perfectPossible ? FishingHit.Perfect : FishingHit.Regular;
        }

        /// <summary>Seconds a flawless reel may take beyond the fastest catch (the client's frames and the RPC).</summary>
        public const float FlawlessSlack = .5f;

        [ServerRpc(RequireOwnership = false)]
        private void ReelInServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !sessions.TryGetValue(sender.ClientId, out Session session)) return;
            EndSession(sender.ClientId, session);
            SendBroadcast(sender, FishingPhase.None, session);
        }

        private void Resolve(NetworkConnection connection, Session session, FishingHit hit)
        {
            session.Resolved = true;
            EndSession(connection.ClientId, session);
            FishCatch[] fish = FishingRules.RollCatch(session.Random, session.Species, hit, session.SizeBonus);
            int points = FishingRules.TotalValue(fish);
            // The catch goes into the bag as Fish, counted in points (a legendary huge fish is 10).
            if (points > 0)
            {
                TowerOfBabel.Networking.Resources.NetworkResourceService.Instance?.ServerGrant(connection, TowerOfBabel.Resources.ResourceType.Fish, points, out _);
                TowerOfBabel.Networking.Statistics.NetworkStatisticsService.Instance?.ServerRecordGathered(connection, TowerOfBabel.Resources.ResourceType.Fish, points);
                TowerOfBabel.Networking.Statistics.NetworkStatisticsService.Instance?.ServerRecordFish(connection, fish);
            }
            if (!journals.TryGetValue(connection.ClientId, out Journal journal)) journals[connection.ClientId] = journal = new Journal();
            journal.Points += points;
            journal.Fish += fish.Length;
            foreach (FishCatch one in fish) journal.Best = Mathf.Max(journal.Best, one.Value);

            var species = new byte[fish.Length];
            var sizes = new float[fish.Length];
            for (int i = 0; i < fish.Length; i++) { species[i] = (byte)fish[i].Species; sizes[i] = fish[i].SizeFactor; }
            ResultTargetRpc(connection, (byte)hit, species, sizes, points, journal.Points, journal.Fish, journal.Best);
            SendNearby(connection, hit == FishingHit.Miss ? FishingPhase.Escaped : FishingPhase.Landed,
                session.Bobber, (byte)session.Species, (byte)hit, sizes);
            if (points > 0)
                NetworkUpgradeService.Instance?.ServerGrantActionExperience(connection, UpgradeJob.Fish, points,
                    session.Bobber + Vector3.up * .5f, CatchLabel(fish, hit));
        }

        public static string CatchLabel(FishCatch[] fish, FishingHit hit)
        {
            if (fish == null || fish.Length == 0) return "The fish got away";
            string name = FishingRules.Info(fish[0].Species).Name;
            return fish.Length > 1
                ? $"Perfect! Caught 2 {name}"
                : $"Caught a {fish[0].SizeLabel} {name}";
        }

        private void EndSession(int clientId, Session session)
        {
            if (session.Routine != null) StopCoroutine(session.Routine);
            session.Routine = null;
            sessions.Remove(clientId);
        }

        private void SendBroadcast(NetworkConnection connection, FishingPhase phase, Session session) =>
            SendNearby(connection, phase, session.Bobber,
                // Remote players only learn the species once it bites.
                phase is FishingPhase.Landed or FishingPhase.Escaped or FishingPhase.Bite ? (byte)session.Species : (byte)255,
                (byte)FishingHit.Miss, Array.Empty<float>());

        /// <summary>
        /// Sends a fishing event to the caster and to the clients that have the caster's avatar loaded (see
        /// <see cref="TowerOfBabel.Networking.Players.NetworkPlayerService.IsObserving"/>); nobody else could see the line or the catch.
        /// </summary>
        private void SendNearby(NetworkConnection caster, FishingPhase phase, Vector3 bobber, byte species, byte hit, float[] sizes)
        {
            if (players == null) players = FindFirstObjectByType<TowerOfBabel.Networking.Players.NetworkPlayerService>();
            uint playerId = (uint)caster.ClientId;
            foreach (NetworkConnection client in ServerManager.Clients.Values)
            {
                if (client == null || !client.IsActive) continue;
                if (!ShouldReceive(client.ClientId, caster.ClientId, players != null ? id => players.IsObserving(id, playerId) : null)) continue;
                BroadcastTargetRpc(client, playerId, phase, bobber, species, hit, sizes);
            }
        }

        /// <summary>The caster always hears its own line; others only when they observe the caster (everyone without a player service).</summary>
        public static bool ShouldReceive(int clientId, int casterId, Func<int, bool> observes) =>
            clientId == casterId || observes == null || observes(clientId);

        private void HandleRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (connection == null || args.ConnectionState != RemoteConnectionState.Stopped) return;
            if (sessions.TryGetValue(connection.ClientId, out Session session)) EndSession(connection.ClientId, session);
            journals.Remove(connection.ClientId);
        }

        // ------------------------------------------------------------------ client receivers

        [TargetRpc]
        private void RejectTargetRpc(NetworkConnection connection)
        {
            LocalSessionActive = false;
            LocalRejected?.Invoke();
        }

        [TargetRpc]
        private void ReelTargetRpc(NetworkConnection connection, int seed, float agility, float speed, float barSize,
            float warningDuration, float timeLimit, Vector2 screenPosition)
        {
            LocalReel?.Invoke(new FishingReel
            {
                Seed = seed, Agility = agility, Speed = speed, BarSize = barSize, WarningDuration = warningDuration,
                TimeLimit = timeLimit, ScreenPosition = screenPosition
            });
        }

        [TargetRpc]
        private void ResultTargetRpc(NetworkConnection connection, byte hit, byte[] species, float[] sizes, int points,
            int totalPoints, int totalFish, int best)
        {
            LocalSessionActive = false;
            var fish = new FishCatch[Mathf.Min(species?.Length ?? 0, sizes?.Length ?? 0)];
            for (int i = 0; i < fish.Length; i++) fish[i] = new FishCatch((FishSpecies)species[i], sizes[i]);
            LocalResult?.Invoke(new FishingResult((FishingHit)hit, fish, points, totalPoints, totalFish, best));
        }

        [TargetRpc]
        private void BroadcastTargetRpc(NetworkConnection connection, uint playerId, FishingPhase phase, Vector3 bobber, byte species, byte hit, float[] sizes)
        {
            var speciesValue = species < FishingRules.SpeciesCount ? (FishSpecies)species : FishSpecies.BubbleMinnow;
            var fish = new FishCatch[sizes?.Length ?? 0];
            for (int i = 0; i < fish.Length; i++) fish[i] = new FishCatch(speciesValue, sizes[i]);
            Publish(new FishingBroadcast(playerId, phase, bobber, speciesValue, (FishingHit)hit, fish));
        }

        /// <summary>Raises <see cref="Broadcast"/>; public so review tools and tests can drive presenters offline.</summary>
        public static void Publish(FishingBroadcast broadcast) => Broadcast?.Invoke(broadcast);
    }
}
