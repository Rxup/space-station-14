namespace Content.Shared.Backmen.Weapons.Ranged.Events;

/// <summary>
/// Raised on a gun to let upgrades modify the cooldown between basic entity ammo recharges.
/// </summary>
[ByRefEvent]
public record struct RechargeBasicEntityAmmoGetCooldownModifiersEvent(float Multiplier);
