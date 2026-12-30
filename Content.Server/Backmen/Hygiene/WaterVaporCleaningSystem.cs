using Content.Shared.Atmos;
using Content.Shared.Mobs.Components;

namespace Content.Server.Backmen.Hygiene;

/// <summary>
/// Cleans mobs exposed to water vapor at the same rate as a running shower.
/// </summary>
public sealed partial class WaterVaporCleaningSystem : EntitySystem
{
    [Dependency] private StainSystem _stains = default!;

    private const float MinWaterVaporMoles = 1f; // About 1% of a standard tile's air.
    private const float SkinWashFraction = 0.35f;
    private const float ClothingWashFraction = 0.02f;
    private const float ItemWashFraction = 0.06f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateComponent, AtmosExposedUpdateEvent>(OnAtmosExposed);
    }

    private void OnAtmosExposed(EntityUid uid, MobStateComponent component, ref AtmosExposedUpdateEvent args)
    {
        if (args.GasMixture.GetMoles(Gas.WaterVapor) < MinWaterVaporMoles)
            return;

        _stains.WashEntity(uid, SkinWashFraction, ClothingWashFraction, ItemWashFraction);
    }
}
