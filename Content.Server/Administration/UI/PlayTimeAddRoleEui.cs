using System;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Logs;
using Content.Server.EUI;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class PlayTimeAddRoleEui : BaseEui
{
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private PlayTimeTrackingManager _playTimeTracking = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    private string? _statusMessage;
    private bool _statusIsError;

    public PlayTimeAddRoleEui()
    {
        IoCManager.InjectDependencies(this);
    }

    public override void Opened()
    {
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        return new PlayTimeAddRoleEuiState
        {
            StatusMessage = _statusMessage,
            StatusIsError = _statusIsError,
        };
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (msg is not PlayTimeAddRoleEuiMsg.AddTime addTime)
            return;

        if (!_adminManager.HasAdminFlag(Player, AdminFlags.WhiteList))
        {
            Close();
            return;
        }

        var ckey = addTime.Ckey.Trim();
        var role = addTime.Role.Trim();

        if (string.IsNullOrEmpty(ckey))
        {
            SetStatus(Loc.GetString("playtime-addrole-ui-error-ckey"), true);
            return;
        }

        if (!_playerManager.TryGetSessionByUsername(ckey, out var player))
        {
            SetStatus(Loc.GetString("parse-session-fail", ("username", ckey)), true);
            return;
        }

        if (string.IsNullOrEmpty(role) || !_prototypeManager.HasIndex<PlayTimeTrackerPrototype>(role))
        {
            SetStatus(Loc.GetString("playtime-addrole-ui-error-role"), true);
            return;
        }

        if (!PlayTimeAddRoleEuiMsg.IsValidMinutes(addTime.Minutes))
        {
            SetStatus(Loc.GetString(
                "playtime-addrole-ui-error-minutes",
                ("min", PlayTimeAddRoleEuiMsg.MinMinutes),
                ("max", PlayTimeAddRoleEuiMsg.MaxMinutes)), true);
            return;
        }

        TimeSpan newTime;
        try
        {
            _playTimeTracking.AddTimeToTracker(player, role, TimeSpan.FromMinutes(addTime.Minutes));
            _playTimeTracking.QueueSendTimers(player);
            newTime = _playTimeTracking.GetPlayTimeForTracker(player, role);
        }
        catch (InvalidOperationException)
        {
            SetStatus(Loc.GetString("playtime-addrole-ui-error-not-loaded"), true);
            return;
        }

        SetStatus(Loc.GetString(
            "cmd-playtime_addrole-succeed",
            ("username", player.Name),
            ("role", role),
            ("time", newTime)), false);

        _adminLogger.Add(
            LogType.AdminCommands,
            LogImpact.High,
            $"{Player:actor} added {addTime.Minutes} minutes to {player:subject}'s {role} playtime tracker (now {newTime}).");
    }

    private void SetStatus(string message, bool isError)
    {
        _statusMessage = message;
        _statusIsError = isError;
        StateDirty();
    }
}
