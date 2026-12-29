using System.Numerics;
using Content.Shared.Backmen.Projectiles.ImpactMarks;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client.Backmen.Projectiles.ImpactMarks;

/// <summary>
/// Lightweight world-space impact sparks, dust and debris.
/// Rendered client-side to avoid spawning short-lived network entities for every hit.
/// </summary>
public sealed partial class ImpactParticleOverlay : Overlay
{
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private const int MaxParticles = 512;

    private readonly List<ImpactParticle> _particles = new();
    private readonly ParticleTexture _spark;
    private readonly ParticleTexture _rock;
    private readonly ParticleTexture _wood;
    private readonly ParticleTexture _glass;
    private readonly ParticleTexture _snow;
    private readonly ParticleTexture _smoke;

    public ImpactParticleOverlay()
    {
        IoCManager.InjectDependencies(this);

        var debris = _cache.GetResource<RSIResource>("/Textures/_Goobstation/Effects/impact_debris.rsi").RSI;
        _spark = new ParticleTexture(debris["spark_streak"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.515625f, 0.5f), new Vector2(0.09375f, 0.25f));
        _rock = new ParticleTexture(debris["rock"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.484375f, 0.515625f), new Vector2(0.09375f, 0.09375f));
        _wood = new ParticleTexture(debris["wood"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.515625f, 0.515625f), new Vector2(0.09375f, 0.21875f));
        _glass = new ParticleTexture(debris["glass"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.484375f, 0.515625f), new Vector2(0.09375f, 0.15625f));
        _snow = new ParticleTexture(debris["snow"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.484375f, 0.515625f), new Vector2(0.09375f, 0.09375f));

        var smoke = _cache.GetResource<RSIResource>("/Textures/Effects/chemsmoke.rsi").RSI;
        _smoke = new ParticleTexture(smoke["chemsmoke"].GetFrames(RsiDirection.South)[0],
            new Vector2(0.5f, 0.5f), new Vector2(1f, 1f));
    }

    private float Rand(float min, float max) => min + _random.NextFloat() * (max - min);

    private Vector2 RandVec(float min, float max) => new(Rand(min, max), Rand(min, max));

    public void AddImpact(
        MapCoordinates coordinates,
        Vector2 direction,
        Vector2 normal,
        ImpactDebrisKind debris,
        ImpactSmokeKind smoke,
        bool spawnDebris)
    {
        var origin = coordinates.Position + normal * 0.04f;

        if (smoke != ImpactSmokeKind.None)
        {
            var color = SmokeColor(smoke);
        var smokeCount = 2 + _random.Next(2);
            for (var i = 0; i < smokeCount; i++)
            {
            var velocity = normal * _random.NextFloat() * 0.45f
                               + direction * Rand(-0.25f, 0.25f)
                               + RandVec(-0.25f, 0.25f);
                Add(new ImpactParticle
                {
                    Texture = _smoke,
                    Position = origin + RandVec(-0.04f, 0.04f),
                    Velocity = velocity,
                    Color = color,
                    StartAlpha = 0.5f,
                    Age = 0f,
                    Lifetime = Rand(0.55f, 0.9f),
                    Width = 0.12f,
                    Height = 0.12f,
                    Growth = 1.8f,
                    Drag = 2.6f,
                    Rotation = _random.NextFloat() * MathF.Tau,
                    Spin = Rand(-1f, 1f),
                    MapId = coordinates.MapId,
                });
            }
        }

        if (!spawnDebris || debris == ImpactDebrisKind.None)
            return;

        if (debris == ImpactDebrisKind.Sparks)
        {
            var reflected = direction - 2f * Vector2.Dot(direction, normal) * normal;
            var count = 4 + _random.Next(4);
            for (var i = 0; i < count; i++)
            {
                var velocity = (reflected + normal * 0.6f).Normalized() * Rand(2.5f, 5f)
                               + RandVec(-1.1f, 1.1f);
                var directionAngle = MathF.Atan2(velocity.Y, velocity.X);
                Add(new ImpactParticle
                {
                    Texture = _spark,
                    Position = origin,
                    Velocity = velocity,
                    Color = Color.FromHex("#FFF1A8"),
                    StartAlpha = 0.95f,
                    Age = 0f,
                    Lifetime = Rand(0.14f, 0.3f),
                    Width = Rand(0.12f, 0.22f),
                    Height = Rand(0.025f, 0.045f),
                    Rotation = directionAngle,
                    Drag = 6f,
                    Gravity = -3f,
                    MapId = coordinates.MapId,
                });
            }

            return;
        }

        var (texture, colorHex, minSpeed, maxSpeed) = debris switch
        {
            ImpactDebrisKind.Rock => (_rock, "#8F7E68", 1.5f, 2.7f),
            ImpactDebrisKind.Wood => (_wood, "#A3875F", 1.5f, 2.7f),
            ImpactDebrisKind.Glass => (_glass, "#C8E9F5", 2.0f, 3.5f),
            ImpactDebrisKind.Snow => (_snow, "#EEF4FA", 1.2f, 2.2f),
            _ => (_rock, "#8F7E68", 1.5f, 2.7f),
        };

        var chunkCount = 2 + _random.Next(3);
        for (var i = 0; i < chunkCount; i++)
        {
            var velocity = normal * Rand(0.5f, 1.5f)
                           + direction * Rand(0.4f, 1.4f)
                           + RandVec(-0.7f, 0.7f);
            var size = Rand(0.055f, 0.09f);
            Add(new ImpactParticle
            {
                Texture = texture,
                Position = origin,
                Velocity = velocity.Normalized() * Rand(minSpeed, maxSpeed),
                Color = Color.FromHex(colorHex),
                StartAlpha = 1f,
                Age = 0f,
                Lifetime = Rand(0.35f, 0.6f),
                Width = size,
                Height = size,
                Rotation = _random.NextFloat() * MathF.Tau,
                Spin = Rand(-10f, 10f),
                Drag = 3.5f,
                Gravity = -2.5f,
                MapId = coordinates.MapId,
            });
        }
    }

