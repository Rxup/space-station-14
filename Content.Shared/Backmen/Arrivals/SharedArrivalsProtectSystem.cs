using System.Numerics;
using Content.Shared.Tag;
using Content.Shared.Tiles;
using Content.Shared.Tools.Components;
using Content.Shared.Wires;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Arrivals;

public abstract partial class SharedArrivalsProtectSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> ArrivalsProtectAllowUse = "ArrivalsProtectAllowUse";

    protected EntityQuery<ArrivalsProtectGridComponent> ArrivalsProtectGridQuery;
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ToolUserAttemptUseEvent>(OnTryUse);
        SubscribeLocalEvent<ArrivalsProtectGridComponent, FlatPackUserAttemptUseEvent>(OnTryUnpack);

        // start-backmen: arrivals-protect
        SubscribeLocalEvent<ArrivalsProtectComponent, AttemptChangePanelEvent>(OnAttemptChangePanel);
        // end-backmen: arrivals-protect

        ArrivalsProtectGridQuery = GetEntityQuery<ArrivalsProtectGridComponent>();
    }

    // start-backmen: arrivals-protect
    private void OnAttemptChangePanel(Entity<ArrivalsProtectComponent> ent, ref AttemptChangePanelEvent args)
    {
        args.Cancelled = true;
    }
    // end-backmen: arrivals-protect

    private void OnTryUnpack(Entity<ArrivalsProtectGridComponent> ent, ref FlatPackUserAttemptUseEvent args)
    {
        args.Cancelled = true;
    }


    private void OnTryUse(ref ToolUserAttemptUseEvent msg)
    {
        if (msg.Target == null)
        {
            return;
        }

        // Tagged structures, such as the arena altar, stay usable on a protected grid.
        if (_tag.HasTag(msg.Target.Value, ArrivalsProtectAllowUse))
            return;

        var pos = Transform(msg.Target!.Value);
        var grid = _transform.GetGrid((msg.Target.Value, pos));

        if (grid == null)
            return;

        if (ArrivalsProtectGridQuery.HasComp(grid) || IsLocationProtected(pos.Coordinates))
        {
            msg.Cancelled = true;
        }
    }

    /// <summary>
    /// True when the coordinates are on a hard- or light-protected grid, including a protected
    /// grid overlapping the same map position.
    /// </summary>
    public bool IsLocationProtected(EntityCoordinates coords)
    {
        var grid = _transform.GetGrid(coords);
        if (IsGridProtected(grid))
            return true;

        var mapCoords = _transform.ToMapCoordinates(coords);
        if (mapCoords.MapId == MapId.Nullspace)
            return false;

        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(mapCoords.MapId, Box2.CenteredAround(mapCoords.Position, new Vector2(0.2f, 0.2f)), ref grids);
        foreach (var other in grids)
        {
            if (IsGridProtected(other.Owner))
                return true;
        }

        return false;
    }

    public bool IsGridProtected(EntityUid? grid)
    {
        return grid != null &&
               (HasComp<ArrivalsProtectGridComponent>(grid.Value) || HasComp<ProtectedGridComponent>(grid.Value));
    }

    public bool AllowsProtectedUse(EntityUid uid)
    {
        return _tag.HasTag(uid, ArrivalsProtectAllowUse);
    }
}
