using Godot;
using System.Collections.Generic;

/// <summary>
/// Корабль. Повесь на корневой узел модели корабля (ship_greybox2).
///
/// СИСТЕМА ОТСЧЁТА. Пока игрок внутри (в цилиндре Interior*), он двигается и поворачивается вместе с кораблём,
/// как бы тот ни двигался. Внутри своя гравитация "к полу" (ось -Y корабля), её можно выключить.
/// Чтобы корабль стоял на планете и двигался вместе с ней, сделай его дочерним узлом планеты.
///
/// ИНТЕРАКТИВ (наведи прицел и нажми E):
///   - терминал у подножия корабля: "Подняться на борт" (переносит на крышу, к внешнему люку);
///   - внешний люк на крыше: открыть / закрыть / изнутри - "Выбраться наружу";
///   - кольцо вокруг люка снаружи: "Спуститься на землю";
///   - люки в полах палуб: открыть / закрыть (наведись на люк или на перила вокруг шахты);
///   - пульт на мостике: включить / выключить гравитацию (экраны меняют цвет);
///   - пульт в инженерном отсеке: включить / выключить свет.
///
/// Ещё при запуске: коллизии из Блендера становятся двусторонними, из маркера LadderZone делается лестница,
/// на места светильников (Lights_*) ставятся настоящие источники света.
///
/// Имена узлов (Hatch_Outer, Br_MainConsole...) - из модели. Если переименуешь в Блендере - поправь здесь.
/// </summary>
public partial class Ship : Node3D
{
    [ExportGroup("Gravity")]
    [Export] public bool GravityOn = true;           // искусственная гравитация
    [Export] public float Gravity = 9.8f;            // её сила, м/с²
    [Export] public bool FeelOutsideGravity = true;  // при выключенной гравитации чувствовать планету рядом (если корабль стоит на ней)

    [ExportGroup("Interior")]
    // Внутренний объём - цилиндр вдоль оси Y корабля (в координатах корабля). Значения - под ship_greybox.
    [Export] public float InteriorRadius = 2.8f;
    [Export] public float InteriorBottom = 0f;
    [Export] public float InteriorTop = 13.9f;

    [ExportGroup("Boarding")]
    [Export] public float TopHatchHeight = 14.28f;   // высота верха закрытого внешнего люка (в координатах корабля)
    [Export] public float TerminalDistance = 5f;     // как далеко от оси корабля стоит терминал посадки
    [Export] public float AirlockFloor = 11.6f;      // низ шлюза: спустился ниже (на мостик) - внешний люк закрывается сам

    [ExportGroup("Docking")]
    // Корабль сам встаёт на маркер MountMarkerName той планеты, где стоит (становится её дочерним узлом
    // и двигается вместе с ней). При старте - на домашнюю. Планеты ищутся по имени узла в сцене.
    [Export] public string HomePlanetName = "Planet";
    [Export] public string AlienPlanetName = "AlienPlanet";
    [Export] public string MountMarkerName = "ShipMount";

    [ExportGroup("Lights")]
    [Export] public bool LightsOn = true;
    [Export] public Color LightColor = new(1f, 0.93f, 0.82f);
    [Export] public float LightEnergy = 1.4f;

    [ExportGroup("Model")]
    [Export] public bool DoubleSidedCollision = true;
    [Export] public bool RemoveRailings = true;             // убрать перила вокруг шахты (и модель, и коллизию)
    // Носовой конус в модели - со сплошными "крышками" сверху и снизу, они закрывают проход через шлюз.
    // Убираем крышки (остаётся только боковая поверхность) и даём конусу коллизию, чтобы на нём можно было стоять.
    [Export] public bool OpenNoseCone = true;
    [Export] public string NoseConeName = "NoseCone";
    [Export] public string LadderMarkerName = "LadderZone";  // пустышка в модели: её размер = размер зоны лестницы
    // У противовеса (нижней части) в модели нет коллизии - добавляем цилиндр, чтобы сквозь него нельзя было пройти
    [Export] public bool AddCounterweightCollider = true;
    [Export] public float CounterweightRadius = 3.2f;
    [Export] public float CounterweightBottom = -8.5f;  // в координатах корабля
    [Export] public float CounterweightTop = -0.9f;

