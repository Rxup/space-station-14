using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Armor;
using Content.Shared.Body.Part;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Combat;

[TestFixture]
public sealed class HardsuitHelmetArmorTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

#pragma warning disable RA0002
    [Test]
    public async Task HelmetsMatchTheirSuitArmor()
    {
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var factory = entMan.ComponentFactory;
            var byHelmet = new Dictionary<string, List<EntityPrototype>>();

            foreach (var suit in Server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (suit.Abstract || !suit.ID.StartsWith("ClothingOuterHardsuit"))
                    continue;

                if (!suit.TryGetComponent<ToggleableClothingComponent>(out var toggle, factory))
                    continue;

                var helmetId = toggle!.ClothingPrototype.Id;
                if (!helmetId.StartsWith("ClothingHead"))
                    continue;

                if (!byHelmet.TryGetValue(helmetId, out var suits))
                {
                    suits = new List<EntityPrototype>();
                    byHelmet[helmetId] = suits;
                }

                suits.Add(suit);
            }

            var checkedPairs = 0;
            foreach (var (helmetId, suits) in byHelmet)
            {
                var expectedId = "ClothingOuterHardsuit" +
                                 helmetId.Replace("ClothingHeadHelmetHardsuit", string.Empty);
                var suit = suits.FirstOrDefault(x => x.ID == expectedId) ??
                           suits.FirstOrDefault(x => !x.ID.EndsWith("Special") &&
                                                     !x.ID.EndsWith("Real") &&
                                                     !x.ID.EndsWith("MouseOps")) ??
                           suits[0];
                var helmet = Server.ProtoMan.Index<EntityPrototype>(helmetId);

                Assert.That(helmet.TryGetComponent<ArmorComponent>(out var helmetArmor, factory), Is.True,
                    $"{helmetId} must have an Armor component.");
                Assert.That(suit.TryGetComponent<ArmorComponent>(out var suitArmor, factory), Is.True,
                    $"{suit.ID} must have an Armor component.");
                Assert.That(helmetArmor!.ArmorCoverage.Contains(BodyPartType.Head), Is.True,
                    $"{helmetId} must cover the head.");

                AssertDamageModifiersEqual(suitArmor!.Modifiers, helmetArmor.Modifiers, helmetId, suit.ID);
                AssertTraumaDeductionsEqual(suitArmor, helmetArmor, helmetId, suit.ID);
                checkedPairs++;
            }

            var extraPairs = new Dictionary<string, string>
            {
                ["ClothingHeadHelmetFire"] = "ClothingOuterSuitFire",
                ["ClothingHeadHelmetAtmosFire"] = "ClothingOuterSuitAtmosFire",
                ["ClothingHeadHelmetSpaceNinja"] = "ClothingOuterSuitSpaceNinja",
                ["ClothingHeadHelmetSpaceNinjaBK"] = "ClothingOuterSuitSpaceNinja",
                ["ClothingHeadSecurityPilotHelmet"] = "ClothingOuterHardsuitSecurityPilot",
            };
            foreach (var (helmetId, suitId) in extraPairs)
            {
                var helmet = Server.ProtoMan.Index<EntityPrototype>(helmetId);
                var suit = Server.ProtoMan.Index<EntityPrototype>(suitId);
                Assert.That(helmet.TryGetComponent<ArmorComponent>(out var helmetArmor, factory), Is.True,
                    $"{helmetId} must have an Armor component.");
                Assert.That(suit.TryGetComponent<ArmorComponent>(out var suitArmor, factory), Is.True,
                    $"{suitId} must have an Armor component.");
                Assert.That(helmetArmor!.ArmorCoverage.Contains(BodyPartType.Head), Is.True,
                    $"{helmetId} must cover the head.");

                AssertDamageModifiersEqual(suitArmor!.Modifiers, helmetArmor.Modifiers, helmetId, suitId);
                AssertTraumaDeductionsEqual(suitArmor, helmetArmor, helmetId, suitId);
                checkedPairs++;
            }

            Assert.That(checkedPairs, Is.GreaterThanOrEqualTo(60),
                "Expected to verify all paired helmets.");
        });
    }
    private static void AssertDamageModifiersEqual(
        DamageModifierSet expected,
        DamageModifierSet actual,
        string helmetId,
        string suitId)
    {
        Assert.That(actual.Coefficients, Is.EqualTo(expected.Coefficients),
            $"{helmetId} damage coefficients must match {suitId}.");
        Assert.That(actual.FlatReduction, Is.EqualTo(expected.FlatReduction),
            $"{helmetId} flat reductions must match {suitId}.");
    }

    private static void AssertTraumaDeductionsEqual(
        ArmorComponent expected,
        ArmorComponent actual,
        string helmetId,
        string suitId)
    {
        foreach (var key in expected.TraumaDeductions.Keys.Union(actual.TraumaDeductions.Keys))
        {
            var expectedValue = expected.TraumaDeductions.GetValueOrDefault(key);
            var actualValue = actual.TraumaDeductions.GetValueOrDefault(key);
            Assert.That(actualValue, Is.EqualTo(expectedValue),
                $"{helmetId} trauma deduction for {key} must match {suitId}.");
        }
    }
#pragma warning restore RA0002
}
