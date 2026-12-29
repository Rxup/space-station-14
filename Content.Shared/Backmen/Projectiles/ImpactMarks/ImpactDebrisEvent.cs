using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Cosmetic impact event sent to clients in PVS.
/// </summary>
[Serializable, NetSerializable]
public sealed class ImpactDebrisEvent(
    MapCoordinates coordinates,
    Vector2 direction,
    Vector2 normal,
    ImpactDebrisKind debris,
    ImpactSmokeKind smoke,
    bool spawnDebris) : EntityEventArgs
{
    public readonly MapCoordinates Coordinates = coordinates;
    public readonly Vector2 Direction = direction;
    public readonly Vector2 Normal = normal;
    public readonly ImpactDebrisKind Debris = debris;
    public readonly ImpactSmokeKind Smoke = smoke;
    public readonly bool SpawnDebris = spawnDebris;
}
