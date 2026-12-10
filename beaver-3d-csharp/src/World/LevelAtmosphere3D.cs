#nullable enable

using Godot;

namespace Beaver3D.World;

/// <summary>
/// Mejora gráfica por mundo: tonemapping ACES, SSAO/SSIL, glow, niebla volumétrica con rayos de luz,
/// luz de relleno suave, sombras de 4 cascadas y partículas ambientales que siguen a la cámara
/// (luciérnagas en el bosque, motas espirituales en la ciudad nocturna, nieve en las cumbres).
/// Duplica el Environment de la escena en tiempo de ejecución para no alterar los recursos guardados.
/// </summary>
#if GODOT4_1_OR_GREATER
[GlobalClass]
#endif
public partial class LevelAtmosphere3D : Node
{
    public enum AtmosphereTheme
    {
        Forest = 0,
        Nocturne = 1,
        Frost = 2
    }

    [Export] public AtmosphereTheme Theme { get; set; } = AtmosphereTheme.Forest;
    [Export(PropertyHint.Range, "0.0,2.0,0.05")] public float ParticleDensity { get; set; } = 1.0f;
    [Export] public bool EnableVolumetricFog { get; set; } = true;
    [Export] public bool EnableScreenSpaceEffects { get; set; } = true;
    [Export] public bool AddFillLight { get; set; } = true;

    private Node3D? _particleAnchor;

