using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Body.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Body;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// A player without ears must not receive local speech or radio chat, while
/// emotes remain visible. This covers the server-side recipient filtering.
/// </summary>
[TestFixture]
public sealed class EarsChatTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task WithoutEars_DoesNotReceiveSpeechButStillSeesEmotes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid source = default;
        EntityUid listener = default;
        EntityUid ears = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            listener = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, listener);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            Assert.That(body.TryGetOrganByCategory(listener, "Ears", out var earOrgan), Is.True,
                "The connected test player must have ears before the test.");
            ears = earOrgan.Owner;
            source = entMan.SpawnAtPosition(MobHuman, entMan.GetComponent<TransformComponent>(listener).Coordinates);

            Assert.That(organs.RemoveOrgan(ears, earOrgan.Comp), Is.True);
        });

        await Pair.RunTicksSync(3);

        ChatUIController? controller = null;
        int historyCount = 0;
        await Client.WaitAssertion(() =>
        {
            controller = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            historyCount = controller.History.Count;
        });

        await Server.WaitPost(() =>
        {
            Server.EntMan.System<ChatSystem>().TrySendInGameICMessage(
                source, "deaf listener must not hear this", InGameICChatType.Speak, ChatTransmitRange.Normal, hideLog: true);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("deaf listener")), Is.False,
                "Local speech must not reach a listener without ears.");
        });

        await Server.WaitPost(() =>
        {
            Server.ResolveDependency<IChatManager>().ChatMessageToOne(
                ChatChannel.Radio, "radio must not reach deaf ears", "radio must not reach deaf ears",
                default, false, ServerSession!.Channel);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("radio must not reach deaf ears")), Is.False,
                "Radio chat must not reach a listener without ears.");
        });

        await Server.WaitPost(() =>
        {
            Server.ResolveDependency<IChatManager>().ChatMessageToAll(
                ChatChannel.Radio,
                "announcement must not reach deaf ears",
                "announcement must not reach deaf ears",
                default,
                false,
                false);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("announcement must not reach deaf ears")), Is.False,
                "Radio announcements must not reach a listener without ears.");
        });

        await Server.WaitPost(() =>
        {
            Server.EntMan.System<ChatSystem>().TrySendInGameICMessage(
                source, "emote must still be seen", InGameICChatType.Emote, ChatTransmitRange.Normal, hideLog: true);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("emote must still be seen")), Is.True,
                "Emotes must remain visible to a listener without ears.");
        });

        await Client.WaitAssertion(() => historyCount = controller!.History.Count);

        await Server.WaitPost(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().InsertOrganIntoBody(listener, ears), Is.True);
        });

        await Pair.RunTicksSync(3);

        await Server.WaitPost(() =>
        {
            Server.EntMan.System<ChatSystem>().TrySendInGameICMessage(
                source, "hearing restored", InGameICChatType.Speak, ChatTransmitRange.Normal, hideLog: true);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("Hearing restored")), Is.True,
                "Local speech must arrive again after the ears are inserted.");
        });

        await Server.WaitPost(() =>
        {
            Server.ResolveDependency<IChatManager>().ChatMessageToAll(
                ChatChannel.Radio,
                "announcement must reach restored ears",
                "announcement must reach restored ears",
                default,
                false,
                false);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(controller!.History.Skip(historyCount).Any(msg => msg.Msg.Message.Contains("announcement must reach restored ears")), Is.True,
                "Radio announcements must arrive after the ears are restored.");
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null));
    }
}
