using Content.IntegrationTests.Fixtures;
using Content.Server.Hands.Systems;
using Content.Server.Medical.BiomassReclaimer;
using Content.Server.Power.Components;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

[TestFixture]
public sealed class BiomassReclaimerBodyPartsTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [TestCase("OrganHumanBrain")]
    [TestCase("LeftArmHuman")]
    public async Task BiomassReclaimerAcceptsBodyParts(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid reclaimer = default;
        EntityUid part = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            reclaimer = entMan.SpawnAtPosition("BiomassReclaimer", map.GridCoords);
            var reclaimerXform = entMan.GetComponent<TransformComponent>(reclaimer);
            if (!reclaimerXform.Anchored)
                entMan.System<SharedTransformSystem>().AnchorEntity(reclaimer, reclaimerXform);

            if (entMan.TryGetComponent<ApcPowerReceiverComponent>(reclaimer, out var power))
                power.Powered = true;

            var reclaimerComp = entMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            reclaimerComp.BaseInsertionDelay = 0f;
            reclaimerComp.ProcessingTimePerUnitMass = 5f;

            part = entMan.SpawnAtPosition(prototype, map.GridCoords);
            var user = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var hands = entMan.System<HandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, part,
                checkActionBlocker: false, animateUser: false, animate: false), Is.True);

            var ev = new AfterInteractUsingEvent(user, part, reclaimer, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(reclaimer, ev);
        });

        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.Deleted(part), Is.True,
                $"{prototype} was not consumed by the biomass reclaimer.");
            var reclaimerComp = Server.EntMan.GetComponent<BiomassReclaimerComponent>(reclaimer);
            Assert.That(reclaimerComp.ProcessingTimer, Is.GreaterThan(0f));
        });
    }
}
