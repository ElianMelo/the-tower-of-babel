using NaughtyAttributes;
using System.Collections.Generic;
using System.Linq;
using TowerOfBabel.World.Chunks;
using TowerOfBabel.World.Tower;
using UnityEngine;
using UnityEngine.Serialization;

public class TowerGenerator : MonoBehaviour
{
    public Transform parent;
    public GameObject pillarObject;
    public GameObject archObject;
    public GameObject floorTileObject;
    public GameObject glassWaterFloorObject;
    public GameObject stairStepObject;

    [Header("Detail phase")]
    [Tooltip("Buildable vine shapes released after a floor's structure is complete, in TowerAssetType order (Vine0..Vine7).")]
    public GameObject[] detailVineObjects = new GameObject[TowerAssetTypeExtensions.VineCount];
    [Tooltip("The buildable lava lamp sconce, hung where the scene's TowerLavaLamps places its lamps.")]
    public GameObject detailLavaLampObject;
    [Tooltip("Average share of pillar faces with a vine. The outside and inside of each pillar are separate building blocks.")]
    [Range(0, 1)] public float detailVineCoverage = .22f;
    [Tooltip("How strongly vines gather into patches around each ring: 0 spreads them evenly, 1 leaves bare stretches between thick patches.")]
    [Range(0, 1)] public float detailVineClustering = .75f;
    [FormerlySerializedAs("detailBushSeed")] public int detailSeed = 2417;

    [Header("Interior phase")]
    [Tooltip("One buildable aquarium prefab per shape, in TowerAssetType order (Column, Hex, BubbleStack, ArcInner, ArcOuter, Stadium). Released once a floor's structure and detail are complete.")]
    public GameObject[] interiorFishTankObjects = new GameObject[TowerAssetTypeExtensions.FishTankCount];
    [Tooltip("Floors whose interior is furnished with aquaria.")]
    public int[] fishTankFloors = { 0 };
    [Tooltip("The buildable viewing bench, set in the walkways between the aquaria of every furnished floor.")]
    public GameObject interiorBenchObject;
    [Tooltip("Floors whose interior is the statue gallery (0 is the first floor).")]
    public int[] statueFloors = { 1 };
    [Tooltip("One prefab per statue design, in TowerAssetType order.")]
    public GameObject[] interiorStatueObjects = new GameObject[TowerAssetTypeExtensions.StatueCount];

    public float radius;
    public float pillarAngle;
    public float tileAngle;
    public float yOffset;
    public float tileDecreaseRate;

    public float radiusFactor;
    public float heighIncrease;
    public int levels;
    public float decreaseAmount;

    public float stairHeight;
    public float floorHeight;

    public Vector2 center = Vector2.zero;
    public Vector3 center3D = Vector3.zero;

    private float baseHeight = 0f;
    private List<Vector3> stairs = new();
    private readonly RadialFloorMeshCache floorMeshes = new();

