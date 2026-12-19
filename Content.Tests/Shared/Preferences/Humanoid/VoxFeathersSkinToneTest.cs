// backmen: vox-hue-precision
using System.Numerics;
using Content.Shared.Humanoid;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.Tests.Shared.Preferences.Humanoid;

[TestFixture]
public sealed class VoxFeathersSkinToneTest
{
    [Test]
    public void ClampedColorsStayValidAfterByteQuantization()
    {
        var random = new RobustRandom();
        var strategy = new ClampedHsvColoration()
        {
            Hue = (0.081f, 0.48f),
            Saturation = (0.2f, 0.8f),
            Value = (0.36f, 0.55f),
        };

        for (var i = 0; i < 1000000; i++)
        {
            var color = new Color(random.NextFloat(), random.NextFloat(), random.NextFloat());
            var skinColor = HumanoidCharacterAppearance.ClampColor(strategy.ClosestSkinColor(color));

            Assert.That(strategy.VerifySkinColor(skinColor, out var reason),
                $"Vox color {skinColor} (from input {color}) failed verification on iteration {i}. Reason: {reason}");
        }

        for (var s = 0; s <= 100; s++)
        {
            for (var v = 36; v <= 55; v++)
            {
                foreach (var inputHue in new[] { 0f, 0.5f, 1f })
                {
                    var color = Color.FromHsv(new Vector4(inputHue, s / 100f, v / 100f, 1f));
                    var skinColor = HumanoidCharacterAppearance.ClampColor(strategy.ClosestSkinColor(color));

                    Assert.That(strategy.VerifySkinColor(skinColor, out var reason),
                        $"Vox boundary color {skinColor} (from hsv {inputHue}, {s / 100f}, {v / 100f}) failed verification. Reason: {reason}");
                }
            }
        }
    }
}
