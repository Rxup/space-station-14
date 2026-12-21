using Content.Server.Construction;
using Content.Shared.Backmen.Surgery.Graph;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Surgery.Graph;

public sealed partial class SurgeryGuideTargetSystem : SharedSurgeryGuideTargetSystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    protected override void OnStartSurgery(Entity<SurgeryGuideTargetComponent> ent, ref SurgeryGuideStartSurgeryMessage args)
    {
        if (!CanUseGuide(args.Actor, ent.Owner) || !IsLyingDown(ent.Owner))
            return;

        base.OnStartSurgery(ent, ref args);
        var currentGraph = _construction.GetCurrentGraph(ent);
        if (!_prototype.Resolve(args.Prototype, out var construction)
            || construction.Category != ent.Comp.Category
            || currentGraph is null
            || currentGraph.ID != construction.Graph.Id)
            return;

        _construction.SetPathfindingTarget(ent, construction.TargetNode);
    }

    protected override void OnStartCleanup(Entity<SurgeryGuideTargetComponent> ent, ref SurgeryGuideStartCleanupMessage args)
    {
        base.OnStartCleanup(ent, ref args);
        _construction.SetPathfindingTarget(ent, "Base");
    }
}