    public override void _Ready()
    {
        CallDeferred(MethodName.ApplyAtmosphere);
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_particleAnchor) || _particleAnchor == null)
        {
            return;
        }

        Camera3D? cam = GetViewport()?.GetCamera3D();
        if (cam != null)
        {
            _particleAnchor.GlobalPosition = cam.GlobalPosition;
        }
    }

    private void ApplyAtmosphere()
    {
        Node root = GetParent() ?? this;
        WorldEnvironment? worldEnv = FindFirst<WorldEnvironment>(root);
        DirectionalLight3D? sun = FindFirst<DirectionalLight3D>(root);

        if (worldEnv?.Environment != null)
        {
            Godot.Environment env = (Godot.Environment)worldEnv.Environment.Duplicate();
            ConfigureEnvironment(env);
            worldEnv.Environment = env;
        }

        if (sun != null)
        {
            ConfigureSun(sun);
            if (AddFillLight)
            {
                CreateFillLight(root, sun);
            }
        }

        if (ParticleDensity > 0.01f)
        {
            CreateAmbientParticles();
        }
    }

    private void ConfigureEnvironment(Godot.Environment env)
    {
        env.TonemapMode = Godot.Environment.ToneMapper.Aces;
        env.TonemapWhite = 6.0f;
        env.AdjustmentEnabled = true;
        env.GlowEnabled = true;
        env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight;
        env.GlowHdrThreshold = 0.9f;

        if (EnableScreenSpaceEffects)
        {
            env.SsaoEnabled = true;
            env.SsaoRadius = 1.4f;
            env.SsaoIntensity = 1.6f;
            env.SsaoPower = 1.4f;
            env.SsilEnabled = true;
            env.SsilRadius = 4.0f;
        }

        env.VolumetricFogEnabled = EnableVolumetricFog;
        env.VolumetricFogLength = 90.0f;
        env.VolumetricFogDetailSpread = 2.0f;

        switch (Theme)
        {
            case AtmosphereTheme.Forest:
                env.TonemapExposure = 1.0f;
                env.AdjustmentContrast = 1.07f;
                env.AdjustmentSaturation = 1.14f;
                env.GlowIntensity = 0.55f;
                env.GlowBloom = 0.04f;
                env.SsilIntensity = 0.75f;
                env.VolumetricFogDensity = 0.010f;
                env.VolumetricFogAlbedo = new Color(0.86f, 0.95f, 0.88f);
                env.VolumetricFogAnisotropy = 0.62f;
                break;

            case AtmosphereTheme.Nocturne:
                env.TonemapExposure = 1.12f;
                env.AdjustmentContrast = 1.10f;
                env.AdjustmentSaturation = 1.18f;
                env.GlowIntensity = 0.95f;
                env.GlowBloom = 0.09f;
                env.SsilIntensity = 0.55f;
                env.VolumetricFogDensity = 0.018f;
                env.VolumetricFogAlbedo = new Color(0.58f, 0.48f, 0.86f);
                env.VolumetricFogEmission = new Color(0.04f, 0.02f, 0.08f);
                env.VolumetricFogEmissionEnergy = 1.0f;
                env.VolumetricFogAnisotropy = 0.45f;
                break;

            case AtmosphereTheme.Frost:
                env.TonemapExposure = 0.92f;
                env.AdjustmentContrast = 1.06f;
                env.AdjustmentSaturation = 1.06f;
                env.GlowIntensity = 0.6f;
                env.GlowBloom = 0.05f;
                env.SsilIntensity = 0.65f;
                env.VolumetricFogDensity = 0.013f;
                env.VolumetricFogAlbedo = new Color(0.92f, 0.96f, 1.0f);
                env.VolumetricFogAnisotropy = 0.5f;
                break;
        }
    }

    private void ConfigureSun(DirectionalLight3D sun)
    {
        sun.ShadowEnabled = true;
        sun.ShadowBlur = 1.6f;
        sun.LightAngularDistance = 0.6f;
        sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        sun.DirectionalShadowBlendSplits = true;
        sun.DirectionalShadowMaxDistance = 85.0f;
        sun.LightVolumetricFogEnergy = Theme == AtmosphereTheme.Nocturne ? 1.4f : 1.1f;
    }

    private void CreateFillLight(Node root, DirectionalLight3D sun)
    {
        if (root.GetNodeOrNull("AtmosphereFillLight") != null)
        {
            return;
        }

        Color fillColor = Theme switch
        {
            AtmosphereTheme.Forest => new Color(0.62f, 0.78f, 1.0f),
            AtmosphereTheme.Nocturne => new Color(0.55f, 0.42f, 1.0f),
            _ => new Color(0.70f, 0.86f, 1.0f)
        };

        DirectionalLight3D fill = new()
        {
            Name = "AtmosphereFillLight",
            LightColor = fillColor,
            LightEnergy = Theme == AtmosphereTheme.Nocturne ? 0.32f : 0.24f,
            ShadowEnabled = false,
            LightSpecular = 0.1f,
            LightVolumetricFogEnergy = 0.0f
        };
        root.AddChild(fill);

        // Rim/fill light from the opposite horizontal side of the sun, angled slightly downward.
        Vector3 sunDir = -sun.GlobalTransform.Basis.Z;
        Vector3 fillDir = new Vector3(-sunDir.X, -0.35f, -sunDir.Z);
        if (fillDir.LengthSquared() < 0.01f)
        {
            fillDir = new Vector3(0.3f, -0.35f, 0.6f);
        }

        fillDir = fillDir.Normalized();
        Vector3 up = Mathf.Abs(fillDir.Dot(Vector3.Up)) > 0.95f ? Vector3.Forward : Vector3.Up;
        fill.GlobalTransform = Transform3D.Identity.LookingAt(fillDir, up);
    }

    private void CreateAmbientParticles()
    {
        _particleAnchor = new Node3D { Name = "AtmosphereParticleAnchor" };
        AddChild(_particleAnchor);

        ParticleProcessMaterial process = new()
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(20f, 7f, 20f),
            Spread = 180f,
            TurbulenceEnabled = true,
            TurbulenceNoiseScale = 4.5f
        };

        StandardMaterial3D drawMat = new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };

        int amount;
        float lifetime;
        float quadSize;
        Gradient ramp = new();

        switch (Theme)
        {
            case AtmosphereTheme.Forest:
                amount = 110;
                lifetime = 7.0f;
                quadSize = 0.09f;
                process.Gravity = new Vector3(0f, 0.03f, 0f);
                process.InitialVelocityMin = 0.05f;
                process.InitialVelocityMax = 0.3f;
                process.TurbulenceNoiseStrength = 0.6f;
                process.ScaleMin = 0.5f;
                process.ScaleMax = 1.2f;
                drawMat.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                ramp.Offsets = new[] { 0f, 0.2f, 0.5f, 0.8f, 1f };
                ramp.Colors = new[]
                {
                    new Color(1f, 0.95f, 0.5f, 0f),
                    new Color(1f, 0.95f, 0.5f, 0.9f),
                    new Color(0.75f, 1f, 0.45f, 0.35f),
                    new Color(1f, 0.92f, 0.45f, 0.9f),
                    new Color(1f, 0.95f, 0.5f, 0f)
                };
                break;

            case AtmosphereTheme.Nocturne:
                amount = 140;
                lifetime = 6.5f;
                quadSize = 0.08f;
                process.Gravity = new Vector3(0f, 0.18f, 0f);
                process.InitialVelocityMin = 0.05f;
                process.InitialVelocityMax = 0.25f;
                process.TurbulenceNoiseStrength = 0.8f;
                process.ScaleMin = 0.5f;
                process.ScaleMax = 1.4f;
                drawMat.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                ramp.Offsets = new[] { 0f, 0.25f, 0.75f, 1f };
                ramp.Colors = new[]
                {
                    new Color(0.65f, 0.45f, 1f, 0f),
                    new Color(0.7f, 0.5f, 1f, 0.85f),
                    new Color(0.4f, 0.85f, 1f, 0.6f),
                    new Color(0.4f, 0.85f, 1f, 0f)
                };
                break;

            default:
                amount = 260;
                lifetime = 6.0f;
                quadSize = 0.075f;
                process.Gravity = new Vector3(0.15f, -1.3f, 0.05f);
                process.InitialVelocityMin = 0.1f;
                process.InitialVelocityMax = 0.45f;
                process.TurbulenceNoiseStrength = 0.45f;
                process.ScaleMin = 0.6f;
                process.ScaleMax = 1.5f;
                drawMat.BlendMode = BaseMaterial3D.BlendModeEnum.Mix;
                ramp.Offsets = new[] { 0f, 0.12f, 0.85f, 1f };
                ramp.Colors = new[]
                {
                    new Color(1f, 1f, 1f, 0f),
                    new Color(0.96f, 0.98f, 1f, 0.9f),
                    new Color(0.92f, 0.96f, 1f, 0.8f),
                    new Color(0.92f, 0.96f, 1f, 0f)
                };
                break;
        }

        process.ColorRamp = new GradientTexture1D { Gradient = ramp };

        GpuParticles3D particles = new()
        {
            Name = "AmbientParticles",
            Amount = Mathf.Max(8, Mathf.RoundToInt(amount * ParticleDensity)),
            Lifetime = lifetime,
            Preprocess = lifetime,
            LocalCoords = false,
            ProcessMaterial = process,
            DrawPass1 = new QuadMesh { Size = new Vector2(quadSize, quadSize), Material = drawMat },
            VisibilityAabb = new Aabb(new Vector3(-24f, -12f, -24f), new Vector3(48f, 24f, 48f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _particleAnchor.AddChild(particles);
    }

    private static T? FindFirst<T>(Node root) where T : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is T match)
            {
                return match;
            }
        }

        foreach (Node child in root.GetChildren())
        {
            T? nested = FindFirst<T>(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }
}
