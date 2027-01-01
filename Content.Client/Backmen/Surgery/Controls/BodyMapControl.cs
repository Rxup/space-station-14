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
    WoundableSeverity? Severity = null,
    bool ArteryInjured = false,
    bool VeinInjured = false,
    bool Tourniqueted = false);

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
    private readonly List<Vector2> _capillaryPerfused = new();
    private readonly List<Vector2> _capillaryBlocked = new();

    private NetEntity? _selected;
    private Node? _hovered;
    private bool _arachne;
    private float _time;
    private bool _showVascular;
    private float _pulseRate;
    private float _perfusion;

    public bool HasVascularNetwork => _showVascular;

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
        _showVascular = false;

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

    /// <summary>
    /// Enables the circulatory overlay with the server-authoritative pulse and
    /// perfusion. Passing null/NaN hides the overlay (surgery window, no data).
    /// </summary>
    public void SetCirculationState(float? pulseRate, float? perfusion)
    {
        _showVascular = pulseRate is { } pulse && !float.IsNaN(pulse)
            && perfusion is { } flow && !float.IsNaN(flow);
        _pulseRate = pulseRate ?? 0f;
        _perfusion = perfusion ?? 0f;
    }

    public void SetSelected(NetEntity? selected)
    {
        _selected = selected;
    }

    private Dictionary<VascularKey, Node> GetVascularNodes()
    {
        var nodes = new Dictionary<VascularKey, Node>();
        foreach (var node in _nodes)
            nodes.TryAdd(GetVascularNodeKey(node.Entry), node);

        return nodes;
    }

    private VascularKey GetVascularNodeKey(BodyMapEntry entry) =>
        _arachne && !string.IsNullOrEmpty(entry.Category)
            ? new VascularKey(BodyPartType.Other, BodyPartSymmetry.None, entry.Category)
            : new VascularKey(entry.PartType, entry.Symmetry);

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

        if (_showVascular)
        {
            DrawCapillaryBed(handle, map);
            DrawVascularNetwork(handle, map);
        }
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

    private void DrawVascularNetwork(DrawingHandleScreen handle, UIBox2 map)
    {
        var nodes = GetVascularNodes();
        var rootKey = _arachne ? ArachneChestKey : ChestVascularKey;
        if (!nodes.ContainsKey(rootKey))
            return;

        var edges = _arachne ? ArachneVascularEdges : HumanVascularEdges;
        var arteryPaths = _arachne ? ArachneArteryPaths : HumanArteryPaths;
        var veinPaths = _arachne ? ArachneVeinPaths : HumanVeinPaths;
        var heartWorking = _pulseRate > 0.01f && _perfusion > 0.01f;
        var flowStrength = Math.Clamp(_perfusion, 0f, 1f);
        var pulseFactor = Math.Clamp(_pulseRate / 70f, 0f, 2.5f);
        var flowSpeed = 0.32f * MathF.Max(0.15f, pulseFactor * (0.35f + 0.65f * flowStrength));
        var arteryAlpha = 0.30f + 0.25f * flowStrength;
        var veinAlpha = 0.25f + 0.25f * flowStrength;

        DrawHeartMarker(handle,
            ToMapPoint(_arachne ? ArachneHeartPoint : HumanHeartPoint, map),
            flowStrength);

        if (!_arachne)
            DrawAbdominalTrunk(handle, map, nodes, heartWorking, flowStrength, flowSpeed);

        for (var edgeIndex = 0; edgeIndex < edges.Length; edgeIndex++)
        {
            var edge = edges[edgeIndex];
            if (!nodes.ContainsKey(edge.Parent) || !nodes.ContainsKey(edge.Child))
                continue;

            var arteryFlow = HasArterialReach(edge.Child, nodes, heartWorking);
            var veinFlow = arteryFlow && !nodes[edge.Child].Entry.VeinInjured;
            var separation = _arachne
                && edge.Child.Category is { } childCategory
                && childCategory.StartsWith("SpiderLeg", StringComparison.Ordinal)
                    ? 1.7f
                    : 2.4f;
            var arteryPath = OffsetPolyline(ToMapPath(arteryPaths[edgeIndex], map), separation);
            var veinPath = OffsetPolyline(ToMapPath(veinPaths[edgeIndex], map), -separation);

            DrawVesselStroke(handle, arteryPath,
                arteryFlow ? ArteryColor.WithAlpha(arteryAlpha) : ArteryBlockedColor.WithAlpha(0.55f),
                arteryFlow ? 2 : 1);
            DrawVesselStroke(handle, veinPath,
                veinFlow ? VeinColor.WithAlpha(veinAlpha) : VeinBlockedColor.WithAlpha(0.55f),
                veinFlow ? 2 : 1);

            if (arteryFlow)
                DrawFlowDots(handle, arteryPath, ArteryDotColor, false, edgeIndex, flowSpeed, flowStrength);
            if (veinFlow)
                DrawFlowDots(handle, veinPath, VeinDotColor, true, edgeIndex, flowSpeed, flowStrength);
        }

        DrawVascularWarnings(handle, map, nodes, heartWorking);
    }

    private void DrawHeartMarker(DrawingHandleScreen handle, Vector2 center, float flowStrength)
    {
        var heartWorking = _pulseRate > 0.01f && _perfusion > 0.01f;
        var beatSpeed = MathF.Max(1.6f, _pulseRate / 60f * MathF.Tau);
        var beat = heartWorking ? 1f + 0.07f * MathF.Sin(_time * beatSpeed) : 0f;
        var size = 7f * (1f + beat);
        var points = new Vector2[HeartIconShape.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var point = HeartIconShape[i];
            points[i] = center + new Vector2(point.X * size, point.Y * size);
        }

        DrawFilledPolygon(handle, points,
            heartWorking
                ? ArteryColor.WithAlpha(0.35f + 0.20f * flowStrength)
                : ArteryBlockedColor.WithAlpha(0.5f));
        DrawPolygonOutline(handle, points,
            (heartWorking ? ArteryDotColor : NoFlowColor).WithAlpha(heartWorking ? 0.7f : 0.5f),
            1.2f);
    }

    private void DrawAbdominalTrunk(
        DrawingHandleScreen handle,
        UIBox2 map,
        IReadOnlyDictionary<VascularKey, Node> nodes,
        bool heartWorking,
        float flowStrength,
        float flowSpeed)
    {
        if (!nodes.TryGetValue(ChestVascularKey, out var chestNode))
            return;

        var arteryFlow = heartWorking
            && !IsArteryBlocked(ChestVascularKey, nodes)
            && !IsTourniquetBlocked(ChestVascularKey, nodes);
        var veinFlow = arteryFlow && !chestNode.Entry.VeinInjured;
        var arteryAlpha = 0.30f + 0.25f * flowStrength;
        var veinAlpha = 0.25f + 0.25f * flowStrength;
        var arteryPath = OffsetPolyline(ToMapPath(AbdominalTrunkArteryPath, map), 2.4f);
        var veinPath = OffsetPolyline(ToMapPath(AbdominalTrunkVeinPath, map), -2.4f);

        DrawVesselStroke(handle, arteryPath,
            arteryFlow ? ArteryColor.WithAlpha(arteryAlpha) : ArteryBlockedColor.WithAlpha(0.55f),
            arteryFlow ? 2 : 1);
        DrawVesselStroke(handle, veinPath,
            veinFlow ? VeinColor.WithAlpha(veinAlpha) : VeinBlockedColor.WithAlpha(0.55f),
            veinFlow ? 2 : 1);

        if (arteryFlow)
            DrawFlowDots(handle, arteryPath, ArteryDotColor, false, 40, flowSpeed, flowStrength);
        if (veinFlow)
            DrawFlowDots(handle, veinPath, VeinDotColor, true, 41, flowSpeed, flowStrength);
    }

    private void DrawCapillaryBed(DrawingHandleScreen handle, UIBox2 map)
    {
        var nodes = GetVascularNodes();
        var rootKey = _arachne ? ArachneChestKey : ChestVascularKey;
        if (!nodes.ContainsKey(rootKey))
            return;

        var heartWorking = _pulseRate > 0.01f && _perfusion > 0.01f;
        var flowStrength = Math.Clamp(_perfusion, 0f, 1f);
        _capillaryPerfused.Clear();
        _capillaryBlocked.Clear();

        foreach (var region in GetCapillaryRegions(_arachne))
        {
            if (!nodes.ContainsKey(region.Key))
                continue;

            var perfused = heartWorking
                && HasArterialReach(region.Key, nodes, heartWorking)
                && !IsArteryBlocked(region.Key, nodes);
            var buffer = perfused ? _capillaryPerfused : _capillaryBlocked;
            AppendCapillarySegments(buffer, region.Segments, map);
        }

        if (_capillaryPerfused.Count > 0)
        {
            handle.DrawPrimitives(
                DrawPrimitiveTopology.LineList,
                _capillaryPerfused,
                CapillaryColor.WithAlpha(0.18f + 0.17f * flowStrength));
        }

        if (_capillaryBlocked.Count > 0)
        {
            handle.DrawPrimitives(
                DrawPrimitiveTopology.LineList,
                _capillaryBlocked,
                CapillaryBlockedColor.WithAlpha(0.32f));
        }
    }

    private static void AppendCapillarySegments(
        List<Vector2> buffer,
        Vector2[] normalizedSegments,
        UIBox2 map)
    {
        for (var i = 0; i + 1 < normalizedSegments.Length; i += 2)
        {
            buffer.Add(ToMapPoint(normalizedSegments[i], map));
            buffer.Add(ToMapPoint(normalizedSegments[i + 1], map));
        }
    }

    private static List<CapillaryRegion> GetCapillaryRegions(bool arachne)
    {
        if (arachne)
        {
            return _arachneCapillaryRegions ??= new List<CapillaryRegion>
            {
                new(ArachneChestKey, BuildCapillaryMesh(ArachneChestShape, 0x111u, 0.060f, 0.045f)),
                new(ArachneHeadKey, BuildCapillaryMesh(ArachneHeadShape, 0x222u, 0.055f, 0.040f)),
                new(ArachneArmLeftKey, BuildCapillaryMesh(ArachneArmLeftShape, 0x333u, 0.055f, 0.040f)),
                new(ArachneArmRightKey, BuildCapillaryMesh(ArachneArmRightShape, 0x444u, 0.055f, 0.040f)),
                new(ArachneHandLeftKey, BuildCapillaryMesh(ArachneHandLeftShape, 0x555u, 0.055f, 0.035f)),
                new(ArachneHandRightKey, BuildCapillaryMesh(ArachneHandRightShape, 0x666u, 0.055f, 0.035f)),
                new(ArachneFrontKey, BuildCapillaryMesh(ArachneFrontShape, 0x777u, 0.055f, 0.040f)),
                new(ArachneAbdomenKey, BuildCapillaryMesh(ArachneAbdomenShape, 0x888u, 0.060f, 0.045f)),
                new(SpiderLegLeft1Key, BuildCapillaryMesh(SpiderLegLeft1Shape, 0x991u, 0.040f, 0.022f)),
                new(SpiderLegLeft2Key, BuildCapillaryMesh(SpiderLegLeft2Shape, 0x992u, 0.040f, 0.022f)),
                new(SpiderLegLeft3Key, BuildCapillaryMesh(SpiderLegLeft3Shape, 0x993u, 0.040f, 0.022f)),
                new(SpiderLegLeft4Key, BuildCapillaryMesh(SpiderLegLeft4Shape, 0x994u, 0.040f, 0.022f)),
                new(SpiderLegRight1Key, BuildCapillaryMesh(SpiderLegRight1Shape, 0x995u, 0.040f, 0.022f)),
                new(SpiderLegRight2Key, BuildCapillaryMesh(SpiderLegRight2Shape, 0x996u, 0.040f, 0.022f)),
                new(SpiderLegRight3Key, BuildCapillaryMesh(SpiderLegRight3Shape, 0x997u, 0.040f, 0.022f)),
                new(SpiderLegRight4Key, BuildCapillaryMesh(SpiderLegRight4Shape, 0x998u, 0.040f, 0.022f)),
            };
        }

        return _capillaryRegions ??= new List<CapillaryRegion>
        {
            new(ChestVascularKey, BuildCapillaryMesh(HumanChestShape, 0x101u, 0.075f, 0.045f)),
            new(HeadVascularKey, BuildCapillaryMesh(HumanHeadShape, 0x202u, 0.075f, 0.045f)),
            new(ArmLeftVascularKey, BuildCapillaryMesh(HumanArmLeftShape, 0x303u, 0.075f, 0.045f)),
            new(ArmRightVascularKey, BuildCapillaryMesh(HumanArmRightShape, 0x404u, 0.075f, 0.045f)),
            new(HandLeftVascularKey, BuildCapillaryMesh(HumanHandLeftShape, 0x505u, 0.075f, 0.045f)),
            new(HandRightVascularKey, BuildCapillaryMesh(HumanHandRightShape, 0x606u, 0.075f, 0.045f)),
            new(LegLeftVascularKey, BuildCapillaryMesh(HumanLegLeftShape, 0x707u, 0.075f, 0.045f)),
            new(LegRightVascularKey, BuildCapillaryMesh(HumanLegRightShape, 0x808u, 0.075f, 0.045f)),
            new(FootLeftVascularKey, BuildCapillaryMesh(HumanFootLeftShape, 0x909u, 0.075f, 0.045f)),
            new(FootRightVascularKey, BuildCapillaryMesh(HumanFootRightShape, 0xA0Au, 0.075f, 0.045f)),
        };
    }

    private static Vector2[] BuildCapillaryMesh(
        Vector2[] shape,
        uint seed,
        float xStep,
        float yStep)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (var point in shape)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        var width = max.X - min.X;
        var height = max.Y - min.Y;
        if (width <= 0f || height <= 0f)
            return [];

        var cols = Math.Max(2, (int) MathF.Ceiling(width / xStep));
        var rows = Math.Max(2, (int) MathF.Ceiling(height / yStep));
        var cellWidth = width / cols;
        var cellHeight = height / rows;
        var grid = new int[rows, cols];
        var points = new List<Vector2>();
        var state = seed;

        for (var row = 0; row < rows; row++)
        for (var col = 0; col < cols; col++)
            grid[row, col] = -1;

        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                var x = min.X + (col + 0.5f + (NextCapillaryUnit(ref state) - 0.5f) * 0.7f) * cellWidth;
                var y = min.Y + (row + 0.5f + (NextCapillaryUnit(ref state) - 0.5f) * 0.7f) * cellHeight;
                var point = new Vector2(x, y);
                if (!PointInPolygon(shape, point))
                    continue;

                grid[row, col] = points.Count;
                points.Add(point);
            }
        }

        var segments = new List<Vector2>();
        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                var index = grid[row, col];
                if (index < 0)
                    continue;

                var from = points[index];
                if (col + 1 < cols && grid[row, col + 1] >= 0)
                {
                    AddCapillaryConnection(
                        segments, from, points[grid[row, col + 1]], shape, ref state);
                }

                if (row + 1 < rows && grid[row + 1, col] >= 0)
                {
                    AddCapillaryConnection(
                        segments, from, points[grid[row + 1, col]], shape, ref state);
                }

                if (col + 1 < cols
                    && row + 1 < rows
                    && grid[row + 1, col + 1] >= 0
                    && NextCapillaryUnit(ref state) < 0.3f)
                {
                    AddCapillaryConnection(
                        segments, from, points[grid[row + 1, col + 1]], shape, ref state);
                }
            }
        }

        return segments.ToArray();
    }

    private static void AddCapillaryConnection(
        List<Vector2> segments,
        Vector2 from,
        Vector2 to,
        Vector2[] shape,
        ref uint state)
    {
        var midpoint = (from + to) * 0.5f;
        if (!PointInPolygon(shape, midpoint))
            return;

        var edge = to - from;
        var length = edge.Length();
        if (length <= 0.0001f)
            return;

        var normal = new Vector2(-edge.Y, edge.X) / length;
        var bend = (NextCapillaryUnit(ref state) - 0.5f) * length * 0.35f;
        var bentMidpoint = midpoint + normal * bend;
        if (!PointInPolygon(shape, bentMidpoint))
            bentMidpoint = midpoint;

        segments.Add(from);
        segments.Add(bentMidpoint);
        segments.Add(bentMidpoint);
        segments.Add(to);
    }

    private static float NextCapillaryUnit(ref uint state)
    {
        state = state * 1664525u + 1013904223u;
        return (state >> 8) * (1f / 16777216f);
    }

    private void DrawVascularWarnings(
        DrawingHandleScreen handle,
        UIBox2 map,
        IReadOnlyDictionary<VascularKey, Node> nodes,
        bool heartWorking)
    {
        var rootKey = _arachne ? ArachneChestKey : ChestVascularKey;
        foreach (var (key, node) in nodes)
        {
            if (key != rootKey && !TryGetVascularParent(key, out _))
                continue;

            var arteryInjured = node.Entry.ArteryInjured;
            var veinInjured = node.Entry.VeinInjured;
            var tourniquet = node.Entry.Tourniqueted;
            if (!arteryInjured && !veinInjured && !tourniquet)
                continue;

            var center = GetVascularAnchor(key, map);
            if (tourniquet)
                DrawTourniquetMarker(handle, center);

            var splitInjuries = tourniquet || arteryInjured && veinInjured;
            if (arteryInjured)
            {
                DrawBreakMarker(handle, splitInjuries ? center + new Vector2(-8f, 0f) : center, ArteryColor);
            }

            if (veinInjured)
            {
                DrawBreakMarker(handle, splitInjuries ? center + new Vector2(8f, 0f) : center, VeinColor);
            }
        }

        if (!heartWorking)
        {
            var chestCenter = GetVascularAnchor(rootKey, map);
            handle.DrawCircle(chestCenter, 15f, NoFlowColor.WithAlpha(0.75f), false);
        }
    }

    private void DrawFlowDots(
        DrawingHandleScreen handle,
        Vector2[] path,
        Color color,
        bool reverse,
        int edgeIndex,
        float speed,
        float strength)
    {
        var length = PolylineLength(path);
        if (length <= 1f)
            return;

        var count = Math.Clamp((int) MathF.Round(length / 55f), 1, 4);
        var clampedStrength = Math.Clamp(strength, 0f, 1f);
        var dotColor = color.WithAlpha(0.25f + 0.45f * clampedStrength);
        var radius = 1.5f + 0.8f * clampedStrength;
        var phaseBase = _time * speed + edgeIndex * 0.37f;

        for (var i = 0; i < count; i++)
        {
            var t = phaseBase + i / (float) count;
            t -= MathF.Floor(t);
            if (reverse)
                t = 1f - t;

            handle.DrawCircle(SamplePolyline(path, t), radius, dotColor);
        }
    }

    private static void DrawTourniquetMarker(DrawingHandleScreen handle, Vector2 center)
    {
        handle.DrawCircle(center, 10f, TourniquetColor, false);
        handle.DrawRect(
            new UIBox2(center + new Vector2(-9f, -2f), center + new Vector2(9f, 2f)),
            TourniquetColor);
    }

    private static void DrawBreakMarker(DrawingHandleScreen handle, Vector2 center, Color color)
    {
        handle.DrawCircle(center, 6.5f, color, false);
        handle.DrawLine(center + new Vector2(-3.2f, -3.2f), center + new Vector2(3.2f, 3.2f), color);
        handle.DrawLine(center + new Vector2(-3.2f, 3.2f), center + new Vector2(3.2f, -3.2f), color);
    }

    private static void DrawThickPolyline(
        DrawingHandleScreen handle,
        Vector2[] points,
        Color color,
        float thickness)
    {
        for (var i = 0; i < points.Length - 1; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            var edge = b - a;
            var length = edge.Length();
            if (length <= 0.01f)
                continue;

            var normal = new Vector2(-edge.Y, edge.X) / length;
            var layers = Math.Max(1, (int) MathF.Round(thickness));
            var start = -(layers - 1) * 0.5f;
            for (var layer = 0; layer < layers; layer++)
                handle.DrawLine(a + normal * (start + layer), b + normal * (start + layer), color);
        }
    }

    private static void DrawVesselStroke(
        DrawingHandleScreen handle,
        Vector2[] points,
        Color color,
        float thickness)
    {
        // A faint dark backing keeps the translucent vessel readable over the
        // bright damage fill of a wounded body part.
        DrawThickPolyline(handle, points, VesselUnderlayColor.WithAlpha(0.4f), thickness + 1.4f);
        DrawThickPolyline(handle, points, color, thickness);
    }

    private static Vector2[] OffsetPolyline(Vector2[] points, float offset)
    {
        var result = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var prev = points[Math.Max(0, i - 1)];
            var next = points[Math.Min(points.Length - 1, i + 1)];
            var edge = next - prev;
            if (edge.LengthSquared() < 0.0001f)
                edge = i + 1 < points.Length ? points[i + 1] - points[i] : points[i] - points[i - 1];

            var normal = new Vector2(-edge.Y, edge.X);
            var length = normal.Length();
            if (length > 0.0001f)
                normal /= length;

            result[i] = points[i] + normal * offset;
        }

        return result;
    }

    private static Vector2[] ToMapPath(Vector2[] points, UIBox2 map)
    {
        var result = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
            result[i] = ToMapPoint(points[i], map);

        return result;
    }

    private static Vector2 ToMapPoint(Vector2 point, UIBox2 map) =>
        new(map.Left + map.Width * point.X, map.Top + map.Height * point.Y);

    private Vector2 GetVascularAnchor(VascularKey key, UIBox2 map)
    {
        foreach (var node in _nodes)
        {
            if (GetVascularNodeKey(node.Entry) != key)
                continue;

            var shape = GetNormalizedShape(node.Entry, _arachne);
            if (shape != null)
                return ToMapPoint(GetCentroid(shape), map);
        }

        foreach (var edge in HumanVascularEdges)
        {
            if (edge.Parent == key)
                return ToMapPoint(edge.Points[0], map);

            if (edge.Child == key)
                return ToMapPoint(edge.Points[^1], map);
        }

        return new Vector2(map.Center.X, map.Center.Y);
    }

    private static float PolylineLength(Vector2[] points)
    {
        var length = 0f;
        for (var i = 1; i < points.Length; i++)
            length += (points[i] - points[i - 1]).Length();

        return length;
    }

    private static Vector2 SamplePolyline(Vector2[] points, float t)
    {
        if (points.Length == 0)
            return Vector2.Zero;

        if (points.Length == 1)
            return points[0];

        t = Math.Clamp(t, 0f, 1f);
        var total = PolylineLength(points);
        if (total <= 0f)
            return points[0];

        var target = total * t;
        var walked = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            var segment = (b - a).Length();
            if (walked + segment >= target)
            {
                var ratio = segment > 0f ? (target - walked) / segment : 0f;
                return Vector2.Lerp(a, b, ratio);
            }

            walked += segment;
        }

        return points[^1];
    }

    private static bool HasArterialReach(
        VascularKey key,
        IReadOnlyDictionary<VascularKey, Node> nodes,
        bool heartWorking)
    {
        if (!heartWorking || !nodes.ContainsKey(key))
            return false;

        if (!TryGetVascularParent(key, out var parent))
            return !IsArteryBlocked(key, nodes);

        return HasArterialReach(parent, nodes, heartWorking)
            && !IsArteryBlocked(parent, nodes)
            && !IsTourniquetBlocked(key, nodes);
    }

    private static bool IsArteryBlocked(
        VascularKey key,
        IReadOnlyDictionary<VascularKey, Node> nodes)
    {
        if (!nodes.TryGetValue(key, out var node))
            return false;

        if (node.Entry.ArteryInjured || node.Entry.Tourniqueted)
            return true;

        return TryGetVascularParent(key, out var parent) && IsArteryBlocked(parent, nodes);
    }

    private static bool IsTourniquetBlocked(
        VascularKey key,
        IReadOnlyDictionary<VascularKey, Node> nodes)
    {
        if (!nodes.TryGetValue(key, out var node))
            return false;

        if (node.Entry.Tourniqueted)
            return true;

        return TryGetVascularParent(key, out var parent) && IsTourniquetBlocked(parent, nodes);
    }

    private static bool TryGetVascularParent(VascularKey key, out VascularKey parent)
    {
        if (key.Category is { } category)
        {
            if (category == "Head"
                || category == "ArmLeft"
                || category == "ArmRight"
                || category == "ArachneFront")
            {
                parent = ArachneChestKey;
                return true;
            }

            if (category == "HandLeft")
            {
                parent = ArachneArmLeftKey;
                return true;
            }

            if (category == "HandRight")
            {
                parent = ArachneArmRightKey;
                return true;
            }

            if (category == "ArachneAbdomen"
                || category.StartsWith("SpiderLeg", StringComparison.Ordinal))
            {
                parent = ArachneFrontKey;
                return true;
            }

            parent = default;
            return false;
        }

        if (key == HeadVascularKey
            || key == ArmLeftVascularKey
            || key == ArmRightVascularKey
            || key == LegLeftVascularKey
            || key == LegRightVascularKey)
        {
            parent = ChestVascularKey;
            return true;
        }

        if (key == HandLeftVascularKey)
        {
            parent = ArmLeftVascularKey;
            return true;
        }

        if (key == HandRightVascularKey)
        {
            parent = ArmRightVascularKey;
            return true;
        }

        if (key == FootLeftVascularKey)
        {
            parent = LegLeftVascularKey;
            return true;
        }

        if (key == FootRightVascularKey)
        {
            parent = LegRightVascularKey;
            return true;
        }

        parent = default;
        return false;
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

    // Height-normalized aspect of the body texture: curves are built in "pixels at
    // height = 1" so waves keep their shape and do not stretch with the X axis.
    private const float VascularPixelAspect = 171f / 360f;
    private const float VascularWaveAmplitude = 0.008f;
    private const float VascularFineAmplitude = 0.0015f;

    private static Vector2[] SmoothPolyline(Vector2[] points, int subdivisions)
    {
        if (points.Length < 3 || subdivisions < 2)
            return (Vector2[]) points.Clone();

        var result = new List<Vector2>((points.Length - 1) * subdivisions + 1);
        for (var segment = 0; segment < points.Length - 1; segment++)
        {
            var p0 = points[Math.Max(0, segment - 1)];
            var p1 = points[segment];
            var p2 = points[segment + 1];
            var p3 = points[Math.Min(points.Length - 1, segment + 2)];
            for (var step = 0; step < subdivisions; step++)
            {
                var t = step / (float) subdivisions;
                var t2 = t * t;
                var t3 = t2 * t;
                result.Add(0.5f * ((2f * p1)
                    + (-p0 + p2) * t
                    + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
                    + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }

        result.Add(points[^1]);
        return result.ToArray();
    }

    private static Vector2[][] BuildVascularPaths(VascularEdge[] edges, bool artery)
    {
        var result = new Vector2[edges.Length][];
        for (var i = 0; i < edges.Length; i++)
            result[i] = BuildVascularCurve(edges[i], artery);
        return result;
    }

    private static uint GetVascularPhaseSeed(VascularEdge edge)
    {
        if (edge.Child.Category is { } category)
        {
            var normalized = category
                .Replace("Left", string.Empty, StringComparison.Ordinal)
                .Replace("Right", string.Empty, StringComparison.Ordinal);
            var seed = 2166136261u;
            foreach (var character in normalized)
                seed = unchecked((seed ^ character) * 16777619u);
            return seed;
        }

        return (uint) ((int) edge.Child.Type * 97
            + (edge.Child.Symmetry == BodyPartSymmetry.None ? 0 : 11));
    }

    private static Vector2[] BuildVascularCurve(VascularEdge edge, bool artery)
    {
        var skeleton = SmoothPolyline(edge.Points, 16);
        for (var i = 0; i < skeleton.Length; i++)
            skeleton[i] = new Vector2(skeleton[i].X * VascularPixelAspect, skeleton[i].Y);

        var totalLength = PolylineLength(skeleton);
        if (totalLength <= 0.001f)
            return skeleton;

        var phaseSeed = GetVascularPhaseSeed(edge);
        var phase = VascularHash(phaseSeed) * MathF.Tau;
        var vesselPhase = artery ? 0.9f : 2.7f;
        var amplitude = VascularWaveAmplitude
            * Math.Clamp(totalLength / 0.4f, 0.65f, 1.15f)
            * edge.WaveScale;
        var cycles = 1.1f + VascularHash(phaseSeed ^ 0x9E3779B9u) * 0.5f;
        var result = new Vector2[skeleton.Length];
        var walked = 0f;
        for (var i = 0; i < skeleton.Length; i++)
        {
            if (i > 0)
                walked += (skeleton[i] - skeleton[i - 1]).Length();

            var u = walked / totalLength;
            var envelope = MathF.Pow(MathF.Max(0f, MathF.Sin(u * MathF.PI)), 0.8f);
            var prev = skeleton[Math.Max(0, i - 1)];
            var next = skeleton[Math.Min(skeleton.Length - 1, i + 1)];
            var tangent = next - prev;
            var tangentLength = tangent.Length();
            tangent = tangentLength > 0.000001f ? tangent / tangentLength : new Vector2(0f, 1f);
            var normal = new Vector2(-tangent.Y, tangent.X);

            var wander = MathF.Sin(u * MathF.Tau * cycles + phase) * 0.70f
                + MathF.Sin(u * MathF.Tau * (cycles * 2.15f) + phase * 1.7f + 0.8f) * 0.20f
                + MathF.Sin(u * MathF.Tau * 6.4f + phase * 2.3f + vesselPhase) * 0.10f;
            var amplitudeVariation = 0.80f
                + 0.20f * MathF.Sin(u * MathF.Tau * (cycles * 0.55f) + phase * 0.6f + vesselPhase * 0.4f);
            var lateral = wander * amplitude * envelope * amplitudeVariation
                + MathF.Sin(u * MathF.Tau * 8.6f + phase * 3.1f + vesselPhase)
                * VascularFineAmplitude * envelope;

            var curved = skeleton[i] + normal * lateral;
            result[i] = new Vector2(curved.X / VascularPixelAspect, curved.Y);
        }

        result[0] = edge.Points[0];
        result[^1] = edge.Points[^1];
        return result;
    }

    private static float VascularHash(uint value)
    {
        unchecked
        {
            value ^= value >> 16;
            value *= 0x7feb352du;
            value ^= value >> 15;
            value *= 0x846ca68bu;
            value ^= value >> 16;
        }

        return (value & 0xFFFFFF) / 16777215f;
    }

    private static readonly Color ArteryColor = Color.FromHex("#ff5f6d");
    private static readonly Color ArteryBlockedColor = Color.FromHex("#70434a");
    private static readonly Color ArteryDotColor = Color.FromHex("#ffb3b8");
    private static readonly Color VeinColor = Color.FromHex("#5fa8ff");
    private static readonly Color VeinBlockedColor = Color.FromHex("#40536c");
    private static readonly Color VeinDotColor = Color.FromHex("#b7d9ff");
    private static readonly Color TourniquetColor = Color.FromHex("#e2b341");
    private static readonly Color NoFlowColor = Color.FromHex("#d7d7e2");
    private static readonly Color CapillaryColor = Color.FromHex("#f29acb");
    private static readonly Color CapillaryBlockedColor = Color.FromHex("#6f5578");
    private static readonly Color VesselUnderlayColor = Color.FromHex("#08050c");

    private static List<CapillaryRegion>? _capillaryRegions;
    private static List<CapillaryRegion>? _arachneCapillaryRegions;

    private static readonly VascularKey ChestVascularKey = new(BodyPartType.Chest, BodyPartSymmetry.None);
    private static readonly VascularKey HeadVascularKey = new(BodyPartType.Head, BodyPartSymmetry.None);
    private static readonly VascularKey ArmLeftVascularKey = new(BodyPartType.Arm, BodyPartSymmetry.Left);
    private static readonly VascularKey ArmRightVascularKey = new(BodyPartType.Arm, BodyPartSymmetry.Right);
    private static readonly VascularKey HandLeftVascularKey = new(BodyPartType.Hand, BodyPartSymmetry.Left);
    private static readonly VascularKey HandRightVascularKey = new(BodyPartType.Hand, BodyPartSymmetry.Right);
    private static readonly VascularKey LegLeftVascularKey = new(BodyPartType.Leg, BodyPartSymmetry.Left);
    private static readonly VascularKey LegRightVascularKey = new(BodyPartType.Leg, BodyPartSymmetry.Right);
    private static readonly VascularKey FootLeftVascularKey = new(BodyPartType.Foot, BodyPartSymmetry.Left);
    private static readonly VascularKey FootRightVascularKey = new(BodyPartType.Foot, BodyPartSymmetry.Right);

    private static VascularKey ArachneKey(string category) =>
        new(BodyPartType.Other, BodyPartSymmetry.None, category);

    private static readonly VascularKey ArachneChestKey = ArachneKey("Chest");
    private static readonly VascularKey ArachneHeadKey = ArachneKey("Head");
    private static readonly VascularKey ArachneArmLeftKey = ArachneKey("ArmLeft");
    private static readonly VascularKey ArachneArmRightKey = ArachneKey("ArmRight");
    private static readonly VascularKey ArachneHandLeftKey = ArachneKey("HandLeft");
    private static readonly VascularKey ArachneHandRightKey = ArachneKey("HandRight");
    private static readonly VascularKey ArachneFrontKey = ArachneKey("ArachneFront");
    private static readonly VascularKey ArachneAbdomenKey = ArachneKey("ArachneAbdomen");
    private static readonly VascularKey SpiderLegLeft1Key = ArachneKey("SpiderLegLeft1");
    private static readonly VascularKey SpiderLegLeft2Key = ArachneKey("SpiderLegLeft2");
    private static readonly VascularKey SpiderLegLeft3Key = ArachneKey("SpiderLegLeft3");
    private static readonly VascularKey SpiderLegLeft4Key = ArachneKey("SpiderLegLeft4");
    private static readonly VascularKey SpiderLegRight1Key = ArachneKey("SpiderLegRight1");
    private static readonly VascularKey SpiderLegRight2Key = ArachneKey("SpiderLegRight2");
    private static readonly VascularKey SpiderLegRight3Key = ArachneKey("SpiderLegRight3");
    private static readonly VascularKey SpiderLegRight4Key = ArachneKey("SpiderLegRight4");

    private static readonly Vector2 HumanHeartPoint = new(0.455f, 0.295f);
    private static readonly Vector2 ArachneHeartPoint = new(0.50f, 0.30f);

    private static readonly Vector2[] HeadVascularPath =
    [
        HumanHeartPoint,
        new(0.468f, 0.250f),
        new(0.490f, 0.200f),
        new(0.500f, 0.145f),
        new(0.500f, 0.100f),
    ];

    private static readonly Vector2[] ArmLeftVascularPath =
    [
        HumanHeartPoint,
        new(0.415f, 0.260f),
        new(0.360f, 0.240f),
        new(0.310f, 0.240f),
        new(0.265f, 0.255f),
        new(0.230f, 0.290f),
        new(0.200f, 0.330f),
        new(0.170f, 0.370f),
        new(0.145f, 0.410f),
        new(0.130f, 0.445f),
    ];

    private static readonly Vector2[] ArmRightVascularPath =
    [
        HumanHeartPoint,
        new(0.500f, 0.265f),
        new(0.560f, 0.245f),
        new(0.620f, 0.232f),
        new(0.665f, 0.232f),
        new(0.710f, 0.245f),
        new(0.745f, 0.270f),
        new(0.770f, 0.300f),
        new(0.800f, 0.340f),
        new(0.830f, 0.380f),
        new(0.855f, 0.415f),
        new(0.870f, 0.445f),
    ];

    private static readonly Vector2[] HandLeftVascularPath = Polygon(
        (0.130f, 0.445f), (0.125f, 0.475f), (0.110f, 0.505f),
        (0.085f, 0.530f), (0.060f, 0.540f));

    private static readonly Vector2[] HandRightVascularPath = MirrorX(HandLeftVascularPath);

    private static readonly Vector2[] LegLeftVascularPath = Polygon(
        (0.50f, 0.53f), (0.48f, 0.565f), (0.44f, 0.60f), (0.41f, 0.64f),
        (0.38f, 0.68f), (0.35f, 0.73f), (0.325f, 0.79f), (0.31f, 0.85f), (0.30f, 0.90f));

    private static readonly Vector2[] LegRightVascularPath = MirrorX(LegLeftVascularPath);

    private static readonly Vector2[] FootLeftVascularPath = Polygon(
        (0.30f, 0.90f), (0.285f, 0.93f), (0.265f, 0.955f), (0.245f, 0.98f));

    private static readonly Vector2[] FootRightVascularPath = MirrorX(FootLeftVascularPath);

    private static readonly Vector2[] AbdominalTrunkVascularPath = Polygon(
        (0.455f, 0.295f), (0.465f, 0.35f), (0.48f, 0.42f), (0.495f, 0.48f), (0.50f, 0.53f));

    private static readonly VascularEdge[] HumanVascularEdges =
    [
        new(ChestVascularKey, HeadVascularKey, HeadVascularPath),
        new(ChestVascularKey, ArmLeftVascularKey, ArmLeftVascularPath),
        new(ChestVascularKey, ArmRightVascularKey, ArmRightVascularPath),
        new(ArmLeftVascularKey, HandLeftVascularKey, HandLeftVascularPath),
        new(ArmRightVascularKey, HandRightVascularKey, HandRightVascularPath),
        new(ChestVascularKey, LegLeftVascularKey, LegLeftVascularPath),
        new(ChestVascularKey, LegRightVascularKey, LegRightVascularPath),
        new(LegLeftVascularKey, FootLeftVascularKey, FootLeftVascularPath),
        new(LegRightVascularKey, FootRightVascularKey, FootRightVascularPath),
    ];

    private static readonly Vector2[][] HumanArteryPaths = BuildVascularPaths(HumanVascularEdges, true);
    private static readonly Vector2[][] HumanVeinPaths = BuildVascularPaths(HumanVascularEdges, false);

    private static readonly VascularEdge AbdominalTrunkVascularEdge =
        new(ChestVascularKey, ChestVascularKey, AbdominalTrunkVascularPath, 0.85f);

    private static readonly Vector2[] AbdominalTrunkArteryPath =
        BuildVascularCurve(AbdominalTrunkVascularEdge, true);

    private static readonly Vector2[] AbdominalTrunkVeinPath =
        BuildVascularCurve(AbdominalTrunkVascularEdge, false);

    private static readonly Vector2[] ArachneHeadVascularPath = Polygon(
        (0.50f, 0.30f), (0.50f, 0.24f), (0.50f, 0.17f), (0.50f, 0.10f));

    private static readonly Vector2[] ArachneArmLeftVascularPath = Polygon(
        (0.50f, 0.30f), (0.44f, 0.27f), (0.37f, 0.26f), (0.32f, 0.29f),
        (0.28f, 0.34f), (0.245f, 0.39f), (0.22f, 0.43f));

    private static readonly Vector2[] ArachneArmRightVascularPath = MirrorX(ArachneArmLeftVascularPath);

    private static readonly Vector2[] ArachneHandLeftVascularPath = Polygon(
        (0.22f, 0.43f), (0.20f, 0.455f), (0.175f, 0.465f));

    private static readonly Vector2[] ArachneHandRightVascularPath = MirrorX(ArachneHandLeftVascularPath);

    private static readonly Vector2[] ArachneFrontVascularPath = Polygon(
        (0.50f, 0.30f), (0.50f, 0.37f), (0.50f, 0.44f), (0.50f, 0.51f));

    private static readonly Vector2[] ArachneAbdomenVascularPath = Polygon(
        (0.50f, 0.51f), (0.50f, 0.60f), (0.50f, 0.70f), (0.50f, 0.80f));

    private static readonly Vector2[] SpiderLegLeft1VascularPath = Polygon(
        (0.50f, 0.505f), (0.43f, 0.495f), (0.36f, 0.475f), (0.28f, 0.465f),
        (0.20f, 0.46f), (0.13f, 0.46f), (0.07f, 0.465f), (0.057f, 0.466f));

    private static readonly Vector2[] SpiderLegRight1VascularPath = MirrorX(SpiderLegLeft1VascularPath);

    private static readonly Vector2[] SpiderLegLeft2VascularPath = Polygon(
        (0.50f, 0.53f), (0.43f, 0.52f), (0.37f, 0.51f), (0.31f, 0.517f),
        (0.25f, 0.523f), (0.19f, 0.532f), (0.13f, 0.553f), (0.07f, 0.570f), (0.035f, 0.587f));

    private static readonly Vector2[] SpiderLegRight2VascularPath = MirrorX(SpiderLegLeft2VascularPath);

    private static readonly Vector2[] SpiderLegLeft3VascularPath = Polygon(
        (0.50f, 0.56f), (0.43f, 0.55f), (0.37f, 0.555f), (0.34f, 0.56f),
        (0.28f, 0.572f), (0.22f, 0.595f), (0.165f, 0.626f), (0.11f, 0.653f), (0.072f, 0.68f));

    private static readonly Vector2[] SpiderLegRight3VascularPath = MirrorX(SpiderLegLeft3VascularPath);

    private static readonly Vector2[] SpiderLegLeft4VascularPath = Polygon(
        (0.50f, 0.58f), (0.43f, 0.595f), (0.37f, 0.61f), (0.31f, 0.622f),
        (0.275f, 0.648f), (0.24f, 0.68f), (0.205f, 0.718f), (0.175f, 0.748f),
        (0.15f, 0.778f), (0.138f, 0.795f));

    private static readonly Vector2[] SpiderLegRight4VascularPath = MirrorX(SpiderLegLeft4VascularPath);

    private static readonly VascularEdge[] ArachneVascularEdges =
    [
        new(ArachneChestKey, ArachneHeadKey, ArachneHeadVascularPath, 0.8f),
        new(ArachneChestKey, ArachneArmLeftKey, ArachneArmLeftVascularPath, 0.9f),
        new(ArachneChestKey, ArachneArmRightKey, ArachneArmRightVascularPath, 0.9f),
        new(ArachneArmLeftKey, ArachneHandLeftKey, ArachneHandLeftVascularPath, 0.75f),
        new(ArachneArmRightKey, ArachneHandRightKey, ArachneHandRightVascularPath, 0.75f),
        new(ArachneChestKey, ArachneFrontKey, ArachneFrontVascularPath, 0.8f),
        new(ArachneFrontKey, ArachneAbdomenKey, ArachneAbdomenVascularPath, 0.8f),
        new(ArachneFrontKey, SpiderLegLeft1Key, SpiderLegLeft1VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegLeft2Key, SpiderLegLeft2VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegLeft3Key, SpiderLegLeft3VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegLeft4Key, SpiderLegLeft4VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegRight1Key, SpiderLegRight1VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegRight2Key, SpiderLegRight2VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegRight3Key, SpiderLegRight3VascularPath, 0.5f),
        new(ArachneFrontKey, SpiderLegRight4Key, SpiderLegRight4VascularPath, 0.5f),
    ];

    private static readonly Vector2[][] ArachneArteryPaths = BuildVascularPaths(ArachneVascularEdges, true);
    private static readonly Vector2[][] ArachneVeinPaths = BuildVascularPaths(ArachneVascularEdges, false);

    private static readonly Vector2[] HeartIconShape = Polygon(
        (0.00f, 0.55f), (-0.25f, 0.32f), (-0.45f, 0.10f), (-0.50f, -0.15f),
        (-0.38f, -0.42f), (-0.15f, -0.45f), (0.00f, -0.25f), (0.15f, -0.45f),
        (0.38f, -0.42f), (0.50f, -0.15f), (0.45f, 0.10f), (0.25f, 0.32f));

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

    private readonly record struct VascularKey(BodyPartType Type, BodyPartSymmetry Symmetry, string? Category = null);

    private readonly record struct VascularEdge(
        VascularKey Parent,
        VascularKey Child,
        Vector2[] Points,
        float WaveScale = 1f);

    private readonly record struct CapillaryRegion(VascularKey Key, Vector2[] Segments);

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
