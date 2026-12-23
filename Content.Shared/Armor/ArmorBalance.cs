using Content.Shared.Backmen.Surgery.Traumas;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Shared.Armor;

/// <summary>
/// Shared armor balance tuning. The effective protection is increased by a global
/// factor so every armor piece benefits consistently without editing every prototype.
/// </summary>
public static class ArmorBalance
{
    public const float ProtectionMultiplier = 1.2f;
    private const float MinimumEffectiveCoefficient = 0.05f;

    public static float GetEffectiveCoefficient(float coefficient)
    {
        if (coefficient <= 0f || coefficient >= 1f)
            return coefficient;

        return MathF.Max(MinimumEffectiveCoefficient, 1f - (1f - coefficient) * ProtectionMultiplier);
    }

    public static float GetEffectiveFlatReduction(float reduction)
    {
        return reduction > 0f ? reduction * ProtectionMultiplier : reduction;
    }

    public static FixedPoint2 GetEffectiveTraumaDeduction(FixedPoint2 deduction)
    {
        if (deduction <= FixedPoint2.Zero)
            return deduction;

        return FixedPoint2.Min(FixedPoint2.New(1f), deduction * ProtectionMultiplier);
    }

    public static DamageModifierSet GetEffectiveModifiers(DamageModifierSet modifiers)
    {
        var effective = new DamageModifierSet();

        foreach (var (type, coefficient) in modifiers.Coefficients)
            effective.Coefficients[type] = GetEffectiveCoefficient(coefficient);

        foreach (var (type, reduction) in modifiers.FlatReduction)
            effective.FlatReduction[type] = GetEffectiveFlatReduction(reduction);

        return effective;
    }
}
