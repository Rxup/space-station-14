using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Backmen.Explosion;

[TestFixture]
public sealed class ExplosionWallBreachTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task ExplosionBreaksUndamagedWallsAndLeavesTheRoom()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var entMan = Server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        EntityUid outsideWall = default;

        await Server.WaitPost(() =>
        {
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;

                    entMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
                }
            }

            outsideWall = entMan.SpawnAttachedTo("WallSolid", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            mapSys.InitializeMap(map.MapId);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var damageSys = entMan.System<DamageableSystem>();
            Assert.That(damageSys.GetTotalDamage(outsideWall), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(damageSys.CanBeDamagedBy(outsideWall, "Heat"), Is.True);
            Assert.That(damageSys.CanBeDamagedBy(outsideWall, "Blunt"), Is.True);
            Assert.That(damageSys.CanBeDamagedBy(outsideWall, "Piercing"), Is.True);

            var epicenter = entMan.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords);
            entMan.System<ExplosionSystem>().QueueExplosion(
                epicenter,
                "Default",
                totalIntensity: 8000f,
                slope: 5f,
                maxTileIntensity: 100f,
                cause: null);
        });

        await Pair.RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var damageSys = entMan.System<DamageableSystem>();
            Assert.That(WallBrokenOrDamaged(entMan, damageSys, outsideWall), Is.True,
                "An explosion must continue past the room walls and damage structures outside.");
        });
    }

    private static bool WallBrokenOrDamaged(IEntityManager entMan, DamageableSystem damageSys, EntityUid wall)
    {
        if (!entMan.EntityExists(wall) || entMan.Deleted(wall))
            return true;

        if (entMan.TryGetComponent(wall, out MetaDataComponent? meta) &&
            meta.EntityPrototype?.ID != "WallSolid")
            return true;

        return damageSys.GetTotalDamage(wall) > 0;
    }
}
