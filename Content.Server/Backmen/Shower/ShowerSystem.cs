using Content.Server.Backmen.Hygiene;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Backmen.Hygiene;
using Content.Shared.Backmen.Showers;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Maps;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Backmen.Shower;

public sealed partial class ShowerSystem : SharedShowerSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private StainSystem _stains = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;

    private static readonly ProtoId<ReagentPrototype> WaterId = "Water";
    private static readonly FixedPoint2 WaterPerWash = FixedPoint2.New(0.5f);
    private static readonly FixedPoint2 MaxPuddle = FixedPoint2.New(10f);
    private readonly HashSet<EntityUid> _nearby = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ShowerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var shower, out var xform))
        {
            if (!shower.ToggleShower || now < shower.NextWash)
                continue;

            shower.NextWash = now + shower.WashInterval;
            Wash((uid, shower), xform);
            WetFloor(xform);
        }
    }

    private void Wash(Entity<ShowerComponent> ent, TransformComponent xform)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.Radius, _nearby, LookupFlags.Dynamic | LookupFlags.Sundries);
        foreach (var uid in _nearby)
        {
            if (_container.IsEntityOrParentInContainer(uid))
                continue;

            _stains.WashEntity(uid, ent.Comp.SkinWashFraction, ent.Comp.ClothingWashFraction, ent.Comp.ItemWashFraction);
        }
    }

    private void WetFloor(TransformComponent xform)
    {
        if (!_turf.TryGetTileRef(xform.Coordinates, out var tile))
            return;

        if (_puddle.TryGetPuddle(tile.Value, out var puddleUid)
            && _puddleQuery.TryComp(puddleUid, out var puddle)
            && _solutionContainer.ResolveSolution(puddleUid, puddle.SolutionName, ref puddle.Solution, out var solution)
            && solution.Volume >= MaxPuddle)
            return;

        _puddle.TrySpillAt(tile.Value, new Solution(WaterId, WaterPerWash), out _, false, false);
    }
}
