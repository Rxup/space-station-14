using System.Numerics;
using Content.Shared.Backmen.Emoting.Interactions.Leaning;
using Content.Shared.Jittering;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Backmen.Emoting.Interactions.Leaning;

public sealed partial class WallLeanVisualsSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<JitteringComponent> _jitterQuery = default!;

    private readonly Dictionary<EntityUid, Vector2> _pendingOffset = new();
    private readonly Dictionary<EntityUid, (Vector2 Offset, Angle Rotation)> _applied = new();

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<WallLeaningComponent> ent, ref ComponentShutdown args)
    {
        var applied = _applied.GetValueOrDefault(ent.Owner);
        _applied.Remove(ent.Owner);
        var appliedOffset = applied.Offset;
        var appliedRotation = applied.Rotation;

        if (!_spriteQuery.TryComp(ent, out var sprite))
            return;

        _sprite.SetRotation((ent, sprite), sprite.Rotation - appliedRotation);
        if (_jitterQuery.HasComp(ent))
        {
            if (appliedOffset != Vector2.Zero)
                _pendingOffset[ent.Owner] = _pendingOffset.GetValueOrDefault(ent.Owner) + appliedOffset;
            return;
        }

        _sprite.SetOffset((ent, sprite), sprite.Offset - appliedOffset);
    }

    private void RestorePendingOffsets()
    {
        if (_pendingOffset.Count == 0)
            return;

        List<EntityUid>? restore = null;
        foreach (var (uid, offset) in _pendingOffset)
        {
            var deleted = TerminatingOrDeleted(uid);
            if (!deleted && _jitterQuery.HasComp(uid))
                continue;

            restore ??= new List<EntityUid>(_pendingOffset.Count);
            restore.Add(uid);

            if (deleted || offset == Vector2.Zero || !_spriteQuery.TryComp(uid, out var sprite))
                continue;

            _sprite.SetOffset((uid, sprite), sprite.Offset - offset);
        }

        if (restore == null)
            return;

        foreach (var uid in restore)
            _pendingOffset.Remove(uid);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        RestorePendingOffsets();

        var eyeRotation = _eye.CurrentEye.Rotation;
        var query = EntityQueryEnumerator<WallLeaningComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var leaning, out var sprite, out var xform))
        {
            if (_jitterQuery.HasComp(uid))
                continue;

            var target = Vector2.Zero;
            var rotation = Angle.Zero;
            if (Exists(leaning.Wall))
            {
                var delta = _transform.GetWorldPosition(leaning.Wall) - _transform.GetWorldPosition(xform);
                if (delta.LengthSquared() > 0.0001f)
                {
                    var worldOffset = delta.Normalized() * leaning.Distance;
                    target = sprite.NoRotation
                        ? eyeRotation.RotateVec(worldOffset)
                        : (-_transform.GetWorldRotation(xform)).RotateVec(worldOffset);

                    if (sprite.NoRotation && MathF.Abs(target.X) > MathF.Abs(target.Y))
                    {
                        rotation = leaning.Tilt * -MathF.Sign(target.X);
                        var feet = -Vector2.UnitY * leaning.TiltPivotHeight;
                        target += feet - rotation.RotateVec(feet);
                    }
                }
            }

            var applied = _applied.GetValueOrDefault(uid);
            if (target == applied.Offset && rotation == applied.Rotation)
                continue;

            _sprite.SetOffset((uid, sprite), sprite.Offset - applied.Offset + target);
            _sprite.SetRotation((uid, sprite), sprite.Rotation - applied.Rotation + rotation);
            _applied[uid] = (target, rotation);
        }
    }
}
