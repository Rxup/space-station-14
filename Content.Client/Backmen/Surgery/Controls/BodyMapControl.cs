using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared.Body.Part;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Surgery.Controls;

public readonly record struct BodyMapEntry(
    NetEntity Entity,
    BodyPartType PartType,
    BodyPartSymmetry Symmetry,
    string Label);

/// <summary>
///     ReBELL 2: схема тела для окна хирургии. Рисует силуэт и светящиеся узлы частей,
///     обрабатывает наведение/клики без создания отдельных кнопок.
/// </summary>
public sealed partial class BodyMapControl : Control
{
    [Dependency] private IResourceCache _cache = default!;

    private readonly Texture _bodyTexture;
    private readonly Font _labelFont;
    private readonly List<Node> _nodes = new();

    private NetEntity? _selected;
    private Node? _hovered;
    private float _time;

    public event Action<NetEntity>? NodePressed;

    public BodyMapControl()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Stop;
        _bodyTexture = _cache.GetTexture("/Textures/Interface/target-doll.svg.192dpi.png");
        _labelFont = _cache.GetFont("/Fonts/NotoSans/NotoSans-Regular.ttf", 10);
    }

    public void SetEntries(IEnumerable<BodyMapEntry> entries, NetEntity? selected)
    {
        _nodes.Clear();

        var groups = new Dictionary<(BodyPartType, BodyPartSymmetry), int>();
        var list = new List<BodyMapEntry>(entries);
        foreach (var entry in list)
        {
            var key = (entry.PartType, entry.Symmetry);
            groups.TryGetValue(key, out var count);
            groups[key] = count + 1;
        }

        var indices = new Dictionary<(BodyPartType, BodyPartSymmetry), int>();
        foreach (var entry in list)
        {
            var key = (entry.PartType, entry.Symmetry);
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

        var map = GetMapRect(width, height);

        handle.DrawTextureRect(_bodyTexture, map, new Color(0.19f, 0.19f, 0.26f, 0.95f));

        // лёгкие сканлайны поверх силуэта
        for (var y = map.Top; y < map.Bottom; y += 4f)
        {
            handle.DrawRect(new UIBox2(new Vector2(map.Left, y), new Vector2(map.Right, y + 1f)),
                new Color(1f, 1f, 1f, 0.035f));
        }

        if (_nodes.Count == 0)
            return;

        foreach (var node in _nodes)
        {
            var pos = GetNodePosition(node, map);
            var selected = _selected.HasValue && _selected.Value == node.Entry.Entity;
            var hovered = _hovered == node;

            if (selected)
            {
                var pulse = 15f + MathF.Sin(_time * 4f) * 2f;
                handle.DrawCircle(pos, pulse, Color.FromHex("#C9A8F0"), false);
            }

            handle.DrawCircle(pos, 9f, Color.FromHex("#4A2473"));
            handle.DrawCircle(pos, 9f, Color.FromHex("#663399"), false);
            handle.DrawCircle(pos, 4f, selected || hovered ? Color.FromHex("#E9E9F2") : Color.FromHex("#B58CE6"));

            if (selected)
            {
                var labelPos = pos + new Vector2(14f, -7f);
                handle.DrawString(_labelFont, labelPos, node.Entry.Label, Color.FromHex("#C9A8F0"));
            }
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        var map = GetMapRect((float) PixelWidth, (float) PixelHeight);
        Node? found = null;
        foreach (var node in _nodes)
        {
            if ((GetNodePosition(node, map) - args.RelativePixelPosition).LengthSquared() <= 14f * 14f)
            {
                found = node;
                break;
            }
        }

        _hovered = found;
        ToolTip = found?.Entry.Label;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        var map = GetMapRect((float) PixelWidth, (float) PixelHeight);
        foreach (var node in _nodes)
        {
            if ((GetNodePosition(node, map) - args.RelativePixelPosition).LengthSquared() > 14f * 14f)
                continue;

            NodePressed?.Invoke(node.Entry.Entity);
            args.Handle();
            return;
        }
    }

    private UIBox2 GetMapRect(float width, float height)
    {
        const float pad = 8f;
        var maxWidth = MathF.Max(1f, width - pad * 2f);
        var maxHeight = MathF.Max(1f, height - pad * 2f);

        var ratio = _bodyTexture.Width / (float) _bodyTexture.Height;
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

    private static Vector2 GetNodePosition(Node node, UIBox2 map)
    {
        var (nx, ny) = GetNormalizedPosition(node.Entry.PartType, node.Entry.Symmetry);

        var pos = new Vector2(
            map.Left + map.Width * nx,
            map.Top + map.Height * ny);

        if (node.GroupCount > 1)
            pos.X += (node.GroupIndex - (node.GroupCount - 1) / 2f) * 24f;

        return pos;
    }

    private static (float X, float Y) GetNormalizedPosition(BodyPartType type, BodyPartSymmetry symmetry)
    {
        var right = symmetry == BodyPartSymmetry.Right;

        return type switch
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
