using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Backmen.Harpy;

[RegisterComponent, NetworkedComponent]
public sealed partial class HarpySingerComponent : Component
{
    [DataField("midiActionId", serverOnly: true)]
    public EntProtoId? MidiActionId = "ActionHarpyPlayMidi";

    [DataField("midiAction", serverOnly: true)] // server only, as it uses a server-BUI event !type
    public EntityUid? MidiAction;
}
