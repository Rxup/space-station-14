using System.Linq;
using System.Reflection;
using Content.Client.Administration.UI.PlayTimeAddRole;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration;
using Content.Server.Administration.Commands;
using Content.Shared.Administration;

namespace Content.IntegrationTests.Tests.Administration;

[TestFixture]
public sealed class PlayTimeAddRoleUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public void PlayTimeUiCommandHasSameAccessAsAddRoleCommand()
    {
        var addRoleCommand = typeof(PlayTimeAddRoleCommand).GetCustomAttribute<AdminCommandAttribute>();
        var uiCommand = typeof(PlayTimeAddRoleUiCommand).GetCustomAttribute<AdminCommandAttribute>();

        Assert.That(addRoleCommand, Is.Not.Null);
        Assert.That(uiCommand, Is.Not.Null);
        Assert.That(uiCommand!.Flags, Is.EqualTo(addRoleCommand!.Flags));
        Assert.That(uiCommand.Flags, Is.EqualTo(AdminFlags.WhiteList));
    }

    [Test]
    public async Task PlayTimeUiWindowListsRolesAndShowsStatus()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new PlayTimeAddRoleWindow();
            try
            {
                Assert.That(window.RoleList.Count, Is.GreaterThan(0));
                var hasDetectiveTracker = Enumerable.Range(0, window.RoleList.Count)
                    .Any(index => (string?) window.RoleList[index].Metadata == "JobDetective");
                Assert.That(hasDetectiveTracker, Is.True);
                Assert.That(window.SubmitButton.Disabled, Is.True);

                window.ApplyState(new PlayTimeAddRoleEuiState
                {
                    StatusMessage = "status",
                    StatusIsError = true,
                });
                Assert.That(window.StatusLabel.Text, Is.EqualTo("status"));
            }
            finally
            {
                window.Dispose();
            }
        });
    }
}
