using Content.IntegrationTests.Fixtures;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Loadouts;

[TestFixture]
public sealed class SecuritySidearmLoadoutTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task StarterSidearmIsNotDuplicated()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stationSpawning = entMan.System<StationSpawningSystem>();

            foreach (var job in new[] { "SecurityOfficer", "Warden", "HeadOfSecurity" })
            {
                var profile = new HumanoidCharacterProfile();
                var mob = stationSpawning.SpawnPlayerMob(testMap.GridCoords, job: job, profile, station: null);

                var pistolCount = CountPrototype(entMan, mob, "WeaponPistolMk58");
                var magazineCount = CountPrototype(entMan, mob, "MagazinePistol9x17");

                entMan.DeleteEntity(mob);

                Assert.That(pistolCount, Is.EqualTo(1), $"{job} should get exactly one starter sidearm.");
                Assert.That(magazineCount, Is.GreaterThanOrEqualTo(1), $"{job} should still get magazines for the starter sidearm.");
            }
        });
    }

    private static int CountPrototype(IEntityManager entMan, EntityUid owner, string prototypeId)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID != prototypeId || uid == owner)
                continue;

            var parent = xform.ParentUid;
            while (parent.IsValid())
            {
                if (parent == owner)
                {
                    count++;
                    break;
                }

                if (!entMan.TryGetComponent<TransformComponent>(parent, out var parentXform))
                    break;

                parent = parentXform.ParentUid;
            }
        }

        return count;
    }
}
