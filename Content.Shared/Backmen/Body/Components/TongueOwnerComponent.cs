namespace Content.Shared.Backmen.Body.Components;

/// <summary>
/// Marks a body whose tongue organ has been present at least once, so losing the
/// tongue can apply a lasting tongue-mute without affecting species that never
/// had a tongue in the first place.
/// </summary>
[RegisterComponent]
public sealed partial class TongueOwnerComponent : Component;
