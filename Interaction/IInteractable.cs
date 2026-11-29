using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// То, с чем игрок может взаимодействовать (навёл прицел + нажал E): люк, кнопка, терминал.
///
/// Два способа сделать объект интерактивным:
///   1. Скрипт узла реализует IInteractable - тогда работает для любого коллайдера внутри этого узла.
///   2. Зарегистрировать коллайдер вручную: Interactables.Register(тело, объект) - удобно для узлов
///      из импортированных моделей, на которые нельзя повесить свой скрипт (так делает Ship.cs).
/// </summary>
public interface IInteractable
{
    /// <summary>Подсказка на экране ("Открыть люк"). null или пусто = сейчас взаимодействовать нельзя.</summary>
    string GetPrompt(SpacePlayer player);

    /// <summary>Игрок нажал E.</summary>
    void Interact(SpacePlayer player);

    /// <summary>
    /// Приоритет, если на луче прицела несколько объектов (луч проходит сквозь невидимые зоны Area3D):
    /// выбирается объект с большим приоритетом. Например, лестница -1: люк за ней важнее.
    /// </summary>
    int Priority => 0;
}

/// <summary>Интерактивный объект из двух функций: подсказка и действие. Чтобы не писать класс на каждую кнопку.</summary>
public class ActionInteractable : IInteractable
{
    private readonly Func<SpacePlayer, string> _prompt;
    private readonly Action<SpacePlayer> _action;

    public int Priority { get; }

    public ActionInteractable(Func<SpacePlayer, string> prompt, Action<SpacePlayer> action, int priority = 0)
    {
        _prompt = prompt;
        _action = action;
        Priority = priority;
    }

    public string GetPrompt(SpacePlayer player) => _prompt(player);
    public void Interact(SpacePlayer player) => _action(player);
}

/// <summary>Реестр: какой коллайдер к какому интерактивному объекту относится.</summary>
public static class Interactables
{
    private static readonly Dictionary<ulong, IInteractable> Map = new();

    public static void Register(CollisionObject3D body, IInteractable target) => Map[body.GetInstanceId()] = target;

    public static void Unregister(CollisionObject3D body) => Map.Remove(body.GetInstanceId());

    /// <summary>Ищем интерактивный объект для коллайдера: сначала в реестре, потом среди его родителей.</summary>
    public static IInteractable Find(Node collider)
    {
        for (Node n = collider; n != null; n = n.GetParent())
        {
            if (Map.TryGetValue(n.GetInstanceId(), out var registered)) return registered;
            if (n is IInteractable own) return own;
        }
        return null;
    }
}
