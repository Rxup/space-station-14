using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Mind;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.GhostTheme;
using Content.Shared.GhostTypes;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Backmen.Ghost;

[TestFixture]
public sealed class GhostThemeTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task PlayerGhostPrototypeUsesRedSprite()
    {
        var map = await Pair.CreateTestMap();
        NetEntity netGhost = default;

        await Server.WaitPost(() =>
        {
            var ghost = Server.EntMan.SpawnEntity("MobObserver", map.MapCoords);
            netGhost = Server.EntMan.GetNetEntity(ghost);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var ghost = Server.EntMan.GetEntity(netGhost);
            Assert.That(Server.EntMan.HasComponent<GhostSpriteStateComponent>(ghost), Is.False,
                "Death-based ghost sprites must be disabled.");
            Assert.That(Server.EntMan.HasComponent<GhostThemeComponent>(ghost), Is.False,
                "An untargeted prototype should not have a donor ghost theme.");
        });

        await AssertGhostSprite(netGhost, "Backmen/Mobs/Ghost/ghost_red.rsi", "animated-red");
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task DeathGhostUsesRedDefaultSprite(bool canReturn)
    {
        var netGhost = await SpawnDeathGhost(canReturn, null);

        await Server.WaitAssertion(() =>
        {
            var ghost = Server.EntMan.GetEntity(netGhost);
            Assert.That(Server.EntMan.HasComponent<GhostThemeComponent>(ghost), Is.False,
                "No donor theme should be applied without a selected ghost theme.");
            Assert.That(Server.EntMan.HasComponent<GhostSpriteStateComponent>(ghost), Is.False,
                "Death-based ghost sprites must be disabled.");
        });

        await AssertGhostSprite(netGhost, "Backmen/Mobs/Ghost/ghost_red.rsi", "animated-red");
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task DeathGhostKeepsDonorTheme(bool canReturn)
    {
        var netGhost = await SpawnDeathGhost(canReturn, "tier2");

        await Server.WaitAssertion(() =>
        {
            var ghost = Server.EntMan.GetEntity(netGhost);
            Assert.That(Server.EntMan.TryGetComponent<GhostThemeComponent>(ghost, out var theme), Is.True,
                "The selected donor ghost theme was not applied to the death ghost.");
            Assert.That(theme!.GhostTheme?.Id, Is.EqualTo("tier2"));
            Assert.That(Server.EntMan.HasComponent<GhostSpriteStateComponent>(ghost), Is.False,
                "Death-based ghost sprites must be disabled.");
        });

        await AssertGhostSprite(netGhost, "Backmen/Mobs/Ghost/ghost_lava.rsi", "animated-lava");
    }

    private async Task<NetEntity> SpawnDeathGhost(bool canReturn, string? ghostTheme)
    {
        var map = await Pair.CreateTestMap();

        if (ghostTheme != null)
            await OverrideCVar(Side.Client, CCVars.SponsorsSelectedGhost, ghostTheme);

        var serverSession = ServerSession!;
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            mob = entMan.SpawnEntity("MobHuman", map.MapCoords);
            var mindSys = entMan.System<MindSystem>();
            var (mindId, mind) = mindSys.CreateMind(serverSession.UserId, "Ghost Theme Test");
            mindSys.TransferTo(mindId, mob, mind: mind);
            Server.PlayerMan.SetAttachedEntity(serverSession, mob);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            entMan.System<MobStateSystem>().ChangeMobState(mob, MobState.Dead);

            var mindSys = entMan.System<MindSystem>();
            Assert.That(mindSys.TryGetMind(mob, out var mindId, out var mind), Is.True);
            var ghostSystem = entMan.System<Content.Server.Ghost.GhostSystem>();
            Assert.That(ghostSystem.OnGhostAttempt(mindId, canReturnGlobal: canReturn, mind: mind), Is.True,
                "Failed to ghost the dead character.");
        });

        await Pair.RunTicksSync(15);

        var ghost = serverSession.AttachedEntity;
        Assert.That(ghost, Is.Not.Null, "Player should be attached to a ghost.");
        return Server.EntMan.GetNetEntity(ghost!.Value);
    }

    private async Task AssertGhostSprite(NetEntity netGhost, string expectedRsi, string expectedState)
    {
        await Client.WaitAssertion(() =>
        {
            var ghost = Client.EntMan.GetEntity(netGhost);
            var sprite = Client.EntMan.GetComponent<SpriteComponent>(ghost);
            var spriteSystem = Client.EntMan.System<SpriteSystem>();

            Assert.That(sprite.BaseRSI, Is.Not.Null);
            Assert.That(sprite.BaseRSI!.Path.ToString(), Does.EndWith(expectedRsi),
                $"The ghost uses the wrong base RSI: {sprite.BaseRSI.Path}");

            Assert.That(spriteSystem.LayerMapTryGet((ghost, sprite), "ghostVariant", out var index, false), Is.True);
            Assert.That(sprite[index].RsiState.Name, Is.EqualTo(expectedState),
                "The ghost should use the expected ghost theme state.");
        });
    }
}
