using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Body.Systems;
using Content.Shared.Backmen.Body;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.GhostTypes;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// The death recap must keep the last hits in order and turn them into a readable cause of death.
/// </summary>
[TestFixture]
public sealed class DeathRecapTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    private static DamageSpecifier Damage(string type, int amount)
    {
        return new DamageSpecifier { DamageDict = { [type] = amount } };
    }

    private static Entity<MindComponent> GiveMind(IEntityManager entMan, EntityUid body)
    {
        var mindSystem = entMan.System<SharedMindSystem>();
        var mind = mindSystem.CreateMind(null);
        mindSystem.TransferTo(mind.Owner, body, mind: mind.Comp);
        return mind;
    }

    [Test]
    public async Task HitsAreRecordedInOrderWithTypePartAndSource()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var damage = entMan.System<DamageableSystem>();
            var meta = entMan.System<MetaDataSystem>();

            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var attacker = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            meta.SetEntityName(attacker, "Recap Attacker");

            var mind = GiveMind(entMan, patient);

            // One hit can contain several damage types; all positive entries must be kept.
            damage.ChangeDamage(patient,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 5, ["Slash"] = 2 } },
                origin: attacker,
                targetPart: TargetBodyPart.Chest);
            damage.ChangeDamage(patient,
                Damage("Piercing", 4),
                targetPart: TargetBodyPart.Head);
            damage.ChangeDamage(patient,
                Damage("Heat", 3),
                origin: attacker,
                targetPart: TargetBodyPart.LeftArm);

            var recap = entMan.GetComponent<LastBodyDamageComponent>(mind.Owner);
            Assert.That(recap.RecentHits, Has.Count.EqualTo(3));

            var first = recap.RecentHits[0];
            Assert.Multiple(() =>
            {
                Assert.That(first.Damage["Blunt"], Is.EqualTo(FixedPoint2.New(5)));
                Assert.That(first.Damage["Slash"], Is.EqualTo(FixedPoint2.New(2)));
                Assert.That(first.Total, Is.EqualTo(FixedPoint2.New(7)));
                Assert.That(first.TargetPart, Is.EqualTo(TargetBodyPart.Chest));
                Assert.That(first.Source, Is.EqualTo("Recap Attacker"));
            });

            var second = recap.RecentHits[1];
            Assert.Multiple(() =>
            {
                Assert.That(second.Damage["Piercing"], Is.EqualTo(FixedPoint2.New(4)));
                Assert.That(second.TargetPart, Is.EqualTo(TargetBodyPart.Head));
                Assert.That(second.Source, Is.Null, "A hit without an origin must not invent a source.");
            });

            var third = recap.RecentHits[2];
            Assert.Multiple(() =>
            {
                Assert.That(third.Damage["Heat"], Is.EqualTo(FixedPoint2.New(3)));
                Assert.That(third.TargetPart, Is.EqualTo(TargetBodyPart.LeftArm));
                Assert.That(third.Source, Is.EqualTo("Recap Attacker"));
            });

            Assert.That(first.Time, Is.LessThanOrEqualTo(second.Time));
            Assert.That(second.Time, Is.LessThanOrEqualTo(third.Time));
        });
    }

    [Test]
    public async Task HistoryIsBoundedAndMessageShowsNewestHits()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var damage = entMan.System<DamageableSystem>();
            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var mind = GiveMind(entMan, patient);

            for (var i = 0; i < StoreDamageTakenOnMindSystem.MaxStoredHits + 4; i++)
                damage.ChangeDamage(patient, Damage("Blunt", 1), targetPart: TargetBodyPart.LeftArm);

            var recap = entMan.GetComponent<LastBodyDamageComponent>(mind.Owner);
            Assert.That(recap.RecentHits, Has.Count.EqualTo(StoreDamageTakenOnMindSystem.MaxStoredHits),
                "Hit history must be capped so long fights stay compact.");

            var text = entMan.System<StoreDamageTakenOnMindSystem>().FormatDeathRecap(recap);
            var hitLines = text.Split('\n').Count(line => line.StartsWith("- "));
            Assert.That(hitLines, Is.EqualTo(StoreDamageTakenOnMindSystem.MaxDisplayedHits),
                "Only the newest few hits should be shown.");
        });
    }

    [Test]
    public async Task BloodlossDeath_SetsCauseAndBuildsMessage()
    {
        var map = await Pair.CreateTestMap();
        Entity<MindComponent> mind = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            mind = GiveMind(entMan, patient);

            var bloodstream = entMan.System<BloodstreamSystem>();
            var blood = entMan.GetComponent<BloodstreamComponent>(patient);
            Assert.That(bloodstream.TryModifyBloodLevel((patient, blood), -blood.BloodReferenceSolution.Volume), Is.True);
        });

        await Pair.RunTicksSync(150);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.System<MobStateSystem>().IsDead(mind.Comp.OwnedEntity!.Value), Is.True,
                "Draining the blood must kill the patient so the recap is finalized.");

            var recap = entMan.GetComponent<LastBodyDamageComponent>(mind.Owner);
            Assert.That(recap.CauseOfDeath, Is.Not.Null);
            Assert.That(recap.CauseOfDeath, Is.EqualTo(DeathRecapCause.Bloodloss));
            Assert.That(recap.DeathTime, Is.Not.Null);

            var text = entMan.System<StoreDamageTakenOnMindSystem>().FormatDeathRecap(recap);
            Assert.That(text, Does.StartWith(Loc.GetString("death-recap-title",
                ("cause", Loc.GetString("death-recap-cause-bloodloss")))));
        });
    }

    [Test]
    public async Task OrdinaryWoundShowsHitPartSourceAndTraumaCause()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var damage = entMan.System<DamageableSystem>();
            var meta = entMan.System<MetaDataSystem>();

            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var attacker = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            meta.SetEntityName(attacker, "Recap Attacker");
            var mind = GiveMind(entMan, patient);

            damage.ChangeDamage(patient, Damage("Blunt", 5), origin: attacker, targetPart: TargetBodyPart.Chest);

            // Force the death transition: the single hit is not lethal by numbers, but the recap
            // rules only look at the recorded hits and the state at the moment of death.
            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Dead);

            var recap = entMan.GetComponent<LastBodyDamageComponent>(mind.Owner);
            Assert.That(recap.CauseOfDeath, Is.EqualTo(DeathRecapCause.Trauma));
            Assert.That(recap.CauseDetail, Is.Null);

            Assert.That(recap.RecentHits, Has.Count.EqualTo(1));
            var hit = recap.RecentHits[0];
            Assert.Multiple(() =>
            {
                Assert.That(hit.Total, Is.EqualTo(FixedPoint2.New(5)));
                Assert.That(hit.TargetPart, Is.EqualTo(TargetBodyPart.Chest));
                Assert.That(hit.Source, Is.EqualTo("Recap Attacker"));
            });

            var text = entMan.System<StoreDamageTakenOnMindSystem>().FormatDeathRecap(recap);
            Assert.That(text, Does.Contain("Recap Attacker"));
            Assert.That(text, Does.Contain(Loc.GetString("death-recap-cause-trauma")));
        });
    }

    [Test]
    public async Task DestroyedHeartIsReportedAsCause()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var bodySystem = entMan.System<BodySystem>();

            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var mind = GiveMind(entMan, patient);

            Assert.That(bodySystem.TryGetOrganByCategory(patient, "Heart", out var heart), Is.True);
            entMan.EnsureComponent<DestroyedOrganComponent>(heart);

            entMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Dead);

            var recap = entMan.GetComponent<LastBodyDamageComponent>(mind.Owner);
            Assert.That(recap.CauseOfDeath, Is.EqualTo(DeathRecapCause.Heart));
            Assert.That(recap.CauseDetail, Is.EqualTo("heart"));
        });
    }

    [Test]
    public async Task DeathWithoutMindDoesNotThrow()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var mobState = entMan.System<MobStateSystem>();
            var patient = entMan.SpawnAtPosition(MobHuman, map.GridCoords);

            Assert.That(
                !entMan.TryGetComponent<MindContainerComponent>(patient, out var container) || container.Mind == null,
                Is.True,
                "The test body must not have a mind.");

            entMan.System<DamageableSystem>().ChangeDamage(patient, Damage("Blunt", 5), targetPart: TargetBodyPart.Chest);
            Assert.DoesNotThrow(() => mobState.ChangeMobState(patient, MobState.Dead));
            Assert.That(mobState.IsDead(patient), Is.True);
        });
    }
}
