using Content.Server.StationEvents.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.StationEvents.Components;

/// <summary>
/// This event spawns a bluespace goat
/// somewhere around the station. Beee.
/// </summary>
[RegisterComponent, Access(typeof(BluespaceGoatRule))]
public sealed partial class BluespaceGoatRuleComponent : Component
{
    [DataField("bsgoatSpawnerPrototype")]
    public EntProtoId BsgoatSpawnerPrototype = "SpawnMobBluespaceGoat";

    [DataField("artifactFlashPrototype")]
    public EntProtoId ArtifactFlashPrototype = "EffectFlashBluespace";

    [DataField("possibleSightings")]
    public List<string> PossibleSighting = new()
    {
        "bluespace-artifact-sighting-1",
        "bluespace-artifact-sighting-2",
        "bluespace-artifact-sighting-3",
        "bluespace-artifact-sighting-4",
        "bluespace-artifact-sighting-5",
        "bluespace-artifact-sighting-6",
        "bluespace-artifact-sighting-7"
    };
}
