using Content.Client.Humanoid;
using Content.IntegrationTests.Pair;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests.Markings;

[AttributeUsage(AttributeTargets.Method)]
public sealed class MarkingTestAttribute : TestAttribute, IWrapTestMethod
{
    private sealed class MarkingTestCommand(TestCommand inner) : DelegatingTestCommand(inner)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            var fixture = innerCommand.Test.Fixture as MarkingsViewModelTests;
            fixture!.Client.WaitAssertion(() =>
                {
                    context.CurrentResult = innerCommand.Execute(context);
                })
                .Wait();
            return context.CurrentResult;
        }
    }

    public TestCommand Wrap(TestCommand command)
    {
        return new MarkingTestCommand(command);
    }
}

[TestFixture]
[TestOf(typeof(MarkingsViewModel))]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MarkingsViewModelTests
{
    public ProtoId<SpeciesPrototype> TestSpecies = "Moth";
    public ProtoId<OrganCategoryPrototype> Head = "Head";
    public ProtoId<OrganCategoryPrototype> Chest = "Chest"; // backmen: chest-organ
    public ProtoId<MarkingPrototype> MothAntennasCharred = "MothAntennasCharred";
    public ProtoId<MarkingPrototype> MothChestCharred = "MothChestCharred";
    public ProtoId<MarkingPrototype> MothChestDeathhead = "MothChestDeathhead";
    public ProtoId<MarkingPrototype> MothChestFan = "MothChestFan";
    public ProtoId<MarkingPrototype> LizardHornsCurled = "LizardHornsCurled";
    public ProtoId<MarkingPrototype> MothAntennasDefault = "MothAntennasDefault";

    public TestPair Pair = default!;
    public RobustIntegrationTest.ClientIntegrationInstance Client => Pair.Client;
    public MarkingsViewModel Model = default!;
    public MarkingManager Manager = default!;

    [SetUp]
    public async Task SetUp()
    {
        Pair = await PoolManager.GetServerClient(testContext: new NUnitTestContextWrap(TestContext.CurrentContext, TestContext.Out));
        await Client.WaitPost(() =>
        {
            Model = new MarkingsViewModel();
            Manager = Client.ResolveDependency<MarkingManager>();

            Model.OrganData = Manager.GetMarkingData(TestSpecies);
            Model.OrganProfileData = Manager.GetProfileData(TestSpecies, Sex.Male, Color.White, Color.White);
            Model.ValidateMarkings();
        });
    }

    [TearDown]
    public async Task TearDown()
    {
        await Pair.CleanReturnAsync();
    }

    [MarkingTest]
    public void MarkingSelection()
    {
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasCharred), Is.True, "You should be able to select a marking in a limit-1 category if another marking is selected");
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(1), "The markings model should respect the limits when selecting markings");
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingId, Is.EqualTo(MothAntennasCharred), "The markings model should have replaced the default marking with charred antennae");

        Assert.That(Model.TrySelectMarking(Chest, HumanoidVisualLayers.Chest, MothChestCharred), Is.True); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(1)); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)![0].MarkingId, Is.EqualTo(MothChestCharred)); // backmen: chest-organ

        Assert.That(Model.TrySelectMarking(Chest, HumanoidVisualLayers.Chest, MothChestDeathhead), Is.True); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(2)); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)![1].MarkingId, Is.EqualTo(MothChestDeathhead)); // backmen: chest-organ

        Assert.That(Model.TrySelectMarking(Chest, HumanoidVisualLayers.Chest, MothChestFan), Is.False); // backmen: chest-organ
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, LizardHornsCurled), Is.False);

        Model.EnforceLimits = false;
        Assert.That(Model.TrySelectMarking(Chest, HumanoidVisualLayers.Chest, MothChestFan), Is.True); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(3)); // backmen: chest-organ
        Assert.That(Model.SelectedMarkings(Chest, HumanoidVisualLayers.Chest)![2].MarkingId, Is.EqualTo(MothChestFan)); // backmen: chest-organ
    }

    [MarkingTest]
    public void MarkingDeselection()
    {
        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.False);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(1));
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingId, Is.EqualTo(MothAntennasDefault));

        Model.EnforceLimits = false;

        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(0));
    }

    [MarkingTest]
    public void MarkingColors()
    {
        Model.TrySetMarkingColor(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault, 0, Color.AliceBlue);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));
    }

    [MarkingTest]
    public void MarkingColorRestoration()
    {
        Model.EnforceLimits = false;
        Model.TrySetMarkingColor(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault, 0, Color.AliceBlue);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));

        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);

        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));
    }

    [MarkingTest]
    public void HairGradientIsPreservedWhenSwitchingHairStyle()
    {
        Model.OrganData = Manager.GetMarkingData("Human");
        Model.OrganProfileData = Manager.GetProfileData("Human", Sex.Male, Color.White, Color.White);
        Model.Markings = new();

        var changes = 0;
        Model.MarkingsChanged += (_, _) => changes++;

        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.Hair, "HumanHairAfro"), Is.True);
        var gradient = new HairGradientData
        {
            Enabled = true,
            Roots = Color.Red,
            Tips = Color.Blue,
            Style = HairGradientStyle.Streaks,
            Offset = 0.25f,
        };

        Assert.That(Model.SetHairGradient(gradient), Is.True);
        Assert.That(Model.GetHairMarking()?.HairGradient, Is.EqualTo(gradient));

        // Hair is a limit-1 layer, so switching styles replaces the marking but keeps its gradient.
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.Hair, "HumanHairBaby"), Is.True);
        var hair = Model.GetHairMarking();
        Assert.That(hair, Is.Not.Null);
        Assert.That(hair!.Value.HairGradient, Is.EqualTo(gradient));
        Assert.That(changes, Is.GreaterThanOrEqualTo(3));

        Assert.That(Model.SetHairGradient(null), Is.True);
        Assert.That(Model.GetHairMarking()?.HairGradient, Is.Null);
    }
}
