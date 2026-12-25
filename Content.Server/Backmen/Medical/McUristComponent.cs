namespace Content.Server.Backmen.Medical;

/// <summary>
/// Marks a human as McUrist: on initial body spawn it receives random, capped
/// organ and limb injuries once, then this marker is removed.
/// </summary>
[RegisterComponent]
public sealed partial class McUristComponent : Component;
