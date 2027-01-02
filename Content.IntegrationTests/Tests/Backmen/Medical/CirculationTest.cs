using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Backmen.Tourniquet;
using Content.Server.Backmen.DelayedDeath;
using Content.Server.Backmen.Surgery;
using Content.Server.Backmen.Surgery.Trauma.Systems;
using Content.Server.Body.Systems;
using Content.Server.Medical;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Circulation;
using Content.Shared.Backmen.Surgery;
using Content.Shared.Backmen.Surgery.Consciousness;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Backmen.Surgery.Traumas.Components;
using Content.Shared.Backmen.Surgery.Wounds.Components;
using Content.Shared.Backmen.Surgery.Wounds.Systems;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class CirculationTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId ArmorVest = "ClothingOuterArmorBasic";
    private static readonly EntProtoId Helmet = "ClothingHeadHelmetBasic";
    private static readonly ProtoId<ReagentPrototype> Morphine = "Morphine";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task HealthyHuman_HasPhysiologicalPressure()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.TryGetComponent<CirculationComponent>(human, out var circulation), Is.True);
            Assert.That(circulation!.UsesHeart, Is.True);
            Assert.That(circulation.SystolicPressure, Is.EqualTo(120f).Within(1.5f));
            Assert.That(circulation.DiastolicPressure, Is.EqualTo(80f).Within(1.5f));
            Assert.That(circulation.PulseRate, Is.EqualTo(70f).Within(1.5f));

            var analyzer = entMan.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState(human);
            Assert.That(analyzer.SystolicPressure, Is.EqualTo(circulation.SystolicPressure).Within(0.01f));
            Assert.That(analyzer.DiastolicPressure, Is.EqualTo(circulation.DiastolicPressure).Within(0.01f));
            Assert.That(analyzer.PulseRate, Is.EqualTo(circulation.PulseRate).Within(0.01f));
            Assert.That(analyzer.Perfusion, Is.EqualTo(circulation.Perfusion).Within(0.01f));
        });
    }

    [Test]
    public async Task BloodLoss_LowersPressure()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var bloodstream = entMan.GetComponent<BloodstreamComponent>(human);
            entMan.System<BloodstreamSystem>().TryBleedOut(
                (human, (BloodstreamComponent?) bloodstream),
                FixedPoint2.New(300));
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var circulation = Server.EntMan.GetComponent<CirculationComponent>(human);
            Assert.That(circulation.SystolicPressure, Is.LessThan(100f),
                "Losing half of the circulating volume must lower systolic pressure.");
            Assert.That(circulation.DiastolicPressure, Is.LessThan(80f));
            Assert.That(circulation.PulseRate, Is.GreaterThan(70f),
                "The heart must compensate for hypovolemia with tachycardia.");
        });
    }

    [Test]
    public async Task HeartRemoval_StopsCirculation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            Assert.That(body.TryGetOrganByCategory(human, "Heart", out var heart), Is.True);
            Assert.That(organs.RemoveOrgan(heart, entMan.GetComponent<OrganComponent>(heart)), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var circulation = entMan.GetComponent<CirculationComponent>(human);
            Assert.That(circulation.SystolicPressure, Is.EqualTo(0f).Within(0.01f));
            Assert.That(circulation.DiastolicPressure, Is.EqualTo(0f).Within(0.01f));
            Assert.That(circulation.PulseRate, Is.EqualTo(0f).Within(0.01f));
            Assert.That(Server.EntMan.System<HealthAnalyzerSystem>()
                .GetHealthAnalyzerUiState(human).Perfusion, Is.EqualTo(0f).Within(0.01f));
            Assert.That(entMan.HasComponent<DelayedDeathComponent>(human), Is.True,
                "The existing heart-removal delayed death must remain active.");
        });
    }

    [Test]
    public async Task CardiacArrest_StopsBloodstreamMetabolism()
    {
        var map = await Pair.CreateTestMap();
        EntityUid control = default;
        EntityUid heartless = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            control = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            heartless = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();
            Assert.That(body.TryGetOrganByCategory(heartless, "Heart", out var heart), Is.True);
            Assert.That(organs.RemoveOrgan(heart, entMan.GetComponent<OrganComponent>(heart)), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bloodstream = entMan.System<BloodstreamSystem>();
            var morphine = new Solution();
            morphine.AddReagent(Morphine, FixedPoint2.New(10));

            var controlStream = entMan.GetComponent<BloodstreamComponent>(control);
            var heartlessStream = entMan.GetComponent<BloodstreamComponent>(heartless);
            Assert.That(bloodstream.TryAddToBloodstream((control, controlStream), morphine.Clone()), Is.True);
            Assert.That(bloodstream.TryAddToBloodstream((heartless, heartlessStream), morphine.Clone()), Is.True);
        });

        await Pair.RunTicksSync(180);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var controlStream = entMan.GetComponent<BloodstreamComponent>(control);
            var heartlessStream = entMan.GetComponent<BloodstreamComponent>(heartless);

            Assert.That(solutions.TryGetSolution(
                control, controlStream.BloodSolutionName, out _, out var controlBlood), Is.True);
            Assert.That(solutions.TryGetSolution(
                heartless, heartlessStream.BloodSolutionName, out _, out var heartlessBlood), Is.True);

            var controlMorphine = controlBlood!.GetTotalPrototypeQuantity(Morphine);
            var heartlessMorphine = heartlessBlood!.GetTotalPrototypeQuantity(Morphine);

            Assert.That(entMan.GetComponent<CirculationComponent>(heartless).Perfusion, Is.LessThanOrEqualTo(0.01f));
            Assert.That(heartlessMorphine, Is.GreaterThan(controlMorphine),
                "Without circulation, blood-borne medication must not be metabolized at the normal rate.");
        });
    }

    [Test]
    public async Task ArterialWound_NeedsTourniquetOrSurgery()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid chest = default;
        Entity<WoundComponent> wound = default;

        // Keep automatic vascular rolls from interfering with setup.
        await OverrideCVar(Side.Server, CCVars.ArteryHitChance, 0f);
        await OverrideCVar(Side.Server, CCVars.VeinHitChance, 0f);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Assert.That(entMan.System<BkmBodySharedSystem>().TryGetWoundableTargetByType(
                human, BodyPartType.Chest, null, out chest), Is.True);

            Assert.That(entMan.System<WoundSystem>().TryInduceWound(
                chest, "Slash", FixedPoint2.New(20), out var induced), Is.True);
            wound = induced!.Value;
        });

        await OverrideCVar(Side.Server, CCVars.ArteryHitChance, 1f);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var woundable = entMan.GetComponent<WoundableComponent>(chest);
            var inflicter = entMan.GetComponent<TraumaInflicterComponent>(wound.Owner);
            var bleed = entMan.GetComponent<BleedInflicterComponent>(wound.Owner);
            var baseBleed = bleed.BleedingAmountRaw;

            Assert.That(entMan.System<ServerTraumaSystem>().TryApplyTraumas(
                (chest, woundable),
                (wound.Owner, inflicter),
                new[] { TraumaType.VeinsDamage },
                FixedPoint2.New(20)), Is.True);

            Assert.That(bleed.VesselKind, Is.EqualTo(BloodVesselKind.Artery));
            Assert.That(bleed.BleedingAmountRaw, Is.GreaterThan(baseBleed));
            Assert.That(bleed.IsBleeding, Is.True);

            var analyzer = entMan.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState(human);
            var chestState = analyzer.Organs?.Find(organ => organ.Category == "Chest");
            Assert.That(chestState, Is.Not.Null);
            Assert.That(chestState!.ArteryInjured, Is.True);
            Assert.That(chestState.VeinInjured, Is.False);

            var containerSys = entMan.System<SharedContainerSystem>();
            var tourniquetContainer = containerSys.EnsureContainer<ContainerSlot>(
                human,
                TourniquetSystem.TourniquetContainerId);
            var tourniquet = entMan.SpawnEntity("Tourniquet", map.MapCoords);
            entMan.GetComponent<TourniquetComponent>(tourniquet).BodyPartTourniqueted = chest;
            Assert.That(containerSys.Insert(tourniquet, tourniquetContainer), Is.True);

            var withTourniquet = entMan.System<HealthAnalyzerSystem>()
                .GetHealthAnalyzerUiState(human)
                .Organs?.Find(organ => organ.Category == "Chest");
            Assert.That(withTourniquet?.Tourniqueted, Is.True);
        });

        // Heat cautery must not close a deep vessel injury.
        await OverrideCVar(Side.Server, CCVars.ArteryHitChance, 0f);
        await Server.WaitPost(() =>
        {
            var woundable = Server.EntMan.GetComponent<WoundableComponent>(chest);
            Assert.That(Server.EntMan.System<WoundSystem>().TryInduceWound(
                chest, "Heat", FixedPoint2.New(10), out _, woundable), Is.True);

            var bleed = Server.EntMan.GetComponent<BleedInflicterComponent>(wound.Owner);
            Assert.That(bleed.VesselKind, Is.EqualTo(BloodVesselKind.Artery));
            Assert.That(bleed.IsBleeding, Is.True,
                "Cautery must not stop arterial bleeding.");
        });

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var woundable = entMan.GetComponent<WoundableComponent>(chest);
            var bleed = entMan.GetComponent<BleedInflicterComponent>(wound.Owner);

            // Ordinary healing helpers also must leave the deep vessel injury intact.
            Assert.That(entMan.System<WoundSystem>().TryHaltAllBleeding(chest, woundable), Is.True);
            Assert.That(bleed.VesselKind, Is.EqualTo(BloodVesselKind.Artery));
            Assert.That(bleed.IsBleeding, Is.True);

            var bloodstream = entMan.System<BloodstreamSystem>();
            Assert.That(bloodstream.TryAddBleedModifier(
                chest, "TourniquetPresent", 100, false, true, woundable), Is.True);
            Assert.That(bloodstream.CanWoundBleed((wound.Owner, bleed)), Is.False,
                "A tourniquet must suppress the vessel bleed.");

            Assert.That(bloodstream.TryRemoveBleedModifier(
                chest, "TourniquetPresent", true, woundable), Is.True);
            Assert.That(bloodstream.CanWoundBleed((wound.Owner, bleed)), Is.True,
                "Removing the tourniquet must restore the untreated bleed.");

            // Surgical clamping is the definitive treatment for a deep vessel.
            var surgerySys = entMan.System<SurgerySystem>();
            var stepEnt = surgerySys.GetSingleton(new EntProtoId("SurgeryStepClampBleeders"))!.Value;
            var surgeryEnt = surgerySys.GetSingleton(new EntProtoId("SurgeryStopBloodOutput"))!.Value;
            var ev = new SurgeryStepEvent(
                human,
                human,
                chest,
                new List<EntityUid>(),
                surgeryEnt);
            entMan.EventBus.RaiseLocalEvent(stepEnt, ref ev);

            Assert.That(bleed.VesselKind, Is.EqualTo(BloodVesselKind.None));
            Assert.That(bleed.BleedingAmountRaw, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(bleed.IsBleeding, Is.False);
            Assert.That(entMan.System<ServerTraumaSystem>().HasWoundableTrauma(chest, TraumaType.VeinsDamage), Is.False);

            var afterSurgery = entMan.System<HealthAnalyzerSystem>().GetHealthAnalyzerUiState(human);
            var chestAfterSurgery = afterSurgery.Organs?.Find(organ => organ.Category == "Chest");
            Assert.That(chestAfterSurgery?.ArteryInjured, Is.False);
        });
    }

    [Test]
    public async Task ArmorAndHelmet_ProtectVesselsLikeOrgans()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            Assert.That(cfg.GetCVar(CCVars.ArteryHitChance), Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(cfg.GetCVar(CCVars.VeinHitChance), Is.EqualTo(0.25f).Within(0.0001f));

            var human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var inventory = entMan.System<InventorySystem>();
            var vest = entMan.SpawnEntity(ArmorVest, map.MapCoords);
            var helmet = entMan.SpawnEntity(Helmet, map.MapCoords);
            Assert.That(inventory.TryEquip(human, vest, "outerClothing"), Is.True);
            Assert.That(inventory.TryEquip(human, helmet, "head"), Is.True);

            var body = entMan.System<BkmBodySharedSystem>();
            var wounds = entMan.System<WoundSystem>();
            var trauma = entMan.System<ServerTraumaSystem>();

            Assert.That(body.TryGetWoundableTargetByType(
                human, BodyPartType.Chest, null, out var chest), Is.True);
            Assert.That(body.TryGetWoundableTargetByType(
                human, BodyPartType.Head, null, out var head), Is.True);

            Assert.That(wounds.TryInduceWound(chest, "Piercing", FixedPoint2.New(15), out var chestWound), Is.True);
            Assert.That(wounds.TryInduceWound(head, "Piercing", FixedPoint2.New(15), out var headWound), Is.True);

            var chestInflicter = entMan.GetComponent<TraumaInflicterComponent>(chestWound!.Value.Owner);
            var headInflicter = entMan.GetComponent<TraumaInflicterComponent>(headWound!.Value.Owner);

            var chestOrgan = trauma.GetArmourChanceDeduction(
                human, (chestWound.Value.Owner, chestInflicter), TraumaType.OrganDamage, BodyPartType.Chest);
            var chestVein = trauma.GetArmourChanceDeduction(
                human, (chestWound.Value.Owner, chestInflicter), TraumaType.VeinsDamage, BodyPartType.Chest);
            Assert.That(chestOrgan, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(chestVein, Is.EqualTo(chestOrgan));

            var headOrgan = trauma.GetArmourChanceDeduction(
                human, (headWound.Value.Owner, headInflicter), TraumaType.OrganDamage, BodyPartType.Head);
            var headVein = trauma.GetArmourChanceDeduction(
                human, (headWound.Value.Owner, headInflicter), TraumaType.VeinsDamage, BodyPartType.Head);
            Assert.That(headOrgan, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(headVein, Is.EqualTo(headOrgan));
        });
    }

    [Test]
    public async Task HeartlessSpecies_DerivesPressureFromBloodVolume()
    {
        var map = await Pair.CreateTestMap();
        EntityUid slime = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            slime = entMan.SpawnAtPosition("MobSlimePerson", map.GridCoords);
            var body = entMan.System<BodySystem>();
            Assert.That(body.TryGetOrganByCategory(slime, "Heart", out _), Is.False,
                "The test requires a species without a heart.");

            var stream = entMan.GetComponent<BloodstreamComponent>(slime);
            Assert.That(entMan.System<BloodstreamSystem>().TryBleedOut(
                (slime, stream), FixedPoint2.New(300)), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var circulation = Server.EntMan.GetComponent<CirculationComponent>(slime);
            Assert.That(circulation.UsesHeart, Is.False);
            Assert.That(circulation.SystolicPressure, Is.LessThan(100f),
                "A heartless body with half its blood volume must not report normal pressure.");
            Assert.That(circulation.PulseRate, Is.GreaterThan(70f));
        });
    }

    [Test]
    public async Task NonBodyMob_UsesBloodVolumeForPressure()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            mob = entMan.SpawnAtPosition("MobTomatoKiller", map.GridCoords);
            Assert.That(entMan.HasComponent<BodyComponent>(mob), Is.False,
                "The test requires a bloodstream mob without a body component.");

            var stream = entMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(entMan.System<BloodstreamSystem>().TryBleedOut(
                (mob, stream), FixedPoint2.New(300)), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var circulation = Server.EntMan.GetComponent<CirculationComponent>(mob);
            Assert.That(circulation.SystolicPressure, Is.LessThan(100f),
                "A non-body mob must also reflect blood loss instead of keeping defaults.");
        });
    }

    [Test]
    public async Task HypotensionModifier_IsKeyedToBody()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var stream = entMan.GetComponent<BloodstreamComponent>(human);
            Assert.That(entMan.System<BloodstreamSystem>().TryBleedOut(
                (human, stream), FixedPoint2.New(450)), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var consciousness = entMan.GetComponent<ConsciousnessComponent>(human);
            Assert.That(
                consciousness.Modifiers.ContainsKey((human, ConsciousnessModifierIds.Hypotension)),
                Is.True,
                "Hypotension must be attributed to the body itself.");
            Assert.That(
                consciousness.Modifiers.Keys.Any(key =>
                    key.Item2 == ConsciousnessModifierIds.Hypotension && key.Item1 != human),
                Is.False);
        });

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var stream = entMan.GetComponent<BloodstreamComponent>(human);
            Assert.That(entMan.System<BloodstreamSystem>().TryAddToBloodstream(
                (human, stream),
                new Solution("Blood", FixedPoint2.New(450))), Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var circulation = entMan.GetComponent<CirculationComponent>(human);
            var consciousness = entMan.GetComponent<ConsciousnessComponent>(human);
            Assert.That(circulation.SystolicPressure, Is.GreaterThan(90f));
            Assert.That(
                consciousness.Modifiers.ContainsKey((human, ConsciousnessModifierIds.Hypotension)),
                Is.False,
                "Restoring blood volume must clear the body-keyed hypotension modifier.");
        });
    }
}
