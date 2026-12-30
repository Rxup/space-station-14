using Content.IntegrationTests.Fixtures;
using Content.Server._Impstation.Revenant.EntitySystems;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.Backmen.Revenant;

[TestFixture]
public sealed class RevenantAnimatedBodyTypeTest : GameTest
{
    [Test]
    public async Task AnimatedItemGetsKinematicControllerAndRestoresBodyType()
    {
        var pair = Pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();

        EntityUid item = default;
        await server.WaitPost(() => item = entMan.SpawnEntity("CableApcStack1", testMap.GridCoords));
        await pair.RunTicksSync(2);

        var animated = entMan.System<RevenantAnimatedSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PhysicsComponent>(item).BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(animated.TryAnimateObject(item, TimeSpan.FromSeconds(10)), Is.True);
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<InputMoverComponent>(item), Is.True);
            Assert.That(entMan.GetComponent<PhysicsComponent>(item).BodyType,
                Is.EqualTo(BodyType.KinematicController));
            animated.InanimateTarget(item);
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<InputMoverComponent>(item), Is.False);
            Assert.That(entMan.GetComponent<PhysicsComponent>(item).BodyType, Is.EqualTo(BodyType.Dynamic));
        });
    }
}
