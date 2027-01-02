using Content.Shared.Backmen.Disease;
using Content.Server.Temperature.Systems;
using Content.Shared.Temperature.Components;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Disease.Effects;

/// <summary>
/// Raises or lowers a mob's temperature. Used by viral fever and chills.
/// </summary>
[UsedImplicitly]
public sealed partial class DiseaseTemperatureChange : DiseaseEffect
{
    [DataField("delta", required: true)]
    public float Delta;

    public override object GenerateEvent(Entity<DiseaseCarrierComponent> ent, ProtoId<DiseasePrototype> disease)
    {
        return new DiseaseEffectArgs<DiseaseTemperatureChange>(ent, disease, this);
    }
}

public sealed partial class DiseaseEffectSystem
{
    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery = default!;
    [Dependency] private TemperatureSystem _temperatureSystem = default!;

    private void DiseaseTemperatureChange(
        Entity<DiseaseCarrierComponent> ent,
        ref DiseaseEffectArgs<DiseaseTemperatureChange> args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!_temperatureQuery.TryComp(args.DiseasedEntity, out var temperature))
            return;

        _temperatureSystem.ForceChangeTemperature(
            args.DiseasedEntity,
            temperature.CurrentTemperature + args.DiseaseEffect.Delta,
            temperature);
    }
}
