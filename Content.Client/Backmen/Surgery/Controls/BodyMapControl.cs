#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared.Backmen.Surgery.Wounds;
using Content.Shared.Body.Part;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Surgery.Controls;

public readonly record struct BodyMapEntry(
    NetEntity Entity,
    BodyPartType PartType,
    BodyPartSymmetry Symmetry,
    string Label,
    string? Category = null,
    WoundableSeverity? Severity = null);

/// <summary>
///     ReBELL 2: интерактивная схема тела для хирургии и анализатора.
///     Рисует анатомический силуэт и подсвечивает контур выбранной/наведённой части тела
///     вместо отдельных круглых узлов. Для арахн использует паучий силуэт и его сегменты.
/// </summary>
public sealed partial class BodyMapControl : Control
{
    [Dependency] private IResourceCache _cache = default!;

    private readonly Texture _humanTexture;
    private readonly Texture _arachneTexture;
    private readonly List<Node> _nodes = new();
    private readonly List<Vector2> _fillBuffer = new();
    private readonly List<Vector2> _outlineBuffer = new();

    private NetEntity? _selected;
    private Node? _hovered;
    private bool _arachne;
    private float _time;

    public event Action<NetEntity>? NodePressed;

    public BodyMapControl()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Stop;
        _humanTexture = _cache.GetTexture("/Textures/_Backmen/ReBELL/UI/human_body.png");
        _arachneTexture = _cache.GetTexture("/Textures/_Backmen/ReBELL/UI/arachne_body.png");
    }

    public void SetEntries(IEnumerable<BodyMapEntry> entries, NetEntity? selected)
    {
        _nodes.Clear();

        var list = new List<BodyMapEntry>(entries);
        _arachne = false;

        var groups = new Dictionary<(BodyPartType, BodyPartSymmetry, string?), int>();
        var indices = new Dictionary<(BodyPartType, BodyPartSymmetry, string?), int>();

        foreach (var entry in list)
        {
            if (entry.Category is { } category
                && (category.StartsWith("Arachne", StringComparison.Ordinal)
                    || category.StartsWith("SpiderLeg", StringComparison.Ordinal)))
            {
                _arachne = true;
                break;
            }
        }

        foreach (var entry in list)
        {
            var key = (entry.PartType, entry.Symmetry, entry.Category);
            groups.TryGetValue(key, out var count);
            groups[key] = count + 1;
        }

        foreach (var entry in list)
        {
            var key = (entry.PartType, entry.Symmetry, entry.Category);
            indices.TryGetValue(key, out var index);
            indices[key] = index + 1;

            _nodes.Add(new Node(entry, index, groups[key]));
        }

        _selected = selected;
        _hovered = null;
    }

    public void SetSelected(NetEntity? selected)
    {
        _selected = selected;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _time += args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelWidth;
        var height = (float) PixelHeight;
        if (width <= 0f || height <= 0f)
            return;

        var texture = _arachne ? _arachneTexture : _humanTexture;
        var map = GetMapRect(texture, width, height);

        handle.DrawTextureRect(texture, map, Color.White);

        // лёгкие сканлайны поверх силуэта
        for (var y = map.Top; y < map.Bottom; y += 4f)
        {
            handle.DrawRect(new UIBox2(new Vector2(map.Left, y), new Vector2(map.Right, y + 1f)),
                new Color(1f, 1f, 1f, 0.028f));
        }

        if (_nodes.Count == 0)
            return;

        Node? selectedNode = null;
        Node? hoveredNode = null;

        foreach (var node in _nodes)
        {
            if (_selected.HasValue && _selected.Value == node.Entry.Entity)
            {
                selectedNode = node;
                continue;
            }

            if (_hovered == node)
            {
                hoveredNode = node;
                continue;
            }

            DrawRegion(handle, node, map, RegionState.Normal);
        }

        if (hoveredNode != null)
            DrawRegion(handle, hoveredNode, map, RegionState.Hovered);

        if (selectedNode != null)
            DrawRegion(handle, selectedNode, map, RegionState.Selected);
    }

    private void DrawRegion(DrawingHandleScreen handle, Node node, UIBox2 map, RegionState state)
    {
        var points = GetRegionPoints(node, map);
        var (fill, outline, _) = GetSeverityColors(node.Entry.Severity);

        switch (state)
        {
            case RegionState.Normal:
                // A thin outline is easy to miss on the dark silhouette: fill damaged
                // regions so the scanner clearly marks them before hover/selection.
                if (node.Entry.Severity is { } severity && severity != WoundableSeverity.Healthy)
                {
                    var fillAlpha = severity switch
                    {
                        WoundableSeverity.Minor => 0.5f,
                        WoundableSeverity.Moderate => 0.58f,
                        WoundableSeverity.Severe or WoundableSeverity.Critical => 0.68f,
                        WoundableSeverity.Loss => 0.55f,
                        _ => 0.3f,
                    };
                    DrawFilledPolygon(handle, points, fill.WithAlpha(fillAlpha));
                    DrawPolygonOutline(handle, points, outline.WithAlpha(0.95f), 1.5f);
                }
                else
                {
                    DrawPolygonOutline(handle, points, outline.WithAlpha(0.4f), 1f);
                }
                break;

            case RegionState.Hovered:
                DrawFilledPolygon(handle, points, fill.WithAlpha(0.5f));
                DrawPolygonOutline(handle, points, Color.FromHex("#B58CE6"), 2f);
                break;

            case RegionState.Selected:
                var pulse = (MathF.Sin(_time * 4f) + 1f) * 0.5f;
                DrawFilledPolygon(handle, points, fill.WithAlpha(0.48f + 0.15f * pulse));
                DrawPolygonOutline(handle, points, Color.FromHex("#663399").WithAlpha(0.22f), 7f);
                DrawPolygonOutline(handle, points, Color.FromHex("#C9A8F0"), 2f + pulse);
                break;
        }
    }

    private void DrawFilledPolygon(DrawingHandleScreen handle, Vector2[] points, Color color)
    {
        if (points.Length < 3)
            return;

        _fillBuffer.Clear();
        _fillBuffer.Add(GetCentroid(points));
        _fillBuffer.AddRange(points);
        _fillBuffer.Add(points[0]);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fillBuffer, color);
    }

    private void DrawPolygonOutline(DrawingHandleScreen handle, Vector2[] points, Color color, float thickness)
    {
        if (points.Length < 2)
            return;

        _outlineBuffer.Clear();
        var layers = Math.Max(1, (int) MathF.Round(thickness));
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            var edge = b - a;
            var length = edge.Length();
            if (length <= 0.001f)
                continue;

            var normal = new Vector2(-edge.Y, edge.X) / length;
            for (var layer = 0; layer < layers; layer++)
            {
                var offset = layer - (layers - 1) * 0.5f;
                _outlineBuffer.Add(a + normal * offset);
                _outlineBuffer.Add(b + normal * offset);
            }
        }

        if (_outlineBuffer.Count > 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _outlineBuffer, color);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        var found = FindNodeAt(args.RelativePixelPosition);
        _hovered = found;
        ToolTip = found?.Entry.Label;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var node = FindNodeAt(args.RelativePixelPosition);
        if (node == null)
            return;

        NodePressed?.Invoke(node.Entry.Entity);
        args.Handle();
    }

    private Node? FindNodeAt(Vector2 position)
    {
        var texture = _arachne ? _arachneTexture : _humanTexture;
        var map = GetMapRect(texture, (float) PixelWidth, (float) PixelHeight);

        Node? found = null;
        var foundArea = float.MaxValue;

        foreach (var node in _nodes)
        {
            var polygon = GetRegionPoints(node, map);
            if (!PointInPolygon(polygon, position))
                continue;

            var area = PolygonArea(polygon);
            if (area >= foundArea)
                continue;

            foundArea = area;
            found = node;
        }

        return found;
    }

    private Vector2[] GetRegionPoints(Node node, UIBox2 map)
    {
        var shape = GetNormalizedShape(node.Entry, _arachne);
        if (shape == null)
            return GetFallbackDiamond(node, map);

        var offset = node.GroupCount > 1
            ? (node.GroupIndex - (node.GroupCount - 1) / 2f) * 20f
            : 0f;

        var points = new Vector2[shape.Length];
        for (var i = 0; i < shape.Length; i++)
        {
            var point = shape[i];
            points[i] = new Vector2(
                map.Left + map.Width * point.X + offset,
                map.Top + map.Height * point.Y);
        }

        return points;
    }

    private Vector2[] GetFallbackDiamond(Node node, UIBox2 map)
    {
        var center = GetNodePosition(node, map);
        return
        [
            center + new Vector2(0f, -10f),
            center + new Vector2(8f, 0f),
            center + new Vector2(0f, 10f),
            center + new Vector2(-8f, 0f),
        ];
    }

    private static UIBox2 GetMapRect(Texture texture, float width, float height)
    {
        const float pad = 8f;
        var maxWidth = MathF.Max(1f, width - pad * 2f);
        var maxHeight = MathF.Max(1f, height - pad * 2f);

        var ratio = texture.Width / (float) texture.Height;
        var drawHeight = maxHeight;
        var drawWidth = drawHeight * ratio;

        if (drawWidth > maxWidth)
        {
            drawWidth = maxWidth;
            drawHeight = drawWidth / ratio;
        }

        var left = (width - drawWidth) / 2f;
        var top = (height - drawHeight) / 2f;
        return new UIBox2(new Vector2(left, top), new Vector2(left + drawWidth, top + drawHeight));
    }

    private static (Color Fill, Color Outline, Color Core) GetSeverityColors(WoundableSeverity? severity)
    {
        return severity switch
        {
            WoundableSeverity.Minor => (Color.FromHex("#C9A227"), Color.FromHex("#F2D16B"), Color.FromHex("#FFF0A8")),
            WoundableSeverity.Moderate => (Color.FromHex("#C66A1C"), Color.FromHex("#FFB454"), Color.FromHex("#FFE0B2")),
            WoundableSeverity.Severe or WoundableSeverity.Critical => (Color.FromHex("#C9343F"), Color.FromHex("#FF7A85"), Color.FromHex("#FFD0D5")),
            WoundableSeverity.Loss => (Color.FromHex("#555560"), Color.FromHex("#D7D7E2"), Color.FromHex("#FFFFFF")),
            _ => (Color.FromHex("#4A2473"), Color.FromHex("#663399"), Color.FromHex("#B58CE6")),
        };
    }

    private static Vector2 GetCentroid(Vector2[] points)
    {
        var sum = Vector2.Zero;
        foreach (var point in points)
            sum += point;

        return sum / MathF.Max(1f, points.Length);
    }

    private static bool PointInPolygon(Vector2[] polygon, Vector2 point)
    {
        var inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > point.Y) != (b.Y > point.Y)
                && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float PolygonArea(Vector2[] polygon)
    {
        var area = 0f;
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            area += a.X * b.Y - b.X * a.Y;
        }

        return MathF.Abs(area) * 0.5f;
    }

    private Vector2 GetNodePosition(Node node, UIBox2 map)
    {
        var (nx, ny) = GetNormalizedPosition(node.Entry, _arachne);

        var pos = new Vector2(
            map.Left + map.Width * nx,
            map.Top + map.Height * ny);

        if (node.GroupCount > 1)
            pos.X += (node.GroupIndex - (node.GroupCount - 1) / 2f) * 20f;

        return pos;
    }

    private static (float X, float Y) GetNormalizedPosition(BodyMapEntry entry, bool arachne)
    {
        if (entry.Category is { } category)
        {
            if (category == "ArachneFront")
                return (0.5f, 0.50f);

            if (category == "ArachneAbdomen")
                return (0.5f, 0.74f);

            if (category.StartsWith("SpiderLegLeft", StringComparison.Ordinal))
                return (0.20f, SpiderLegY(category));

            if (category.StartsWith("SpiderLegRight", StringComparison.Ordinal))
                return (0.80f, SpiderLegY(category));

            if (arachne)
            {
                switch (category)
                {
                    case "Head":
                        return (0.5f, 0.11f);
                    case "Chest":
                        return (0.5f, 0.32f);
                    case "ArmLeft":
                        return (0.25f, 0.31f);
                    case "ArmRight":
                        return (0.75f, 0.31f);
                    case "HandLeft":
                        return (0.19f, 0.45f);
                    case "HandRight":
                        return (0.81f, 0.45f);
                }
            }
        }

        var right = entry.Symmetry == BodyPartSymmetry.Right;

        return entry.PartType switch
        {
            BodyPartType.Head => (0.5f, 0.11f),
            BodyPartType.Chest => (0.5f, 0.34f),
            BodyPartType.Groin => (0.5f, 0.49f),
            BodyPartType.Arm => (right ? 0.80f : 0.20f, 0.34f),
            BodyPartType.Hand => (right ? 0.91f : 0.09f, 0.49f),
            BodyPartType.Leg => (right ? 0.61f : 0.39f, 0.69f),
            BodyPartType.Foot => (right ? 0.61f : 0.39f, 0.90f),
            BodyPartType.Tail => (0.5f, 0.78f),
            _ => (0.5f, 0.97f),
        };
    }

    private static float SpiderLegY(string category)
    {
        var index = 1;
        if (category.Length > 0 && char.IsDigit(category[^1]))
            index = category[^1] - '0';

        return 0.45f + Math.Clamp(index - 1, 0, 3) * 0.10f;
    }

    private static Vector2[]? GetNormalizedShape(BodyMapEntry entry, bool arachne)
    {
        if (arachne)
        {
            if (entry.Category is { } category)
            {
                switch (category)
                {
                    case "ArachneFront":
                        return ArachneFrontShape;
                    case "ArachneAbdomen":
                        return ArachneAbdomenShape;
                    case "Head":
                        return ArachneHeadShape;
                    case "Chest":
                        return ArachneChestShape;
                    case "ArmLeft":
                        return ArachneArmLeftShape;
                    case "ArmRight":
                        return ArachneArmRightShape;
                    case "HandLeft":
                        return ArachneHandLeftShape;
                    case "HandRight":
                        return ArachneHandRightShape;
                }

                if (category.StartsWith("SpiderLegLeft", StringComparison.Ordinal))
                    return GetSpiderLegShape(category, true);
                if (category.StartsWith("SpiderLegRight", StringComparison.Ordinal))
                    return GetSpiderLegShape(category, false);
            }

            return entry.PartType switch
            {
                BodyPartType.Head => ArachneHeadShape,
                BodyPartType.Chest or BodyPartType.Groin => ArachneChestShape,
                BodyPartType.Arm => entry.Symmetry == BodyPartSymmetry.Right
                    ? ArachneArmRightShape
                    : ArachneArmLeftShape,
                BodyPartType.Hand => entry.Symmetry == BodyPartSymmetry.Right
                    ? ArachneHandRightShape
                    : ArachneHandLeftShape,
                _ => null,
            };
        }

        var right = entry.Symmetry == BodyPartSymmetry.Right;
        return entry.PartType switch
        {
            BodyPartType.Head => HumanHeadShape,
            BodyPartType.Chest or BodyPartType.Groin => HumanChestShape,
            BodyPartType.Arm => right ? HumanArmRightShape : HumanArmLeftShape,
            BodyPartType.Hand => right ? HumanHandRightShape : HumanHandLeftShape,
            BodyPartType.Leg => right ? HumanLegRightShape : HumanLegLeftShape,
            BodyPartType.Foot => right ? HumanFootRightShape : HumanFootLeftShape,
            _ => null,
        };
    }

    private static Vector2[] GetSpiderLegShape(string category, bool left)
    {
        var index = 1;
        if (category.Length > 0 && char.IsDigit(category[^1]))
            index = category[^1] - '0';

        return index switch
        {
            1 => left ? SpiderLegLeft1Shape : SpiderLegRight1Shape,
            2 => left ? SpiderLegLeft2Shape : SpiderLegRight2Shape,
            3 => left ? SpiderLegLeft3Shape : SpiderLegRight3Shape,
            _ => left ? SpiderLegLeft4Shape : SpiderLegRight4Shape,
        };
    }

    private static Vector2[] Polygon(params (float X, float Y)[] points)
    {
        var result = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
            result[i] = new Vector2(points[i].X, points[i].Y);
        return result;
    }

    private static Vector2[] Ellipse(float cx, float cy, float rx, float ry, int segments = 20)
    {
        var result = new Vector2[segments];
        for (var i = 0; i < segments; i++)
        {
            var angle = i / (float) segments * MathF.Tau;
            result[i] = new Vector2(cx + MathF.Cos(angle) * rx, cy + MathF.Sin(angle) * ry);
        }

        return result;
    }

    private static Vector2[] MirrorX(Vector2[] shape)
    {
        var result = new Vector2[shape.Length];
        for (var i = 0; i < shape.Length; i++)
            result[i] = new Vector2(1f - shape[i].X, shape[i].Y);
        return result;
    }

    private static readonly Vector2[] HumanHeadShape = Polygon(
        (0.445f, 0.012f), (0.555f, 0.012f), (0.600f, 0.045f), (0.620f, 0.090f),
        (0.610f, 0.130f), (0.570f, 0.160f), (0.600f, 0.185f), (0.400f, 0.185f),
        (0.430f, 0.160f), (0.390f, 0.130f), (0.380f, 0.090f), (0.400f, 0.045f));

    private static readonly Vector2[] HumanChestShape = Polygon(
        (0.400f, 0.185f), (0.330f, 0.190f), (0.300f, 0.225f), (0.320f, 0.280f),
        (0.345f, 0.340f), (0.360f, 0.400f), (0.360f, 0.455f), (0.300f, 0.520f),
        (0.290f, 0.575f), (0.420f, 0.590f), (0.500f, 0.560f), (0.580f, 0.590f),
        (0.710f, 0.575f), (0.700f, 0.520f), (0.640f, 0.455f), (0.640f, 0.400f),
        (0.655f, 0.340f), (0.680f, 0.280f), (0.700f, 0.225f), (0.670f, 0.190f),
        (0.600f, 0.185f), (0.550f, 0.205f), (0.450f, 0.205f));

    private static readonly Vector2[] HumanArmLeftShape = Polygon(
        (0.340f, 0.185f), (0.280f, 0.195f), (0.230f, 0.230f), (0.200f, 0.280f),
        (0.165f, 0.320f), (0.135f, 0.370f), (0.105f, 0.420f), (0.090f, 0.455f),
        (0.140f, 0.470f), (0.190f, 0.450f), (0.240f, 0.430f), (0.280f, 0.390f),
        (0.310f, 0.340f), (0.340f, 0.290f), (0.360f, 0.240f), (0.360f, 0.200f));

    private static readonly Vector2[] HumanArmRightShape = MirrorX(HumanArmLeftShape);

    private static readonly Vector2[] HumanHandLeftShape = Polygon(
        (0.100f, 0.450f), (0.155f, 0.450f), (0.205f, 0.470f), (0.195f, 0.500f),
        (0.160f, 0.535f), (0.100f, 0.550f), (0.035f, 0.540f), (0.020f, 0.510f),
        (0.060f, 0.485f));

    private static readonly Vector2[] HumanHandRightShape = MirrorX(HumanHandLeftShape);

    private static readonly Vector2[] HumanLegLeftShape = Polygon(
        (0.450f, 0.560f), (0.300f, 0.570f), (0.270f, 0.630f), (0.240f, 0.700f),
        (0.220f, 0.780f), (0.230f, 0.850f), (0.235f, 0.915f), (0.360f, 0.915f),
        (0.390f, 0.860f), (0.410f, 0.790f), (0.440f, 0.720f), (0.470f, 0.650f),
        (0.480f, 0.600f));

    private static readonly Vector2[] HumanLegRightShape = MirrorX(HumanLegLeftShape);

    private static readonly Vector2[] HumanFootLeftShape = Polygon(
        (0.235f, 0.905f), (0.370f, 0.905f), (0.360f, 0.950f), (0.320f, 0.995f),
        (0.170f, 0.995f), (0.150f, 0.960f), (0.170f, 0.930f));

    private static readonly Vector2[] HumanFootRightShape = MirrorX(HumanFootLeftShape);

    private static readonly Vector2[] ArachneHeadShape = Ellipse(0.500f, 0.120f, 0.097f, 0.078f);

    private static readonly Vector2[] ArachneChestShape = Polygon(
        (0.400f, 0.205f), (0.350f, 0.230f), (0.340f, 0.290f), (0.365f, 0.370f),
        (0.360f, 0.425f), (0.410f, 0.445f), (0.500f, 0.435f), (0.590f, 0.445f),
        (0.640f, 0.425f), (0.635f, 0.370f), (0.660f, 0.290f), (0.650f, 0.230f),
        (0.600f, 0.205f), (0.550f, 0.215f), (0.450f, 0.215f));

    private static readonly Vector2[] ArachneArmLeftShape = Polygon(
        (0.360f, 0.215f), (0.300f, 0.235f), (0.260f, 0.275f), (0.225f, 0.330f),
        (0.200f, 0.395f), (0.165f, 0.425f), (0.170f, 0.455f), (0.220f, 0.455f),
        (0.265f, 0.425f), (0.300f, 0.385f), (0.335f, 0.330f), (0.370f, 0.275f),
        (0.390f, 0.235f));

    private static readonly Vector2[] ArachneArmRightShape = MirrorX(ArachneArmLeftShape);

    private static readonly Vector2[] ArachneHandLeftShape = Polygon(
        (0.150f, 0.420f), (0.210f, 0.430f), (0.280f, 0.455f), (0.250f, 0.480f),
        (0.180f, 0.485f), (0.140f, 0.455f));

    private static readonly Vector2[] ArachneHandRightShape = MirrorX(ArachneHandLeftShape);

    private static readonly Vector2[] ArachneFrontShape = Ellipse(0.500f, 0.520f, 0.180f, 0.095f);

    private static readonly Vector2[] ArachneAbdomenShape = Ellipse(0.500f, 0.735f, 0.225f, 0.165f);

    private static readonly Vector2[] SpiderLegLeft1Shape = Polygon(
        (0.379f, 0.466f), (0.343f, 0.460f), (0.306f, 0.454f), (0.259f, 0.451f),
        (0.212f, 0.447f), (0.166f, 0.447f), (0.119f, 0.448f), (0.084f, 0.455f),
        (0.053f, 0.460f), (0.057f, 0.472f), (0.091f, 0.469f), (0.121f, 0.468f),
        (0.164f, 0.471f), (0.208f, 0.473f), (0.251f, 0.477f), (0.294f, 0.482f),
        (0.327f, 0.488f), (0.361f, 0.494f));

    private static readonly Vector2[] SpiderLegRight1Shape = MirrorX(SpiderLegLeft1Shape);

    private static readonly Vector2[] SpiderLegLeft2Shape = Polygon(
        (0.354f, 0.491f), (0.314f, 0.496f), (0.272f, 0.502f), (0.215f, 0.515f),
        (0.159f, 0.529f), (0.104f, 0.548f), (0.050f, 0.567f), (0.033f, 0.577f),
        (0.018f, 0.585f), (0.032f, 0.595f), (0.052f, 0.588f), (0.070f, 0.583f),
        (0.126f, 0.567f), (0.181f, 0.551f), (0.235f, 0.540f), (0.288f, 0.528f),
        (0.326f, 0.524f), (0.366f, 0.519f));

    private static readonly Vector2[] SpiderLegRight2Shape = MirrorX(SpiderLegLeft2Shape);

    private static readonly Vector2[] SpiderLegLeft3Shape = Polygon(
        (0.327f, 0.547f), (0.292f, 0.557f), (0.255f, 0.569f), (0.214f, 0.587f),
        (0.174f, 0.605f), (0.130f, 0.629f), (0.087f, 0.654f), (0.075f, 0.667f),
        (0.066f, 0.679f), (0.084f, 0.685f), (0.100f, 0.675f), (0.113f, 0.666f),
        (0.160f, 0.646f), (0.206f, 0.625f), (0.246f, 0.608f), (0.285f, 0.591f),
        (0.318f, 0.583f), (0.353f, 0.573f));

    private static readonly Vector2[] SpiderLegRight3Shape = MirrorX(SpiderLegLeft3Shape);

    private static readonly Vector2[] SpiderLegLeft4Shape = Polygon(
        (0.286f, 0.607f), (0.267f, 0.625f), (0.247f, 0.643f), (0.222f, 0.672f),
        (0.198f, 0.699f), (0.176f, 0.725f), (0.154f, 0.751f), (0.141f, 0.775f),
        (0.130f, 0.798f), (0.150f, 0.802f), (0.169f, 0.780f), (0.186f, 0.759f),
        (0.214f, 0.735f), (0.242f, 0.711f), (0.268f, 0.683f), (0.293f, 0.657f),
        (0.313f, 0.640f), (0.334f, 0.623f));

    private static readonly Vector2[] SpiderLegRight4Shape = MirrorX(SpiderLegLeft4Shape);

    private enum RegionState
    {
        Normal,
        Hovered,
        Selected,
    }

    private sealed class Node
    {
        public readonly BodyMapEntry Entry;
        public readonly int GroupIndex;
        public readonly int GroupCount;

        public Node(BodyMapEntry entry, int groupIndex, int groupCount)
        {
            Entry = entry;
            GroupIndex = groupIndex;
            GroupCount = groupCount;
        }
    }
}
