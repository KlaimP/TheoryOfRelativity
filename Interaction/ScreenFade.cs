using Godot;
using System;

/// <summary>
/// Плавное затемнение экрана: экран гаснет, в темноте выполняется действие (например, телепорт), экран снова светлеет.
/// Использование: ScreenFade.Run(() => { ... что сделать в темноте ... });
/// </summary>
public partial class ScreenFade : CanvasLayer
{
    /// <summary>Затемнение идёт прямо сейчас (в это время взаимодействия игнорируются).</summary>
    public static bool Busy { get; private set; }

    private static ScreenFade _instance;
    private ColorRect _rect;

    public static void Run(Action inTheDark, float fadeOut = 0.35f, float hold = 0.2f, float fadeIn = 0.5f)
    {
        if (Busy) return;
        Busy = true;

        if (_instance == null || !IsInstanceValid(_instance))
        {
            _instance = new ScreenFade();
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_instance);
        }

        Tween tween = _instance.CreateTween();
        tween.TweenProperty(_instance._rect, "color:a", 1f, fadeOut);
        tween.TweenCallback(Callable.From(() => inTheDark?.Invoke()));
        tween.TweenInterval(hold);
        tween.TweenProperty(_instance._rect, "color:a", 0f, fadeIn);
        tween.TweenCallback(Callable.From(() => Busy = false));
    }

    public ScreenFade()
    {
        Layer = 100; // поверх всего интерфейса
        _rect = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_rect);
    }

    public override void _ExitTree()
    {
        if (_instance == this) { _instance = null; Busy = false; }
    }
}
