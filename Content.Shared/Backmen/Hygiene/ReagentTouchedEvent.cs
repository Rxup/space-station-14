using Content.Shared.Chemistry.Components;

namespace Content.Shared.Backmen.Hygiene;

[ByRefEvent]
public readonly record struct ReagentTouchedEvent(EntityUid Target, Solution Solution);
