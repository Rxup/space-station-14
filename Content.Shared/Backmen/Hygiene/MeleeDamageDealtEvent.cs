using Content.Shared.Damage;

namespace Content.Shared.Backmen.Hygiene;

/// <summary>
/// Raised on a melee target after a melee attack has actually dealt damage.
/// </summary>
[ByRefEvent]
public readonly record struct MeleeDamageDealtEvent(EntityUid User, EntityUid Target, DamageSpecifier Damage);
