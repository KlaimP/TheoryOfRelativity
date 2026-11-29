using Godot;

/// <summary>
/// Взаимодействие игрока с миром: каждый кадр пускает луч из центра экрана, ищет на что смотрим (IInteractable)
/// и показывает внизу экрана подсказку "[E] Открыть люк". По нажатию E выполняет действие.
/// SpacePlayer создаёт этот узел сам.
/// </summary>
public partial class PlayerInteraction : Node
{
    public SpacePlayer Player;
    public float Reach = 2.6f;   // как далеко дотягиваемся (м)

    /// <summary>На что сейчас наведён прицел (или null).</summary>
    public IInteractable Target { get; private set; }

    private string _prompt;
    private bool _shown;
    private Control _promptRow;
    private Label _keyLabel;
    private Label _promptLabel;
    private Panel _crosshair;
    private StyleBoxFlat _crosshairStyle;
    private Tween _fade;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 10; // после игрока: луч из уже передвинутой камеры
        BuildUi();
    }

    public override void _PhysicsProcess(double delta)
    {
        Target = null;
        _prompt = null;

        Camera3D cam = Player?.Camera;
        if (cam != null && !ScreenFade.Busy) FindTarget(cam);

        UpdateUi();
    }

    /// <summary>
    /// Луч из камеры вперёд на Reach метров. Невидимые зоны (Area3D - ступеньки лестницы, дыры люков)
    /// луч прошивает насквозь и идёт дальше, а на твёрдом теле (стена, люк, пульт) останавливается.
    /// Из всего, что попалось, выбираем объект с наибольшим Priority (при равном - ближайший).
    /// Зоны, которые не должны ловить луч вообще, ставь на слой 0 (CollisionLayer = 0).
    /// </summary>
    private void FindTarget(Camera3D cam)
    {
        Vector3 from = cam.GlobalPosition;
        Vector3 to = from - cam.GlobalTransform.Basis.Z * Reach;
        var exclude = new Godot.Collections.Array<Rid> { Player.GetRid() };  // себя не учитываем
        var space = Player.GetWorld3D().DirectSpaceState;
        int bestPriority = int.MinValue;

        for (int i = 0; i < 6; i++)
        {
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.Exclude = exclude;
            query.CollideWithAreas = true;

            var hit = space.IntersectRay(query);
            if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node collider) break;

            IInteractable target = Interactables.Find(collider);
            string prompt = target?.GetPrompt(Player);
            if (!string.IsNullOrEmpty(prompt) && target.Priority > bestPriority)
            {
                Target = target;
                _prompt = prompt;
                bestPriority = target.Priority;
            }

            if (collider is not Area3D) break;  // твёрдое тело заслоняет всё, что за ним
            exclude.Add(hit["rid"].AsRid());    // зону прошиваем и ищем дальше
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Target == null || ScreenFade.Busy) return;
        if (e.IsActionPressed(Controls.Interact) && !e.IsEcho())
        {
            Target.Interact(Player);
            GetViewport().SetInputAsHandled();
        }
    }

    // ---------------------------------------------------------------------
    //  Интерфейс: точка прицела и подсказка
    // ---------------------------------------------------------------------

    private void BuildUi()
    {
        var layer = new CanvasLayer { Layer = 5 };
        AddChild(layer);

        // Точка прицела по центру экрана: маленькая и полупрозрачная, а на интерактивном объекте - больше и ярче
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(center);
        _crosshairStyle = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.45f) };
        _crosshairStyle.SetCornerRadiusAll(4);
        _crosshair = new Panel { CustomMinimumSize = new Vector2(4, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
        _crosshair.AddThemeStyleboxOverride("panel", _crosshairStyle);
        center.AddChild(_crosshair);

        // Подсказка внизу по центру: [клавиша] действие
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        row.OffsetTop = -190;
        row.OffsetBottom = -140;
        row.Modulate = new Color(1, 1, 1, 0);
        layer.AddChild(row);
        _promptRow = row;

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.05f, 0.1f, 0.75f),
            BorderColor = new Color(0.55f, 0.75f, 1f, 0.5f),
            ContentMarginLeft = 12, ContentMarginRight = 18, ContentMarginTop = 8, ContentMarginBottom = 8,
        };
        panelStyle.SetBorderWidthAll(1);
        panelStyle.SetCornerRadiusAll(10);
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        row.AddChild(panel);

        var content = new HBoxContainer();
        content.AddThemeConstantOverride("separation", 12);
        panel.AddChild(content);

        // "Кнопка" с клавишей
        var keyStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.92f, 0.95f, 1f, 0.95f),
            ContentMarginLeft = 9, ContentMarginRight = 9, ContentMarginTop = 2, ContentMarginBottom = 2,
        };
        keyStyle.SetCornerRadiusAll(6);
        var keyPanel = new PanelContainer { CustomMinimumSize = new Vector2(32, 32) };
        keyPanel.AddThemeStyleboxOverride("panel", keyStyle);
        _keyLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _keyLabel.AddThemeFontSizeOverride("font_size", 18);
        _keyLabel.AddThemeColorOverride("font_color", new Color(0.05f, 0.07f, 0.12f));
        keyPanel.AddChild(_keyLabel);
        content.AddChild(keyPanel);

        _promptLabel = new Label { VerticalAlignment = VerticalAlignment.Center };
        _promptLabel.AddThemeFontSizeOverride("font_size", 20);
        _promptLabel.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        content.AddChild(_promptLabel);
    }

    private void UpdateUi()
    {
        bool show = _prompt != null;
        if (show)
        {
            _keyLabel.Text = Controls.KeyName(Controls.Interact);
            _promptLabel.Text = _prompt;
        }

        // прицел: на объекте - крупнее и ярче
        _crosshair.CustomMinimumSize = show ? new Vector2(8, 8) : new Vector2(4, 4);
        _crosshairStyle.BgColor = show ? new Color(1, 1, 1, 0.95f) : new Color(1, 1, 1, 0.45f);

        if (show == _shown) return;
        _shown = show;
        // плавное появление / исчезание подсказки
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_promptRow, "modulate:a", show ? 1f : 0f, show ? 0.12f : 0.2f);
    }
}
