using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TowerOfBabel;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Map of the Kevin Iglesias "Human Animations" pack to the game. Clip ids are paths below
/// <c>Animations/&lt;Body&gt;/</c> without the <c>HumanF@</c>/<c>HumanM@</c> prefix and extension, e.g.
/// <c>Movement/Walk/Walk01_Forward</c>; <see cref="PathOf"/> resolves an id for either body. Every clip the player
/// animator uses is declared here, and <see cref="WriteCatalog"/> documents the whole pack for future work.
/// </summary>
public static class PlayerAnimationLibrary
{
    public enum Body { Female, Male }

    public const string PackRoot = "Assets/Kevin Iglesias/Human Animations/Animations";
    public const string CatalogPath = "Documentation/Animation/ANIMATION_CATALOG.md";

    /// <summary>
    /// A work, dance or jump action: an optional lead-in clip, then a clip held (looped) until cancelled. With
    /// <see cref="Then"/>, the hold is a two-clip cycle instead: Loop, Then, Loop, Then...
    /// </summary>
    public readonly struct ActionClips
    {
        public readonly string Begin, Loop, Then, Description;
        public ActionClips(string loop, string description, string begin = null, string then = null)
        { Loop = loop; Description = description; Begin = begin; Then = then; }
    }

    /// <summary>Directional locomotion clip and the direction it travels (x right, y forward; scaled by measured speed).</summary>
    public readonly struct DirectionalClip
    {
        public readonly string Id, RootMotionId;
        public readonly Vector2 Direction;
        public DirectionalClip(string id, string rootMotionId, Vector2 direction) { Id = id; RootMotionId = rootMotionId; Direction = direction; }
    }

    public const string Idle = "Idles/Idle01";

    /// <summary>Spontaneous idle moves by IdleVariant: 1 is a single look-around; 2-4 shift into another stance and back.</summary>
    public static readonly IReadOnlyDictionary<int, (string into, string hold, string back)> IdleBreaks = new Dictionary<int, (string, string, string)>
    {
        { 1, (null, "Idles/Idle01_Break01", null) },
        { 2, ("Idles/Idle01-Idle02", "Idles/Idle02", "Idles/Idle02-Idle01") },
        { 3, ("Idles/Idle01-Idle03", "Idles/Idle03", "Idles/Idle03-Idle01") },
        { 4, ("Idles/Idle01-Idle04", "Idles/Idle04", "Idles/Idle04-Idle01") },
    };

    public static readonly (string begin, string loop, string stop) RelaxSit = ("Misc/Sit/SitGround01 - Begin", "Misc/Sit/SitGround01 - Loop", "Misc/Sit/SitGround01 - Stop");
    public static readonly (string begin, string loop, string stop) RelaxSleep = ("Misc/Sleep/SleepGround01 - Down", "Misc/Sleep/SleepGround01 - Loop", "Misc/Sleep/SleepGround01 - Up");

    /// <summary>Seat heights by SitVariant; the bench uses the variant whose hips land closest to its cushion.</summary>
    public static readonly (string begin, string loop, string stop)[] SeatSits =
    {
        ("Misc/Sit/SitLow01 - Begin", "Misc/Sit/SitLow01 - Loop", "Misc/Sit/SitLow01 - Stop"),
        ("Misc/Sit/SitMedium01 - Begin", "Misc/Sit/SitMedium01 - Loop", "Misc/Sit/SitMedium01 - Stop"),
        ("Misc/Sit/SitHigh01 - Begin", "Misc/Sit/SitHigh01 - Loop", "Misc/Sit/SitHigh01 - Stop"),
    };

    public static readonly (string begin, string fall, string land) Jump = ("Movement/Jump/Jump01 - Begin", "Movement/Jump/Fall01", "Movement/Jump/Jump01 - Land");

    private static DirectionalClip D(string folder, string name, float x, float y) =>
        new($"{folder}/{name}", $"{folder}/RootMotion/{name} [RM]", new Vector2(x, y).normalized);

    /// <summary>
    /// Locomotion rings. The torso always faces the camera, so forward and back use the plain walk/run, and sideways
    /// and diagonal moves use the strafe clips, which keep the chest square while side-stepping.
    /// </summary>
    public static readonly DirectionalClip[] WalkRing =
    {
        D("Movement/Walk", "Walk01_Forward", 0, 1), D("Movement/Walk", "Walk01_Backward", 0, -1),
        D("Movement/Strafe/StrafeWalk", "StrafeWalk01_Left", -1, 0), D("Movement/Strafe/StrafeWalk", "StrafeWalk01_Right", 1, 0),
        D("Movement/Strafe/StrafeWalk", "StrafeWalk01_ForwardLeft", -1, 1), D("Movement/Strafe/StrafeWalk", "StrafeWalk01_ForwardRight", 1, 1),
        D("Movement/Strafe/StrafeWalk", "StrafeWalk01_BackwardLeft", -1, -1), D("Movement/Strafe/StrafeWalk", "StrafeWalk01_BackwardRight", 1, -1),
    };