    private void Add(ImpactParticle particle)
    {
        if (_particles.Count >= MaxParticles)
            _particles.RemoveRange(0, Math.Max(1, _particles.Count - MaxParticles + 1));

        _particles.Add(particle);
    }

    private static Color SmokeColor(ImpactSmokeKind smoke)
    {
        return smoke switch
        {
            ImpactSmokeKind.Rock => Color.FromHex("#8F7E68"),
            ImpactSmokeKind.Wood => Color.FromHex("#A3875F"),
            ImpactSmokeKind.Snow => Color.FromHex("#EEF4FA"),
            _ => Color.FromHex("#A8A8A8"),
        };
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var dt = args.DeltaSeconds;
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var particle = _particles[i];
            particle.Age += dt;
            if (particle.Age >= particle.Lifetime)
            {
                _particles.RemoveAt(i);
                continue;
            }

            particle.Velocity += new Vector2(0f, particle.Gravity) * dt;
            particle.Velocity *= MathF.Max(0f, 1f - particle.Drag * dt);
            particle.Position += particle.Velocity * dt;
            particle.Rotation += particle.Spin * dt;
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        foreach (var particle in _particles)
        {
            if (particle.MapId != args.MapId)
                continue;
            if (!args.WorldBounds.Contains(particle.Position))
                continue;

            var progress = particle.Age / particle.Lifetime;
            var alpha = particle.StartAlpha * MathF.Pow(MathF.Max(0f, 1f - progress), 1.35f);
            if (alpha <= 0.001f)
                continue;

            var size = particle.Growth > 0f
                ? 1f + (particle.Growth - 1f) * progress
                : 1f;
            var visibleSize = new Vector2(particle.Width * size, particle.Height * size);
            var texture = particle.Texture;
            var fullSize = new Vector2(visibleSize.X / texture.UvSize.X, visibleSize.Y / texture.UvSize.Y);
            var quadOffset = new Vector2(0.5f - texture.UvCenter.X, texture.UvCenter.Y - 0.5f) * fullSize;
            var transform = Matrix3x2.CreateScale(fullSize)
                            * Matrix3x2.CreateTranslation(quadOffset)
                            * Matrix3x2.CreateRotation(particle.Rotation)
                            * Matrix3x2.CreateTranslation(particle.Position);

            handle.SetTransform(transform);
            handle.DrawTextureRect(
                texture.Texture,
                new Box2(-0.5f, -0.5f, 0.5f, 0.5f),
                particle.Color.WithAlpha(alpha));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private sealed class ImpactParticle
    {
        public ParticleTexture Texture = default!;
        public MapId MapId;
        public Vector2 Position;
        public Vector2 Velocity;
        public Color Color;
        public float StartAlpha;
        public float Age;
        public float Lifetime;
        public float Width;
        public float Height;
        public float Growth;
        public float Drag;
        public float Gravity;
        public float Rotation;
        public float Spin;
    }

    private sealed class ParticleTexture(Texture texture, Vector2 uvCenter, Vector2 uvSize)
    {
        public readonly Texture Texture = texture;
        public readonly Vector2 UvCenter = uvCenter;
        public readonly Vector2 UvSize = uvSize;
    }
}
