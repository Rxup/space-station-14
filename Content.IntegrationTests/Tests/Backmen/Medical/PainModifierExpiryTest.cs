using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Pain;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Expiring pain modifiers must not modify the dictionaries while their Update loops are enumerating them.
/// </summary>
[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.PainEnabled), true)]
public sealed class PainModifierExpiryTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task TemporaryPainModifiers_ExpireWithoutEnumerationErrors()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid head = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            head = entMan.GetComponent<ConsciousnessComponent>(human).NerveSystem!.Value.Comp.RootNerve;
            var nerve = entMan.GetComponent<NerveOrganComponent>(head);
            var nerveSystem = entMan.GetComponent<NerveSystemComponent>(entMan.GetComponent<ConsciousnessComponent>(human).NerveSystem!.Value);
            var pain = entMan.System<ServerPainSystem>();

            Assert.That(
                pain.TryAddPainModifier(
                    nerveSystem.Owner,
                    head,
                    "AuditTemporaryPain",
                    FixedPoint2.New(10),
                    PainType.TraumaticPain,
                    nerveSystem,
                    TimeSpan.FromSeconds(0.2)),
                Is.True);
            Assert.That(
                pain.TryAddPainFeelsModifier(
                    human,
                    "AuditTemporaryFeels",
                    head,
                    FixedPoint2.New(-0.2),
                    nerve,
                    TimeSpan.FromSeconds(0.2)),
                Is.True);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var nerveSystem = entMan.GetComponent<NerveSystemComponent>(entMan.GetComponent<ConsciousnessComponent>(human).NerveSystem!.Value);
            var nerve = entMan.GetComponent<NerveOrganComponent>(head);

            Assert.That(nerveSystem.Modifiers.ContainsKey((head, "AuditTemporaryPain")), Is.False);
            Assert.That(nerve.PainFeelingModifiers.ContainsKey((human, "AuditTemporaryFeels")), Is.False);
        });
    }
}
