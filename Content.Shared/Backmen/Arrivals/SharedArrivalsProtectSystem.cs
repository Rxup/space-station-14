using System.Numerics;
using Content.Shared._Lavaland.Procedural.Components;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared.Mobs.Components;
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

    private static readonly ProtoId<TagPrototype> ArrivalsProtectExempt = "ArrivalsProtectExempt";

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

        // Exempt structures, such as the arena altar, stay usable and breakable.
        if (_tag.HasTag(msg.Target.Value, ArrivalsProtectExempt))
            return;

        // Mobs stay repairable and otherwise tool-interactable on a protected grid.
        if (HasComp<MobStateComponent>(msg.Target.Value))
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
        // start-backmen: lavaland-build
        if (IsLavalandBuildAllowed(grid))
            return false;
        // end-backmen: lavaland-build

        if (IsGridProtected(grid))
            return true;

        var mapCoords = _transform.ToMapCoordinates(coords);
        if (mapCoords.MapId == MapId.Nullspace)
            return false;

        var grids = new List<Entity<MapGridComponent>>();
        // The box only finds overlapping grids whose fixtures are slightly inset.
        // Protection still requires a real tile under the click, so a neighbor tile stays free.
        _map.FindGridsIntersecting(mapCoords.MapId, Box2.CenteredAround(mapCoords.Position, new Vector2(0.2f, 0.2f)), ref grids);
        foreach (var other in grids)
        {
            if (!IsGridProtected(other.Owner))
                continue;

            if (_map.TryGetTileRef(other.Owner, other.Comp, mapCoords.Position, out var tile) && !tile.Tile.IsEmpty)
                return true;
        }

        return false;
    }

    // start-backmen: lavaland-build
    /// <summary>
    /// The Lavaland outpost and its mining shuttle are player-buildable even when their grids
    /// carry protection components.
    /// </summary>
    public bool IsLavalandBuildAllowed(EntityUid? grid)
    {
        if (grid == null)
            return false;

        if (HasComp<MiningShuttleComponent>(grid.Value))
            return true;

        var mapUid = Transform(grid.Value).MapUid;
        return mapUid != null &&
               TryComp<LavalandMapComponent>(mapUid.Value, out var lavaland) &&
               lavaland.Outpost == grid.Value;
    }
    // end-backmen: lavaland-build

    public bool IsGridProtected(EntityUid? grid)
    {
        return grid != null &&
               (HasComp<ArrivalsProtectGridComponent>(grid.Value) || HasComp<ProtectedGridComponent>(grid.Value));
    }

}
