using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.Administration;

[Serializable, NetSerializable]
public sealed class PlayTimeAddRoleEuiState : EuiStateBase
{
    public string? StatusMessage;
    public bool StatusIsError;
}

public static class PlayTimeAddRoleEuiMsg
{
    [Serializable, NetSerializable]
    public sealed class AddTime : EuiMessageBase
    {
        public string Ckey = string.Empty;
        public string Role = string.Empty;
        public int Minutes;
    }
}