    public static readonly DirectionalClip[] RunRing =
    {
        D("Movement/Run", "Run01_Forward", 0, 1), D("Movement/Run", "Run01_Backward", 0, -1),
        D("Movement/Strafe/StrafeRun", "StrafeRun01_Left", -1, 0), D("Movement/Strafe/StrafeRun", "StrafeRun01_Right", 1, 0),
        D("Movement/Strafe/StrafeRun", "StrafeRun01_ForwardLeft", -1, 1), D("Movement/Strafe/StrafeRun", "StrafeRun01_ForwardRight", 1, 1),
        D("Movement/Strafe/StrafeRun", "StrafeRun01_BackwardLeft", -1, -1), D("Movement/Strafe/StrafeRun", "StrafeRun01_BackwardRight", 1, -1),
    };

    /// <summary>Sprinting is forward-only in the controller, so only the forward arc is needed.</summary>
    public static readonly DirectionalClip[] SprintRing =
    {
        D("Movement/Sprint", "Sprint01_Forward", 0, 1),
        D("Movement/Sprint", "Sprint01_ForwardLeft", -1, 1), D("Movement/Sprint", "Sprint01_ForwardRight", 1, 1),
    };

    /// <summary>Every action the animator can play, keyed by its (unmirrored) trigger.</summary>
    public static readonly IReadOnlyDictionary<PlayerAnimationTrigger, ActionClips> Actions = new Dictionary<PlayerAnimationTrigger, ActionClips>
    {
        { PlayerAnimationTrigger.BuildGround, new("Work/Hammering/HammeringGround01_R - Loop", "Kneel and hammer at the floor", "Work/Hammering/HammeringGround01_R - Begin") },
        { PlayerAnimationTrigger.BuildKnee, new("Work/Hammering/HammeringGround01_R - Loop", "Kneel and hammer, hands lifted to knee height", "Work/Hammering/HammeringGround01_R - Begin") },
        { PlayerAnimationTrigger.BuildChest, new("Work/Hammering/HammeringTable01_R - Loop", "Stand and hammer at chest height", "Work/Hammering/HammeringTable01_R - Begin") },
        { PlayerAnimationTrigger.BuildHead, new("Work/Hammering/HammeringWall01_R - Loop", "Hammer a wall, hands lifted to head height", "Work/Hammering/HammeringWall01_R - Begin") },

        { PlayerAnimationTrigger.GatherGround, new("Work/Gathering/Gathering03", "Kneel and pick from the floor") },
        { PlayerAnimationTrigger.GatherKnee, new("Work/Gathering/Gathering02", "Squat and pick at knee height") },
        { PlayerAnimationTrigger.GatherChest, new("Work/Gathering/Gathering01", "Stand and pick at chest height") },
        { PlayerAnimationTrigger.GatherHead, new("Work/Gathering/Gathering01", "Reach up and pick overhead") },

        // Rock is mined with the pickaxe: two-handed swings at the ground and overhead, one-handed in between.
        { PlayerAnimationTrigger.MineGround, new("Work/Mining/Mining01 - Loop Ground", "Swing the pickaxe two-handed into rock at the feet", "Work/Mining/Mining - Begin") },
        { PlayerAnimationTrigger.MineKnee, new("Work/Mining/MiningOneHand01_R - Ground", "Chip at knee-high rock with a one-handed pickaxe") },
        { PlayerAnimationTrigger.MineChest, new("Work/Mining/MiningOneHand01_R - Wall", "Chip at a chest-high rock face with a one-handed pickaxe") },
        { PlayerAnimationTrigger.MineHead, new("Work/Mining/Mining01 - Loop Wall", "Swing the pickaxe two-handed into rock overhead", "Work/Mining/Mining - Begin") },

        { PlayerAnimationTrigger.ProcessCrush, new("Work/Carry/Carry01_PickUp01", "Crusher: lift a stone from the pile and heave it into the hopper", then: "Work/Carry/Carry01_Drop01") },
        { PlayerAnimationTrigger.ProcessMelt, new("Misc/Opening/Opening01 - Loop", "Furnace: tend the furnace door", "Misc/Opening/Opening01 - Begin") },
        { PlayerAnimationTrigger.ProcessMill, new("Work/Farming/FarmingWithPlow01_R - Loop", "Mill: push the mill bar", "Work/Farming/FarmingWithPlow01_R - Begin") },
        { PlayerAnimationTrigger.ProcessPress, new("Work/Skinning/SkinningTable01_R - Loop", "Press: work the press bed", "Work/Skinning/SkinningTable01_R - Begin") },
        { PlayerAnimationTrigger.ProcessSpin, new("Work/Fishing/FishingPullOut02 - Loop", "Turbine: crank the reel", "Work/Fishing/FishingPullOut02 - Begin") },
        { PlayerAnimationTrigger.ProcessGrow, new("Work/Watering/Watering01_R", "Planter: water the seedlings") },
        { PlayerAnimationTrigger.ProcessSmelt, new("Work/Hammering/HammeringAnvil01_R - Loop", "Smelter: forge on the anvil", "Work/Hammering/HammeringAnvil01_R - Begin") },

        // Fishing: the throw leads into holding the rod; the pull-out yank leads into holding the catch up in both hands.
        { PlayerAnimationTrigger.FishCast, new("Work/Fishing/Fishing01 - Loop", "Throw the line, then wait for a bite holding the rod", "Work/Fishing/FishingThrow01") },
        { PlayerAnimationTrigger.FishFight, new("Work/Fishing/FishingFighting01", "Fight a hooked fish during the skill check") },
        { PlayerAnimationTrigger.FishLand, new("Work/Carry/Carry01_Idle01", "Yank the fish out of the water, then hold it up to show it off", "Work/Fishing/FishingPullOut01") },
        { PlayerAnimationTrigger.FishReel, new("Work/Fishing/FishingPullOut02 - Loop", "Reel an empty line back in", "Work/Fishing/FishingPullOut02 - Begin") },

        { PlayerAnimationTrigger.DanceGrooveBounce, new("Social/Dance/Steps/Dance01", "Low bouncing groove with pumping arms") },
        { PlayerAnimationTrigger.DanceKneePop, new("Social/Dance/Steps/Dance02", "Hopping knee lifts") },
        { PlayerAnimationTrigger.DanceDiscoPoint, new("Social/Dance/Steps/Dance04", "Wide lunges, hand to the head, disco points") },
        { PlayerAnimationTrigger.DanceIslandSway, new("Social/Dance/Steps/Dance05", "Arms out, easy hip sway") },
        { PlayerAnimationTrigger.DanceSkyWave, new("Social/Dance/Steps/Dance07", "One hand waving high overhead") },
        { PlayerAnimationTrigger.DanceSprinkler, new("Social/Dance/Steps/Dance08", "Arm sweeping out in steps") },
        { PlayerAnimationTrigger.DanceSpinStep, new("Social/Dance/Steps/Dance10", "Stepping turn all the way around") },
        { PlayerAnimationTrigger.DanceWhirlwind, new("Social/Dance/Steps/Dance14", "Deep crouching spin with flying hair") },
        { PlayerAnimationTrigger.DanceHighKick, new("Social/Dance/Steps/Dance16", "High kicks with raised arms") },
        { PlayerAnimationTrigger.DanceAirplaneGlide, new("Social/Dance/Steps/Dance17", "Arms spread wide, gliding sway") },
    };

