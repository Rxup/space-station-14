using Content.IntegrationTests.Fixtures;
using Content.Server.Hands.Systems;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Kitchen.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Backmen.Body;

[TestFixture]
public sealed class HeadBrainExtractionTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task SharpItemExtractsBrainFromDetachedHead()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bundle = default;
        EntityUid brain = default;

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var bodySys = entMan.System<BkmBodySharedSystem>();
            var relationSys = entMan.System<OrganRelationInitializerSystem>();
            var detachedSys = entMan.System<BkmDetachedBodySystem>();
            var handsSys = entMan.System<HandsSystem>();

            bundle = entMan.SpawnEntity("BackmenDetachedBody", map.MapCoords);
            var head = entMan.SpawnEntity("OrganHumanHead", MapCoordinates.Nullspace);
            brain = entMan.SpawnEntity("OrganHumanBrain", MapCoordinates.Nullspace);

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

            Assert.That(detachedSys.TryStartHeadBrainExtraction((bundle, entMan.GetComponent<BkmDetachedBodyComponent>(bundle)), user, knife), Is.True);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            Assert.That(entMan.EntityExists(brain), Is.True);
            Assert.That(entMan.GetComponent<OrganComponent>(brain).Body, Is.Null);

            var bundleBody = entMan.GetComponent<BodyComponent>(bundle);
            Assert.That(bundleBody.Organs?.Contains(brain) == true, Is.False,
                "The extracted brain should no longer be inside the detached head.");
        });
    }
}
