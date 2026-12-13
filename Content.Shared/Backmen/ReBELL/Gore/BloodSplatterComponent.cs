using Content.Shared.Chemistry.Components;
using Robust.Shared.GameStates;

namespace Content.Shared.Backmen.ReBELL.Gore;

/// <summary>
///     Кровавые брызги на стене (ReBELL 2).
///     Сущность висит на тайле стены по образцу плакатов/флагов, поэтому никакого
///     специального рендера не нужно: цвет применяется на клиенте.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class BloodSplatterComponent : Component
{
    /// <summary>
    ///     Цвет крови жертвы (тинт спрайта).
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#8A0303");

    /// <summary>
    ///     ДНК жертвы для форензики.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? Dna;

    /// <summary>
    ///     Когда след появился — для TTL (только сервер).
    /// </summary>
    public TimeSpan SpawnedAt;

    /// <summary>
    ///     Копия крови жертвы — её забирает тряпка при уборке (только сервер).
    /// </summary>
    public Solution? Reagents;
}
