using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.Hands.Systems;
using Content.Server.Verbs;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class HeadBrainExtractionTest : GameTest
{
    private sealed class Setup
    {
        public EntityUid Bundle;
        public EntityUid Brain;
        public EntityUid User;
        public EntityUid Knife;
    }

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    private static Setup CreateSetup(IEntityManager entMan, TestMapData map)
    {
        var bodySys = entMan.System<BkmBodySharedSystem>();
        var relationSys = entMan.System<OrganRelationInitializerSystem>();
        var handsSys = entMan.System<HandsSystem>();

        var bundle = entMan.SpawnEntity("BackmenDetachedBody", map.MapCoords);
        var head = entMan.SpawnEntity("OrganHumanHead", MapCoordinates.Nullspace);
        var brain = entMan.SpawnEntity("OrganHumanBrain", MapCoordinates.Nullspace);

        Assert.That(bodySys.InsertOrganIntoBody(bundle, head), Is.True);
        Assert.That(bodySys.InsertOrganIntoBody(bundle, brain), Is.True);
        relationSys.WireRelationships((bundle, entMan.GetComponent<BodyComponent>(bundle)));

        var created = new BkmDetachedBodyCreatedEvent(bundle, bundle, BkmDetachContext.Surgery);
        entMan.EventBus.RaiseLocalEvent(bundle, ref created);

        var user = entMan.SpawnEntity("MobHuman", map.MapCoords);
        var knife = entMan.SpawnEntity("KitchenKnife", map.MapCoords);
        entMan.GetComponent<SharpComponent>(knife).ButcherDelayModifier = 0.01f;
        Assert.That(handsSys.TryPickupAnyHand(user, knife,
            checkActionBlocker: false, animateUser: false, animate: false), Is.True);

        return new Setup
        {
            Bundle = bundle,
            Brain = brain,
            User = user,
            Knife = knife,
        };
    }

    private static void AssertBrainExtracted(IEntityManager entMan, Setup setup)
    {
        Assert.That(entMan.EntityExists(setup.Brain), Is.True);
        Assert.That(entMan.GetComponent<OrganComponent>(setup.Brain).Body, Is.Null);

        var bundleBody = entMan.GetComponent<BodyComponent>(setup.Bundle);
        Assert.That(bundleBody.Organs?.Contains(setup.Brain) == true, Is.False,
            "The extracted brain should no longer be inside the detached head.");
    }

    [Test]
    public async Task SharpItemExtractsBrainAndTransfersMind()
    {
        var map = await Pair.CreateTestMap();
        Setup setup = default!;
        Entity<MindComponent> mind = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            setup = CreateSetup(entMan, map);
            var minds = entMan.System<SharedMindSystem>();
            mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, setup.Bundle);
            Assert.That(minds.TryGetMind(setup.Bundle, out _, out _), Is.True);

            var detachedSys = entMan.System<BkmDetachedBodySystem>();
            Assert.That(detachedSys.TryStartHeadBrainExtraction(
                (setup.Bundle, entMan.GetComponent<BkmDetachedBodyComponent>(setup.Bundle)),
                setup.User,
                setup.Knife), Is.True);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            AssertBrainExtracted(entMan, setup);

            var minds = entMan.System<SharedMindSystem>();
            Assert.That(minds.TryGetMind(setup.Brain, out var brainMind, out _), Is.True,
                "The mind should move to the extracted brain.");
            Assert.That(brainMind, Is.EqualTo(mind.Owner));
            Assert.That(minds.TryGetMind(setup.Bundle, out _, out _), Is.False,
                "The detached head should no longer contain the mind.");
        });
    }

    [Test]
    public async Task SharpItemAfterInteractExtractsBrain()
    {
        var map = await Pair.CreateTestMap();
        Setup setup = default!;
        var handled = false;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            setup = CreateSetup(entMan, map);
            var ev = new AfterInteractUsingEvent(setup.User, setup.Knife, setup.Bundle, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(setup.Bundle, ev);
            handled = ev.Handled;
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(handled, Is.True, "Using a sharp item on the detached head should start extraction.");
            AssertBrainExtracted(Server.EntMan, setup);
        });
    }

    [Test]
    public async Task InteractionVerbExtractsBrain()
    {
        var map = await Pair.CreateTestMap();
        Setup setup = default!;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            setup = CreateSetup(entMan, map);

            var verbSys = entMan.System<VerbSystem>();
            var verbs = verbSys.GetLocalVerbs(setup.Bundle, setup.User, typeof(InteractionVerb));
            var verb = verbs.FirstOrDefault(v => v.Text == Loc.GetString("bkm-detached-head-brain-extract-verb"));

            Assert.That(verb, Is.Not.Null, "Detached head should offer the brain extraction verb.");
            Assert.That(verb!.Disabled, Is.False, "The verb must be enabled while holding a sharp item.");
            verb.Act?.Invoke();
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            AssertBrainExtracted(Server.EntMan, setup);
        });
    }

    [Test]
    public async Task InteractionVerbUsesUserSharpnessWithoutSharpItem()
    {
        var map = await Pair.CreateTestMap();
        Setup setup = default!;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            setup = CreateSetup(entMan, map);

            var hands = entMan.System<HandsSystem>();
            Assert.That(hands.TryDrop(setup.User, setup.Knife), Is.True);
            var item = entMan.SpawnEntity("Crowbar", map.MapCoords);
            Assert.That(hands.TryPickupAnyHand(setup.User, item,
                checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var sharp = entMan.EnsureComponent<SharpComponent>(setup.User);
            sharp.ButcherDelayModifier = 0.01f;

            var verbSys = entMan.System<VerbSystem>();
            var verbs = verbSys.GetLocalVerbs(setup.Bundle, setup.User, typeof(InteractionVerb));
            var verb = verbs.FirstOrDefault(v => v.Text == Loc.GetString("bkm-detached-head-brain-extract-verb"));

            Assert.That(verb, Is.Not.Null, "Detached head should offer the brain extraction verb.");
            Assert.That(verb!.Disabled, Is.False,
                "The verb must be enabled for a sharp user even when the held item is not sharp.");
            verb.Act?.Invoke();
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            AssertBrainExtracted(Server.EntMan, setup);
        });
    }
}
