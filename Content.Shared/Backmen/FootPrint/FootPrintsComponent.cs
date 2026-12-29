using System.Numerics;
using Content.Shared.Chemistry.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Backmen.FootPrint;

[RegisterComponent, NetworkedComponent]
public sealed partial class FootPrintsComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly), DataField("path")]
    public ResPath RsiPath = new("/Textures/Effects/footprints.rsi");

    // all of those are set as a layer
    [ViewVariables(VVAccess.ReadOnly), DataField]
    public string LeftBarePrint = "footprint-left-bare-human";

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public string RightBarePrint = "footprint-right-bare-human";

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public string ShoesPrint = "footprint-shoes";

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public string SuitPrint = "footprint-suit";

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public string[] DraggingPrint =
    [
        "dragging-1",
        "dragging-2",
        "dragging-3",
        "dragging-4",
        "dragging-5",
    ];
    // yea, those

    [ViewVariables(VVAccess.ReadOnly), DataField("protoId")]
    public EntProtoId<FootPrintComponent> StepProtoId = "Footstep";

    [ViewVariables(VVAccess.ReadWrite), DataField]
    public Vector2 OffsetPrint = new(0.1f, 0f);

    [ViewVariables(VVAccess.ReadOnly), DataField]
    public Color PrintsColor = Color.FromHex("#00000000");

    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float StepSize = 0.7f;

    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float DragSize = 0.5f;
    public bool RightStep = true;
    public Vector2 StepPos = Vector2.Zero;

    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float ColorQuantity;

    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float ColorReduceAlpha = 0.1f;

    /// <summary>
    /// How much of the footprint color alpha dries out per second.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float DryRate = 0.1f;

    /// <summary>
    /// Footsteps are not spawned below this alpha to avoid spawning invisible footprints.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    public float MinVisibleAlpha = 0.2f;

    [ViewVariables(VVAccess.ReadWrite)]
    public Solution? ReagentToTransfer;

    /// <summary>
    /// Removes the remaining footprint residue and wet reagent stock.
    /// </summary>
    public void Clear()
    {
        PrintsColor = PrintsColor.WithAlpha(0f);
        ColorQuantity = 0f;
        ReagentToTransfer = null;
    }
}
