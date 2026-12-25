using Robust.Shared.Configuration;

namespace Content.Shared.Backmen.CCVar;

public sealed partial class CCVars
{

    public static readonly CVarDef<bool> CanOperateOnSelf =
        // The guide's utility verb is predicted and runs on the client too.
        CVarDef.Create("surgery.can_operate_on_self", true, CVar.SERVER | CVar.REPLICATED);
}
