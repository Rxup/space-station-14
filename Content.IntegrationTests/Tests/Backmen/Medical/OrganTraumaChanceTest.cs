using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class OrganTraumaChanceTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task SmallPiercingHits_AccumulateIntoOrganTraumaRoll()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BkmBodySharedSystem>();
            var wounds = entMan.System<WoundSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();

            Assert.That(body.TryGetWoundableTargetByType(
                human, BodyPartType.Chest, null, out var chest), Is.True);

            // A 9x17 pistol round: 9 piercing per shot, while the Piercing threshold is 12.
            Assert.That(wounds.TryInduceWound(
                chest, "Piercing", FixedPoint2.New(9), out var wound), Is.True);

            var inflicter = entMan.GetComponent<TraumaInflicterComponent>(wound!.Value.Owner);
            inflicter.TraumasChances[TraumaType.OrganDamage] = FixedPoint2.New(1);

            Assert.That(trauma.HasWoundableTrauma(chest, TraumaType.OrganDamage), Is.False,
                "The first 9-damage hit must not roll yet; it is below the 12-point threshold.");

            Assert.That(wounds.TryInduceWound(
                chest, "Piercing", FixedPoint2.New(9), out _), Is.True);

            Assert.That(trauma.HasWoundableTrauma(chest, TraumaType.OrganDamage), Is.True,
                "The second 9-damage hit must cross the 12-point threshold and roll organ trauma.");
        });
    }
}