    /// <summary>Asset path of clip <paramref name="id"/> for <paramref name="body"/>.</summary>
    public static string PathOf(string id, Body body = Body.Female)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("Empty clip id.");
        int slash = id.LastIndexOf('/');
        string folder = id.Substring(0, slash), name = id.Substring(slash + 1);
        // The male set names the opening folder "Open".
        if (body == Body.Male && folder == "Misc/Opening") folder = "Misc/Open";
        string prefix = body == Body.Female ? "HumanF@" : "HumanM@";
        return $"{PackRoot}/{body}/{folder}/{prefix}{name}.fbx";
    }

    public static AnimationClip Load(string id, Body body = Body.Female) =>
        HumanoidPose.Load(PathOf(id, body)) ?? throw new InvalidOperationException($"Animation clip '{id}' ({body}) is missing at {PathOf(id, body)}.");

    /// <summary>Every clip id the player animator uses, with what it is for.</summary>
    public static IEnumerable<(string id, string use)> UsedClips()
    {
        yield return (Idle, "Idle");
        foreach (var pair in IdleBreaks)
        {
            if (pair.Value.into != null) yield return (pair.Value.into, $"Idle move {pair.Key} (in)");
            yield return (pair.Value.hold, $"Idle move {pair.Key}");
            if (pair.Value.back != null) yield return (pair.Value.back, $"Idle move {pair.Key} (out)");
        }
        foreach (var ring in new[] { ("Walk", WalkRing), ("Run", RunRing), ("Sprint", SprintRing) })
            foreach (var clip in ring.Item2)
            {
                yield return (clip.Id, $"Locomotion: {ring.Item1}");
                yield return (clip.RootMotionId, $"Locomotion speed reference: {ring.Item1}");
            }
        yield return (Jump.begin, "Jump take-off"); yield return (Jump.fall, "Falling"); yield return (Jump.land, "Landing");
        yield return (SeatSits[1].begin, "Bench: sit down"); yield return (SeatSits[1].loop, "Bench: seated");
        yield return (SeatSits[0].loop, "Seat height reference"); yield return (SeatSits[2].loop, "Seat height reference");
        yield return (RelaxSit.begin, "Relax: sit on the ground"); yield return (RelaxSit.loop, "Relax: sitting"); yield return (RelaxSit.stop, "Relax: stand up");
        yield return (RelaxSleep.begin, "Relax: lie down"); yield return (RelaxSleep.loop, "Relax: napping"); yield return (RelaxSleep.stop, "Relax: get up");
        foreach (var pair in Actions)
        {
            if (pair.Value.Begin != null) yield return (pair.Value.Begin, $"{pair.Key} (lead-in)");
            yield return (pair.Value.Loop, pair.Key.ToString());
            if (pair.Value.Then != null) yield return (pair.Value.Then, $"{pair.Key} (cycle)");
        }
    }

    /// <summary>
    /// Writes <see cref="CatalogPath"/>: every female clip of the pack grouped by folder, with length, looping, the
    /// male counterpart and where the game uses it.
    /// </summary>
    [MenuItem("Tower of Babel/Player/Animations/Write animation catalog")]
    public static string WriteCatalog()
    {
        var uses = UsedClips().GroupBy(u => u.id).ToDictionary(g => g.Key, g => string.Join("; ", g.Select(u => u.use).Distinct()));
        string femaleRoot = $"{PackRoot}/Female/";
        var files = Directory.GetFiles(femaleRoot, "*.fbx", SearchOption.AllDirectories)
            .Select(f => f.Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToList();

        var text = new StringBuilder();
        text.AppendLine("# Animation catalog");
        text.AppendLine();
        text.AppendLine("Generated by **Tower of Babel/Player/Animations/Write animation catalog** (`PlayerAnimationLibrary.WriteCatalog`).");
        text.AppendLine("Do not edit by hand; see [ANIMATION_SYSTEM.md](ANIMATION_SYSTEM.md) for how the player animator uses these clips.");
        text.AppendLine();
        text.AppendLine($"Source: Kevin Iglesias *Human Animations* (`{PackRoot}`), {files.Count} female clips, mirrored by a male set " +
                        "(`HumanM@`, same folders except `Misc/Opening` is `Misc/Open`). Clip ids below drop the `HumanF@` prefix; " +
                        "`PlayerAnimationLibrary.PathOf(id, body)` resolves them. `[RM]` clips carry root motion and are the speed reference " +
                        "for their in-place twins.");
        text.AppendLine();
        int used = 0;
        foreach (var group in files.GroupBy(f => Path.GetDirectoryName(f.Substring(femaleRoot.Length)).Replace('\\', '/')))
        {
            text.AppendLine($"## {group.Key}");
            text.AppendLine();
            text.AppendLine("| Clip | Length (s) | Loops | Male | Used by |");
            text.AppendLine("|---|---:|:---:|:---:|---|");
            foreach (string file in group)
            {
                string name = Path.GetFileNameWithoutExtension(file).Replace("HumanF@", "");
                string id = $"{group.Key}/{name}";
                var clip = HumanoidPose.Load(file);
                bool male = File.Exists(PathOf(id, Body.Male));
                uses.TryGetValue(id, out string use);
                if (use != null) used++;
                text.AppendLine($"| `{name}` | {(clip != null ? clip.length.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "?")} | " +
                                $"{(clip != null && clip.isLooping ? "yes" : "")} | {(male ? "yes" : "**no**")} | {use ?? ""} |");
            }
            text.AppendLine();
        }
        text.Insert(text.ToString().IndexOf("## ", StringComparison.Ordinal), $"The game uses {used} of these clips.\n\n");
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
        File.WriteAllText(CatalogPath, text.ToString().Replace("\r\n", "\n"));
        return Path.GetFullPath(CatalogPath);
    }
}
