using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Backmen.Emoting;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Movement.Events;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Backmen.Emoting.Interactions.Leaning;

public sealed partial class WallLeanSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private RotateToFaceSystem _rotateToFace = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private EntityQuery<WallLeaningComponent> _wallLeaningQuery = default!;
    [Dependency] private EntityQuery<BuckleComponent> _buckleQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private const float MaxLeanDistance = 1.3f;
    private const float MaxLeanReach = 2.2f;
    private const float WallHugDistance = 0.12f;

    private static readonly SpriteSpecifier LeanIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Interface/Emotes/emote_menu.rsi"), "lean");

    [SubscribeLocalEvent]
    private void OnGetInteractions(ref GetEmoteInteractionsEvent args)
    {
        var user = args.User;
        var wall = args.Target;
        if (user == wall || !_tag.HasTag(wall, WallTag))
            return;

        if (_wallLeaningQuery.TryComp(user, out var leaning) && leaning.Wall == wall)
        {
            args.Interactions.Add(new EmoteInteraction
            {
                Id = "lean-stop",
                Name = Loc.GetString("wall-lean-stop"),
                Icon = LeanIcon,
                Priority = 5,
                Act = () => StopLeaning(user),
            });
            return;
        }

        if (!args.CanInteract || !CanLean(user, wall, out _, out _))
            return;

        args.Interactions.Add(new EmoteInteraction
        {
            Id = "lean",
            Name = Loc.GetString("wall-lean"),
            Icon = LeanIcon,
            Priority = 5,
            Act = () => TryLean(user, wall),
        });
    }

    private bool CanLeanBase(Entity<TransformComponent?> user, Entity<TransformComponent?> wall, out TransformComponent userXform, out TransformComponent wallXform)
    {
        userXform = Transform(user.Owner);
        wallXform = Transform(wall.Owner);
        return wallXform.Anchored
               && userXform.GridUid != null
               && userXform.GridUid == wallXform.GridUid
               && userXform.ParentUid == userXform.GridUid
               && !_standing.IsDown(user.Owner)
               && !(_buckleQuery.TryComp(user.Owner, out var buckle) && buckle.Buckled);
    }

    public bool CanLean(Entity<TransformComponent?> user, Entity<TransformComponent?> wall, out EntityCoordinates spot, out Vector2 worldDir)
    {
        spot = default;
        worldDir = Vector2.Zero;
        if (!CanLeanBase(user, wall, out var userXform, out var wallXform)
            || wallXform.GridUid is not { } gridUid
            || !_gridQuery.TryComp(gridUid, out var grid))
            return false;

        var fromWall = userXform.LocalPosition - wallXform.LocalPosition;
        if (fromWall.IsLongerThan(MaxLeanReach))
            return false;

        var cardinal = Vector2i.Zero;
        if (MathF.Abs(fromWall.X) >= MathF.Abs(fromWall.Y))
        {
            if (fromWall.X > 0f)
                cardinal = Vector2i.Right;
            else if (fromWall.X < 0f)
                cardinal = Vector2i.Left;
        }
        else if (fromWall.Y > 0f)
        {
            cardinal = Vector2i.Up;
        }
        else if (fromWall.Y < 0f)
        {
            cardinal = Vector2i.Down;
        }

        if (cardinal == Vector2i.Zero)
            return false;

        var spotTile = _map.TileIndicesFor(gridUid, grid, wallXform.Coordinates) + cardinal;
        if (!_map.TryGetTileRef(gridUid, grid, spotTile, out var tileRef)
            || tileRef.Tile.IsEmpty
            || _turf.IsTileBlocked(gridUid, spotTile, CollisionGroup.MobMask, grid))
            return false;

        var towardWall = -(Vector2) cardinal;
        spot = _map.GridTileToLocal(gridUid, grid, spotTile).Offset(towardWall * WallHugDistance);
        if (!_interaction.InRangeUnobstructed(user.Owner, spot, MaxLeanReach, CollisionGroup.MobMask))
            return false;

        worldDir = _transform.GetWorldRotation(gridUid).RotateVec(towardWall);
        return true;
    }

    private bool IsStillLeaning(EntityUid user, EntityUid wall)
    {
        return CanLeanBase(user, wall, out var userXform, out var wallXform)
               && !(wallXform.LocalPosition - userXform.LocalPosition).IsLongerThan(MaxLeanDistance);
    }

    public bool TryLean(Entity<TransformComponent?> user, Entity<TransformComponent?> wall)
    {
        if (!CanLean(user, wall, out var spot, out var worldDir) || !_actionBlocker.CanMove(user.Owner))
            return false;

        if (!Transform(user.Owner).Coordinates.TryDistance(EntityManager, spot, out var distance) || distance > 0.02f)
            _transform.SetCoordinates(user.Owner, spot);

        var leaning = EnsureComp<WallLeaningComponent>(user.Owner);
        leaning.Wall = wall.Owner;
        Dirty(user.Owner, leaning);

        _rotateToFace.TryFaceAngle(user.Owner, Angle.FromWorldVec(-worldDir));

        if (_net.IsServer)
        {
            _chat.TrySendInGameICMessage(user.Owner,
                Loc.GetString("wall-lean-emote", ("wall", Identity.Entity(wall.Owner, EntityManager))),
                InGameICChatType.Emote,
                ChatTransmitRange.Normal,
                ignoreActionBlocker: true);
        }

        return true;
    }

    public void StopLeaning(Entity<WallLeaningComponent?> user)
    {
        RemComp<WallLeaningComponent>(user.Owner);
    }

    [SubscribeLocalEvent]
    private void OnMoveInput(Entity<WallLeaningComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement)
            StopLeaning(ent.AsNullable());
    }

    [SubscribeLocalEvent]
    private void OnDowned(Entity<WallLeaningComponent> ent, ref DownedEvent args)
    {
        StopLeaning(ent.AsNullable());
    }

    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<WallLeaningComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            StopLeaning(ent.AsNullable());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<WallLeaningComponent>();
        while (query.MoveNext(out var uid, out var leaning))
        {
            if (TerminatingOrDeleted(leaning.Wall) || !IsStillLeaning(uid, leaning.Wall))
                RemCompDeferred<WallLeaningComponent>(uid);
        }
    }
}
