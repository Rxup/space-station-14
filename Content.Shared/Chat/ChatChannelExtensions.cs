namespace Content.Shared.Chat;

public static class ChatChannelExtensions
{
    public static Color TextColor(this ChatChannel channel)
    {
        // start-backmen: ui-rebell-chat
        // ReBELL 2: приглушённая палитра чата — тёмная база и оттенки Rebecca Purple.
        return channel switch
        {
            ChatChannel.Server => Color.FromHex("#E9E9F2"),
            ChatChannel.Radio => Color.FromHex("#B58CE6"),
            ChatChannel.LOOC => Color.FromHex("#A8A8B8"),
            ChatChannel.OOC => Color.FromHex("#C9A8F0"),
            ChatChannel.Dead => Color.FromHex("#8A5FBF"),
            ChatChannel.Admin => Color.FromHex("#D06A73"),
            ChatChannel.AdminAlert => Color.FromHex("#D06A73"),
            ChatChannel.AdminChat => Color.FromHex("#C9A8F0"),
            ChatChannel.Whisper => Color.FromHex("#6F6F82"),
            _ => Color.FromHex("#E9E9F2")
        };
        // end-backmen: ui-rebell-chat
    }
}
