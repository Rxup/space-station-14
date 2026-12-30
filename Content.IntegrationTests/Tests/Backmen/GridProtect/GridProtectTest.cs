using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Construction;
using Content.Shared._Lavaland.Procedural.Components;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared.Backmen.Arrivals;
using Content.Shared.Charges.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.RCD.Components;
using Content.Shared.Tiles;
using Content.Shared.Tools.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Backmen.GridProtect;

[TestFixture]
public sealed class GridProtectTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task ProtectedGridBlocksConstructionFlatpackAndDamage()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        EntityUid user = default;
        EntityUid wall = default;
        EntityUid window = default;
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            entMan.EnsureComponent<ArrivalsProtectGridComponent>(map.Grid);
            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid);
            EnsureTiles(map, new Vector2i(1, 0), new Vector2i(0, 1), new Vector2i(1, 1), new Vector2i(2, 0));
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            wall = entMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            window = entMan.SpawnAttachedTo("FrostyTintedWindow", map.GridCoords.Offset(new Vector2(0.5f, 1.5f)));
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1.5f, 1.5f)));
            entMan.System<SharedMapSystem>().InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var build = new BuildAttemptEvent(user, null, map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            entMan.EventBus.RaiseEvent(EventSource.Local, build);
            Assert.That(build.Cancelled, Is.True, "Players must not construct on a protected arena grid.");

            var unpack = new FlatPackUserAttemptUseEvent(user, "SolarAssembly", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(map.Grid.Owner, ref unpack, true);
            Assert.That(unpack.Cancelled, Is.True, "Players must not unpack flatpacks on a protected arena grid.");

            var toolUse = new ToolUserAttemptUseEvent(wall);
            entMan.EventBus.RaiseLocalEvent(user, ref toolUse, true);
            Assert.That(toolUse.Cancelled, Is.True, "Players must not use tools to deconstruct the arena.");

            var protect = entMan.System<SharedArrivalsProtectSystem>();
            Assert.That(protect.IsLocationProtected(map.GridCoords.Offset(new Vector2(1.5f, 0.5f))), Is.True);
            var outside = entMan.System<SharedTransformSystem>()
                .ToMapCoordinates(map.GridCoords.Offset(new Vector2(3.05f, 0.5f)));
            Assert.That(protect.IsLocationProtected(new EntityCoordinates(map.MapUid, outside.Position)), Is.False,
                "A click just outside the protected grid must stay allowed.");

            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(500) } };
            var damageSys = entMan.System<DamageableSystem>();
            damageSys.TryChangeDamage(wall, damage, ignoreResistances: true);
            damageSys.TryChangeDamage(window, damage, ignoreResistances: true);
            Assert.That(entMan.EntityExists(wall), Is.True, "Arena walls must survive damage.");
            Assert.That(entMan.EntityExists(window), Is.True, "Arena windows must survive damage.");
            Assert.That(damageSys.GetTotalDamage(wall), Is.EqualTo(FixedPoint2.Zero));

            damageSys.TryChangeDamage(mob, new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(10) } }, ignoreResistances: true);
            Assert.That(damageSys.GetTotalDamage(mob), Is.GreaterThan(FixedPoint2.Zero),
                "Mobs on the arena must still take damage.");
            Assert.That(entMan.HasComponent<GodmodeComponent>(mob), Is.False);
            Assert.That(entMan.HasComponent<ArrivalsProtectComponent>(mob), Is.False);
        });
    }

    [Test]
    public async Task ProtectedGridNeverProtectsMobsAndHonorsBuildingExemptTag()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        EntityUid mob = default;
        EntityUid seal = default;
        EntityUid wall = default;

        await Server.WaitPost(() =>
        {
            entMan.EnsureComponent<ArrivalsProtectGridComponent>(map.Grid);
            EnsureTiles(map, new Vector2i(1, 0), new Vector2i(0, 1));
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            seal = entMan.SpawnAttachedTo("SpawnerWallOfSteadfastnessSeal", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            wall = entMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(0.5f, 1.5f)));
            entMan.System<SharedMapSystem>().InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ArrivalsProtectComponent>(mob), Is.False,
                "Mobs must not receive entity protection on any protected grid.");
            Assert.That(entMan.HasComponent<GodmodeComponent>(mob), Is.False);
            Assert.That(entMan.HasComponent<ArrivalsProtectComponent>(seal), Is.False,
                "Buildings tagged ArrivalsProtectExempt must stay unprotected.");
            var mobTool = new ToolUserAttemptUseEvent(mob);
            entMan.EventBus.RaiseLocalEvent(mob, ref mobTool, true);
            Assert.That(mobTool.Cancelled, Is.False, "Tools must still work on mobs standing on a protected grid.");

            Assert.That(entMan.HasComponent<ArrivalsProtectComponent>(wall), Is.True,
                "Untagged buildings on a protected grid must stay protected.");
        });
    }

    [Test]
    public async Task UnprotectedGridAllowsConstructionFlatpackAndDamage()
    {
        var map = await Pair.CreateTestMap();
        var entMan = Server.EntMan;

        await Server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var wall = entMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));

            var build = new BuildAttemptEvent(user, null, map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            entMan.EventBus.RaiseEvent(EventSource.Local, build);
            Assert.That(build.Cancelled, Is.False);

            var unpack = new FlatPackUserAttemptUseEvent(user, "SolarAssembly", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(map.Grid.Owner, ref unpack, true);
            Assert.That(unpack.Cancelled, Is.False);

            var damageSys = entMan.System<DamageableSystem>();
            damageSys.TryChangeDamage(wall, new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(50) } }, ignoreResistances: true);
            Assert.That(damageSys.GetTotalDamage(wall), Is.GreaterThan(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task LavalandOutpostAndMiningShuttleAllowConstruction()
    {
        var map = await Pair.CreateTestMap();
        var entMan = Server.EntMan;

        await Server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid);
            var lavaland = entMan.EnsureComponent<LavalandMapComponent>(map.MapUid);
            lavaland.Outpost = map.Grid.Owner;

            var target = map.GridCoords.Offset(new Vector2(1.5f, 0.5f));
            var protect = entMan.System<SharedArrivalsProtectSystem>();
            Assert.That(protect.IsLocationProtected(target), Is.False,
                "The Lavaland outpost must stay buildable.");

            var build = new BuildAttemptEvent(default, null, target);
            entMan.EventBus.RaiseEvent(EventSource.Local, build);
            Assert.That(build.Cancelled, Is.False, "Construction on the Lavaland outpost must be allowed.");

            lavaland.Outpost = EntityUid.Invalid;
            entMan.EnsureComponent<MiningShuttleComponent>(map.Grid);
            Assert.That(protect.IsLocationProtected(target), Is.False,
                "The mining shuttle must stay buildable.");

            build = new BuildAttemptEvent(default, null, target);
            entMan.EventBus.RaiseEvent(EventSource.Local, build);
            Assert.That(build.Cancelled, Is.False, "Construction on the mining shuttle must be allowed.");

            entMan.RemoveComponent<MiningShuttleComponent>(map.Grid);
            build = new BuildAttemptEvent(default, null, target);
            entMan.EventBus.RaiseEvent(EventSource.Local, build);
            Assert.That(build.Cancelled, Is.True, "Other protected grids must still block construction.");
        });
    }

    [Test]
    public async Task ProtectedGridBlocksRcdConstruction()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        EntityUid user = default;
        EntityUid rcd = default;
        var target = map.GridCoords.Offset(new Vector2(1.5f, 0.5f));

        await Server.WaitPost(() =>
        {
            entMan.EnsureComponent<ArrivalsProtectGridComponent>(map.Grid);
            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid);

            var mapSys = entMan.System<SharedMapSystem>();
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(2, 0), map.Tile.Tile);

            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            rcd = entMan.SpawnAttachedTo("RCD", map.GridCoords);
            mapSys.InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, rcd, checkActionBlocker: false, animate: false), Is.True);
            var charges = entMan.System<SharedChargesSystem>();
            charges.SetMaxCharges(rcd, 100);
            charges.SetCharges(rcd, 100);
        });

        await Server.WaitPost(() =>
        {
            entMan.System<SharedInteractionSystem>().InteractUsing(user, rcd, map.Grid.Owner, target, checkCanInteract: false, checkCanUse: false);
        });
        await Pair.RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var walls = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "WallSolid" && xform.GridUid == map.Grid.Owner)
                    walls++;
            }

            Assert.That(walls, Is.EqualTo(0), "RCD must not place walls on a protected arena grid.");
        });
    }

    [Test]
    public async Task LavalandOutpostAllowsRcdConstruction()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        EntityUid user = default;
        EntityUid rcd = default;
        var target = map.GridCoords.Offset(new Vector2(1.5f, 0.5f));

        await Server.WaitPost(() =>
        {
            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid);
            entMan.EnsureComponent<LavalandMapComponent>(map.MapUid).Outpost = map.Grid.Owner;

            var mapSys = entMan.System<SharedMapSystem>();
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(2, 0), map.Tile.Tile);

            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            rcd = entMan.SpawnAttachedTo("RCD", map.GridCoords);
            mapSys.InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, rcd, checkActionBlocker: false, animate: false), Is.True);
            var charges = entMan.System<SharedChargesSystem>();
            charges.SetMaxCharges(rcd, 100);
            charges.SetCharges(rcd, 100);
        });

        await Server.WaitPost(() =>
        {
            entMan.System<SharedInteractionSystem>().InteractUsing(user, rcd, map.Grid.Owner, target, checkCanInteract: false, checkCanUse: false);
        });
        await Pair.RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var walls = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "WallSolid" && xform.GridUid == map.Grid.Owner)
                    walls++;
            }

            Assert.That(walls, Is.EqualTo(1), "RCD must be able to build on the Lavaland outpost.");
        });
    }

    [Test]
    public async Task HolyAltarStillAcceptsBlessedBibleOnProtectedGrid()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        EntityUid user = default;
        EntityUid altar = default;
        EntityUid bible = default;

        await Server.WaitPost(() =>
        {
            entMan.EnsureComponent<ArrivalsProtectGridComponent>(map.Grid);
            entMan.EnsureComponent<ProtectedGridComponent>(map.Grid);
            EnsureTiles(map, new Vector2i(1, 0));
            altar = entMan.SpawnAttachedTo("HolyAltar", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            entMan.System<Content.Shared.Tag.TagSystem>().AddTag(altar, "ArrivalsProtectExempt");
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            bible = entMan.SpawnAttachedTo("BlessedBible", map.GridCoords);
            entMan.System<SharedMapSystem>().InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, bible, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(entMan.HasComponent<ArrivalsProtectComponent>(altar), Is.False);
            var toolUse = new ToolUserAttemptUseEvent(altar);
            entMan.EventBus.RaiseLocalEvent(user, ref toolUse, true);
            Assert.That(toolUse.Cancelled, Is.False, "HolyAltar must remain usable with BlessedBible.");
        });

        await Server.WaitPost(() =>
        {
            entMan.System<SharedInteractionSystem>().InteractUsing(user, bible, altar, entMan.GetComponent<TransformComponent>(altar).Coordinates, checkCanInteract: false, checkCanUse: false);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<DoAfterComponent>(user), Is.True,
                "Using BlessedBible on HolyAltar should start the summon do-after.");
        });

        await Pair.RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            var spawned = false;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID is "UriilSpawn" or "MobUriil")
                    spawned = true;
            }

            Assert.That(spawned, Is.True, "HolyAltar must still summon Uriil on a protected arena.");
        });
    }

    [Test]
    public async Task UriilArenaLoadsAsProtectedGrid()
    {
        var entMan = Server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var mapLoader = entMan.System<MapLoaderSystem>();

        await Server.WaitAssertion(() =>
        {
            mapSys.CreateMap(out var mapId);
            Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath("/Maps/Backmen/Lavaland/uriilArena.yml"), out var grid), Is.True);
            Assert.That(entMan.HasComponent<ArrivalsProtectGridComponent>(grid!.Value.Owner), Is.True);
            Assert.That(entMan.HasComponent<ProtectedGridComponent>(grid.Value.Owner), Is.True);

            var altarTagged = false;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID != "HolyAltar" || xform.GridUid != grid.Value.Owner)
                    continue;

                altarTagged = entMan.System<Content.Shared.Tag.TagSystem>().HasTag(uid, "ArrivalsProtectExempt");
            }

            Assert.That(altarTagged, Is.True, "The arena altar must carry ArrivalsProtectExempt.");
            mapSys.DeleteMap(mapId);
        });
    }

    private void EnsureTiles(TestMapData map, params Vector2i[] indices)
    {
        var mapSys = Server.EntMan.System<SharedMapSystem>();
        foreach (var index in indices)
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, index, map.Tile.Tile);
    }

    private async Task<TestMapData> CreateProtectedMap()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        await Server.WaitPost(() =>
        {
            Server.EntMan.EnsureComponent<ArrivalsProtectGridComponent>(map.Grid);
            Server.EntMan.EnsureComponent<ProtectedGridComponent>(map.Grid);
            Server.EntMan.System<SharedMapSystem>().InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);
        return map;
    }
}
