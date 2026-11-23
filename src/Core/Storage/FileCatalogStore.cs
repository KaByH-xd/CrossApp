using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

/// <summary>
/// Файлове сховище: кеш у пам'яті, дозавантаження при першому зверненні, запис на диск після
/// кожної зміни. На диск іде список ProductDto (формат), а не сама сутність.
///
/// Лабораторна 9: шлях більше не зашитий у код — його обчислює точка входу з конфігурації
/// (Storage:DataPath / CROSSAPP_DATA_PATH + Storage:FileName) і передає сюди;
/// формат файлу (camelCase, кирилиця без escape-кодів, поле sku) і атомарний запис (.tmp + File.Move) — у <see cref="CatalogJson"/>.
/// Контракт ICatalogStore лишається синхронним: асинхронним сховище стане з EF Core (тиждень 11).
/// </summary>
public sealed class FileCatalogStore(string path, string defaultUnit = Product.DefaultUnit) : ICatalogStore
{
    private readonly Dictionary<string, Product> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _path = Path.GetFullPath(path);
    private bool _loaded;

    /// <summary>Повний шлях до файлу даних (для виводу в консоль).</summary>
    public string FilePath => _path;

    private void EnsureLoaded()
    {
        if (_loaded) return;

        // Відсутній файл → порожній каталог; пошкоджений → StorageException (технічна помилка, не DomainException).
        foreach (Product product in CatalogJson.Read(_path, defaultUnit)) // FromDto повторно перевіряє інваріанти
        {
            if (!_cache.TryAdd(product.Id, product))
                throw new StorageException($"Файл {_path} містить дублікат id={product.Id}.");
        }
        _loaded = true;
    }

    // Атомарно: спершу items.json.tmp, потім File.Move(tmp, items.json, overwrite: true).
    private void Flush() => CatalogJson.WriteAtomic(_path, _cache.Values);

    public IReadOnlyList<Product> List()
    {
        EnsureLoaded();
        return _cache.Values.ToList().AsReadOnly();
    }

    public Product? GetById(string id)
    {
        EnsureLoaded();
        return _cache.GetValueOrDefault(id);
    }

    public void Add(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureLoaded();
        if (_cache.ContainsKey(item.Id))
            throw new InvalidOperationException($"Запис з id={item.Id} уже існує.");
        _cache.Add(item.Id, item);
        Flush();
    }

    public void Update(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureLoaded();
        if (!_cache.ContainsKey(item.Id))
            throw new InvalidOperationException($"Немає запису з id={item.Id}.");
        _cache[item.Id] = item;
        Flush();
    }

    public bool Remove(string id)
    {
        EnsureLoaded();
        if (!_cache.Remove(id)) return false;
        Flush();
        return true;
    }
}
