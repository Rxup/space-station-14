using System.Linq;
using System.Reflection;
using Content.Client.Administration.UI.PlayTimeAddRole;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration;
using Content.Server.Administration.Commands;
using Content.Shared.Administration;
using Robust.Shared.Localization;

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

    [Test]
    public async Task PlayTimeUiValidatesMinutesRange()
    {
        Assert.That(PlayTimeAddRoleEuiMsg.IsValidMinutes(0), Is.False);
        Assert.That(PlayTimeAddRoleEuiMsg.IsValidMinutes(-1), Is.False);
        Assert.That(PlayTimeAddRoleEuiMsg.IsValidMinutes(PlayTimeAddRoleEuiMsg.MaxMinutes + 1), Is.False);
        Assert.That(PlayTimeAddRoleEuiMsg.IsValidMinutes(1), Is.True);
        Assert.That(PlayTimeAddRoleEuiMsg.IsValidMinutes(PlayTimeAddRoleEuiMsg.MaxMinutes), Is.True);

        await Client.WaitAssertion(() =>
        {
            var window = new PlayTimeAddRoleWindow();
            try
            {
                window.CkeyInput.Text = "ckey";
                window.RoleList[0].Selected = true;

                window.MinutesInput.SetText("0", true);
                Assert.That(window.SubmitButton.Disabled, Is.True);
                Assert.That(window.StatusLabel.Text, Is.EqualTo(Loc.GetString(
                    "playtime-addrole-ui-error-minutes",
                    ("min", PlayTimeAddRoleEuiMsg.MinMinutes),
                    ("max", PlayTimeAddRoleEuiMsg.MaxMinutes))));

                window.MinutesInput.SetText("-5", true);
                Assert.That(window.SubmitButton.Disabled, Is.True);

                window.MinutesInput.SetText((PlayTimeAddRoleEuiMsg.MaxMinutes + 1).ToString(), true);
                Assert.That(window.SubmitButton.Disabled, Is.True);

                window.MinutesInput.SetText("60", true);
                Assert.That(window.SubmitButton.Disabled, Is.False);
            }
            finally
            {
                window.Dispose();
            }
        });
    }
}
