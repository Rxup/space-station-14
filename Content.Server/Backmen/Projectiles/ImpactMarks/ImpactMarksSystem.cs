using System.Numerics;
using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Adds bullet holes, dents and material debris to structures when they are hit.
/// </summary>
public sealed partial class ImpactMarksSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<DamageGroupPrototype> BruteGroup = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> BurnGroup = "Burn";

    private const float PixelSize = 1f / 32f;

    private EntityQuery<BulletHolesComponent> _holesQuery;
    private EntityQuery<ImpactDebrisComponent> _debrisQuery;
    private EntityQuery<MeleeWeaponComponent> _meleeQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        base.Initialize();

        _holesQuery = GetEntityQuery<BulletHolesComponent>();
        _debrisQuery = GetEntityQuery<ImpactDebrisComponent>();
        _meleeQuery = GetEntityQuery<MeleeWeaponComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        SubscribeLocalEvent<ProjectileComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<HitscanBasicRaycastComponent, HitscanRaycastFiredEvent>(OnHitscanHit);
        SubscribeLocalEvent<BulletHolesComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<BulletHolesComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnProjectileHit(Entity<ProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        if (!_holesQuery.HasComp(args.Target) && !_debrisQuery.HasComp(args.Target))
            return;

        if (!_physicsQuery.TryComp(ent, out var physics) || physics.LinearVelocity.LengthSquared() < 0.0001f)
            return;

        var position = _transform.GetMapCoordinates(ent);
        TryMark(args.Target, position, physics.LinearVelocity, args.Damage);
    }

    private void OnHitscanHit(Entity<HitscanBasicRaycastComponent> ent, ref HitscanRaycastFiredEvent args)
    {
        if (args.Data.HitEntity is not { } target)
            return;

        if (!_holesQuery.HasComp(target) && !_debrisQuery.HasComp(target))
            return;

        if (!TryComp<HitscanBasicDamageComponent>(ent, out var damage))
            return;

        TryMark(target, args.Data.HitPosition, args.Data.ShotDirection, damage.Damage);
    }

    private void OnAttacked(Entity<BulletHolesComponent> ent, ref AttackedEvent args)
    {
        if (!_meleeQuery.TryComp(args.Used, out var melee))
            return;

        var brute = GetGroupDamage(_melee.GetDamage(args.Used, args.User, melee), BruteGroup);
        if (brute < ent.Comp.DentMinDamage)
            return;

        var (wallPos, wallRot) = _transform.GetWorldPositionRotation(ent);
        var toWall = wallPos - _transform.GetWorldPosition(args.User);
        if (toWall.LengthSquared() < 0.0001f)
            return;

        var localDir = (-wallRot).RotateVec(toWall.Normalized());
        var entry = GetRayEntryPoint(ent, -localDir, localDir, out _);
        var lateral = new Vector2(-localDir.Y, localDir.X) * _random.NextFloat(-0.5f, 0.5f);
        var offset = entry + lateral + localDir * _random.NextFloat(0f, ent.Comp.MaxDepth);

        AddHole(ent, offset, ent.Comp.DentMaxOffset, BulletHoleType.Dent, (byte) _random.Next(ent.Comp.DentVariants));
    }

    private void OnDamageChanged(Entity<BulletHolesComponent> ent, ref DamageChangedEvent args)
    {
        if (_damageable.GetTotalDamage((ent.Owner, args.Damageable)) > FixedPoint2.Zero || ent.Comp.Holes.Count == 0)
            return;

        ent.Comp.Holes.Clear();
        ent.Comp.NextIndex = 0;
        Dirty(ent);
    }

    private void TryMark(EntityUid target, MapCoordinates position, Vector2 direction, DamageSpecifier damage)
    {
        if (direction.LengthSquared() < 0.0001f)
            return;

        var brute = GetGroupDamage(damage, BruteGroup);
        var burn = GetGroupDamage(damage, BurnGroup);
        if (brute <= FixedPoint2.Zero && burn <= FixedPoint2.Zero)
            return;

        var type = brute > FixedPoint2.Zero ? BulletHoleType.Bullet : BulletHoleType.Scorch;
        var (wallPos, wallRot) = _transform.GetWorldPositionRotation(target);
        var localDir = (-wallRot).RotateVec(direction.Normalized());
        var localPoint = (-wallRot).RotateVec(position.Position - wallPos);
        var entry = GetContactPoint(target, localPoint, localDir, out var normal);

        if (_holesQuery.TryComp(target, out var holes) &&
            (type == BulletHoleType.Bullet ? brute : burn) >= holes.MinDamage)
        {
            var offset = entry + localDir * _random.NextFloat(0f, holes.MaxDepth);
            AddHole((target, holes), offset, holes.MaxOffset, type, 0);
        }

        if (!_debrisQuery.TryComp(target, out var debrisComp))
            return;

        var coords = new MapCoordinates(wallPos + wallRot.RotateVec(entry), position.MapId);
        var ev = new ImpactDebrisEvent(
            coords,
            direction.Normalized(),
            wallRot.RotateVec(normal),
            debrisComp.Debris,
            debrisComp.Smoke,
            type == BulletHoleType.Bullet);
        RaiseNetworkEvent(ev, Filter.Pvs(coords));
    }

    private Vector2 GetContactPoint(EntityUid target, Vector2 localPoint, Vector2 localDir, out Vector2 normal)
    {
        var bestDistance = float.PositiveInfinity;
        var found = false;
        var bestBox = default(Box2);

        if (TryComp<FixturesComponent>(target, out var fixtures))
        {
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard)
                    continue;

                var box = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
                var distance = (localPoint - Vector2.Clamp(localPoint, box.BottomLeft, box.TopRight)).LengthSquared();
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                bestBox = box;
                found = true;
            }
        }

        if (!found)
        {
            var entry = GetEntryPoint(localPoint, localDir);
            normal = NormalFromPoint(entry, localDir);
            return entry;
        }

        var contact = Vector2.Clamp(localPoint, bestBox.BottomLeft, bestBox.TopRight);
        var left = MathF.Abs(localPoint.X - bestBox.Left);
        var right = MathF.Abs(localPoint.X - bestBox.Right);
        var bottom = MathF.Abs(localPoint.Y - bestBox.Bottom);
        var top = MathF.Abs(localPoint.Y - bestBox.Top);

        if (left <= right && left <= bottom && left <= top)
            normal = new Vector2(-1f, 0f);
        else if (right <= bottom && right <= top)
            normal = new Vector2(1f, 0f);
        else if (bottom <= top)
            normal = new Vector2(0f, -1f);
        else
            normal = new Vector2(0f, 1f);

        return contact;
    }

    private Vector2 GetRayEntryPoint(EntityUid target, Vector2 local, Vector2 localDir, out Vector2 normal)
    {
        var bestT = float.PositiveInfinity;
        var found = false;
        var bestNormal = Vector2.Zero;

        if (TryComp<FixturesComponent>(target, out var fixtures))
        {
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard)
                    continue;

                var box = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
                if (!TryRayAabb(local, localDir, box, out var t, out var hitNormal) || t >= bestT)
                    continue;

                bestT = t;
                bestNormal = hitNormal;
                found = true;
            }
        }

        if (found)
        {
            normal = bestNormal;
            return local + localDir * bestT;
        }

        var entry = GetEntryPoint(local, localDir);
        normal = NormalFromPoint(entry, localDir);
        return entry;
    }

    private static bool TryRayAabb(Vector2 origin, Vector2 dir, Box2 box, out float tMin, out Vector2 normal)
    {
        tMin = float.NegativeInfinity;
        var tMax = float.PositiveInfinity;
        normal = Vector2.Zero;

        for (var axis = 0; axis < 2; axis++)
        {
            var p = axis == 0 ? origin.X : origin.Y;
            var d = axis == 0 ? dir.X : dir.Y;
            var min = axis == 0 ? box.Left : box.Bottom;
            var max = axis == 0 ? box.Right : box.Top;

            if (MathF.Abs(d) < 0.0001f)
            {
                if (p < min || p > max)
                    return false;
                continue;
            }

            var t1 = (min - p) / d;
            var t2 = (max - p) / d;
            var near = MathF.Min(t1, t2);
            var far = MathF.Max(t1, t2);
            if (near > tMin)
            {
                tMin = near;
                normal = axis == 0
                    ? new Vector2(d > 0f ? -1f : 1f, 0f)
                    : new Vector2(0f, d > 0f ? -1f : 1f);
            }

            tMax = MathF.Min(tMax, far);
            if (tMin > tMax)
                return false;
        }

        return tMin >= 0f && !float.IsInfinity(tMin);
    }

    private static Vector2 NormalFromPoint(Vector2 entry, Vector2 fallbackDir)
    {
        if (MathF.Abs(entry.X) >= MathF.Abs(entry.Y) && MathF.Abs(entry.X) > 0f)
            return new Vector2(MathF.Sign(entry.X), 0f);
        if (MathF.Abs(entry.Y) > 0f)
            return new Vector2(0f, MathF.Sign(entry.Y));
        return -fallbackDir;
    }

    private static Vector2 GetEntryPoint(Vector2 local, Vector2 dir)
    {
        var tMin = float.NegativeInfinity;
        var tMax = float.PositiveInfinity;
        for (var axis = 0; axis < 2; axis++)
        {
            var p = axis == 0 ? local.X : local.Y;
            var d = axis == 0 ? dir.X : dir.Y;
            if (MathF.Abs(d) < 0.0001f)
            {
                if (MathF.Abs(p) > 0.5f)
                    return Vector2.Clamp(local, new Vector2(-0.5f), new Vector2(0.5f));
                continue;
            }

            var t1 = (-0.5f - p) / d;
            var t2 = (0.5f - p) / d;
            tMin = MathF.Max(tMin, MathF.Min(t1, t2));
            tMax = MathF.Min(tMax, MathF.Max(t1, t2));
        }

        if (tMin > tMax || float.IsInfinity(tMin))
            return Vector2.Clamp(local, new Vector2(-0.5f), new Vector2(0.5f));

        return local + dir * tMin;
    }

    private void AddHole(Entity<BulletHolesComponent> ent, Vector2 offset, float maxOffset, BulletHoleType type, byte variant)
    {
        if (ent.Comp.MaxHoles <= 0)
            return;

        offset = Vector2.Clamp(offset, new Vector2(-maxOffset), new Vector2(maxOffset));
        offset = new Vector2(
            MathF.Round(offset.X / PixelSize) * PixelSize,
            MathF.Round(offset.Y / PixelSize) * PixelSize);

        var hole = new BulletHole
        {
            Offset = offset,
            Rotation = type == BulletHoleType.Dent ? Angle.FromDegrees(90 * _random.Next(4)) : _random.NextAngle(),
            Type = type,
            Variant = variant,
        };

        var holes = ent.Comp.Holes;
        if (holes.Count < ent.Comp.MaxHoles)
        {
            holes.Add(hole);
        }
        else
        {
            if (holes.Count > ent.Comp.MaxHoles)
                holes.RemoveRange(ent.Comp.MaxHoles, holes.Count - ent.Comp.MaxHoles);

            holes[ent.Comp.NextIndex % ent.Comp.MaxHoles] = hole;
        }

        ent.Comp.NextIndex = (ent.Comp.NextIndex + 1) % ent.Comp.MaxHoles;
        Dirty(ent);
    }

    private FixedPoint2 GetGroupDamage(DamageSpecifier damage, ProtoId<DamageGroupPrototype> group)
    {
        if (!_proto.Resolve(group, out var proto) || !damage.TryGetDamageInGroup(proto, out var total))
            return FixedPoint2.Zero;

        return total;
    }
}
