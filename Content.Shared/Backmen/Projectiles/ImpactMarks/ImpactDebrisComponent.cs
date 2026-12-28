namespace Content.Shared.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Marks a structure as suitable for impact debris effects.
/// </summary>
[RegisterComponent]
public sealed partial class ImpactDebrisComponent : Component
{
    [DataField]
    public ImpactDebrisKind Debris = ImpactDebrisKind.Sparks;

    [DataField]
    public ImpactSmokeKind Smoke = ImpactSmokeKind.Metal;
}

public enum ImpactDebrisKind : byte
{
    None,
    Sparks,
    Rock,
    Wood,
    Glass,
    Snow,
}

public enum ImpactSmokeKind : byte
{
    None,
    Metal,
    Rock,
    Wood,
    Snow,
}
