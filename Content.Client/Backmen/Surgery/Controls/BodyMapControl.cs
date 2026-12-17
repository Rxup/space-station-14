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
///     ReBELL 2: схема тела для окна хирургии. Рисует силуэт и светящиеся узлы частей,
///     обрабатывает наведение/клики без создания отдельных кнопок. Для арахн использует
///     отдельный силуэт паука и раскладку узлов (торс, брюшко, 8 ног).
/// </summary>
public sealed partial class BodyMapControl : Control
{
    [Dependency] private IResourceCache _cache = default!;

    private readonly Texture _humanTexture;
    private readonly Texture _arachneTexture;
    private readonly Font _labelFont;
    private readonly List<Node> _nodes = new();

    private NetEntity? _selected;
    private Node? _hovered;
    private bool _arachne;
    private float _time;

    public event Action<NetEntity>? NodePressed;

    public BodyMapControl()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Stop;
        _humanTexture = _cache.GetTexture("/Textures/Interface/target-doll.svg.192dpi.png");
        _arachneTexture = _cache.GetTexture("/Textures/_Backmen/ReBELL/UI/arachne_body.png");
        _labelFont = _cache.GetFont("/Fonts/NotoSans/NotoSans-Regular.ttf", 10);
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

        handle.DrawTextureRect(texture, map, new Color(0.19f, 0.19f, 0.26f, 0.95f));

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

            var (fill, outline, core) = GetSeverityColors(node.Entry.Severity);
            handle.DrawCircle(pos, 9f, fill);
            handle.DrawCircle(pos, 9f, outline, false);
            handle.DrawCircle(pos, 4f, selected || hovered ? Color.FromHex("#E9E9F2") : core);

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

        var texture = _arachne ? _arachneTexture : _humanTexture;
        var map = GetMapRect(texture, (float) PixelWidth, (float) PixelHeight);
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

        var texture = _arachne ? _arachneTexture : _humanTexture;
        var map = GetMapRect(texture, (float) PixelWidth, (float) PixelHeight);
        foreach (var node in _nodes)
        {
            if ((GetNodePosition(node, map) - args.RelativePixelPosition).LengthSquared() > 14f * 14f)
                continue;

            NodePressed?.Invoke(node.Entry.Entity);
            args.Handle();
            return;
        }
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
            WoundableSeverity.Moderate => (Color.FromHex("#3A2A1E"), Color.FromHex("#B07A3A"), Color.FromHex("#E0B070")),
            WoundableSeverity.Severe or WoundableSeverity.Critical => (Color.FromHex("#3A1A1E"), Color.FromHex("#D06A73"), Color.FromHex("#E9A0A8")),
            WoundableSeverity.Loss => (Color.FromHex("#15151B"), Color.FromHex("#6F6F82"), Color.FromHex("#A8A8B8")),
            _ => (Color.FromHex("#4A2473"), Color.FromHex("#663399"), Color.FromHex("#B58CE6")),
        };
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
                return (0.5f, 0.53f);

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
                        return (0.5f, 0.10f);
                    case "Torso":
                        return (0.5f, 0.30f);
                    case "ArmLeft":
                        return (0.22f, 0.28f);
                    case "ArmRight":
                        return (0.78f, 0.28f);
                    case "HandLeft":
                        return (0.17f, 0.47f);
                    case "HandRight":
                        return (0.83f, 0.47f);
                    case "LegLeft":
                        return (0.37f, 0.72f);
                    case "LegRight":
                        return (0.63f, 0.72f);
                    case "FootLeft":
                        return (0.37f, 0.93f);
                    case "FootRight":
                        return (0.63f, 0.93f);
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
