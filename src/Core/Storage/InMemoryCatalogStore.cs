using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

/// <summary>
/// Сховище в оперативній пам'яті: після завершення програми дані зникають.
/// Лабораторна 10: в Api це Singleton, до якого одночасно звертаються різні HTTP-запити,
/// а Dictionary не потокобезпечний — тому кожна операція виконується під lock.
/// List() повертає копію: перебирати її безпечно, навіть якщо інший запит змінює сховище.
/// </summary>
public sealed class InMemoryCatalogStore(IEnumerable<Product>? seed = null) : ICatalogStore
{
    private readonly Lock _gate = new();

    // Дублікат id у seed одразу кине виняток із ToDictionary — ще під час створення сховища.
    private readonly Dictionary<string, Product> _items =
        (seed ?? []).ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Product> List()
    {
        lock (_gate)
            return _items.Values.ToList().AsReadOnly();
    }

    public Product? GetById(string id)
    {
        lock (_gate)
            return _items.GetValueOrDefault(id);
    }

    public void Add(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (!_items.TryAdd(item.Id, item))
                throw new InvalidOperationException($"Запис з id={item.Id} уже існує.");
        }
    }

    public void Update(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            if (!_items.ContainsKey(item.Id))
                throw new InvalidOperationException($"Немає запису з id={item.Id}.");
            _items[item.Id] = item;
        }
    }

    public bool Remove(string id)
    {
        lock (_gate)
            return _items.Remove(id);
    }
}
