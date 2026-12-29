using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Backmen.Laundry;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SharedLaundrySystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class SharedWashingMachineComponent : Component
{
    // start-backmen: hygiene
    [DataField, Access(Other = AccessPermissions.ReadWrite)]
    public TimeSpan Duration = TimeSpan.FromSeconds(20);

    [ViewVariables, AutoNetworkedField]
    public bool IsRunning;

    [DataField]
    public bool IsBroken;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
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
