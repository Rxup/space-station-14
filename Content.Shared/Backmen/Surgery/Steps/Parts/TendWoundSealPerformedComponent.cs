using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.Surgery.Steps.Parts;

/// <summary>
///     Records that Tend Wounds actually performed its sealing step on a fully
///     retracted field, where that step deliberately preserves IncisionOpen.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class TendWoundSealPerformedComponent : Component;
