using Content.Server.Administration.UI;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.Administration.Commands;

[AdminCommand(AdminFlags.WhiteList)]
public sealed partial class PlayTimeAddRoleUiCommand : LocalizedCommands
{
    [Dependency] private EuiManager _euis = default!;

    public override string Command => "playtime_addrole_ui";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _euis.OpenEui(new PlayTimeAddRoleEui(), player);
    }
}
