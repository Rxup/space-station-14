using System.Numerics;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Backmen.Body.OrganRelations;
using Content.Shared.Backmen.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Backmen.Body.Systems;

/// <summary>
/// Flings a few purely visual gore projectiles from the patient when an external
/// limb or head is detached. The projectiles have no damage, collision or item
/// components and expire on their own via <c>TimedDespawn</c>.
/// </summary>
public sealed partial class BkmDetachmentGoreSystem : EntitySystem
{
    public const int SurgeryGoreCount = 3;
    public const int ViolentGoreCount = 5;

    public const string GorePrototypePrefix = "BkmDetachmentGore";

    private const float MinGoreSpeed = 1.8f;
    private const float MaxSurgeryGoreSpeed = 4.2f;
    private const float MaxViolentGoreSpeed = 5.2f;
    private const float SpawnJitter = 0.15f;

    private static readonly EntProtoId[] GorePrototypes =
    [
        "BkmDetachmentGoreMeatClump",
        "BkmDetachmentGoreMeatCutlet",
        "BkmDetachmentGoreMeatball",
        "BkmDetachmentGoreBlood0",
        "BkmDetachmentGoreBlood1",
        "BkmDetachmentGoreBlood2",
        "BkmDetachmentGoreBlood3",
        "BkmDetachmentGoreBlood4",
    ];

    [Dependency] private readonly BodySystem _body = default!;
    [Dependency] private readonly GunSystem _gun = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Subscribe on BodyComponent because a separate system already owns the
        // BkmDetachedBodyComponent subscription for this event.
        SubscribeLocalEvent<BodyComponent, BkmDetachedBodyCreatedEvent>(OnDetachedBodyCreated);
    }

    private void OnDetachedBodyCreated(Entity<BodyComponent> ent, ref BkmDetachedBodyCreatedEvent args)
    {
        if (TerminatingOrDeleted(args.Bundle) || TerminatingOrDeleted(args.SourceBody))
            return;

        // The event is also raised for chest bundles. Only an actual limb or head should bleed chunks.
        if (!ContainsDetachedLimb(args.Bundle))
            return;

        var violent = args.Context == BkmDetachContext.Violent;
        var count = violent ? ViolentGoreCount : SurgeryGoreCount;
        var maxSpeed = violent ? MaxViolentGoreSpeed : MaxSurgeryGoreSpeed;
        var origin = Transform(args.SourceBody).Coordinates;

        for (var i = 0; i < count; i++)
        {
            var coordinates = origin.Offset(_random.NextVector2(SpawnJitter));
            var gore = Spawn(_random.Pick(GorePrototypes), coordinates);
            var direction = _random.NextAngle().ToVec();
            var speed = _random.NextFloat(MinGoreSpeed, maxSpeed);

            // Reuse the real projectile launch path so the chunks get the same physics,
            // rotation and velocity handling as fired projectiles. With no weapon set,
            // OnlyCollideWhenShot keeps the visual projectiles from ever colliding.
            _gun.ShootProjectile(gore, direction, Vector2.Zero, gunUid: null, user: null, speed: speed);
        }
    }

    /// <summary>
    /// Internal organs cannot reach this event because they are not <see cref="DetachableOrganComponent"/>.
    /// Chest bundles (the chest root or groin split) are produced by the same event,
    /// so only true limbs and the head are accepted here.
    /// </summary>
    private bool ContainsDetachedLimb(EntityUid bundle)
    {
        foreach (var organ in _body.GetOrgansByCategories(bundle, SurgeryBodyPartMapping.ExternalCategories))
        {
            if (organ.Comp.Category is not { } category
                || !SurgeryBodyPartMapping.TryGetBodyPartType(category, out var partType, out _))
                continue;

            if (partType is BodyPartType.Head
                or BodyPartType.Arm
                or BodyPartType.Hand
                or BodyPartType.Leg
                or BodyPartType.Foot)
                return true;
        }

        return false;
    }
}
