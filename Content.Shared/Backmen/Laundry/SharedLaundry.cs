using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared.Backmen.Laundry;

[RegisterComponent]
public sealed partial class SharedWashingMachineComponent : Component
{
    // start-backmen: hygiene
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(20);

    [ViewVariables]
    public bool IsRunning;

    [ViewVariables]
    public TimeSpan EndTime;

    [DataField]
    public float ResidueWash = 0.4f;

    [DataField]
    public SoundSpecifier RunningSound = new SoundPathSpecifier("/Audio/Machines/spinning.ogg",
        AudioParams.Default.WithLoop(true).WithVolume(-3f));

    [DataField]
    public SoundSpecifier DoneSound = new SoundPathSpecifier("/Audio/Machines/microwave_done_beep.ogg");

    [ViewVariables]
    public EntityUid? Stream;
    // end-backmen: hygiene
}

[Serializable, NetSerializable]
public enum WashingMachineVisualState : byte
{
    Broken,
}
