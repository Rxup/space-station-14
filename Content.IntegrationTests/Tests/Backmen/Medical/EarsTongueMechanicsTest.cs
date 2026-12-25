using Content.IntegrationTests.Fixtures;
using Content.Server.Backmen.Body.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Backmen.Body.Components;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Body;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Base organ mechanics: losing the ears makes the body deaf, and losing the tongue
/// applies the existing muteness status effect. Reattaching either organ restores
/// the capability.
/// </summary>
[TestFixture]
public sealed class EarsTongueMechanicsTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId MutedEffect = "StatusEffectMuted";

    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    [Test]
    public async Task EarRemoval_Deafens_ReinsertionRestoresHearing()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid ears = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();
            var earsSystem = entMan.System<EarsSystem>();

            Assert.That(body.TryGetOrganByCategory(human, "Ears", out var earOrgan), Is.True);
            ears = earOrgan.Owner;
            Assert.That(entMan.HasComponent<EarsComponent>(ears), Is.True);
            Assert.That(earsSystem.CanHear(human), Is.True);
            Assert.That(entMan.HasComponent<DeafComponent>(human), Is.False);

            Assert.That(organs.RemoveOrgan(ears, earOrgan.Comp), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.HasComponent<DeafComponent>(human), Is.True,
                "Losing all ears must make the body deaf.");
            Assert.That(Server.EntMan.System<EarsSystem>().CanHear(human), Is.False);
        });

        await Server.WaitPost(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().InsertOrganIntoBody(human, ears), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.HasComponent<DeafComponent>(human), Is.False,
                "An inserted working ear must restore hearing.");
            Assert.That(Server.EntMan.System<EarsSystem>().CanHear(human), Is.True);
        });
    }

    [Test]
    public async Task TongueRemoval_Mutes_ReinsertionUnmutes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid tongue = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            Assert.That(body.TryGetOrganByCategory(human, "Tongue", out var tongueOrgan), Is.True);
            tongue = tongueOrgan.Owner;
            Assert.That(entMan.HasComponent<TongueComponent>(tongue), Is.True);
            Assert.That(entMan.System<ActionBlockerSystem>().CanSpeak(human), Is.True);
            Assert.That(entMan.System<StatusEffectsSystem>().TryGetStatusEffect(human, TongueSystem.TongueMuteEffect, out _), Is.False);

            Assert.That(organs.RemoveOrgan(tongue, tongueOrgan.Comp), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<StatusEffectsSystem>().TryGetStatusEffect(human, TongueSystem.TongueMuteEffect, out _), Is.True,
                "A body without a tongue must receive the tongue-mute status effect.");
            Assert.That(Server.EntMan.System<ActionBlockerSystem>().CanSpeak(human), Is.False);
        });

        await Server.WaitPost(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().InsertOrganIntoBody(human, tongue), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<StatusEffectsSystem>().TryGetStatusEffect(human, TongueSystem.TongueMuteEffect, out _), Is.False,
                "Reinserting the tongue must remove the tongue-mute status effect.");
            Assert.That(Server.EntMan.System<ActionBlockerSystem>().CanSpeak(human), Is.True);
        });
    }

    [Test]
    public async Task ReinsertingTongue_DoesNotClearIndependentMute()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid tongue = default;

        await Server.WaitPost(() =>
        {
            var entMan = Server.EntMan;
            human = entMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = entMan.System<BodySystem>();
            var organs = entMan.System<BkmBodySharedSystem>();

            Assert.That(body.TryGetOrganByCategory(human, "Tongue", out var tongueOrgan), Is.True);
            tongue = tongueOrgan.Owner;
            Assert.That(entMan.System<StatusEffectsSystem>().TrySetStatusEffectDuration(human, MutedEffect), Is.True);
            Assert.That(organs.RemoveOrgan(tongue, tongueOrgan.Comp), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            Assert.That(Server.EntMan.System<BkmBodySharedSystem>().InsertOrganIntoBody(human, tongue), Is.True);
        });

        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.System<StatusEffectsSystem>().TryGetStatusEffect(human, MutedEffect, out _), Is.True,
                "Reattaching a tongue must not cure independently sourced mute.");
            Assert.That(Server.EntMan.System<ActionBlockerSystem>().CanSpeak(human), Is.False);
        });
    }
}
