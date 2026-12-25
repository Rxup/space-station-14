namespace Content.Shared.Backmen.Body.Components;

/// <summary>
/// Marker for a body that has lost all of its ears. Chat delivered by hearing
/// (local speech, whispers and radio) is filtered out for this entity.
/// </summary>
[RegisterComponent]
public sealed partial class DeafComponent : Component;
