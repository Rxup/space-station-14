namespace Content.Client.ReBELL.Reflection;

/// <summary>
///     Маркер клиентской копии игрока, отображаемой на стекле окна.
///     Сущность живёт только на клиенте и не участвует в геймплее.
/// </summary>
[RegisterComponent]
public sealed partial class WindowReflectionComponent : Component
{
}
