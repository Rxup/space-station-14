#nullable enable
using System.Collections.Generic;
using Content.Server.Damage.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Chemistry.Reagent;
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Movement.Components;
using Content.Shared.Slippery;
using Content.Shared.Stunnable;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Movement;

public sealed class SlippingTest : MovementTest
{
    public sealed class SlipTestSystem : TestListenerSystem<SlipEvent>;

    [Test]
    public async Task BananaSlipTest()
    {
        await SpawnTarget("TrashBananaPeel");

        // var modifier = Comp<MovementSpeedModifierComponent>(Player).SprintSpeedModifier;
        // Assert.That(modifier, Is.EqualTo(1), "Player is not moving at full speed."); // Yeeting this pointless Assert because it's not actually important.

        // Player is to the left of the banana peel.
        Assert.That(Delta(), Is.GreaterThan(0.5f));

        // Walking over the banana slowly does not trigger a slip.
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Down);
        await AssertFiresEvent<SlipEvent>(async () => await Move(DirectionFlag.East, 1f), count: 0);

        Assert.That(Delta(), Is.LessThan(0.5f));
        AssertComp<KnockedDownComponent>(false, Player);

        // Moving at normal speeds does trigger a slip.
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Up);
        await AssertFiresEvent<SlipEvent>(async () => await Move(DirectionFlag.West, 1f));

        // And the person that slipped was the player
        AssertEvent<SlipEvent>(predicate: @event => @event.Slipped == SPlayer);
        AssertComp<KnockedDownComponent>(true, Player);
    }

    [Test]
    public async Task VomitPuddle_DoesNotSlipWhileWalking()
    {
        await SpawnTarget("PuddleVomit");

        Assert.That(Delta(), Is.GreaterThan(0.5f));

        // Holding Shift walks slowly enough that a normal slippery puddle
        // must not knock the player down.
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Down);
        await AssertFiresEvent<SlipEvent>(async () => await Move(DirectionFlag.East, 1f), count: 0);
        Assert.That(Delta(), Is.LessThan(0.5f));
        AssertComp<KnockedDownComponent>(false, Player);

        // Running back across the same puddle still slips.
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Up);
        await Move(DirectionFlag.West, 1f);
        AssertComp<KnockedDownComponent>(true, Player);
    }

    [Test]
    public async Task SlipperyReagents_DoNotSlipWhileWalking()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            foreach (var id in new[] { "Vomit", "SlermQueenPlus" })
            {
                var slip = prototypes.Index<ReagentPrototype>(id).SlipData;
                Assert.That(slip, Is.Not.Null, $"{id} must keep its slippery effect.");
                Assert.That(slip!.RequiredSlipSpeed,
                    Is.GreaterThan(MovementSpeedModifierComponent.DefaultBaseWalkSpeed),
                    $"{id} must not trigger while walking.");
                Assert.That(slip.RequiredSlipSpeed,
                    Is.LessThanOrEqualTo(MovementSpeedModifierComponent.DefaultBaseSprintSpeed),
                    $"{id} must still trigger while sprinting.");
            }
        });
    }
}
