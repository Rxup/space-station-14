using System.Linq;
using System.Numerics;
using Content.Server._Lavaland.Biome;
using Content.Server._Lavaland.Procedural.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Lavaland.Procedural.Components;
using Content.Shared._Lavaland.Procedural.Prototypes;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Salvage;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._Lavaland.Procedural.Systems;

/// <summary>
/// Basic system to create Lavaland planet.
/// </summary>
public sealed partial class LavalandPlanetSystem : EntitySystem
{
    /// <summary>
    /// Whether lavaland is enabled or not.
    /// </summary>
    public bool LavalandEnabled = true;

    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<FixturesComponent> _fixtureQuery;

    protected override string SawmillName => "lavaland";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        // start-backmen: lavaland-no-shuttle
        SubscribeLocalEvent<GridInitializeEvent>(OnPlanetGridInit, after: new[] { typeof(ShuttleSystem) });
        // end-backmen: lavaland-no-shuttle

        _xformQuery = GetEntityQuery<TransformComponent>();
        _fixtureQuery = GetEntityQuery<FixturesComponent>();

        Subs.CVar(_config, CCVars.LavalandEnabled, value => LavalandEnabled = value, true);
    }

    #region Events

    // start-backmen: lavaland-no-shuttle
    private void OnPlanetGridInit(GridInitializeEvent ev)
    {
        var mapUid = Transform(ev.EntityUid).MapUid;
        if (mapUid == null || !HasComp<LavalandMapComponent>(mapUid.Value))
            return;

        StripPlanetGridShuttle(ev.EntityUid);
    }

    /// <summary>
    /// Lavaland is a planet. Generated grids stay put; visiting mining shuttles keep Shuttle.
    /// </summary>
    private void StripPlanetGridShuttle(EntityUid grid)
    {
        if (HasComp<DockingShuttleComponent>(grid) || HasComp<MiningShuttleComponent>(grid))
            return;

        RemComp<ShuttleComponent>(grid);
        // Grid init can remove Shuttle before its startup, so shutdown never makes the body static.
        _shuttle.Disable(grid);
    }
    // end-backmen: lavaland-no-shuttle

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _ruinBoundariesDict.Clear();

        var ent = GetPreloaderEntity();
        if (ent == null)
            return;

        Del(ent.Value.Owner);
    }

    #endregion

    #region Public API

    public void EnsurePreloaderMap()
    {
        // Already have a preloader?
        if (GetPreloaderEntity() != null)
            return;

        if (!LavalandEnabled)
            return;

        var mapUid = _map.CreateMap(out var mapId, false);
        EnsureComp<LavalandPreloaderComponent>(mapUid);
        _metaData.SetEntityName(mapUid, "Lavaland Preloader Map");
        _map.SetPaused(mapId, true);
    }

    public Entity<LavalandPreloaderComponent>? GetPreloaderEntity()
    {
        var query = AllEntityQuery<LavalandPreloaderComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            return (uid, comp);
        }

        return null;
    }

    public IEnumerable<Entity<LavalandMapComponent>> GetLavalands()
    {
        var lavalandsQuery = EntityQueryEnumerator<LavalandMapComponent>();
        while (lavalandsQuery.MoveNext(out var uid, out var comp))
        {
            yield return (uid, comp);
        }
    }

    /// <summary>
    /// Setup ALL instances of LavalandMapPrototype.
    /// </summary>
    public void SetupLavalands()
    {
        foreach (var lavaland in _proto.EnumeratePrototypes<LavalandMapPrototype>())
        {
            if (!SetupLavalandPlanet(out _, lavaland))
            {
                Log.Error($"Failed to load lavaland planet: {lavaland.ID}");
            }
        }
    }

    #endregion

    #region Planet Systems

    public bool SetupLavalandPlanet(
        out Entity<LavalandMapComponent>? lavaland,
        LavalandMapPrototype prototype,
        int? seed = null,
        Entity<LavalandPreloaderComponent>? preloader = null)
    {
        lavaland = null;

        if (preloader == null)
        {
            preloader = GetPreloaderEntity();
            if (preloader == null)
                return false;
        }

        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int)Gas.Oxygen] = 21.824779f;
            moles[(int)Gas.Nitrogen] = 82.10312f;

            var mixture = new GasMixture(moles, Atmospherics.T20C);
            _atmos.SetMapAtmosphere(preloader.Value, false, mixture);
        }



        // Basic setup.
        var lavalandMap = _map.CreateMap(out var lavalandMapId, runMapInit: false);
        var mapComp = EnsureComp<LavalandMapComponent>(lavalandMap);
        lavaland = (lavalandMap, mapComp);

        // If specified, force new seed
        seed ??= _random.Next();

        var lavalandPrototypeId = prototype.ID;

        PlanetBasicSetup(lavalandMap, prototype, seed.Value);

        // Ensure that it's paused
        _map.SetPaused(lavalandMapId, true);

        if (!SetupOutpost(lavalandMap, lavalandMapId, prototype.OutpostPath, out var outpost))
            return false;

        var loadBox = Box2.CentredAroundZero(new Vector2(prototype.RestrictedRange * 2, prototype.RestrictedRange * 2));

        mapComp.Outpost = outpost;
        mapComp.Seed = seed.Value;
        mapComp.PrototypeId = lavalandPrototypeId;

        EnsureComp<BiomeOptimizeComponent>(lavalandMap).LoadArea = loadBox;

        // Setup Ruins.
        var pool = _proto.Index(prototype.RuinPool);
        SetupRuins(pool, lavaland.Value, preloader.Value);

        // Hide all grids from the mass scanner.
        foreach (var grid in _map.GetAllGrids(lavalandMapId))
        {
            var flag = IFFFlags.Hide;

            #if DEBUG || TOOLS
            flag = IFFFlags.HideLabel;
            #endif

            _shuttle.AddIFFFlag(grid, flag);
            // start-backmen: lavaland-no-shuttle
            StripPlanetGridShuttle(grid);
            // end-backmen: lavaland-no-shuttle
        }

        QueueDel(preloader.Value);

        // Start!!1!!!
        _map.InitializeMap(lavalandMapId);

        // also preload the planet itself
        _biome.Preload(lavalandMap, Comp<BiomeComponent>(lavalandMap), loadBox);

        //_atmos.RebuildGridTiles((lavalandMap, gridAtmos, Comp<GasTileOverlayComponent>(lavalandMap), Comp<MapGridComponent>(lavalandMap), Transform(lavalandMap)));

        // Finally add destination
        var dest = AddComp<FTLDestinationComponent>(lavalandMap);
        dest.Whitelist = prototype.ShuttleWhitelist;

        return true;
    }

    private void PlanetBasicSetup(EntityUid lavalandMap, LavalandMapPrototype prototype, int seed)
    {
        // Name
        _metaData.SetEntityName(lavalandMap, Loc.GetString(prototype.Name));

        // Biomes
        _biome.EnsurePlanet(lavalandMap, _proto.Index(prototype.BiomePrototype), seed, mapLight: prototype.PlanetColor);

        // Marker Layers
        var biome = EnsureComp<BiomeComponent>(lavalandMap);
        foreach (var marker in prototype.OreLayers)
        {
            _biome.AddMarkerLayer(lavalandMap, biome, marker);
        }
        Dirty(lavalandMap, biome);

        // Gravity
        var gravity = EnsureComp<GravityComponent>(lavalandMap);
        gravity.Enabled = true;
        Dirty(lavalandMap, gravity);

        // Atmos
        var air = prototype.Atmosphere;
        // copy into a new array since the yml deserialization discards the fixed length
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        air.CopyTo(moles, 0);

        _atmos.SetMapAtmosphere(lavalandMap, false, new GasMixture(moles, prototype.Temperature));

        // Restricted Range
        var restricted = new RestrictedRangeComponent
        {
            Range = prototype.RestrictedRange,
        };
        AddComp(lavalandMap, restricted);

        // TODO: Make Restricted Range a square, because lavaland is... Well, a square.
    }

    private bool SetupOutpost(EntityUid lavaland, MapId lavalandMapId, ResPath path, out EntityUid outpost)
    {
        outpost = EntityUid.Invalid;

        // Setup Outpost
        if (!_mapLoader.TryLoadGrid(lavalandMapId, path, out var outpostGrid))
        {
            Log.Error("Failed to load Lavaland outpost!");
            return false;
        }

        outpost = outpostGrid.Value;

        // Align outpost to planet
        _transform.SetCoordinates(outpost, new EntityCoordinates(lavaland, 0, 0));

        // Name it
        _metaData.SetEntityName(outpost, Loc.GetString("lavaland-planet-outpost"));
        var member = EnsureComp<LavalandMemberComponent>(outpost);
        member.SignalName = Loc.GetString("lavaland-planet-outpost");

        return true;
    }

    #endregion

    #region Ruin Generation

    private void SetupRuins(LavalandRuinPoolPrototype pool, Entity<LavalandMapComponent> lavaland, Entity<LavalandPreloaderComponent> preloader)
    {
        // _random.SetSeed(lavaland.Comp.Seed); работает не корректно и задает seed для всех систем
        var rand = new Random(lavaland.Comp.Seed);

        var boundary = GetOutpostBoundary(lavaland);
        if (boundary == null)
            return;

        var coords = GetCoordinates(pool.RuinDistance, pool.MaxDistance);
        rand.Shuffle(coords);
        var usedSpace = new List<Box2> { boundary.Value };

        // Load grid ruins
        SetupHugeRuins(pool.GridRuins, lavaland, preloader, rand, pool.RuinDistance, ref coords, ref usedSpace);

        // Create a new list that excludes all already used spaces that intersect with big ruins.
        // Sweet optimization (another lag machine).
        var newCoords = coords.ToHashSet();
        foreach (var usedBox in usedSpace)
        {
            var list = coords.Where(coord => !usedBox.Contains(coord)).ToHashSet();
            newCoords = newCoords.Concat(list).ToHashSet();
        }

        coords = newCoords.ToList();

        // Load dungeon ruins
        // TODO: make it actual dungeons instead of spawning markers
        SetupDungeonRuins(pool.DungeonRuins, lavaland, rand, pool.RuinDistance, ref coords, ref usedSpace);
    }

    /// <summary>
    /// Contains all already calculated ruin bounds to fastly reuse them in new rounds.
    /// </summary>
    private Dictionary<string, Box2> _ruinBoundariesDict = new();

    private void SetupHugeRuins(
        Dictionary<ProtoId<LavalandGridRuinPrototype>, ushort> ruins,
        Entity<LavalandMapComponent> lavaland,
        Entity<LavalandPreloaderComponent> preloader,
        Random random,
        float ruinDistance,
        ref List<Vector2> coords,
        ref List<Box2> usedSpace)
    {
        // Get and sort all ruins, because we can't sort dictionaries
        var list = GetGridRuinProtos(ruins);
        list.Sort((x, y) => x.Priority.CompareTo(y.Priority));

        // Place them down randomly
        foreach (var ruin in list)
        {
            var attempts = 0;
            while (!LoadGridRuin(ruin, lavaland, preloader, random, ref _ruinBoundariesDict, ref usedSpace, ref coords))
            {
                attempts++;
                if (attempts > ruin.SpawnAttemps)
                    break;
            }
        }
    }

    private void SetupDungeonRuins(
        Dictionary<ProtoId<LavalandDungeonRuinPrototype>, ushort> ruins,
        Entity<LavalandMapComponent> lavaland,
        Random random,
        float ruinDistance,
        ref List<Vector2> coords,
        ref List<Box2> usedSpace)
    {
        // Get and sort all ruins, because we can't sort dictionaries
        var list = GetDungeonRuinProtos(ruins);
        list.Sort((x, y) => x.Priority.CompareTo(y.Priority));

        // Place them down randomly
        foreach (var ruin in list)
        {
            var attempts = 0;
            while (!LoadDungeonRuin(ruin, lavaland, random, ref usedSpace, ref coords))
            {
                attempts++;
                if (attempts > ruin.SpawnAttemps)
                    break;
            }
        }
    }

    private Box2? GetOutpostBoundary(Entity<LavalandMapComponent> lavaland, FixturesComponent? manager = null, TransformComponent? xform = null)
    {
        var uid = lavaland.Comp.Outpost;

        if (!Resolve(uid, ref manager, ref xform) || xform.MapUid != lavaland)
            return null;

        var aabbs = new Box2();

        var transform = _physics.GetRelativePhysicsTransform((uid, xform), xform.MapUid.Value);
        foreach (var fixture in manager.Fixtures.Values)
        {
            if (!fixture.Hard)
                return null;

            var aabb = fixture.Shape.ComputeAABB(transform, 0);
            aabbs = aabbs.Union(aabb);
        }

        aabbs = aabbs.Enlarged(8f);
        return aabbs;
    }

    private bool LoadDungeonRuin(
        LavalandDungeonRuinPrototype ruin,
        Entity<LavalandMapComponent> lavaland,
        Random random,
        ref List<Box2> usedSpace,
        ref List<Vector2> coords)
    {
        if (coords.Count == 0)
            return false;

        var coord = random.Pick(coords);
        var box = Box2.CentredAroundZero(ruin.Boundary);

        // Why there's no method to move the Box2 around???
        var v1 = box.BottomLeft + coord;
        var v2 = box.TopRight + coord;
        var ruinBox = new Box2(v1, v2); // This is ruin box, but moved to it's correct coords on the map

        // If any used boundary intersects with current boundary, return
        if (usedSpace.Any(used => used.Intersects(ruinBox)))
        {
            Log.Debug("Ruin can't be placed on it's coordinates, skipping spawn");
            return false;
        }

        // Spawn the marker
        Spawn(ruin.SpawnedMarker, new EntityCoordinates(lavaland, coord));

        usedSpace.Add(ruinBox);
        coords.Remove(coord);
        return true;
    }

    #endregion

    #region Helper Methods

    private List<Vector2> GetCoordinates(float distance, float maxDistance)
    {
        var coords = new List<Vector2>();
        var moveVector = new Vector2(maxDistance, maxDistance);

        while (moveVector.Y >= -maxDistance)
        {
            // i love writing shitcode
            // Moving like a snake through the entire map placing all dots onto its places.

            while (moveVector.X > -maxDistance)
            {
                coords.Add(moveVector);
                moveVector += new Vector2(-distance, 0);
            }

            coords.Add(moveVector);
            moveVector += new Vector2(0, -distance);

            while (moveVector.X < maxDistance)
            {
                coords.Add(moveVector);
                moveVector += new Vector2(distance, 0);
            }

            coords.Add(moveVector);
            moveVector += new Vector2(0, -distance);
        }

        return coords;
    }

    private List<LavalandGridRuinPrototype> GetGridRuinProtos(Dictionary<ProtoId<LavalandGridRuinPrototype>, ushort> protos)
    {
        var list = new List<LavalandGridRuinPrototype>();

        foreach (var (protoId, count) in protos)
        {
            var proto = _proto.Index(protoId);
            for (var i = 0; i < count; i++)
            {
                list.Add(proto);
            }
        }

        return list;
    }

    private List<LavalandDungeonRuinPrototype> GetDungeonRuinProtos(Dictionary<ProtoId<LavalandDungeonRuinPrototype>, ushort> protos)
    {
        var list = new List<LavalandDungeonRuinPrototype>();
        foreach (var (protoId, count) in protos)
        {
            var proto = _proto.Index(protoId);
            for (var i = 0; i < count; i++)
            {
                list.Add(proto);
            }
        }

        return list;
    }

    #endregion
}
