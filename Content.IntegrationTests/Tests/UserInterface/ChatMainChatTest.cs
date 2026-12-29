using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests.UserInterface;

/// <summary>
/// Regression test for chat hotkeys after leaving a screen.
/// The previous main chat must be cleared even when its screen is no longer the active screen,
/// otherwise the stale chat can steal focus from the gameplay screen's chat.
/// </summary>
[TestFixture]
public sealed class ChatMainChatTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
    };

    [Test]
    public async Task SetMainChat_ClearsInactiveMainChat()
    {
        await Client.WaitAssertion(() =>
        {
            var uiManager = Client.ResolveDependency<IUserInterfaceManager>();
            var chatController = uiManager.GetUIController<ChatUIController>();
            var chats = chatController.Chats;

            Assert.That(chats, Is.Not.Empty, "The client has no registered chat boxes.");

            foreach (var chat in chats)
                chat.Main = false;

            var activeChat = FindChatBox(uiManager.ActiveScreen);
            Assert.That(activeChat, Is.Not.Null,
                $"The active screen {uiManager.ActiveScreen?.GetType().Name ?? "<null>"} has no chat box.");

            var inactiveChat = chats.FirstOrDefault(chat => chat != activeChat);
            Assert.That(inactiveChat, Is.Not.Null,
                "Expected at least one inactive chat box to simulate the stale lobby chat.");
            inactiveChat!.Main = true;

            chatController.SetMainChat(false);

            Assert.That(chats.Count(chat => chat.Main), Is.Zero,
                "SetMainChat(false) must clear all main chats, even those outside the active screen.");

            chatController.SetMainChat(true);

            Assert.That(activeChat!.Main, Is.True, "The active screen's chat must be the new main chat.");
            Assert.That(chats.Count(chat => chat.Main), Is.EqualTo(1),
                "Only one chat box may be the main chat.");
        });
    }

    private static ChatBox? FindChatBox(Control? control)
    {
        if (control is ChatBox chatBox)
            return chatBox;

        if (control == null)
            return null;

        foreach (var child in control.Children)
        {
            var found = FindChatBox(child);
            if (found != null)
                return found;
        }

        return null;
    }
}
