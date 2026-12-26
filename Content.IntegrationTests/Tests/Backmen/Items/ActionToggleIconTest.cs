using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Items;

[TestFixture]
public sealed class ActionToggleIconTest : GameTest
{
    [Test]
    public async Task ToggledActionSwitchesVisibleSpriteLayer()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitRunTicks(2);

        var actionIds = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var actions = entMan.System<Content.Server.Actions.ActionsSystem>();
            var combat = entMan.SpawnEntity("ActionCombatModeToggle", map.MapCoords);
            var internals = entMan.SpawnEntity("ActionToggleInternals", map.MapCoords);
            actionIds.Add(combat);
            actionIds.Add(internals);

            foreach (var action in actionIds)
            {
                Assert.That(entMan.HasComponent<AppearanceComponent>(action), Is.True,
                    "Action entities need Appearance for their toggle visuals.");
                actions.SetToggled(action, true);
            }
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            var spriteSystem = entMan.System<SpriteSystem>();
            var actionSystem = entMan.System<Content.Client.Actions.ActionsSystem>();

            foreach (var serverAction in actionIds)
            {
                var clientAction = ToClientUid(serverAction);
                Assert.That(actionSystem.GetAction(clientAction)?.Comp.Toggled, Is.True,
                    "The client must receive the toggled action state.");
                var sprite = entMan.GetComponent<SpriteComponent>(clientAction);
                Assert.That(spriteSystem.TryGetLayer((clientAction, sprite), ActionVisuals.IconToggled, out var toggledLayer, false),
                    Is.True);
                Assert.That(toggledLayer!.Visible,
                    Is.True, "The toggled-on action layer should be visible.");
                Assert.That(spriteSystem.TryGetLayer((clientAction, sprite), ActionVisuals.Icon, out var normalLayer, false),
                    Is.True);
                Assert.That(normalLayer!.Visible,
                    Is.False, "The toggled-off action layer should be hidden.");
            }
        });
    }

    [Test]
    public async Task ToggledActionWithoutAlternateLayerKeepsIconVisible()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitRunTicks(2);

        EntityUid action = default;
        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            var actions = entMan.System<Content.Server.Actions.ActionsSystem>();
            action = entMan.SpawnEntity("ActionChangelingTakeOverCorpse", map.MapCoords);
            actions.SetToggled(action, true);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var entMan = Client.EntMan;
            var spriteSystem = entMan.System<SpriteSystem>();
            var actionSystem = entMan.System<Content.Client.Actions.ActionsSystem>();
            var clientAction = ToClientUid(action);

            Assert.That(actionSystem.GetAction(clientAction)?.Comp.Toggled, Is.True);
            var sprite = entMan.GetComponent<SpriteComponent>(clientAction);
            Assert.That(spriteSystem.TryGetLayer((clientAction, sprite), ActionVisuals.Icon, out var icon, false),
                Is.True);
            Assert.That(icon!.Visible, Is.True,
                "An action without an IconToggled sprite must keep showing its normal icon when toggled.");
            Assert.That(icon.ActualState != null || icon.Texture != null, Is.True,
                "The normal icon must still have real sprite content.");
        });
    }

    [Test]
    public async Task ChargedActionWithoutAlternateLayerHasNoToggleIcon()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitRunTicks(2);

        EntityUid action = default;
        await Server.WaitPost(() =>
        {
            action = Server.EntMan.SpawnEntity("ActionActivateFreedomImplant", map.MapCoords);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var clientAction = ToClientUid(action);
            var actions = Client.EntMan.System<Content.Client.Actions.ActionsSystem>();
            Assert.That(actions.HasToggleIcon(clientAction), Is.False,
                "Charged actions without a real IconToggled layer must keep the regular selected-action highlight style.");
        });
    }
}
