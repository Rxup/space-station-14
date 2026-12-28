using Content.Client.Eui;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Client.Administration.UI.PlayTimeAddRole;

public sealed class PlayTimeAddRoleEui : BaseEui
{
    private readonly PlayTimeAddRoleWindow _window;

    public PlayTimeAddRoleEui()
    {
        _window = new PlayTimeAddRoleWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSubmit += (ckey, role, minutes) =>
            SendMessage(new PlayTimeAddRoleEuiMsg.AddTime
            {
                Ckey = ckey,
                Role = role,
                Minutes = minutes,
            });
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is PlayTimeAddRoleEuiState addRoleState)
            _window.ApplyState(addRoleState);
    }
}
