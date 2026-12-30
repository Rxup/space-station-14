using Robust.Shared.Prototypes;

namespace Content.Shared.Random;

/// <summary>
/// Linter-friendly version of weightedRandom for Entity prototypes.
/// </summary>
[Prototype]
public sealed partial class WeightedRandomEntityPrototype : IWeightedRandomPrototype<EntityPrototype>
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField("weights")]
    // WeightedRandomPrototype works off a generic ProtoId, so EntProtoId cannot be used here.
    public Dictionary<ProtoId<EntityPrototype>, float> Weights { get; private set; } = new();
}
