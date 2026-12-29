using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Backmen.Showers
{
    /// <summary>
    /// showers that can be enabled
    /// </summary>
    [RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
    public sealed partial class ShowerComponent : Component
    {
        /// <summary>
        /// Toggles shower.
        /// </summary>
        [DataField, AutoNetworkedField]
        public bool ToggleShower;

        [DataField("enableShowerSound")]
        public SoundSpecifier EnableShowerSound = new SoundPathSpecifier("/Audio/Ambience/Objects/shower_enable.ogg");

        public EntityUid? PlayingStream;

        [DataField("loopingSound")]
        public SoundSpecifier LoopingSound = new SoundPathSpecifier("/Audio/Ambience/Objects/shower_running.ogg");

        // start-backmen: hygiene
        [DataField]
        public TimeSpan WashInterval = TimeSpan.FromSeconds(1);

        [DataField]
        public float SkinWashFraction = 0.35f;

        [DataField]
        public float ClothingWashFraction = 0.02f;

        [DataField]
        public float ItemWashFraction = 0.06f;

        [DataField]
        public float Radius = 0.8f;

        [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
        [ViewVariables]
        public TimeSpan NextWash;
        // end-backmen: hygiene

    }


    [Serializable, NetSerializable]
    public enum ShowerVisuals : byte
    {
        ShowerVisualState,
    }

    [Serializable, NetSerializable]
    public enum ShowerVisualState : byte
    {
        Off,
        On
    }
}
