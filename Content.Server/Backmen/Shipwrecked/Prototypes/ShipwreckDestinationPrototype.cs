using Content.Shared.Atmos;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Markers;
using Content.Shared.Procedural;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Shipwrecked.Prototypes;

[Prototype]
public sealed partial class ShipwreckDestinationPrototype : IPrototype
{
    [ViewVariables]
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ViewVariables]
    [DataField("biome", required: true)]
    public ProtoId<BiomeTemplatePrototype> BiomePrototype { get; private set; } = default!;

    [ViewVariables]
    [DataField("lightColor")]
    public Color? LightColor { get; private set; } = null; //= MapLightComponent.DefaultColor;

    [ViewVariables]
    [DataField("structureDistance")]
    public int StructureDistance { get; private set; } = 80;

    [ViewVariables]
    [DataField("structures")]
    public Dictionary<ProtoId<DungeonConfigPrototype>, int> Structures { get; private set; } = new();

    [ViewVariables]
    [DataField("factions")]
    public List<ProtoId<ShipwreckFactionPrototype>> Factions { get; private set; } = new();

    [ViewVariables]
    [DataField("gravity")]
    public bool Gravity { get; private set; } = true;

    [ViewVariables]
    [DataField("atmosphere")]
    public GasMixture? Atmosphere { get; private set; } = null;

    [ViewVariables]
    [DataField("markerLayers")]
    public List<ProtoId<BiomeMarkerLayerPrototype>> MarkerLayers { get; private set; } = new();

    [DataField("components")]
    [AlwaysPushInheritance]
    public ComponentRegistry Components { get; private set; } = new();
}
