using Godot;

/// <summary>
/// Чёрная дыра: обычное небесное тело (гравитация, орбиты - всё от CelestialBody) плюс сфера-линза
/// с шейдером Shaders/black_hole.gdshader, которая искривляет свет и рисует аккреционный диск.
///
/// Повесь на Node3D (готовая сцена - Scenes/BlackHole.tscn). Radius = радиус горизонта событий.
/// Наклони узел в редакторе, чтобы наклонить диск.
/// Настройки вида (диск, цвета, качество) - в LensMaterial > Shader Parameters.
///
/// СВЕТ ДИСКА. Раскалённый газ диска светит сильнее далёкого солнца: рядом с дырой (ближе LightRange)
/// включается тёплый направленный свет от неё, с тенями и лёгким мерцанием (газ неспокоен).
/// Направленный - потому что дыра далеко, и её лучи у планеты почти параллельны (как солнце на Земле).
/// </summary>
public partial class BlackHole : CelestialBody
{
    [ExportGroup("Black Hole")]
    [Export] public float LensRadiusFactor = 30f;   // на каком расстоянии (в радиусах горизонта) свет ещё заметно гнётся
    [Export] public ShaderMaterial LensMaterial;    // пусто = материал с настройками по умолчанию

    [ExportGroup("Disk Light")]
    [Export] public bool DiskLight = true;
    [Export] public Color DiskLightColor = new(1f, 0.68f, 0.42f);  // тёплый, как раскалённый газ
    [Export] public float DiskLightEnergy = 1.4f;
    [Export] public float LightRange = 150000f;      // ближе этого к дыре - светит (у края плавно гаснет)
    [Export] public float Flicker = 0.06f;           // сила мерцания (0 = ровный свет)
    [Export] public float ShadowDistance = 300f;     // до какого расстояния от камеры рисуются тени

    private const string ShaderPath = "res://Shaders/black_hole.gdshader";
    private DirectionalLight3D _light;

    public override void _Ready()
    {
        if (Radius <= 0f)
        {
            GD.PushWarning($"{Name}: задай Radius (радиус горизонта событий). Ставлю 300.");
            Radius = 300f;
        }
        base._Ready();

        // Радиусы в единицах меша (без масштаба узла)
        float baseScale = Mathf.Max(BaseScale.X, Mathf.Max(BaseScale.Y, BaseScale.Z));
        float horizon = Radius / baseScale;
        float lens = horizon * LensRadiusFactor;

        LensMaterial ??= new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        LensMaterial.SetShaderParameter("horizon_radius", horizon);
        LensMaterial.SetShaderParameter("lens_radius", lens);

        var lensMesh = new MeshInstance3D
        {
            Name = "Lens",
            Mesh = new SphereMesh { Radius = lens, Height = lens * 2f, RadialSegments = 48, Rings = 24 },
            MaterialOverride = LensMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(lensMesh);

        if (DiskLight)
        {
            _light = new DirectionalLight3D
            {
                Name = "DiskLight",
                LightColor = DiskLightColor,
                ShadowEnabled = true,
                DirectionalShadowMaxDistance = ShadowDistance,
                Visible = false,
            };
            AddChild(_light);
        }
    }

    public override void _Process(double delta)
    {
        if (_light == null || !Initialized) return;

        Camera3D cam = GetViewport().GetCamera3D();
        if (cam == null) return;

        // Расстояние до камеры - в double: дыра может быть очень далеко
        Vector3D toCam = GravitySystem.ToWorld(cam.GlobalPosition) - WorldPosition;
        double dist = toCam.Length();
        float fade = 1f - Mathf.SmoothStep(LightRange * 0.7f, LightRange, (float)dist);
        _light.Visible = fade > 0.001f && dist > 1.0;
        if (!_light.Visible) return;

        // Мерцание: две медленные волны разной частоты - газ диска то ярче, то тусклее
        float t = Time.GetTicksMsec() / 1000f;
        float flicker = 1f + Flicker * (Mathf.Sin(t * 0.7f) * 0.6f + Mathf.Sin(t * 1.9f + 1.3f) * 0.4f);
        _light.LightEnergy = DiskLightEnergy * fade * flicker;

        // Свет идёт от дыры к камере. Ставим его прямо у камеры (позиция направленному свету не важна,
        // но так GlobalTransform не зависит от масштаба далёкой дыры)
        Vector3 dir = (Vector3)toCam.Normalized();
        Vector3 upHint = Mathf.Abs(dir.Y) > 0.99f ? Vector3.Right : Vector3.Up;
        _light.GlobalTransform = new Transform3D(Basis.LookingAt(dir, upHint), cam.GlobalPosition);
    }
}