    // ---- движение корабля за последний кадр физики (для игрока внутри) ----
    public Vector3 FrameTranslation { get; private set; }               // сдвиг за кадр
    public Basis FrameRotation { get; private set; } = Basis.Identity;  // поворот за кадр
    public Vector3 Velocity { get; private set; }                       // скорость (м/с)
    public Vector3 AngularVelocity { get; private set; }                // скорость вращения (рад/с)

    /// <summary>Все корабли на сцене.</summary>
    public static readonly List<Ship> All = new();

    /// <summary>Планета, на которой стоит корабль (или null - висит в космосе).</summary>
    public CelestialBody DockedAt { get; private set; }

    // Цвета экранов пульта: гравитация включена / выключена
    private static readonly Color ScreenOnColor = new(0.11f, 0.89f, 1f);
    private static readonly Color ScreenOffColor = new(1f, 0.5f, 0.1f);

    private Vector3D _prevWorld;  // прошлая позиция - в мировых координатах, чтобы сдвиги центра мира не считались движением
    private Basis _prevBasis;
    private bool _hasPrev;

    private SlidingHatch _outerHatch;
    private ShipLadder _ladder;
    private readonly List<OmniLight3D> _lights = new();
    private readonly List<StandardMaterial3D> _lightPanels = new();  // светящиеся панели на потолке
    private StandardMaterial3D _consoleScreen;                       // экраны пульта на мостике
    private Vector3 _terminalLocal;                                  // где стоит терминал (в координатах корабля)
    private bool _terminalPlaced;
    private Node3D _terminal;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        // После GravitySystem (-100: двигает планеты), но до игрока (0): игрок должен знать, как сдвинулся корабль
        ProcessPhysicsPriority = -50;

        if (DoubleSidedCollision) MakeCollisionDoubleSided();
        if (AddCounterweightCollider) CreateCounterweightCollider();
        if (RemoveRailings)
            foreach (Node n in FindChildren("*Railing*", "", true, false)) n.QueueFree();
        if (OpenNoseCone) OpenNoseConeCaps();

        if (FindChild(LadderMarkerName, true, false) is Node3D marker) CreateLadder(marker);
        else GD.PushWarning($"{Name}: не нашёл маркер лестницы \"{LadderMarkerName}\".");

        SetupLights();
        SetupHatches();
        SetupConsoles();

