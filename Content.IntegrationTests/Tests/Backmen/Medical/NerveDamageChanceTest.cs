using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class NerveDamageChanceTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task NerveDamageChance_IsNotDisabled()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BkmBodySharedSystem>();
            Assert.That(body.TryGetWoundableTargetByType(human, BodyPartType.Chest, null, out var chest), Is.True);

            var wounds = entMan.System<WoundSystem>();
            Assert.That(wounds.TryInduceWound(chest, "Blunt", FixedPoint2.New(25), out var wound), Is.True);
            var woundable = entMan.GetComponent<WoundableComponent>(chest);
            var inflicter = entMan.GetComponent<TraumaInflicterComponent>(wound!.Value.Owner);
            inflicter.TraumasChances[TraumaType.NerveDamage] = FixedPoint2.New(1);

            var trauma = entMan.System<ServerTraumaSystem>();
            Assert.That(
                trauma.RandomNerveDamageChance((chest, woundable), (wound.Value.Owner, inflicter)),
                Is.True,
                "NerveDamage trauma chance must not be a permanent false stub.");
        });
    }
}
