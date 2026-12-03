using System.Collections.Concurrent;

using TitanMDM.Application.Assistant;

namespace TitanMDM.Infrastructure.Assistant;

/// <summary>
/// Acciones del asistente a la espera de confirmación. Solo en
/// memoria (no escribe en la base de datos): de un solo uso, con
/// vencimiento de pocos minutos y ligadas a organización y usuario.
/// Si el servicio se reinicia, las pendientes se descartan y el
/// usuario simplemente vuelve a pedir la acción.
/// </summary>
public sealed class InMemoryAssistantPendingActionStore
    : IAssistantPendingActionStore
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private const int MaxPendingPerUser = 5;

    private readonly ConcurrentDictionary<Guid, Item> _items = new();
    private readonly TimeProvider _time;

    public InMemoryAssistantPendingActionStore(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    public AssistantPendingAction Add(
        Guid organizationId,
        Guid userId,
        Guid conversationId,
        string tool,
        string title,
        string summary,
        string argumentsJson)
    {
        var now = _time.GetUtcNow().UtcDateTime;

        Purge(now);

        // Una propuesta nueva reemplaza a las más viejas del usuario.
        var mine = _items
            .Where(pair => pair.Value.OrganizationId == organizationId && pair.Value.UserId == userId)
            .OrderBy(pair => pair.Value.Stored.Action.ExpiresAtUtc)
            .ToList();

        foreach (var stale in mine.Take(Math.Max(0, mine.Count - (MaxPendingPerUser - 1))))
        {
            _items.TryRemove(stale.Key, out _);
        }

        var action = new AssistantPendingAction(
            Guid.NewGuid(),
            tool,
            title,
            summary,
            now.Add(Lifetime));

        _items[action.Id] = new Item(
            organizationId,
            userId,
            new StoredAssistantAction(action, conversationId, argumentsJson));

        return action;
    }

    public StoredAssistantAction? Take(
        Guid organizationId,
        Guid userId,
        Guid actionId)
    {
        if (!_items.TryGetValue(actionId, out var item) ||
            item.OrganizationId != organizationId ||
            item.UserId != userId)
        {
            return null;
        }

        if (!_items.TryRemove(actionId, out item))
        {
            return null;
        }

        return item.Stored.Action.ExpiresAtUtc > _time.GetUtcNow().UtcDateTime
            ? item.Stored
            : null;
    }

    private void Purge(DateTime now)
    {
        foreach (var pair in _items)
        {
            if (pair.Value.Stored.Action.ExpiresAtUtc <= now)
            {
                _items.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed record Item(
        Guid OrganizationId,
        Guid UserId,
        StoredAssistantAction Stored);
}
