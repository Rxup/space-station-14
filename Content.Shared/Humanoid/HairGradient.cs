// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from ArcaneSS14/arcane (Content.Shared/Humanoid/HumanoidCharacterAppearance.cs).

using Robust.Shared.Serialization;

namespace Content.Shared.Humanoid;

[Serializable, NetSerializable]
public enum HairGradientStyle : byte
{
    Ombre = 0,
    Split = 1,
    Underdye = 2,
    Streaks = 3,
}

/// <summary>
/// Per-marking hair gradient settings. Stored on the hair marking so they persist
/// inside the existing organ markings JSON without a database migration.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class HairGradientData : IEquatable<HairGradientData>
{
    [DataField]
    public bool Enabled;

    [DataField]
    public Color Roots = Color.Black;

    [DataField]
    public Color Tips = Color.Black;

    [DataField]
    public HairGradientStyle Style = HairGradientStyle.Ombre;

    [DataField]
    public float Offset = 0.5f;

    public HairGradientData Clone()
    {
        return new HairGradientData
        {
            Enabled = Enabled,
            Roots = Roots,
            Tips = Tips,
            Style = Style,
            Offset = Offset,
        };
    }

    public bool Equals(HairGradientData? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Enabled == other.Enabled &&
               Roots.Equals(other.Roots) &&
               Tips.Equals(other.Tips) &&
               Style == other.Style &&
               Offset.Equals(other.Offset);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is HairGradientData other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Enabled, Roots, Tips, Style, Offset);
    }
}
