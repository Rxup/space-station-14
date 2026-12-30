using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Backmen.Hygiene;
using Content.Server.Backmen.Laundry;
using Content.Server.CombatMode;
using Content.Server.Forensics;
using Content.Server.Storage.EntitySystems;
using Content.Server.Weapons.Melee;
using Content.Shared.Atmos;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Backmen.Laundry;
using Content.Shared.Backmen.Showers;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Body.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Medical;
using Content.Shared.Stacks;
using Content.Shared.StepTrigger.Components;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Backmen.Hygiene;

[TestFixture]
public sealed class HygieneTest : GameTest
{
    private static readonly EntProtoId Paper = "Paper";
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId Sink = "Sink";
    private static readonly EntProtoId Shower = "Shower";
    private static readonly EntProtoId WashingMachine = "WashingMachine";
    private static readonly EntProtoId ClothingUniformJumpsuitColorGrey = "ClothingUniformJumpsuitColorGrey";
    private static readonly EntProtoId SheetSteel1 = "SheetSteel1";
    private static readonly EntProtoId Footstep = "Footstep";
    private static readonly EntProtoId PuddleBlood = "PuddleBlood";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<ReagentPrototype> Vomit = "Vomit";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task StainsBloodVomitAndWashingWork()
    {
        var testMap = await Pair.CreateTestMap();
        EntityUid showerMob = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();

            var paper = entMan.SpawnAtPosition(Paper, testMap.GridCoords);
            var blood = new Solution(Blood, 10f);
            Assert.That(stains.Stain(paper, blood, 5f), Is.True);
            Assert.That(entMan.HasComponent<StainableComponent>(paper), Is.True);
            Assert.That(stains.HasBlood(paper), Is.True);
            Assert.That(stains.IsStained(paper), Is.True);

            stains.Wash(paper, 1f);
            Assert.That(stains.HasBlood(paper), Is.False);
            stains.CleanResidue(paper, 1f);
            Assert.That(stains.IsStained(paper), Is.False);

            var dnaBlood = new Solution(Blood, 10f, new List<ReagentData>
            {
                new DnaData { DNA = "ACGTACGTACGTACGT" },
            });
            Assert.That(stains.Stain(paper, dnaBlood, 5f), Is.True);
            Assert.That(entMan.HasComponent<ForensicsComponent>(paper), Is.True);
            stains.CleanForensics(paper, true, true, true, true);
            stains.Scrub(paper);

            var mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var vomit = new VomitedEvent(mob, new Solution(Vomit, 10f));
            entMan.EventBus.RaiseLocalEvent(mob, ref vomit, true);
            Assert.That(stains.IsStained(mob), Is.True, "Vomit should leave a stain on the victim.");
            Assert.That(stains.HasBlood(mob), Is.False);

            var vomitBlood = new Solution(Blood, 10f);
            stains.StainMob(mob, vomitBlood, 5f, StainRegion.Body);
            Assert.That(stains.HasBlood(mob), Is.True);
            stains.WashMob(mob, 1f, true);
            Assert.That(stains.HasBlood(mob), Is.False);
            Assert.That(entMan.GetComponent<StainableComponent>(mob).ResidueVolume, Is.EqualTo(FixedPoint2.Zero),
                "Washing a mob should clear blood residue as well.");

            var sink = entMan.SpawnAtPosition(Sink, testMap.GridCoords);
            Assert.That(entMan.HasComponent<WashingSinkComponent>(sink), Is.True);

            var shower = entMan.SpawnAtPosition(Shower, testMap.GridCoords.Offset(Vector2.UnitX * 3f));
            Assert.That(entMan.HasComponent<ShowerComponent>(shower), Is.True);
            var showerComp = entMan.GetComponent<ShowerComponent>(shower);
            showerComp.ToggleShower = true;
            showerComp.WashInterval = TimeSpan.FromMilliseconds(50);
            showerComp.SkinWashFraction = 1f;
            showerComp.ClothingWashFraction = 1f;
            showerComp.ItemWashFraction = 1f;

            showerMob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords.Offset(Vector2.UnitX * 4f));
            stains.StainMob(showerMob, new Solution(Blood, 10f), 5f, StainRegion.Body);
            Assert.That(stains.HasBlood(showerMob), Is.True);

