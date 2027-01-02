using Content.Shared.Backmen.Disease;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Components;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.EntityEffects.Effects;

/// <summary>
/// The miasma system rotates between 1 disease at a time.
/// This gives all entities the disease the miasme system is currently on.
/// For things ingested by one person, you probably want ChemCauseRandomDisease instead.
/// </summary>
/// <inheritdoc cref="EntityEffectSystem{T, TEffect}"/>
[UsedImplicitly]
public sealed partial class ChemMiasmaPoolSourceEntityEffectSystem : EntityEffectSystem<MobStateComponent, ChemMiasmaPoolSource>
{
    [Dependency] private SharedBkRottingSystem _rotting = default!;
    [Dependency] private SharedDiseaseSystem _disease = default!;

    protected override void Effect(Entity<MobStateComponent> entity, ref EntityEffectEvent<ChemMiasmaPoolSource> args)
    {
        // Touch/ingestion use reagent quantity as scale (often != 1). Skip only partial ticks.
        if (args.Scale < 1f)
            return;

        // One active disease from gas/pool sources — do not stack every pool rotation.
        if (HasComp<DiseasedComponent>(entity))
            return;

        var disease = _rotting.RequestPoolDisease(SharedBkRottingSystem.MiasmaPool);
        if (disease is not { } diseaseId)
            return;

        _disease.TryInfectFromEnvironment(entity.Owner, diseaseId);
    }
}

[UsedImplicitly]
public sealed partial class ChemMiasmaPoolSource : EntityEffectBase<ChemMiasmaPoolSource>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("reagent-effect-guidebook-chem-miasma-pool", ("chance", Probability));
}
