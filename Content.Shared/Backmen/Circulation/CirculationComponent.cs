using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Circulation;

/// <summary>
/// Current hemodynamic state of a body. The actual blood and reagents stay in
/// <see cref="Content.Shared.Body.Components.BloodstreamComponent"/>; this
/// component only stores values derived from that volume and the heart.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(fieldDeltas: true)]
public sealed partial class CirculationComponent : Component
{
    [AutoNetworkedField, ViewVariables]
    public float SystolicPressure = 120f;

    [AutoNetworkedField, ViewVariables]
    public float DiastolicPressure = 80f;

    [AutoNetworkedField, ViewVariables]
    public float PulseRate = 70f;

    [AutoNetworkedField, ViewVariables]
    public float CardiacOutput = 1f;

    [AutoNetworkedField, ViewVariables]
    public float Perfusion = 1f;

    /// <summary>
    /// Set once the body had a heart. It stays set after removal so the body
    /// can still be driven to circulatory arrest.
    /// </summary>
    [AutoNetworkedField, ViewVariables]
    public bool UsesHeart;

    [ViewVariables]
    public TimeSpan NextUpdate;
}
