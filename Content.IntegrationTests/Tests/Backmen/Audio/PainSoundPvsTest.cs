using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Surgery.Pain.Systems;
using Content.Shared.Backmen.Surgery.Pain;
using Robust.Shared.Audio;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Audio;

public sealed class PainSoundObserverSystem : EntitySystem
{
    public int Received;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PlayPainSoundEvent>(OnPlay);
        SubscribeNetworkEvent<PlayLoggedPainSoundEvent>(OnPlayLogged);
    }

    private void OnPlay(PlayPainSoundEvent ev)
    {
        Received++;
    }

    private void OnPlayLogged(PlayLoggedPainSoundEvent ev)
    {
        Received++;
    }
}

[TestFixture]
public sealed class PainSoundPvsTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly ProtoId<SoundCollectionPrototype> PainGruntsMale = "PainGruntsMale";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task PainSoundsAreNotSentToLobbyClients()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            // PVS is disabled by default in integration tests, but it is the behavior being verified.
            Server.CfgMan.SetCVar(CVars.NetPVS, true);
            var mob = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            Server.EntMan.System<ServerPainSystem>().PlayPainSound(mob, new SoundCollectionSpecifier(PainGruntsMale));
        });

        await Pair.RunSeconds(0.2f);

        await Client.WaitAssertion(() =>
        {
            var observer = Client.EntMan.System<PainSoundObserverSystem>();
            Assert.That(observer.Received, Is.Zero,
                "A client in the lobby must not receive pain sound events.");
        });
    }
}
