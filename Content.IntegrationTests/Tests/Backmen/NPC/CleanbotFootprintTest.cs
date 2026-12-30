using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.NPC;
using Content.Server.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Backmen.NPC;

[TestFixture]
public sealed class CleanbotFootprintTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    [Test]
    public async Task CleanbotCleansVisibleFootprints()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bot = default;
        EntityUid footprint = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = 1; x <= 2; x++)
            {
                mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            bot = entMan.SpawnAtPosition("MobCleanBot", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            footprint = entMan.SpawnAtPosition("Footstep", map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));

            var blackboard = new NPCBlackboard();
            blackboard.SetValue(NPCBlackboard.Owner, bot);
            var result = entMan.System<NPCUtilitySystem>().GetEntities(blackboard, "NearbyPuddles", bestOnly: false);

            Assert.That(result.GetEnumerable().Any(x => x.Key == footprint), Is.True,
                "The cleanbot target query must include visible footprint stains.");
        });

        await Pair.RunSeconds(8);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.Deleted(footprint), Is.True,
                "The cleanbot must mop footprint stains instead of ignoring them.");
        });
    }
}
