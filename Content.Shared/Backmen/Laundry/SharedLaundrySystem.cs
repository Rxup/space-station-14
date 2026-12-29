namespace Content.Shared.Backmen.Laundry;

/// <summary>
/// Shared base for systems that own washing machine state, used to scope component write access.
/// </summary>
public abstract partial class SharedLaundrySystem : EntitySystem
{
}