    public bool IsBusy { get; private set; }
    public Transform TowerParent => parent;
    public float GetWallRadius(int floor) => radius - decreaseAmount * (floor / 2 + 1);
    public float PillarSupportRadius
    {
        get
        {
            var mesh = pillarObject != null ? pillarObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) : null;
            if (mesh == null) return .65f;
            var bounds = mesh.bounds; var scale = pillarObject.transform.localScale;
            return new Vector2(Mathf.Max(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x)) * scale.x,
                Mathf.Max(Mathf.Abs(bounds.min.z), Mathf.Abs(bounds.max.z)) * scale.z).magnitude + .05f;
        }
    }
    /// <summary>Radial half-thickness of the arch: its outer face sits this far outside the wall ring.</summary>
    public float ArchOuterHalfDepth
    {
        get
        {
            var mesh = archObject != null ? archObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) : null;
            if (mesh == null) return .2f;
            var b = mesh.bounds; return Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)) * archObject.transform.localScale.z;
        }
    }
    // The ground floor ends just past its pillar bases. Every upper floor rests on the arcade below and ends
    // flush with that arcade's outer arch face instead of overhanging it.
    public float GetFloorOuterRadius(int floor) =>
        floor <= 0 ? GetWallRadius(0) + PillarSupportRadius : GetWallRadius(floor - 1) + ArchOuterHalfDepth;

    public void FillCurrentLevelFloor(float floorRadius, float baseLevel)
    {
        float arcLength = radius * tileAngle * Mathf.Deg2Rad;
        Mesh template = TowerFloorLayout.SupportsRadialFloor(floorTileObject)
            ? floorTileObject.GetComponent<MeshFilter>().sharedMesh : null;
        Mesh walkingTemplate=floorTileObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) ?? template;
        foreach (var sector in TowerFloorLayout.Build(center, baseLevel, floorRadius,
                     tileDecreaseRate, arcLength, floorTileObject.transform.localScale.y))
        {
            int floor = Mathf.Max(0, Mathf.RoundToInt((baseLevel - .2f) / heighIncrease));
            bool glass = glassWaterFloorObject != null && GlassWaterFloorLayout.IsChannel(
                GlassWaterFloorLayout.TileCenter(sector.Position, sector.Rotation, sector.Scale, center), GetWallRadius(floor), tileDecreaseRate);
            var prefab = glass ? glassWaterFloorObject : floorTileObject;
            GameObject instance = CreateTowerAsset(prefab, glass ? TowerAssetType.GlassWaterFloor : TowerAssetType.Floor, sector.Position, sector.Rotation);
            // Glass river tiles share the deck thickness so their underside meets the white tiles' flush; a thinner
            // glass slab left a 5 cm strip of the white tile's side visible from below at every join.
            float thickness = sector.Scale.y * TowerFloorLayout.DeckThicknessStretch;
            instance.transform.localScale = new Vector3(sector.Scale.x / parent.lossyScale.x,
                thickness / parent.lossyScale.y, sector.Scale.z / parent.lossyScale.z);
            if (template != null)
            {
                Mesh mesh = floorMeshes.Get(prefab.GetComponent<MeshFilter>().sharedMesh, sector.Radius, sector.Scale);
                instance.GetComponent<MeshFilter>().sharedMesh = mesh;
                var collider = instance.GetComponent<MeshCollider>();
                if (collider != null) collider.sharedMesh = floorMeshes.Get(walkingTemplate,sector.Radius,sector.Scale);
            }
        }
    }

    public void FillCurrentLevelStairs(float floorRadius, float baseLevel)
    {
        // Number of steps needed to climb from this floor to the next one
        int stepCount = Mathf.CeilToInt(floorHeight / stairHeight);
        if (stepCount <= 0) return;

        float totalSpinRad = 90f * Mathf.Deg2Rad;

        // Four staircases starting at 0, 90, 180 and 270 degrees, each spinning
        // 90 degrees as it climbs to the next floor
        for (int flight = 0; flight < 4; flight++)
        {
            float startAngleRad = flight * 90f * Mathf.Deg2Rad;                                                           

            for (int step = 0; step < stepCount; step++)
            {
                float t = (float)step / stepCount;
                float nextT = (float)(step + 1) / stepCount;

                float angle = startAngleRad + t * totalSpinRad;
                float nextAngle = startAngleRad + nextT * totalSpinRad;

                Vector2 point = CalculatePillarPoint(angle, floorRadius);
                Vector2 nextPoint = CalculatePillarPoint(nextAngle, floorRadius);

                float y = baseLevel + step * stairHeight;

                Vector2 dir = (nextPoint - point).normalized;
                float yAngle = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                yAngle -= 180f;
                GameObject obj = CreateTowerAsset(
                    stairStepObject,
                    TowerAssetType.Stair,
                    new Vector3(point.x, y, point.y),
                    Quaternion.Euler(0, yAngle, 0),
                    "Stair " + flight + "_" + step);
                stairs.Add(obj.transform.position);
            }
        }
    }

    private void RemoveBlockingFloor()
    {
        foreach (var stair in stairs)
        {
            Vector3 direction = stair - center3D;
            direction.y = 0;
            direction = direction.normalized;
            float directionMod = -1f;

            Vector3 origin = stair + (Vector3.up * 0.2f) + (direction * directionMod);
            float rayLength = 2f;
            bool didHit = Physics.Raycast(origin, Vector3.up, out RaycastHit hit, rayLength);
            Debug.DrawRay(origin, Vector3.up * rayLength, didHit ? Color.green : Color.red, 10f);
            if (didHit)
            {
                DestroyImmediate(hit.collider.gameObject);
            }
        }
        stairs.Clear();
    }

    [Button]
    public void ClearGeneratedTower()
    {
        if (IsBusy)
            throw new System.InvalidOperationException("TowerGenerator is already processing an authoring operation.");
        if (parent == null)
            throw new System.InvalidOperationException("TowerGenerator needs a Tower Parent.");

        IsBusy = true;
        try
        {
            while(parent.childCount > 0)
            {
                for (int i = parent.childCount - 1; i >= 0; i--)
                    DestroyImmediate(parent.GetChild(i).gameObject);
            }
            stairs.Clear();
            floorMeshes.Dispose();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [Button]
    public void GenerateTower()
    {
        if (IsBusy)
            throw new System.InvalidOperationException("TowerGenerator is already processing an authoring operation.");
        if (parent == null)
            throw new System.InvalidOperationException("TowerGenerator needs a Tower Parent.");

        IsBusy = true;
        try
        {
            baseHeight = 0f;
            stairs.Clear();
            float currentRadius = radius;
            for (int i = 0; i < levels; i++)
            {
                currentRadius -= i % 2 == 0 ? decreaseAmount : 0;
                foreach (var bay in RingLayout(i))
                {
                    CreateTowerAsset(
                        pillarObject,
                        TowerAssetType.Pillar,
                        bay.Pillar,
                        Quaternion.identity,
                        "Pillar " + bay.Angle);
                    GameObject arch = CreateTowerAsset(
                        archObject,
                        TowerAssetType.Arch,
                        bay.Arch,
                        bay.ArchRotation);
                    // Stretch along the bay so the arch ends exactly on the next pillar's axis.
                    Vector3 scale = arch.transform.localScale;
                    arch.transform.localScale = new Vector3(scale.x * bay.ArchScale, scale.y, scale.z);
                }
                var calculatedFloorRadius = GetFloorOuterRadius(i);
                FillCurrentLevelFloor(calculatedFloorRadius, baseHeight + 0.2f);
                if(i < (levels - 1))
                {
                    FillCurrentLevelStairs(currentRadius, baseHeight + 0.2f);
                }

                baseHeight += heighIncrease;
            }
            Physics.SyncTransforms();
            RemoveBlockingFloor();
            EnsurePillarSupports();
            CreateDetailVines();
            CreateDetailLamps();
            CreateInteriorFishTanks();
            CreateInteriorBenches();
            CreateInteriorStatues();
            // Decoration data survives ConfigureTower's removal of temporary construction objects.
            GetComponent<TowerBushScatter>()?.Generate(this);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public readonly struct RingBay
    {
        public readonly float Angle; public readonly Vector3 Pillar, Arch; public readonly Quaternion ArchRotation; public readonly float ArchScale;
        public RingBay(float angle, Vector3 pillar, Vector3 arch, Quaternion archRotation, float archScale)
        { Angle = angle; Pillar = pillar; Arch = arch; ArchRotation = archRotation; ArchScale = archScale; }
    }

    /// <summary>
    /// Pillar and arch placement for one level. A whole number of bays closes the ring exactly; the old float
    /// loop added an overlapping extra pillar and arch where the angle wrapped on about half the floors.
    /// </summary>
    public IEnumerable<RingBay> RingLayout(int level)
    {
        float ringRadius = GetWallRadius(level);
        int bays = PillarsPerRing(pillarAngle / (ringRadius / radius));
        float step = Mathf.PI * 2f / bays;
        float archScale = ArchChordScale(ringRadius, bays, radius, pillarAngle);
        float height = level * heighIncrease;
        for (int bay = 0; bay < bays; bay++)
        {
            float angle = bay * step;
            Vector2 point = CalculatePillarPoint(angle, ringRadius);
            Vector2 dir = (CalculatePillarPoint(angle + step, ringRadius) - point).normalized;
            float yAngle = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg - 90f;
            yield return new RingBay(angle, new Vector3(point.x, height, point.y), new Vector3(point.x, height + yOffset, point.y),
                Quaternion.Euler(0, yAngle, 0), archScale);
        }
    }

    /// <summary>Whole number of pillar bays closest to the requested angular spacing.</summary>
    public static int PillarsPerRing(float pillarAngleDegrees) =>
        Mathf.Max(3, Mathf.RoundToInt(360f / Mathf.Max(pillarAngleDegrees, .01f)));

    /// <summary>
    /// X scale that fits the arch, modelled for the base ring's chord, to a ring of <paramref name="bays"/> bays.
    /// </summary>
    public static float ArchChordScale(float ringRadius, int bays, float baseRadius, float basePillarAngleDegrees)
    {
        float modelled = 2f * baseRadius * Mathf.Sin(basePillarAngleDegrees * Mathf.Deg2Rad * .5f);
        float chord = 2f * ringRadius * Mathf.Sin(Mathf.PI / bays);
        return modelled > 0f ? chord / modelled : 1f;
    }

    private Vector2 CalculatePillarPoint(float value, float radius)
    {
        return center + new Vector2(
            Mathf.Cos(value),
            Mathf.Sin(value)
        ) * radius;
    }

    private void EnsurePillarSupports()
    {
        if (!TowerFloorLayout.SupportsRadialFloor(floorTileObject)) return;
        var assets = parent.GetComponentsInChildren<TowerAsset>();
        var pillars = assets.Where(a => a.AssetType == TowerAssetType.Pillar).GroupBy(a => Mathf.FloorToInt((a.transform.position.y + .001f) / heighIncrease)).ToDictionary(g => g.Key, g => g.ToArray());
        var archMesh=archObject!=null?archObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10):null;
        var arches=archMesh!=null?new TowerArchSupport(assets.Where(a=>a.AssetType==TowerAssetType.Arch)
            .Select(a=>new ChunkAssetData(0,TowerAssetType.Arch,a.transform.position,a.transform.rotation,a.transform.lossyScale)),archMesh.bounds):null;
        var groups = assets.Where(a => a.AssetType.IsFloor()).GroupBy(a => Mathf.FloorToInt((a.transform.position.y + .001f) / heighIncrease));
        var completed = floorTileObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) ?? floorTileObject.GetComponent<MeshFilter>().sharedMesh;
        var template = floorTileObject.GetComponent<MeshFilter>().sharedMesh;
        foreach (var group in groups)
        {
            var data = group.Select(a => new ChunkAssetData(0, TowerAssetType.Floor, a.transform.position, a.transform.rotation, a.transform.lossyScale)).ToArray();
            var support = new TowerFloorSupport(data, center, completed.bounds.max.y);
            if (!pillars.TryGetValue(group.Key, out var levelPillars)) levelPillars = System.Array.Empty<TowerAsset>();
            var ledge=new TowerPillarLedge(levelPillars.Select(p=>p.transform.position),center,PillarSupportRadius);
            var mainland=new TowerFloorSupport(data,center,completed.bounds.max.y);
            foreach (var pillar in levelPillars)
            {
                var point = new Vector2(pillar.transform.position.x, pillar.transform.position.z);
                if (support.SupportsDisk(point, PillarSupportRadius - .05f, out _) || arches?.SupportsBase(pillar.transform.position)==true) continue;
                var sector = TowerFloorLayout.SupportPad(center, data[0].Position.y, point, PillarSupportRadius, data[0].Scale.y);
                if (group.Key > 0 && GetWallRadius(group.Key) < GetWallRadius(group.Key - 1) - .01f)
                {
                    if (!ledge.TryFindInnerConnection(mainland,point,out float connection))
                        throw new System.InvalidOperationException($"No connected deck behind pillar at {point}.");
                    sector = ledge.Bridge(point,data[0].Position.y,connection,data[0].Scale.y,mainland);
                }
                var instance = CreateTowerAsset(floorTileObject, TowerAssetType.Floor, sector.Position, sector.Rotation, "Pillar support deck");
                float padThickness = floorTileObject.transform.localScale.y * TowerFloorLayout.DeckThicknessStretch;
                instance.transform.localScale = new Vector3(sector.Scale.x / parent.lossyScale.x, padThickness / parent.lossyScale.y, sector.Scale.z / parent.lossyScale.z);
                if (TowerFloorLayout.SupportsRadialFloor(floorTileObject))
                {
                    instance.GetComponent<MeshFilter>().sharedMesh = floorMeshes.Get(template, sector.Radius, sector.Scale);
                    var collider = instance.GetComponent<MeshCollider>(); if (collider != null) collider.sharedMesh = floorMeshes.Get(completed, sector.Radius, sector.Scale);
                }
                support.Add(new ChunkAssetData(0, TowerAssetType.Floor, sector.Position, sector.Rotation, sector.Scale));
            }
        }
    }

    private void CreateDetailVines()
    {
        var assets = parent.GetComponentsInChildren<TowerAsset>()
            .Select(a => new ChunkAssetData(0, a.AssetType, a.transform.position, a.transform.rotation, a.transform.lossyScale));
        foreach (var vine in BuildDetailVines(assets))
        {
            var instance = CreateTowerAsset(GetModelPrefab(vine.AssetType), vine.AssetType, vine.Position, vine.Rotation, "Detail " + vine.AssetType);
            instance.transform.localScale = new Vector3(vine.Scale.x / parent.lossyScale.x,
                vine.Scale.y / parent.lossyScale.y, vine.Scale.z / parent.lossyScale.z);
        }
    }

    /// <summary>Buildable lava lamps, placed by the scene's TowerLavaLamps rules on the generated pillars.</summary>
    private void CreateDetailLamps()
    {
        var lamps = FindFirstObjectByType<TowerLavaLamps>(FindObjectsInactive.Include);
        if (detailLavaLampObject == null || lamps == null || heighIncrease <= 0) return;
        var assets = parent.GetComponentsInChildren<TowerAsset>()
            .Select(a => new ChunkAssetData(0, a.AssetType, a.transform.position, a.transform.rotation, a.transform.lossyScale));
        Mesh stairMesh = stairStepObject != null
            ? stairStepObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) ?? stairStepObject.GetComponent<MeshFilter>()?.sharedMesh
            : null;
        var stairBounds = stairMesh != null ? stairMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
        foreach (var lamp in lamps.BuildLampAssets(assets, a => Mathf.FloorToInt((a.Position.y + .001f) / heighIncrease), center, stairBounds))
        {
            var instance = CreateTowerAsset(detailLavaLampObject, TowerAssetType.LavaLamp, lamp.Position, lamp.Rotation, "Detail lava lamp");
            var s = parent.lossyScale;
            instance.transform.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
        }
    }

    private void CreateInteriorFishTanks()
    {
        foreach (var tank in BuildInteriorFishTanks())
        {
            var prefab = GetModelPrefab(tank.AssetType);
            if (prefab == null) continue;
            var instance = CreateTowerAsset(prefab, tank.AssetType, tank.Position, tank.Rotation, "Interior aquarium");
            var s = parent.lossyScale;
            instance.transform.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
        }
    }

    private void CreateInteriorBenches()
    {
        if (interiorBenchObject == null) return;
        foreach (var bench in BuildInteriorBenches())
        {
            var instance = CreateTowerAsset(interiorBenchObject, TowerAssetType.Bench, bench.Position, bench.Rotation, "Interior bench");
            var s = parent.lossyScale;
            instance.transform.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
        }
    }

    private void CreateInteriorStatues()
    {
        var existing = parent.GetComponentsInChildren<TowerAsset>()
            .Select(a => new ChunkAssetData(0, a.AssetType, a.transform.position, a.transform.rotation, a.transform.lossyScale)).ToList();
        foreach (var statue in BuildInteriorStatues(existing))
        {
            var prefab = GetModelPrefab(statue.AssetType);
            if (prefab == null) continue;
            var instance = CreateTowerAsset(prefab, statue.AssetType, statue.Position, statue.Rotation, "Interior statue");
            var s = parent.lossyScale;
            instance.transform.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
        }
    }

    /// <summary>
    /// The statue gallery of every configured floor, as cached asset data. Statues keep clear of the river channels,
    /// the wall and any stair or pillar in <paramref name="existing"/> on the same deck.
    /// </summary>
    public List<ChunkAssetData> BuildInteriorStatues(IEnumerable<ChunkAssetData> existing = null)
    {
        var result = new List<ChunkAssetData>();
        if (statueFloors == null || heighIncrease <= 0) return result;
        var blockers = (existing ?? Enumerable.Empty<ChunkAssetData>())
            .Where(a => a.AssetType == TowerAssetType.Stair || a.AssetType == TowerAssetType.Pillar).ToList();
        foreach (int floor in statueFloors.Distinct().OrderBy(f => f))
        {
            if (floor < 0 || floor >= levels) continue;
            float deckY = floor * heighIncrease + .2f;
            var onDeck = blockers.Where(b => b.Position.y > deckY - 1.5f && b.Position.y < deckY + heighIncrease - 1f)
                .Select(b => new Vector2(b.Position.x, b.Position.z)).ToList();
            int design = 0;
            foreach (var (position, rotation) in StatuePlacements(center, GetWallRadius(floor), tileDecreaseRate, deckY, onDeck))
                result.Add(new ChunkAssetData(0, TowerAssetTypeExtensions.StatueTypes[design++ % TowerAssetTypeExtensions.StatueCount],
                    position, rotation, Vector3.one));
        }
        return result;
    }

    /// <summary>Distance a statue's centre keeps from a channel, the wall or a stair/pillar sample, in metres.</summary>
    public const float StatueClearance = 1.7f;

    /// <summary>
    /// The statue gallery of one deck: each quarter repeats two statues in the inner band (between the central pool
    /// and the middle river ring) and three in the outer band, all facing the tower's centre. A statue is left out
    /// if its block (with <see cref="StatueClearance"/>) touches a channel, the wall or a blocker.
    /// </summary>
    public static List<(Vector3 position, Quaternion rotation)> StatuePlacements(Vector2 towerCenter, float wallRadius,
        float tileDepth, float deckY, IReadOnlyList<Vector2> blockers = null)
    {
        var result = new List<(Vector3, Quaternion)>();
        var pattern = new (float radius, float angle)[] { (.33f, 28f), (.33f, 62f), (.69f, 17f), (.69f, 45f), (.69f, 73f) };
        bool Clear(Vector2 local)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                Vector2 q = local + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * StatueClearance;
                if (q.magnitude + .5f > wallRadius || GlassWaterFloorLayout.IsChannel(q, wallRadius, tileDepth)) return false;
            }
            if (GlassWaterFloorLayout.IsChannel(local, wallRadius, tileDepth)) return false;
            if (blockers != null)
                foreach (var b in blockers)
                    if ((b - (towerCenter + local)).sqrMagnitude < (StatueClearance + 1.5f) * (StatueClearance + 1.5f)) return false;
            return true;
        }
        for (int quarter = 0; quarter < 4; quarter++)
            foreach (var (share, baseAngle) in pattern)
            {
                float angle = (quarter * 90f + baseAngle) * Mathf.Deg2Rad;
                var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 local = outward * (share * wallRadius);
                if (!Clear(local)) continue;
                Vector2 world = towerCenter + local;
                result.Add((new Vector3(world.x, deckY, world.y), Quaternion.LookRotation(new Vector3(-outward.x, 0f, -outward.y), Vector3.up)));
            }
        return result;
    }

    /// <summary>Viewing benches for every floor furnished with aquaria, as cached asset data.</summary>
    public List<ChunkAssetData> BuildInteriorBenches()
    {
        var result = new List<ChunkAssetData>();
        if (fishTankFloors == null || heighIncrease <= 0) return result;
        foreach (int floor in fishTankFloors.Distinct().OrderBy(f => f))
        {
            if (floor < 0 || floor >= levels) continue;
            float deckY = floor * heighIncrease + .2f, wall = GetWallRadius(floor);
            var tanks = FishTankPlacements(center, wall, tileDecreaseRate, deckY, unchecked(detailSeed * 31 + floor));
            foreach (var (position, rotation) in BenchPlacements(center, wall, tileDecreaseRate, deckY, tanks))
                result.Add(new ChunkAssetData(0, TowerAssetType.Bench, position, rotation, Vector3.one));
        }
        return result;
    }

    /// <summary>Closest a bench's footprint (with its sitters' legs) may come to a tank's footprint, in metres.</summary>
    public const float BenchTankClearance = .6f;

    /// <summary>
    /// Footprint samples of the viewing bench in bench space (x along the bench, y toward its front): the pedestals,
    /// seat and reclined backrest, plus the strip in front where sitters' legs and feet rest.
    /// </summary>
    public static Vector2[] BenchFootprint()
    {
        var points = new List<Vector2>();
        for (float x = -1.25f; x <= 1.251f; x += .25f)
            for (float y = -.375f; y <= .751f; y += .225f)
                points.Add(new Vector2(x, y));
        return points.ToArray();
    }

    /// <summary>
    /// The viewing benches of an aquarium floor. They stand in the walkways between the tank rows, each facing a wall
    /// of water (or the hex) on the row in front of it: single benches in the inner band, and back-to-back pairs that
    /// watch both neighbouring rows where the walkway is wide enough. Each quarter of the deck repeats the same 20
    /// benches. A bench is left out if its footprint, including the legs of its sitters, touches a river channel or
    /// comes within <see cref="BenchTankClearance"/> of a tank's footprint.
    /// </summary>
    public static List<(Vector3 position, Quaternion rotation)> BenchPlacements(Vector2 towerCenter, float wallRadius,
        float tileDepth, float deckY, IReadOnlyList<(TowerAssetType type, Vector3 position, Quaternion rotation)> tanks)
    {
        const float firstFloorWall = 93f, pairOffset = .42f;
        float scale = wallRadius / firstFloorWall;
        var result = new List<(Vector3, Quaternion)>();
        // (ring radius, angle within the quarter, which way it faces: +1 outward, -1 inward, 0 a back-to-back pair)
        var pattern = new (float radius, float angle, int facing)[]
        {
            // Inner band: between the central pool's arc row and the middle river ring.
            (27.75f, 28f, 1), (27.75f, 45f, -1), (27.75f, 62f, 1),
            (36.25f, 26.5f, 0), (36.25f, 45f, 1), (36.25f, 63.5f, 0),
            // Outer band: back-to-back pairs between the rows of long arcs.
            (59f, 21f, 0), (59f, 45f, 0), (59f, 69f, 0),
            (68f, 19f, 0), (68f, 45f, 0), (68f, 71f, 0),
        };
        var tankSamples = new List<Vector2>();
        foreach (var (type, position, rotation) in tanks ?? System.Array.Empty<(TowerAssetType, Vector3, Quaternion)>())
            foreach (var p in FishTankFootprint(type))
            {
                Vector3 w = position + rotation * new Vector3(p.x, 0, p.y);
                tankSamples.Add(new Vector2(w.x, w.z));
            }
        var footprint = BenchFootprint();
        bool Clear(Vector2 local, Vector2 forward)
        {
            var right = new Vector2(forward.y, -forward.x);
            foreach (var p in footprint)
            {
                Vector2 q = local + right * p.x + forward * p.y;
                if (q.magnitude + 1f > wallRadius || GlassWaterFloorLayout.IsChannel(q, wallRadius, tileDepth)) return false;
                Vector2 world = towerCenter + q;
                foreach (var t in tankSamples)
                    if ((t - world).sqrMagnitude < BenchTankClearance * BenchTankClearance) return false;
            }
            return true;
        }
        void Add(Vector2 local, Vector2 forward)
        {
            if (!Clear(local, forward)) return;
            Vector2 world = towerCenter + local;
            result.Add((new Vector3(world.x, deckY, world.y), Quaternion.LookRotation(new Vector3(forward.x, 0, forward.y), Vector3.up)));
        }
        for (int quarter = 0; quarter < 4; quarter++)
            foreach (var (baseRadius, baseAngle, facing) in pattern)
            {
                float angle = (quarter * 90f + baseAngle) * Mathf.Deg2Rad, radius = baseRadius * scale;
                var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                if (facing != 0) { Add(outward * radius, outward * facing); continue; }
                Add(outward * (radius + pairOffset), outward);
                Add(outward * (radius - pairOffset), -outward);
            }
        return result;
    }

    /// <summary>Interior aquaria for every configured floor, as cached asset data.</summary>
    public List<ChunkAssetData> BuildInteriorFishTanks()
    {
        var result = new List<ChunkAssetData>();
        if (fishTankFloors == null || heighIncrease <= 0) return result;
        foreach (int floor in fishTankFloors.Distinct().OrderBy(f => f))
        {
            if (floor < 0 || floor >= levels) continue;
            foreach (var (type, position, rotation) in FishTankPlacements(center, GetWallRadius(floor), tileDecreaseRate,
                         floor * heighIncrease + .2f, unchecked(detailSeed * 31 + floor)))
                result.Add(new ChunkAssetData(0, type, position, rotation, Vector3.one));
        }
        return result;
    }

    /// <summary>Radius of curvature the two arc aquaria are modelled with (build_fish_tank.py ARC_INNER/ARC_OUTER).</summary>
    public const float FishTankArcInnerRadius = 32f, FishTankArcOuterRadius = 63.5f;

    /// <summary>Glass length of the two arc aquaria along their curve, in metres.</summary>
    public const float FishTankArcInnerLength = 14f, FishTankArcOuterLength = 20f;

    /// <summary>
    /// Footprint samples of each aquarium shape in tank space (x along the tank, y toward its front, which faces
    /// away from the tower centre), covering the plinth and its feed pipe with a little clearance. Used to keep every tank off the river channels.
    /// </summary>
    public static Vector2[] FishTankFootprint(TowerAssetType type)
    {
        var points = new List<Vector2>();
        void Ring(float r, int n) { for (int i = 0; i < n; i++) points.Add(new Vector2(Mathf.Cos(i * 2 * Mathf.PI / n), Mathf.Sin(i * 2 * Mathf.PI / n)) * r); }
        void Arc(float half, float depth, float bend)
        {
            for (float x = -half; x <= half + 1e-3f; x += .5f)
            for (int side = -1; side <= 1; side += 2)
            {
                float rho = bend + side * depth; float th = x / bend;
                points.Add(new Vector2(rho * Mathf.Sin(th), bend - rho * Mathf.Cos(th)));
            }
        }
        switch (type)
        {
            case TowerAssetType.FishTankColumn: Ring(1.85f, 16); break;
            case TowerAssetType.FishTankHex: Ring(2.1f, 16); break;
            case TowerAssetType.FishTankBubbleStack: Ring(1.45f, 16); break;
            // 3 m deep glass, plinth .17 m beyond it, feed pipe and clearance: 1.8 m either side of the centre line.
            case TowerAssetType.FishTankArcInner: Arc(FishTankArcInnerLength / 2 + .5f, 1.8f, FishTankArcInnerRadius); break;
            case TowerAssetType.FishTankArcOuter: Arc(FishTankArcOuterLength / 2 + .5f, 1.8f, FishTankArcOuterRadius); break;
            case TowerAssetType.FishTankStadium:
                for (float x = -2.9f; x <= 2.91f; x += .58f) { points.Add(new Vector2(x, 1.05f)); points.Add(new Vector2(x, -1.05f)); }
                break;
        }
        // In the model the tank's front is -y and the arcs bend toward +y, the tower centre.
        for (int i = 0; i < points.Count; i++) points[i] = new Vector2(points[i].x, -points[i].y);
        return points.ToArray();
    }

    /// <summary>
    /// The first floor's aquarium garden. Long, deep curved walls of water fill the two bands between the river
    /// rings, so the deck reads as one aquarium hall rather than a scatter of tanks. Each quarter of the deck, between
    /// two river spokes, holds the same 23 tanks (92 in all) on six rings: by the central pool an inner arc between
    /// two bubble stacks; two inner arcs; two inner arcs around a hex by the middle ring; past it two outer arcs
    /// between columns around a stadium; three outer arcs with bubble stacks in their gaps; and three outer arcs with
    /// columns in their gaps by the outer ring. Rows sit about 5 m apart and tanks in a row about 3 m apart, so there
    /// is a walkway everywhere. An arc is curved for one ring and also used on its neighbours, where the curves differ
    /// by a few centimetres over its length. Arcs keep their exact ring; the others get a little seeded jitter. A
    /// tank's front faces away from the tower centre. Any tank whose footprint would touch a river channel is left out.
    /// </summary>
    public static List<(TowerAssetType type, Vector3 position, Quaternion rotation)> FishTankPlacements(Vector2 towerCenter,
        float wallRadius, float tileDepth, float deckY, int seed)
    {
        const float firstFloorWall = 93f;
        var result = new List<(TowerAssetType, Vector3, Quaternion)>();
        var random = new System.Random(seed);
        float scale = wallRadius / firstFloorWall;
        const TowerAssetType column = TowerAssetType.FishTankColumn, hex = TowerAssetType.FishTankHex,
            bubbles = TowerAssetType.FishTankBubbleStack, stadium = TowerAssetType.FishTankStadium,
            inner = TowerAssetType.FishTankArcInner, outer = TowerAssetType.FishTankArcOuter;
        var pattern = new (TowerAssetType type, float radius, float angle)[]
        {
            // Inner band, between the central pool and the middle river ring.
            (bubbles, 23.5f, 17f), (inner, 23.5f, 45f), (bubbles, 23.5f, 73f),
            (inner, 32f, 28f), (inner, 32f, 62f),
            (inner, 40.5f, 25f), (hex, 40.3f, 45f), (inner, 40.5f, 65f),
            // Outer band, between the middle and outer river rings.
            (column, 54.5f, 8f), (outer, 54.5f, 24f), (stadium, 54.5f, 45f), (outer, 54.5f, 66f), (column, 54.5f, 82f),
            (outer, 63.5f, 18f), (bubbles, 63.5f, 31.5f), (outer, 63.5f, 45f), (bubbles, 63.5f, 58.5f), (outer, 63.5f, 72f),
            (outer, 72.5f, 20f), (column, 72.5f, 32.5f), (outer, 72.5f, 45f), (column, 72.5f, 57.5f), (outer, 72.5f, 70f),
        };
        for (int quarter = 0; quarter < 4; quarter++)
        {
            foreach (var (type, baseRadius, baseAngle) in pattern)
            {
                // Draw every random value first, so one rejected tank never shifts the others.
                float angleJitter = (float)(random.NextDouble() * 2 - 1) * .6f;
                float radiusJitter = (float)(random.NextDouble() * 2 - 1) * .4f;
                bool arc = type == TowerAssetType.FishTankArcInner || type == TowerAssetType.FishTankArcOuter;
                float radius = baseRadius * scale + (arc ? 0 : radiusJitter);
                float angle = (quarter * 90f + baseAngle + (arc ? 0 : angleJitter)) * Mathf.Deg2Rad;
                var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var tangent = new Vector2(-outward.y, outward.x);
                Vector2 local = outward * radius;
                // Tank x runs against the ring tangent seen from above (the model's +x is to the right of its front).
                bool clear = radius + 2f < wallRadius;
                foreach (var p in FishTankFootprint(type))
                {
                    if (!clear) break;
                    clear = !GlassWaterFloorLayout.IsChannel(local - tangent * p.x + outward * p.y, wallRadius, tileDepth);
                }
                if (!clear) continue;
                Vector2 world = towerCenter + local;
                result.Add((type, new Vector3(world.x, deckY, world.y),
                    Quaternion.LookRotation(new Vector3(outward.x, 0, outward.y), Vector3.up)));
            }
        }
        return result;
    }

    /// <summary>
    /// Deterministic detail-phase vines. The outside and inside face of every pillar are considered separately, so each
    /// face is its own building block. A smooth random density around each ring makes vines gather into patches with
    /// bare stretches between them. Each vine gets a random shape and may be mirrored to spread onto either arch.
    /// Outside faces crossed by stairs are skipped; inside, vines run alongside the glass stair ramp.
    /// </summary>
    public List<ChunkAssetData> BuildDetailVines(IEnumerable<ChunkAssetData> towerAssets)
    {
        var result = new List<ChunkAssetData>();
        if (heighIncrease <= 0 || detailVineObjects == null) return result;
        var variants = new List<(TowerAssetType type, Vector3[] samples)>();
        for (int i = 0; i < TowerAssetTypeExtensions.VineTypes.Length && i < detailVineObjects.Length; i++)
        {
            var prefab = detailVineObjects[i];
            if (prefab == null) continue;
            Mesh mesh = prefab.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) ?? prefab.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) continue;
            variants.Add((TowerAssetTypeExtensions.VineTypes[i], StairSamples(mesh)));
        }
        if (variants.Count == 0) return result;
        Mesh stairMesh = stairStepObject != null
            ? stairStepObject.GetComponent<TowerOfBabel.Buildings.Building>()?.GetStageMesh(10) ?? stairStepObject.GetComponent<MeshFilter>()?.sharedMesh
            : null;

        int FloorOf(ChunkAssetData a) => Mathf.FloorToInt((a.Position.y + .001f) / heighIncrease);
        var all = towerAssets.ToArray();
        var stairs = all.Where(a => a.AssetType == TowerAssetType.Stair).ToArray();
        foreach (var level in all.Where(a => a.AssetType == TowerAssetType.Pillar).GroupBy(FloorOf).OrderBy(g => g.Key))
        {
            var random = new System.Random(unchecked(detailSeed + level.Key * 7919));
            float bottom = level.Key * heighIncrease, top = bottom + heighIncrease;
            var nearbyStairs = stairMesh == null ? System.Array.Empty<ChunkAssetData>()
                : stairs.Where(s => s.Position.y > bottom - 1 && s.Position.y < top + 1).ToArray();
            // Each face of the ring gets its own patch pattern, so outside and inside patches don't line up.
            var patterns = new[] { new Patches(random), new Patches(random) };
            foreach (var pillar in level.OrderBy(p => Mathf.Repeat(Mathf.Atan2(p.Position.z - center.y, p.Position.x - center.x), Mathf.PI * 2)))
            {
                float angle = Mathf.Atan2(pillar.Position.z - center.y, pillar.Position.x - center.x);
                Vector3 outward = new Vector3(pillar.Position.x - center.x, 0, pillar.Position.z - center.y).normalized;
                for (int face = 0; face < 2; face++)
                {
                    // Draw every random value in a fixed order so one rejected face never shifts the others.
                    double roll = random.NextDouble();
                    var (type, samples) = variants[random.Next(variants.Count)];
                    Vector3 scale = new(random.NextDouble() < .5 ? -1 : 1, 1, 1);
                    float density = Mathf.Lerp(detailVineCoverage, patterns[face].Density(angle, detailVineCoverage), detailVineClustering);
                    if (roll >= density) continue;
                    bool outside = face == 0;
                    var rotation = Quaternion.LookRotation(outside ? outward : -outward, Vector3.up);
                    if (outside && stairMesh != null && TouchesStair(nearbyStairs, stairMesh.bounds, Matrix4x4.TRS(pillar.Position, rotation, scale), samples)) continue;
                    result.Add(new ChunkAssetData(0, type, pillar.Position, rotation, scale));
                }
            }
        }
        return result;
    }

    /// <summary>Smooth random density around a ring: a few overlapping waves, rescaled to keep the requested average.</summary>
    private readonly struct Patches
    {
        private readonly float phaseA, phaseB, phaseC;
        private readonly int wavesA, wavesB;
        public Patches(System.Random random)
        {
            phaseA = (float)random.NextDouble() * 6.283f; phaseB = (float)random.NextDouble() * 6.283f; phaseC = (float)random.NextDouble() * 6.283f;
            wavesA = 3 + random.Next(4); wavesB = 7 + random.Next(6);
        }
        public float Density(float angle, float average)
        {
            float wave = Mathf.Sin(angle * wavesA + phaseA) * .6f + Mathf.Sin(angle * wavesB + phaseB) * .3f + Mathf.Sin(angle * 23 + phaseC) * .1f;
            // wave lies in [-1, 1]; patches peak near 2.6x the average and fade to nothing between them.
            return Mathf.Clamp01(average * Mathf.Max(0, 1 + wave * 1.6f));
        }
    }

    // A few hundred surface points of the grown vine are enough to find stairs crossing it.
    private static Vector3[] StairSamples(Mesh mesh)
    {
        var vertices = mesh.vertices;
        int stride = Mathf.Max(1, vertices.Length / 240);
        var samples = new List<Vector3>();
        for (int i = 0; i < vertices.Length; i += stride) samples.Add(vertices[i]);
        return samples.ToArray();
    }

    /// <summary>Stairs may cross the vine's root: inside the tower it then grows out from the edge of a step.</summary>
    public const float StairRootAllowance = .8f;

    private static bool TouchesStair(ChunkAssetData[] stairs, Bounds mesh, Matrix4x4 vine, Vector3[] samples)
    {
        Vector3 origin = vine.GetColumn(3);
        foreach (var stair in stairs)
        {
            if ((new Vector2(stair.Position.x - origin.x, stair.Position.z - origin.z)).sqrMagnitude > 64) continue;
            Vector3 c = Vector3.Scale(mesh.center, stair.Scale), e = Vector3.Scale(mesh.extents, stair.Scale) + Vector3.one * .08f;
            var inverse = Quaternion.Inverse(stair.Rotation);
            foreach (var sample in samples)
            {
                if (sample.y < StairRootAllowance) continue;
                Vector3 local = inverse * (vine.MultiplyPoint3x4(sample) - stair.Position) - c;
                if (Mathf.Abs(local.x) < e.x && Mathf.Abs(local.y) < e.y && Mathf.Abs(local.z) < e.z) return true;
            }
        }
        return false;
    }

    private void OnDestroy() => floorMeshes.Dispose();

    public GameObject GetModelPrefab(TowerAssetType assetType)
    {
        return assetType switch
        {
            TowerAssetType.Floor => floorTileObject,
            TowerAssetType.GlassWaterFloor => glassWaterFloorObject,
            TowerAssetType.Stair => stairStepObject,
            TowerAssetType.Pillar => pillarObject,
            TowerAssetType.Arch => archObject,
            TowerAssetType.LavaLamp => detailLavaLampObject,
            TowerAssetType.Bench => interiorBenchObject,
            _ when assetType.IsStatue() =>
                interiorStatueObjects != null && assetType.StatueIndex() < interiorStatueObjects.Length ? interiorStatueObjects[assetType.StatueIndex()] : null,
            _ when assetType.IsFishTank() =>
                interiorFishTankObjects != null && assetType.FishTankIndex() < interiorFishTankObjects.Length ? interiorFishTankObjects[assetType.FishTankIndex()] : null,
            _ when assetType.IsVine() =>
                detailVineObjects != null && assetType.VineIndex() < detailVineObjects.Length ? detailVineObjects[assetType.VineIndex()] : null,
            _ => null
        };
    }

    private GameObject CreateTowerAsset(GameObject modelPrefab, TowerAssetType assetType,
        Vector3 position, Quaternion rotation, string assetName = null)
    {
        if (modelPrefab == null)
            throw new System.InvalidOperationException($"No model prefab is assigned for {assetType}.");

        GameObject instance = Instantiate(modelPrefab, position, rotation, parent);
        TowerAsset marker = instance.GetComponent<TowerAsset>();
        if (marker == null)
            marker = instance.AddComponent<TowerAsset>();
        marker.SetAssetType(assetType);
        if (!string.IsNullOrEmpty(assetName))
            instance.name = assetName;
        return instance;
    }
}