        // Встать на домашнюю планету. Отложенно: пока сцена собирается, менять родителя узла нельзя.
        Callable.From(DockAtStart).CallDeferred();
    }

    public override void _PhysicsProcess(double delta)
    {
        TrackMotion((float)delta);

        // Терминал ставим, когда планеты уже на своих местах: ищем землю лучом вниз
        if (!_terminalPlaced && GravitySystem.IsInitialized) PlaceTerminal();

        // Внешний люк закрывается сам, когда игрок на борту спустился из шлюза ниже (на мостик)
        if (_outerHatch != null && _outerHatch.IsOpen && GravitySystem.Anchor is SpacePlayer p
            && p.Ship == this && ToLocal(p.GlobalPosition).Y < AirlockFloor)
            _outerHatch.SetOpen(false);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // Для проверки: гравитация с клавиатуры (то же, что кнопка на пульте)
        if (e.IsActionPressed(Controls.ShipGravity) && !e.IsEcho()) SetGravity(!GravityOn);
    }

    /// <summary>Считаем, как корабль сдвинулся и повернулся за кадр (в мировых координатах).</summary>
    private void TrackMotion(float dt)
    {
        Vector3D world = GravitySystem.ToWorld(GlobalPosition);
        Basis basis = GlobalTransform.Basis.Orthonormalized();

        if (_hasPrev)
        {
            FrameTranslation = (Vector3)(world - _prevWorld);
            FrameRotation = (basis * _prevBasis.Inverse()).Orthonormalized();

            // Скорость. Если корабль просто переставили (телепорт), скорость не трогаем.
            if (FrameTranslation.Length() < 500f * dt) Velocity = FrameTranslation / dt;

            Quaternion q = FrameRotation.GetRotationQuaternion();
            float angle = q.GetAngle();
            AngularVelocity = angle > 1e-7f ? q.GetAxis() * (angle / dt) : Vector3.Zero;
        }

        else
        {
            // первый кадр или сразу после перестановки корабля: движения не было
            FrameTranslation = Vector3.Zero;
            FrameRotation = Basis.Identity;
            Velocity = Vector3.Zero;
            AngularVelocity = Vector3.Zero;
        }

        _hasPrev = true;
        _prevWorld = world;
        _prevBasis = basis;
    }

    // =====================================================================
    //  Стыковка к планете и временный прыжок
    // =====================================================================

    private void DockAtStart()
    {
        // Уже стоит внутри планеты (например, положили его дочерним узлом в редакторе) - так и оставляем
        if (GetParent() is CelestialBody parent) { DockedAt = parent; return; }
        if (FindPlanet(HomePlanetName) is CelestialBody home) Dock(home, carryPlayer: false);
    }

    private CelestialBody FindPlanet(string name) =>
        string.IsNullOrEmpty(name) ? null : GetTree().CurrentScene?.FindChild(name, true, false) as CelestialBody;

    /// <summary>Маркер стоянки в модели планеты (не в другом корабле).</summary>
    private Node3D FindMount(CelestialBody planet)
    {
        foreach (Node n in planet.FindChildren(MountMarkerName, "Node3D", true, false))
        {
            bool inShip = false;
            for (Node p = n.GetParent(); p != null && p != planet; p = p.GetParent())
                if (p is Ship) { inShip = true; break; }
            if (!inShip) return (Node3D)n;
        }
        return null;
    }

    /// <summary>
    /// Ставит корабль на маркер стоянки планеты: корабль становится дочерним узлом планеты и двигается вместе с ней.
    /// carryPlayer: игрок внутри корабля переносится вместе с ним (на то же место внутри).
    /// </summary>
    public void Dock(CelestialBody planet, bool carryPlayer)
    {
        var player = GravitySystem.Anchor as SpacePlayer;
        bool carry = carryPlayer && player != null && player.Ship == this;
        Transform3D playerInShip = carry ? GlobalTransform.AffineInverse() * player.GlobalTransform : Transform3D.Identity;

        // Центр мира - прямо в планету назначения: она становится "рядом" (без уменьшения scaled space),
        // и все координаты считаются точно
        if (carryPlayer && planet.Initialized) GravitySystem.ShiftOrigin(planet.WorldPosition);

        // Где стоять: маркер стоянки относительно самой планеты (нет маркера - на северном полюсе над поверхностью)
        Node3D mount = FindMount(planet);
        Transform3D local = mount != null
            ? planet.GlobalTransform.AffineInverse() * mount.GlobalTransform
            : new Transform3D(Basis.Identity, Vector3.Up * (planet.Radius + 12f));

        if (GetParent() != planet)
        {
            if (GetParent() != null) Reparent(planet, false);
            else planet.AddChild(this);
        }
        Transform = local;
        DockedAt = planet;
        _hasPrev = false;  // перестановка - не движение: игрок внутри не должен "улететь"

        if (carry) player.TeleportTo(GlobalTransform * playerInShip);

        // Терминал посадки - заново, на земле новой планеты
        _terminal?.QueueFree();
        _terminal = null;
        _terminalPlaced = false;
    }

    /// <summary>Временный прыжок (пока нет полёта): корабль с игроком переносится на другую планету в темноте.</summary>
    private void JumpTo(CelestialBody planet)
    {
        if (planet == null) return;
        ScreenFade.Run(() => Dock(planet, carryPlayer: true), fadeOut: 0.8f, hold: 0.6f, fadeIn: 1.2f);
    }

    // =====================================================================
    //  Для игрока
    // =====================================================================

    /// <summary>Точка сцены внутри корабля?</summary>
    public bool Contains(Vector3 scenePos)
    {
        Vector3 local = GlobalTransform.AffineInverse() * scenePos;
        return local.Y >= InteriorBottom && local.Y <= InteriorTop
            && local.X * local.X + local.Z * local.Z <= InteriorRadius * InteriorRadius;
    }

    /// <summary>Корабль, внутри которого точка (или null).</summary>
    public static Ship FindContaining(Vector3 scenePos)
    {
        foreach (var ship in All)
            if (IsInstanceValid(ship) && ship.IsInsideTree() && ship.Contains(scenePos)) return ship;
        return null;
    }

    /// <summary>Скорость точки корабля (с учётом его вращения).</summary>
    public Vector3 PointVelocity(Vector3 scenePos) => Velocity + AngularVelocity.Cross(scenePos - GlobalPosition);

    /// <summary>Гравитация внутри корабля.</summary>
    public Vector3 GravityAt(Vector3 scenePos)
    {
        if (GravityOn) return -GlobalTransform.Basis.Y.Normalized() * Gravity;
        if (!FeelOutsideGravity) return Vector3.Zero;

        Vector3D world = GravitySystem.ToWorld(scenePos);
        return GravitySystem.GravityAt(world, GravitySystem.FindFrame(world));
    }

    public void SetGravity(bool on)
    {
        GravityOn = on;
        if (_consoleScreen != null) _consoleScreen.Emission = on ? ScreenOnColor : ScreenOffColor;
    }

    public void SetLights(bool on)
    {
        LightsOn = on;
        foreach (var light in _lights) light.Visible = on;
        foreach (var panel in _lightPanels) panel.EmissionEnabled = on;
    }

    // =====================================================================
    //  Посадка: терминал внизу, крыша, люк
    // =====================================================================

    /// <summary>Где стоять на крыше: прямо на закрытом внешнем люке.</summary>
    private Vector3 TopStandPoint(SpacePlayer p) => ToGlobal(new Vector3(0f, TopHatchHeight + p.StandHeight, 0f));

    /// <summary>Где стоять на земле: перед терминалом.</summary>
    private Vector3 GroundStandPoint(SpacePlayer p) => ToGlobal(_terminalLocal + new Vector3(0f, p.StandHeight, 1.4f));

    /// <summary>Подняться на крышу (в темноте люк закрывается, чтобы встать на него).</summary>
    private void BoardFromGround(SpacePlayer p) => ScreenFade.Run(() =>
    {
        _outerHatch?.SetOpen(false, animate: false);
        p.Teleport(TopStandPoint(p), GlobalTransform.Basis.X);
    });

    /// <summary>Спуститься с крыши на землю к терминалу.</summary>
    private void DescendToGround(SpacePlayer p) => ScreenFade.Run(() =>
        p.Teleport(GroundStandPoint(p), -GlobalTransform.Basis.Z));

    /// <summary>
    /// С крыши - внутрь: в темноте игрок оказывается на лестнице в шлюзе, люк над ним открыт.
    /// Когда экран светлеет, люк плавно закрывается над головой.
    /// </summary>
    private void ClimbIn(SpacePlayer p) => ScreenFade.Run(() =>
    {
        _outerHatch.SetOpen(true, animate: false);
        if (_ladder != null)
        {
            p.Teleport(_ladder.ToGlobal(new Vector3(0f, _ladder.HalfHeight - 1.2f, 0f)), -_ladder.FacingWorld);
            p.GrabLadder(_ladder);
        }

        Tween close = CreateTween();
        close.TweenInterval(0.7f);
        close.TweenCallback(Callable.From(() => { if (p.Ship == this) _outerHatch.SetOpen(false); }));
    });

    /// <summary>Выбраться из шлюза на крышу (люк за спиной закрывается).</summary>
    private void ClimbOut(SpacePlayer p) => ScreenFade.Run(() =>
    {
        _outerHatch.SetOpen(false, animate: false);
        p.Teleport(TopStandPoint(p), GlobalTransform.Basis.X);
    });

    private void SetupHatches()
    {
        // Внешний люк: в модели стоит закрытым, открывается - отъезжает вбок по крыше
        if (FindChild("Hatch_Outer", true, false) is Node3D outer)
        {
            _outerHatch = new SlidingHatch(outer, outer.Position, outer.Position + new Vector3(1.75f, 0.02f, 0f), startOpen: false);
            // Снаружи: открыть и сразу спуститься на лестницу. Изнутри: открыть, потом выбраться наружу.
            RegisterColliders(outer, new ActionInteractable(
                p => p.Ship == this
                    ? (_outerHatch.IsOpen ? "Выбраться наружу" : "Открыть люк")
                    : (_outerHatch.IsOpen ? "Спуститься в шлюз" : "Открыть люк и спуститься"),
                p =>
                {
                    if (p.Ship != this) ClimbIn(p);
                    else if (!_outerHatch.IsOpen) _outerHatch.SetOpen(true);
                    else ClimbOut(p);
                }));

            // Кольцо и стенки шлюза: снаружи - спуститься на землю, изнутри (если люк открыт) - выбраться наружу
            var ring = new ActionInteractable(
                p => p.Ship != this ? "Спуститься на землю" : _outerHatch.IsOpen ? "Выбраться наружу" : null,
                p => { if (p.Ship != this) DescendToGround(p); else if (_outerHatch.IsOpen) ClimbOut(p); });
            RegisterByPattern("COL_DockRing*", ring);
            RegisterByPattern("COL_Airlock*", ring);
            RegisterByPattern("DockingRing*", ring);  // для первой версии модели (там коллизия на самом меше)
        }

        // Люки в полах палуб: в модели лежат сдвинутыми в сторону (открыты), закрываются - съезжают на шахту
        foreach (string hatchName in new[] { "Hatch_Living", "Hatch_Lab", "Hatch_Bridge" })
        {
            if (FindChild(hatchName, true, false) is not Node3D node) continue;
            var open = node.Position;
            var closed = new Vector3(0f, open.Y, 0f);   // ровно над шахтой (она по оси корабля)
            var hatch = new SlidingHatch(node, closed, open, startOpen: true);

            // Открытый люк лежит в полу, на него не навестись - поэтому над дырой невидимая зона для прицела
            var hole = new Area3D
            {
                Name = hatchName + "_Hole",
                Position = closed,
                Monitoring = false,  // сама ничего не отслеживает, только ловит луч прицела
                CollisionMask = 0,
            };
            hole.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.75f, Height = 0.3f } });
            node.GetParent().AddChild(hole);

            // Закрыть нельзя, если игрок стоит (или висит на лестнице) прямо в проёме - люк его прищемит
            bool InTheWay(SpacePlayer p)
            {
                Vector3 local = hole.ToLocal(p.GlobalPosition);
                return Mathf.Abs(local.Y) < 1.1f && new Vector2(local.X, local.Z).Length() < 1.2f;
            }

            var toggle = new ActionInteractable(
                p => hatch.IsOpen ? (InTheWay(p) ? "Отойди от проёма, чтобы закрыть люк" : "Закрыть люк") : "Открыть люк",
                p => { if (!hatch.IsOpen || !InTheWay(p)) hatch.SetOpen(!hatch.IsOpen); });
            RegisterColliders(node, toggle); // на сам люк
            Interactables.Register(hole, toggle);
        }
    }

    /// <summary>Терминал посадки у подножия корабля: ставим на землю (луч вниз из точки рядом с кораблём).</summary>
    private void PlaceTerminal()
    {
        _terminalPlaced = true;

        Vector3 down = -GlobalTransform.Basis.Y.Normalized();
        Vector3 from = ToGlobal(new Vector3(0f, -9f, TerminalDistance));
        var query = PhysicsRayQueryParameters3D.Create(from, from + down * 40f);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _terminalLocal = hit.Count > 0
            ? ToLocal(hit["position"].AsVector3())
            : new Vector3(0f, -12f, TerminalDistance);

        var terminal = new Node3D { Name = "BoardingTerminal", Position = _terminalLocal };
        AddChild(terminal);
        _terminal = terminal;

        // Корпус терминала
        var bodyMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.14f, 0.17f), Metallic = 0.6f, Roughness = 0.4f };
        var size = new Vector3(0.6f, 1.3f, 0.4f);
        terminal.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = bodyMaterial },
            Position = new Vector3(0f, size.Y / 2f, 0f),
        });

        // Светящийся экран спереди (наружу от корабля), чуть наклонён
        var screenMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.05f, 0.2f, 0.25f),
            EmissionEnabled = true,
            Emission = ScreenOnColor,
            EmissionEnergyMultiplier = 3f,
        };
        var screen = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.46f, 0.3f), Material = screenMaterial },
            Position = new Vector3(0f, 1.05f, size.Z / 2f + 0.005f),
            RotationDegrees = new Vector3(-12f, 0f, 0f),
        };
        terminal.AddChild(screen);

        // Экран мягко "дышит" - видно издалека, что с терминалом можно что-то сделать
        Tween pulse = terminal.CreateTween().SetLoops();
        pulse.TweenProperty(screenMaterial, "emission_energy_multiplier", 1.5f, 1.2f).SetTrans(Tween.TransitionType.Sine);
        pulse.TweenProperty(screenMaterial, "emission_energy_multiplier", 3.5f, 1.2f).SetTrans(Tween.TransitionType.Sine);

        // Немного света на землю вокруг
        terminal.AddChild(new OmniLight3D
        {
            Position = new Vector3(0f, 1.2f, 0.6f),
            LightColor = ScreenOnColor,
            LightEnergy = 0.6f,
            OmniRange = 3.5f,
        });

        // Коллизия: чтобы на терминал можно было навестись и чтобы сквозь него нельзя было пройти
        var body = new StaticBody3D { Position = new Vector3(0f, size.Y / 2f, 0f) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        terminal.AddChild(body);
        Interactables.Register(body, new ActionInteractable(_ => "Подняться на борт", BoardFromGround));
    }

    // =====================================================================
    //  Пульты, свет
    // =====================================================================

    private void SetupConsoles()
    {
        // Мостик: гравитация. Экраны пульта светятся голубым (вкл) или оранжевым (выкл).
        var gravity = new ActionInteractable(
            _ => GravityOn ? "Выключить гравитацию" : "Включить гравитацию",
            _ => SetGravity(!GravityOn));
        if (FindChild("Br_MainConsole", true, false) is Node console) RegisterColliders(console, gravity);
        if (FindChild("Br_MainScreens", true, false) is MeshInstance3D screens)
        {
            RegisterColliders(screens, gravity);
            _consoleScreen = OwnMaterial(screens);
        }
        SetGravity(GravityOn);

        // Инженерный отсек: свет
        var lights = new ActionInteractable(
            _ => LightsOn ? "Выключить свет" : "Включить свет",
            _ => SetLights(!LightsOn));
        if (FindChild("Eng_ControlPanel", true, false) is Node panel) RegisterColliders(panel, lights);
        if (FindChild("Eng_Screen", true, false) is Node screen) RegisterColliders(screen, lights);

        // Мостик, боковые пульты: временный прыжок между планетами (пока нет полёта)
        var jump = new ActionInteractable(
            _ =>
            {
                CelestialBody home = FindPlanet(HomePlanetName), alien = FindPlanet(AlienPlanetName);
                if (DockedAt != null && DockedAt == alien) return home != null ? "Прыжок домой (тест)" : null;
                return alien != null ? "Прыжок к чёрной дыре (тест)" : null;
            },
            _ =>
            {
                CelestialBody home = FindPlanet(HomePlanetName), alien = FindPlanet(AlienPlanetName);
                JumpTo(DockedAt != null && DockedAt == alien ? home : alien);
            });
        foreach (string side in new[] { "Br_SideConsole_L", "Br_SideConsole_R", "Br_SideScreen_L", "Br_SideScreen_R" })
            if (FindChild(side, true, false) is Node node) RegisterColliders(node, jump);
    }

    private void SetupLights()
    {
        // Светящиеся панели в модели сами комнату не освещают - ставим рядом с каждой настоящий источник света
        string[] names = { "Lights_Engineering", "Lights_Living", "Lights_Lab", "Lights_Bridge", "Lights_Airlock" };
        foreach (string name in names)
        {
            if (FindChild(name, true, false) is not MeshInstance3D panel) continue;

            bool airlock = name == "Lights_Airlock";
            var light = new OmniLight3D
            {
                Name = name + "_Light",
                // чуть ниже потолка и ближе к оси корабля, чтобы свет равномерно заливал палубу
                Position = new Vector3(panel.Position.X * 0.7f, panel.Position.Y - 0.35f, panel.Position.Z * 0.7f),
                LightColor = LightColor,
                LightEnergy = airlock ? LightEnergy * 0.6f : LightEnergy,
                OmniRange = airlock ? 3f : 5.5f,
                ShadowEnabled = false,
            };
            panel.GetParent().AddChild(light);
            _lights.Add(light);

            if (OwnMaterial(panel) is StandardMaterial3D m) _lightPanels.Add(m);
        }
        SetLights(LightsOn);
    }

    /// <summary>Своя копия материала меша, чтобы менять её, не трогая другие меши с тем же материалом.</summary>
    private static StandardMaterial3D OwnMaterial(MeshInstance3D mesh)
    {
        if (mesh.GetActiveMaterial(0) is not StandardMaterial3D source) return null;
        var copy = (StandardMaterial3D)source.Duplicate();
        mesh.SetSurfaceOverrideMaterial(0, copy);
        return copy;
    }

    // =====================================================================
    //  Настройка модели
    // =====================================================================

    /// <summary>Регистрирует все коллайдеры внутри узла (и сам узел, если он коллайдер) как интерактивный объект.</summary>
    private static void RegisterColliders(Node node, IInteractable target)
    {
        if (node is CollisionObject3D own) Interactables.Register(own, target);
        foreach (Node c in node.FindChildren("*", "CollisionObject3D", true, false))
            Interactables.Register((CollisionObject3D)c, target);
    }

    /// <summary>То же для всех узлов, чьё имя подходит под шаблон (например "COL_Railing_Lab*").</summary>
    private void RegisterByPattern(string pattern, IInteractable target)
    {
        foreach (Node n in FindChildren(pattern, "", true, false)) RegisterColliders(n, target);
    }

    private void MakeCollisionDoubleSided()
    {
        // Godot по умолчанию сталкивается с гранью только со стороны её нормали.
        // owned: false - ищем и внутри импортированной модели (её узлы принадлежат не нашей сцене).
        foreach (Node n in FindChildren("*", "CollisionShape3D", true, false))
            if (((CollisionShape3D)n).Shape is ConcavePolygonShape3D shape)
                shape.BackfaceCollision = true;
    }

    /// <summary>
    /// Убирает у меша конуса "крышки" - плоские горизонтальные грани (все три вершины треугольника на одной высоте).
    /// Боковая поверхность остаётся как была, с тем же материалом. Потом даём ей коллизию.
    /// </summary>
    private void OpenNoseConeCaps()
    {
        if (FindChild(NoseConeName, true, false) is not MeshInstance3D cone || cone.Mesh is not ArrayMesh source) return;

        var opened = new ArrayMesh();
        for (int s = 0; s < source.GetSurfaceCount(); s++)
        {
            var arrays = source.SurfaceGetArrays(s);
            Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length == 0) continue; // меш без индексов - не наш случай

            var kept = new List<int>(indices.Length);
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                float ya = vertices[indices[i]].Y, yb = vertices[indices[i + 1]].Y, yc = vertices[indices[i + 2]].Y;
                bool flat = Mathf.Abs(ya - yb) < 1e-3f && Mathf.Abs(ya - yc) < 1e-3f;  // горизонтальная грань = крышка
                if (!flat) { kept.Add(indices[i]); kept.Add(indices[i + 1]); kept.Add(indices[i + 2]); }
            }

            arrays[(int)Mesh.ArrayType.Index] = kept.ToArray();
            opened.AddSurfaceFromArrays(source.SurfaceGetPrimitiveType(s), arrays);
            opened.SurfaceSetMaterial(opened.GetSurfaceCount() - 1, source.SurfaceGetMaterial(s));
        }
        if (opened.GetSurfaceCount() == 0) return;
        cone.Mesh = opened;

        // Коллизия по боковой поверхности: снаружи на конусе можно стоять, изнутри шлюза он не мешает
        if (opened.CreateTrimeshShape() is ConcavePolygonShape3D shape)
        {
            shape.BackfaceCollision = true;
            var body = new StaticBody3D { Name = NoseConeName + "_Collider" };
            body.AddChild(new CollisionShape3D { Shape = shape });
            cone.AddChild(body);
        }
    }

    private void CreateCounterweightCollider()
    {
        float height = CounterweightTop - CounterweightBottom;
        var body = new StaticBody3D
        {
            Name = "CounterweightCollider",
            Position = new Vector3(0f, CounterweightBottom + height / 2f, 0f),
        };
        body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = CounterweightRadius, Height = height } });
        AddChild(body);
    }

    private void CreateLadder(Node3D marker)
    {
        // Пустышка-куб в Блендере имеет размер 2x2x2, растянутый масштабом: высота лестницы = масштаб по Y * 2.
        // Ось лестницы - через центр пустышки (там встаёт игрок, лицом к ступенькам).
        Transform3D t = marker.Transform;
        var ladder = new ShipLadder
        {
            Name = "ShipLadder",
            Transform = new Transform3D(t.Basis.Orthonormalized(), t.Origin),
            HalfHeight = t.Basis.Scale.Y,
        };
        Node parent = marker.GetParent();
        parent.AddChild(ladder);  // рядом с маркером: лестница двигается вместе с кораблём
        _ladder = ladder;

        // Невидимая зона на ступеньках - чтобы на лестницу можно было навести прицел ("[E] Взяться за лестницу")
        if (FindChild("Ladder", true, false) is MeshInstance3D rungs && rungs.GetParent() == parent)
        {
            Aabb box = rungs.Transform * rungs.GetAabb();   // ступеньки в координатах родителя
            var area = new Area3D { Name = "LadderRungs", Position = box.GetCenter(), Monitoring = false, CollisionMask = 0 };
            area.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size + new Vector3(0.2f, 0f, 0.2f) } });
            parent.AddChild(area);
            Interactables.Register(area, ladder);

            // Игрок стоит со стороны, противоположной ступенькам
            Vector3 facing = t.Origin - box.GetCenter();
            facing.Y = 0f;
            if (facing.LengthSquared() > 1e-4f) ladder.Facing = ladder.Transform.Basis.Inverse() * facing.Normalized();
        }
    }

    // =====================================================================
    //  Люк, который плавно отъезжает
    // =====================================================================

    private sealed class SlidingHatch
    {
        private readonly Node3D _node;
        private readonly Vector3 _closed, _open;
        private Tween _tween;

        public bool IsOpen { get; private set; }

        public SlidingHatch(Node3D node, Vector3 closed, Vector3 open, bool startOpen)
        {
            _node = node;
            _closed = closed;
            _open = open;
            IsOpen = startOpen;
            node.Position = startOpen ? open : closed;
        }

        public void SetOpen(bool open, bool animate = true)
        {
            IsOpen = open;
            _tween?.Kill();
            Vector3 target = open ? _open : _closed;
            if (!animate) { _node.Position = target; return; }

            // Плавно разгоняется и тормозит. Process = Physics: люк двигается вместе с физикой (у него есть коллизия).
            _tween = _node.CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
            _tween.TweenProperty(_node, "position", target, 0.9f)
                  .SetTrans(Tween.TransitionType.Cubic)
                  .SetEase(Tween.EaseType.InOut);
        }
    }
}
