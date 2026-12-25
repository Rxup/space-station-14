using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Backmen.Body.Systems;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.Surgery.Body.Organs;
using Content.Shared.Backmen.Surgery.Consciousness.Components;
using Content.Shared.Backmen.Surgery.Consciousness.Systems;
using Content.Shared.Backmen.Surgery.Pain.Components;
using Content.Shared.Backmen.Surgery.Traumas.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Backmen.Medical;

/// <summary>
/// Internal organ damage must reach the nerve system even though internal organs are not woundables themselves.
/// </summary>
[TestFixture]
[EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.PainEnabled), true)]
public sealed class NerveOrganPainTest : GameTest
{
    private static readonly EntProtoId MobHuman = "MobHuman";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task HeartDamage_AddsOrganDamagePainToNerveSystem()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var human = Server.EntMan.SpawnAtPosition(MobHuman, map.GridCoords);
            var body = Server.EntMan.System<BkmBodySharedSystem>();
            Assert.That(body.TryGetBodyOrganEntityComps<HeartComponent>(human, out var hearts), Is.True);

            var heart = hearts![0].Owner;
            var trauma = Server.EntMan.System<TraumaSystem>();
            Assert.That(trauma.TryAddOrganDamageModifier(heart, FixedPoint2.New(10), heart, "audit"), Is.True);

            var nerveEnt = Server.EntMan.System<ConsciousnessSystem>().GetNerveSystem(human);
            Assert.That(nerveEnt, Is.Not.Null);
            var nerve = nerveEnt!.Value.Comp;
            Assert.That(
                nerve.Modifiers.Keys.Select(key => key.Item2),
                Does.Contain("OrganDamage"),
                "Damage to an internal organ must produce OrganDamage pain on the nerve system.");
        });
    }
}
