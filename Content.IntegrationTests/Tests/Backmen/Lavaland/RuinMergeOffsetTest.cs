using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._Lavaland.Procedural.Systems;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Backmen.Lavaland;

[TestFixture]
public sealed class RuinMergeOffsetTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task MergeKeepsRuinAtPlacement()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var mapSys = entMan.System<SharedMapSystem>();
            var transform = entMan.System<SharedTransformSystem>();
            var gridFixture = entMan.System<GridFixtureSystem>();

            // Lavaland's map entity also owns a MapGridComponent (a planet grid),
            // so parent the ruin grid to the map, not to a separate grid.
            var planetUid = mapSys.CreateMap(out var planetMapId);
            var planetGrid = entMan.EnsureComponent<MapGridComponent>(planetUid);
            mapSys.SetTile(planetUid, planetGrid, Vector2i.Zero, testMap.Tile.Tile);

            var ruinGrid = mapSys.CreateGridEntity(planetMapId);
            mapSys.SetTile(ruinGrid.Owner, ruinGrid.Comp, Vector2i.Zero, testMap.Tile.Tile);

            transform.SetCoordinates(ruinGrid.Owner, new EntityCoordinates(planetUid, new Vector2(100, 100)));

            var ruinTileWorld = mapSys.GridTileToWorldPos(ruinGrid.Owner, ruinGrid.Comp, Vector2i.Zero);
            var expectedTile = mapSys.WorldToTile(planetUid, planetGrid, ruinTileWorld);

            var matrix = entMan.System<LavalandPlanetSystem>().GetRuinMergeMatrix(
                planetUid,
                planetGrid,
                ruinGrid.Owner);

            gridFixture.Merge(planetUid, ruinGrid.Owner, matrix);

            Assert.That(mapSys.TryGetTileRef(planetUid, planetGrid, expectedTile, out var tile),
                Is.True, $"Merged ruin tile should stay at {expectedTile}.");
            Assert.That(tile.Tile.IsEmpty, Is.False);
        });
    }
}
