// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Text.Json;
using Content.Client.Humanoid;
using Content.Server.Database;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using NUnit.Framework;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Tests.Shared.Preferences.Humanoid;

[TestFixture]
public sealed class HairGradientTest : ContentUnitTest
{
    [Test]
    public void HairGradientDefaultsToDisabled()
    {
        var gradient = new HairGradientData();

        Assert.That(gradient.Enabled, Is.False);
        Assert.That(gradient.Roots, Is.EqualTo(Color.Black));
        Assert.That(gradient.Tips, Is.EqualTo(Color.Black));
        Assert.That(gradient.Style, Is.EqualTo(HairGradientStyle.Ombre));
        Assert.That(gradient.Offset, Is.EqualTo(0.5f));
    }

    [Test]
    public void MarkingKeepsGradientAcrossColorsAndComparesByValue()
    {
        var gradient = new HairGradientData
        {
            Enabled = true,
            Roots = Color.Red,
            Tips = Color.Blue,
            Style = HairGradientStyle.Split,
            Offset = 0.75f,
        };

        var marking = new Marking("TestHair", new List<Color> { Color.Red })
        {
            HairGradient = gradient,
        };
        var same = new Marking("TestHair", new List<Color> { Color.Red })
        {
            HairGradient = gradient.Clone(),
        };
        var differentStyle = new Marking("TestHair", new List<Color> { Color.Red })
        {
            HairGradient = gradient.Clone(),
        };
        differentStyle.HairGradient!.Style = HairGradientStyle.Streaks;

        Assert.That(marking.Equals(same), Is.True);
        Assert.That(marking.GetHashCode(), Is.EqualTo(same.GetHashCode()));
        Assert.That(marking.Equals(differentStyle), Is.False);

        var recolored = marking.WithColor(Color.Green);
        Assert.That(recolored.MarkingColors, Is.EqualTo(new[] { Color.Green }));
        Assert.That(recolored.HairGradient, Is.Not.Null);
        Assert.That(recolored.HairGradient, Is.EqualTo(gradient));

        var cleared = marking.WithHairGradient(null);
        Assert.That(cleared.HairGradient, Is.Null);
        Assert.That(marking.Equals(cleared), Is.False);
    }

    [Test]
    public void MarkingGradientRoundTripsThroughRobustSerialization()
    {
        var serialization = IoCManager.Resolve<ISerializationManager>();
        serialization.Initialize();

        var marking = new Marking("TestHair", new List<Color> { Color.Red })
        {
            HairGradient = new HairGradientData
            {
                Enabled = true,
                Roots = Color.Red,
                Tips = Color.Blue,
                Style = HairGradientStyle.Underdye,
                Offset = 0.7f,
            },
        };

        var node = serialization.WriteValue(marking, alwaysWrite: true);
        var roundTripped = serialization.Read<Marking>(node);

        Assert.That(roundTripped, Is.EqualTo(marking));
        Assert.That(roundTripped.HairGradient, Is.Not.Null);
        Assert.That(roundTripped.HairGradient!.Style, Is.EqualTo(HairGradientStyle.Underdye));
        Assert.That(roundTripped.HairGradient.Offset, Is.EqualTo(0.7f));
        Assert.That(roundTripped.HairGradient.Tips, Is.EqualTo(Color.Blue));

        var plainMarking = new Marking("TestHair", new List<Color> { Color.Red });
        var plainNode = serialization.WriteValue(plainMarking, alwaysWrite: true);
        var plainRoundTripped = serialization.Read<Marking>(plainNode);

        Assert.That(plainRoundTripped, Is.EqualTo(plainMarking));
        Assert.That(plainRoundTripped.HairGradient, Is.Null);

        // Older profiles predate the field entirely and must keep loading.
        var oldNode = new MappingDataNode();
        foreach (var (key, value) in (MappingDataNode) plainNode)
        {
            if (key != "hairGradient")
                oldNode.Add(key, value);
        }
        var oldRoundTripped = serialization.Read<Marking>(oldNode);
        Assert.That(oldRoundTripped, Is.EqualTo(plainMarking));
        Assert.That(oldRoundTripped.HairGradient, Is.Null);

        // Newly saved profiles carry an explicit null gradient until it is configured.
        const string savedJson =
            "{\"markingId\":\"TestHair\",\"markingColor\":[\"#FF0000FF\"],\"hairGradient\":null}";
        using var document = JsonDocument.Parse(savedJson);
        var dbRoundTripped = serialization.Read<Marking>(document.RootElement.ToDataNode());
        Assert.That(dbRoundTripped, Is.EqualTo(plainMarking));
        Assert.That(dbRoundTripped.HairGradient, Is.Null);
    }

    [Test]
    public void PaletteOffersDistinctTips()
    {
        var roots = new Color(0.35f, 0.18f, 0.08f);

        foreach (var harmony in new[]
                 {
                     HairGradientHarmony.Lighten,
                     HairGradientHarmony.Analogous,
                     HairGradientHarmony.Contrast,
                 })
        {
            var first = HairGradientPalette.Suggest(roots, harmony, 0);
            var second = HairGradientPalette.Suggest(roots, harmony, 1);

            Assert.That(first, Is.Not.EqualTo(roots), $"{harmony} should change the tip color.");
            Assert.That(first, Is.Not.EqualTo(second), $"{harmony} should offer another shade for variant 1.");
            Assert.That(HairGradientPalette.Suggest(roots, harmony, 0), Is.EqualTo(first));
        }
    }
}
