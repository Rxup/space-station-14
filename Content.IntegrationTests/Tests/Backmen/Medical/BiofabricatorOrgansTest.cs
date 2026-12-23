using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Ensures the medical biofabricator can produce the ears and tongue organs through its static pack.
/// </summary>
[TestFixture]
public sealed class BiofabricatorOrgansTest : GameTest
{
    private static readonly (string Recipe, string Result, string Parent)[] Organs =
    {
        ("SynthEars", "BioSynthEars", "OrganHumanEars"),
        ("SynthTongue", "BioSynthTongue", "OrganHumanTongue"),
        ("SynthKidneys", "BioSynthKidneys", "OrganHumanKidneys"),
    };

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task BioSynthOrgans_RecipesAreInMedicalBiofabricatorPack()
    {
        await Server.WaitAssertion(() =>
        {
            var protoMan = Server.ProtoMan;
            var pack = protoMan.Index<LatheRecipePackPrototype>("BackmenSynthBodyParts");

            foreach (var (recipeId, resultId, parentId) in Organs)
            {
                Assert.That(protoMan.TryIndex<LatheRecipePrototype>(recipeId, out var recipe), Is.True,
                    $"Missing lathe recipe {recipeId}.");
                Assert.That(recipe!.Result?.Id, Is.EqualTo(resultId), $"{recipeId} must produce {resultId}.");
                Assert.That(pack.Recipes.Any(r => r.Id == recipeId), Is.True,
                    $"{recipeId} must belong to the BackmenSynthBodyParts lathe pack.");

                Assert.That(recipe.Materials.TryGetValue("Biomass", out var biomass), Is.True,
                    $"{recipeId} must cost Biomass.");
                Assert.That(biomass, Is.GreaterThan(0), $"{recipeId} must cost a positive amount of biomass.");
                Assert.That(recipe.Materials.Count, Is.EqualTo(1),
                    $"{recipeId} should only require biomass, like the other bio-synthetic organs.");
                Assert.That(recipe.CompleteTime, Is.GreaterThan(TimeSpan.Zero));
                Assert.That(recipe.CompleteTime, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(30)),
                    $"{recipeId} should not take longer to produce than the other bio-synthetic organs.");

                Assert.That(protoMan.TryIndex<EntityPrototype>(resultId, out var organ), Is.True,
                    $"Missing organ prototype {resultId}.");
                Assert.That(organ!.Parents, Is.Not.Null);
                Assert.That(organ.Parents!, Does.Contain(parentId), $"{resultId} must inherit from {parentId}.");
            }

            var biofabricator = protoMan.Index<EntityPrototype>("MedicalBiofabricator");
            Assert.That(biofabricator.Components.TryGetComponent("Lathe", out var latheComponent), Is.True,
                "MedicalBiofabricator should have a Lathe component.");
            var lathe = latheComponent as LatheComponent;
            Assert.That(lathe, Is.Not.Null, "MedicalBiofabricator should have a Lathe component.");
            Assert.That(lathe!.StaticPacks.Any(p => p.Id == "BackmenSynthBodyParts"), Is.True,
                "MedicalBiofabricator should grant the BackmenSynthBodyParts pack through its static packs.");
        });
    }
}
