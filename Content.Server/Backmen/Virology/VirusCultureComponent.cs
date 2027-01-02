namespace Content.Server.Backmen.Virology;

/// <summary>
/// Tracks the mutation cooldown for a container holding a virus sample.
/// </summary>
[RegisterComponent]
public sealed partial class VirusCultureComponent : Component
{
    public TimeSpan NextMutation;
}
