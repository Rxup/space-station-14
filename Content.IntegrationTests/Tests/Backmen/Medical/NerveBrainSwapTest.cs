using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Replacing a brain must drop the old nerve-system link and carry existing wound pain to the new brain.
/// </summary>
[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.PainEnabled), true)]
public sealed class NerveBrainSwapTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId OrganHumanBrain = "OrganHumanBrain";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task BrainSwap_ClearsOldWoundPainAndRestoresItOnNewBrain()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(20) } };
            entMan.System<DamageableSystem>().ChangeDamage(human, damage, targetPart: TargetBodyPart.Chest);

            Assert.That(body.TryGetOrganByCategory(human, "Brain", out var brain), Is.True);
            var consciousness = entMan.GetComponent<ConsciousnessComponent>(human);
            Assert.That(consciousness.NerveSystem, Is.Not.Null);
            var oldNerve = entMan.GetComponent<NerveSystemComponent>(consciousness.NerveSystem!.Value);
            Assert.That(oldNerve.Pain, Is.GreaterThan(FixedPoint2.Zero), "The wound must produce pain before the brain is removed.");
            Assert.That(consciousness.Modifiers.Keys.Any(key => key.Item1 == brain.Owner), Is.True,
                "The original brain must own the current wound-pain modifier.");

            Assert.That(organs.RemoveOrgan(brain, entMan.GetComponent<OrganComponent>(brain)), Is.True);
            Assert.That(consciousness.NerveSystem, Is.Null, "Removing the brain must clear its nerve-system link.");
            Assert.That(consciousness.Modifiers.Keys.Any(key => key.Item1 == brain.Owner), Is.False,
                "Removing the brain must remove modifiers keyed to the old nerve system.");

            var newBrain = entMan.SpawnEntity(OrganHumanBrain, map.MapCoords);
            Assert.That(organs.InsertOrganIntoBody(human, newBrain), Is.True);

            Assert.That(consciousness.NerveSystem, Is.Not.Null);
            Assert.That(consciousness.NerveSystem!.Value.Owner, Is.EqualTo(newBrain));
            var newNerve = entMan.GetComponent<NerveSystemComponent>(newBrain);
            Assert.That(newNerve.Pain, Is.GreaterThan(FixedPoint2.Zero),
                "The replacement brain must pick up pain from the existing wound.");
            Assert.That(consciousness.Modifiers.Keys.Any(key => key.Item1 == newBrain && key.Item2 == "WoundPain"), Is.True);
            Assert.That(consciousness.Modifiers.Keys.Any(key => key.Item1 == brain.Owner), Is.False,
                "The old brain's wound-pain modifier must not linger after the swap.");
        });
    }
}
