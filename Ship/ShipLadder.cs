using Godot;
using System.Collections.Generic;

/// <summary>
/// Лестница. Ship.cs создаёт её сам по маркеру LadderZone из модели.
///
/// Как пользоваться: подойти, навести прицел на лестницу, E - взяться. Дальше W/S - вверх/вниз,
/// E - отпустить, Space - спрыгнуть (туда, куда смотришь, или от лестницы, если смотришь на неё).
/// Сама лестница игрока не хватает: случайно пройдя рядом или упав в шахту, ты за неё не зацепишься.
///
/// Ось лестницы - вертикальная линия через центр маркера (вдоль его оси Y). Держаться можно,
/// пока игрок не дальше HoldDistance от оси и в пределах её высоты.
/// </summary>
public partial class ShipLadder : Node3D, IInteractable
{
    public static readonly List<ShipLadder> All = new();

    [Export] public float HalfHeight = 6.9f;     // половина высоты лестницы (от центра узла вверх и вниз)
    [Export] public float HoldDistance = 1.4f;   // как далеко от оси лестницы ещё можно за неё держаться
    [Export] public Vector3 Facing = Vector3.Left; // в какую сторону от ступенек стоит игрок (в координатах узла)

    public Vector3 Up => GlobalTransform.Basis.Y.Normalized();
    public Vector3 FacingWorld => (GlobalTransform.Basis * Facing).Normalized();

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    /// <summary>Сколько точка выше центра лестницы (вдоль её оси).</summary>
    public float Along(Vector3 p) => (p - GlobalPosition).Dot(Up);

    /// <summary>Смещение точки от оси лестницы (поперёк неё).</summary>
    public Vector3 OffsetFromAxis(Vector3 p)
    {
        Vector3 d = p - GlobalPosition;
        return d - Up * d.Dot(Up);
    }

    /// <summary>Можно ли держаться за лестницу из этой точки.</summary>
    public bool CanHold(Vector3 p) =>
        Mathf.Abs(Along(p)) <= HalfHeight + 0.5f && OffsetFromAxis(p).Length() <= HoldDistance;

    /// <summary>Низкий приоритет: если на луче прицела за лестницей люк или кнопка - выбираются они.</summary>
    public int Priority => -1;

    public string GetPrompt(SpacePlayer player)
    {
        if (player.Climbing) return "Отпустить лестницу";
        return CanHold(player.GlobalPosition) ? "Взяться за лестницу" : null;
    }

    public void Interact(SpacePlayer player)
    {
        if (player.Climbing) player.ReleaseLadder();
        else player.GrabLadder(this);
    }
}
