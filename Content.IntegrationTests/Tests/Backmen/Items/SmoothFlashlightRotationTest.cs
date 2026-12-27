using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions.Components;
using Content.Shared.CombatMode;
using Content.Shared.MouseRotator;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using PointLightComponent = Robust.Server.GameObjects.PointLightComponent;

namespace Content.IntegrationTests.Tests.Backmen.Items;

public sealed class SmoothFlashlightRotationTest : InteractionTest
{
    [Test]
    public async Task CombatModeEnablesSmoothMouseRotation()
    {
        await SetCombatMode(true);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent(SPlayer, out MouseRotatorComponent? rotator), Is.True);
            Assert.That(rotator!.Simple4DirMode, Is.False,
                "Combat mode should use smooth mouse rotation for flashlights.");
            Assert.That(rotator.AngleTolerance, Is.EqualTo(Angle.FromDegrees(1)),
                "Combat mode should rotate flashlights with one-degree precision.");

            var combat = SEntMan.GetComponent<CombatModeComponent>(SPlayer);
            Assert.That(combat.CombatToggleActionEntity, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<ActionComponent>(combat.CombatToggleActionEntity!.Value).Toggled, Is.True,
                "Entering combat mode should mark its action as toggled.");
        });

        await SetCombatMode(false);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MouseRotatorComponent>(SPlayer), Is.False,
                "Leaving combat mode should remove the mouse rotator.");
        });
    }

    [Test]
    public async Task FlashlightUsesDirectionalLightMask()
    {
        EntityUid lantern = default;
        await Server.WaitPost(() =>
        {
            lantern = Server.EntMan.SpawnAtPosition("FlashlightLantern", MapData.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.EntMan.TryGetComponent<PointLightComponent>(lantern, out var light), Is.True);
            Assert.That(light!.LightMask, Is.EqualTo(new ProtoId<LightMaskPrototype>("ConeSingle")),
                "Flashlights should use the directional cone light mask.");
            Assert.That(light.MaskAutoRotate, Is.True,
                "The flashlight cone should rotate with its holder.");

            var cone = Server.ProtoMan.Index<LightMaskPrototype>("ConeSingle");
            Assert.That(cone.LightCones[0].Direction.Degrees, Is.EqualTo(180).Within(0.01),
                "The ConeSingle lighting calculation must point north like its cone texture.");
        });
    }
}
