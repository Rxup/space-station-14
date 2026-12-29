using System.Linq;
using Content.Shared.Backmen.CCVar;
using Content.Shared.Backmen.FootPrint;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.FootPrint;

public sealed partial class PuddleFootPrintsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    private EntityQuery<AppearanceComponent> _appearanceQuery;
    private EntityQuery<PuddleComponent> _puddleQuery;
    private EntityQuery<FootPrintsComponent> _footPrintsQuery;
    private EntityQuery<FootPrintComponent> _footPrintQuery;

    private static readonly ProtoId<ReagentPrototype> WaterId = "Water";
    private static readonly FixedPoint2 MaxStock = FixedPoint2.New(1);

    private bool _footprintEnabled = false;

    public override void Initialize()
   {
       base.Initialize();
       SubscribeLocalEvent<PuddleFootPrintsComponent, EndCollideEvent>(OnStepTrigger);

       _appearanceQuery = GetEntityQuery<AppearanceComponent>();
       _puddleQuery = GetEntityQuery<PuddleComponent>();
       _footPrintsQuery = GetEntityQuery<FootPrintsComponent>();
       _footPrintQuery = GetEntityQuery<FootPrintComponent>();

       Subs.CVar(_configuration, CCVars.EnableFootPrints, value => _footprintEnabled = value, true);
   }

    private void OnStepTrigger(EntityUid uid, PuddleFootPrintsComponent comp, ref EndCollideEvent args)
    {
        if(!_footprintEnabled)
            return;

        // Footprints are just traces and must not refill the mob's footprint stock.
        if (_footPrintQuery.HasComp(uid))
            return;

        if (!_appearanceQuery.TryComp(uid, out var appearance) ||
            !_puddleQuery.TryComp(uid, out var puddle) ||
            !_footPrintsQuery.TryComp(args.OtherEntity, out var tripper))
        {
            return;
        }

        if (!_solutionContainerSystem.ResolveSolution(uid, puddle.SolutionName, ref puddle.Solution, out var solutions))
            return;

        if (solutions.Contents.Count <= 0)
            return;

        var volume = solutions.Volume;
        if (volume <= FixedPoint2.Zero)
            return;

        if (volume < comp.MinVolume)
            return;

        var totalSolutionQuantity = volume.Float();
        var waterQuantity = (from sol in solutions.Contents where sol.Reagent.Prototype == WaterId select (float) sol.Quantity).FirstOrDefault();

        if (totalSolutionQuantity <= 0f || waterQuantity / (totalSolutionQuantity / 100f) > comp.OffPercent)
            return;

        var stockVolume = tripper.ReagentToTransfer?.Volume ?? FixedPoint2.Zero;
        var stockCapacity = MaxStock - stockVolume;
        if (stockCapacity <= FixedPoint2.Zero)
            return;

        if (_appearance.TryGetData(uid, PuddleVisuals.SolutionColor, out var color, appearance) &&
            _appearance.TryGetData(uid, PuddleVisuals.CurrentVolume, out var volumeRatio, appearance))
        {
            AddColor((Color)color, (float)volumeRatio * comp.SizeRatio, tripper);
        }

        if (puddle.Solution is not { } solution)
            return;

        var extracted = _solutionContainerSystem.SplitSolution(solution,
            FixedPoint2.Min(FixedPoint2.New(1), stockCapacity));
        if (extracted.Volume <= FixedPoint2.Zero)
            return;

        tripper.ReagentToTransfer ??= new Solution();
        tripper.ReagentToTransfer.MaxVolume = MaxStock;
        tripper.ReagentToTransfer.AddSolution(extracted, _prototypeManager);
    }

    private void AddColor(Color col, float quantity, FootPrintsComponent comp)
    {
        if (comp.ColorQuantity <= 0f || comp.PrintsColor.A < comp.MinVisibleAlpha)
        {
            comp.PrintsColor = col;
            comp.ColorQuantity = quantity;
            return;
        }

        comp.PrintsColor = Color.InterpolateBetween(comp.PrintsColor, col, 0.2f);
        comp.ColorQuantity += quantity;
    }
}
