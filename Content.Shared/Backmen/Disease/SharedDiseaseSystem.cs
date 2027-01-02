using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Disease;

public abstract class SharedDiseaseSystem : EntitySystem
{
    public virtual void TryAddDisease(EntityUid host, DiseasePrototype addedDisease, DiseaseCarrierComponent? target = null)
    {
        // server-only handling
    }

    public virtual void TryAddDisease(EntityUid host,
        ProtoId<DiseasePrototype> addedDisease,
        DiseaseCarrierComponent? target = null)
    {
        // server-only handling
    }

    /// <summary>
    /// Environmental pool infection. Server implementation enforces the
    /// per-round budget and cooldown for natural index cases.
    /// </summary>
    public virtual bool TryInfectFromEnvironment(EntityUid host,
        ProtoId<DiseasePrototype> disease,
        float chance = 1f)
    {
        return false;
    }
}
