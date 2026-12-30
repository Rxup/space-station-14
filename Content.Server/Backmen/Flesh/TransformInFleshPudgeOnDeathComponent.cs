using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.Backmen.Flesh;

[RegisterComponent]
public sealed partial class TransformInFleshPudgeOnDeathComponent : Component
{

    [ViewVariables(VVAccess.ReadWrite),
     DataField("fleshPudgeId")]
    public EntProtoId FleshPudgeId = "MobFleshPudge";

    [DataField("transformSound")]
    public SoundSpecifier TransformSound = new SoundCollectionSpecifier("gib");

}
