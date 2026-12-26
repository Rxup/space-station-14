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
}
