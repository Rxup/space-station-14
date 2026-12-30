using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;

namespace Content.IntegrationTests.Tests.UserInterface;

[TestFixture]
public sealed class LobbyGuiTest : GameTest
{
    [Test]
    public async Task ChangelogToggleHidesAndShowsPanel()
    {
        await Client.WaitAssertion(() =>
        {
            var lobby = new LobbyGui();
            try
            {
                Assert.That(lobby.Changelog.Visible, Is.True);
                Assert.That(lobby.ChangelogRoot.Visible, Is.True);

                lobby.ToggleChangelog();
                Assert.That(lobby.Changelog.Visible, Is.False,
                    "Changelog panel should be hidden after pressing its toggle button.");
                Assert.That(lobby.ChangelogRoot.Visible, Is.True,
                    "The changelog toggle button must stay visible while the panel is hidden.");

                lobby.SwitchState(LobbyGui.LobbyGuiState.Default);
                Assert.That(lobby.Changelog.Visible, Is.False,
                    "Switching the lobby state must not reopen a hidden changelog panel.");

                lobby.ToggleChangelog();
                Assert.That(lobby.Changelog.Visible, Is.True,
                    "Changelog panel should be visible again after pressing its toggle button.");
            }
            finally
            {
                lobby.Dispose();
            }
        });
    }
}