            var machine = entMan.SpawnAtPosition(WashingMachine, testMap.GridCoords.Offset(Vector2.UnitX * 6f));
            var machineComp = entMan.GetComponent<SharedWashingMachineComponent>(machine);
            var container = entMan.System<SharedContainerSystem>();
            Assert.That(container.TryGetContainer(machine, "storagebase", out var storage), Is.True);

            var shirt = entMan.SpawnAtPosition(ClothingUniformJumpsuitColorGrey, testMap.GridCoords);
            Assert.That(container.Insert(shirt, storage), Is.True);
            Assert.That(stains.Stain(shirt, new Solution(Blood, 10f), 5f), Is.True);
            machineComp.Duration = TimeSpan.FromMilliseconds(50);
            var laundry = entMan.System<LaundrySystem>();
            Assert.That(laundry.TryStart((machine, machineComp), mob), Is.True);
            Assert.That(machineComp.IsRunning, Is.True);
        });

        await Server.WaitRunTicks(120);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var laundry = entMan.System<LaundrySystem>();
            var stains = entMan.System<StainSystem>();
            var query = entMan.EntityQueryEnumerator<SharedWashingMachineComponent>();
            Assert.That(query.MoveNext(out var machine, out var comp), Is.True);
            Assert.That(comp.IsRunning, Is.False);
            Assert.That(entMan.System<SharedContainerSystem>().TryGetContainer(machine, "storagebase", out var storage), Is.True);
            foreach (var item in storage.ContainedEntities)
                Assert.That(stains.IsStained(item), Is.False);

            Assert.That(stains.HasBlood(showerMob), Is.False,
                "A mob standing next to the running shower still has blood on them.");
        });
    }

    [Test]
    public async Task RunningWashingMachineRejectsStackMerge()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var storage = entMan.System<StorageSystem>();
            var laundry = entMan.System<LaundrySystem>();
            var machine = entMan.SpawnAtPosition(WashingMachine, testMap.GridCoords);
            var machineComp = entMan.GetComponent<SharedWashingMachineComponent>(machine);
            var first = entMan.SpawnAtPosition(SheetSteel1, testMap.GridCoords);
            var second = entMan.SpawnAtPosition(SheetSteel1, testMap.GridCoords);

            Assert.That(storage.Insert(machine, first, out _, out _), Is.True);
            machineComp.Duration = TimeSpan.FromSeconds(10);
            var mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            Assert.That(laundry.TryStart((machine, machineComp), mob), Is.True);
            Assert.That(machineComp.IsRunning, Is.True);

            var stack = entMan.GetComponent<StackComponent>(second);
            var count = stack.Count;
            Assert.That(storage.Insert(machine, second, out _, out _), Is.False,
                "A running washing machine should reject stack merges.");
            Assert.That(stack.Count, Is.EqualTo(count),
                "A rejected stack merge should leave the incoming stack untouched.");
        });
    }

    [Test]
    public async Task WaterVaporCleansMobLikeShower()
    {
        var testMap = await Pair.CreateTestMap(initialized: false);
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                    mapSys.SetTile(testMap.Grid.Owner, testMap.Grid.Comp, new Vector2i(x, y), testMap.Tile.Tile);
            }

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;

                    entMan.SpawnAttachedTo("WallSolid",
                        testMap.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
                }
            }

            mapSys.InitializeMap(testMap.MapId);
        });

        await Server.WaitRunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var atmosphere = entMan.System<AtmosphereSystem>();

            mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            stains.StainMob(mob, new Solution(Blood, 10f), 0.05f, StainRegion.Body);
            Assert.That(stains.HasBlood(mob), Is.True);

            var air = atmosphere.GetTileMixture(mob, excite: true);
            Assert.That(air, Is.Not.Null);
            air!.AdjustMoles(Gas.WaterVapor, 10f);
        });

        await Server.WaitRunTicks(120);

        await Server.WaitAssertion(() =>
        {
            var stains = Server.EntMan.System<StainSystem>();
            var atmosphere = Server.EntMan.System<AtmosphereSystem>();
            var air = atmosphere.GetTileMixture(mob);
            Assert.That(air, Is.Not.Null);
            Assert.That(air!.GetMoles(Gas.WaterVapor), Is.GreaterThan(1f),
                "The sealed test room should retain its water vapor.");
            Assert.That(stains.HasBlood(mob), Is.False,
                "Water vapor should wash a stained mob like a running shower.");
        });
    }

    [Test]
    public async Task BloodFootprintsDoNotSlipOrStain()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var print = entMan.SpawnAtPosition(Footstep, testMap.GridCoords);

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var puddle = entMan.GetComponent<PuddleComponent>(print);
            Assert.That(solutions.TryGetSolution(print, puddle.SolutionName, out var solutionEnt, out _), Is.True);
            Assert.That(solutions.TryAddReagent(solutionEnt!.Value, Blood, FixedPoint2.New(2), out _), Is.True);

            Assert.That(entMan.GetComponent<StepTriggerComponent>(print).Active, Is.False,
                "Blood footprints must not be slippery.");
            Assert.That(stains.IsStained(mob), Is.False,
                "Stepping on a blood footprint should not stain the character.");
        });
    }

    [Test]
    public async Task WaterFootprintsSlip()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var print = entMan.SpawnAtPosition(Footstep, testMap.GridCoords);

            var puddle = entMan.GetComponent<PuddleComponent>(print);
            Assert.That(solutions.TryGetSolution(print, puddle.SolutionName, out var solutionEnt, out _), Is.True);
            Assert.That(solutions.TryAddReagent(solutionEnt!.Value, Water, FixedPoint2.New(2), out _), Is.True);

            Assert.That(entMan.GetComponent<StepTriggerComponent>(print).Active, Is.True,
                "Water footprints must remain slippery.");

            var ev = new StepTriggeredOffEvent(print, mob);
            entMan.EventBus.RaiseLocalEvent(print, ref ev);

            Assert.That(entMan.HasComponent<KnockedDownComponent>(mob), Is.True,
                "Slipping on a water footprint should still knock the character down.");
        });
    }

    [Test]
    public async Task SlippingOnBloodPuddleStains()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var random = Server.ResolveDependency<IRobustRandom>();
            var mob = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var puddle = entMan.SpawnAtPosition(PuddleBlood, testMap.GridCoords);

            SetSlipReactionSeed(random);
            var ev = new StepTriggeredOffEvent(puddle, mob);
            entMan.EventBus.RaiseLocalEvent(puddle, ref ev);

            Assert.That(entMan.HasComponent<KnockedDownComponent>(mob), Is.True,
                "The blood puddle should have entered the slipping path.");
            Assert.That(stains.IsStained(mob), Is.True,
                "Slipping on a blood puddle should stain the character through the touch reaction.");
        });
    }

    /// <summary>
    /// Finds a seed whose first random draw triggers the puddle touch reaction, so the tests stay deterministic.
    /// </summary>
    private static void SetSlipReactionSeed(IRobustRandom random)
    {
        for (var seed = 0; ; seed++)
        {
            random.SetSeed(seed);
            if (!random.Prob(0.5f))
                continue;

            random.SetSeed(seed);
            return;
        }
    }

    [Test]
    public async Task MeleeHitsStainAttackerWithVictimBlood()
    {
        var testMap = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var stains = entMan.System<StainSystem>();
            var attacker = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords);
            var victim = entMan.SpawnAtPosition(MobHuman, testMap.GridCoords.Offset(Vector2.UnitX * 0.5f));

            Assert.That(stains.HasBlood(attacker), Is.False);

            Assert.That(entMan.TryGetComponent<BloodstreamComponent>(victim, out var bloodstream), Is.True);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(victim, bloodstream!.BloodSolutionName, out _, out var bloodSolution), Is.True);
            Assert.That(bloodSolution!.Volume, Is.GreaterThan(FixedPoint2.Zero));

            entMan.System<CombatModeSystem>().SetInCombatMode(attacker, true);
            var melee = entMan.System<MeleeWeaponSystem>();
            Assert.That(melee.TryGetWeapon(attacker, out var weaponUid, out var weapon), Is.True);
            Assert.That(melee.AttemptLightAttack(attacker, weaponUid, weapon!, victim), Is.True);

            Assert.That(stains.HasBlood(attacker), Is.True,
                "A melee hit should leave the victim's blood on the attacker.");
        });
    }
}
