using Core.Abstractions;
using Core.Domain;
using Core.Events;

namespace Core.Services;

/// <summary>
/// Бізнес-операції над каталогом. Залежить лише від контракту ICatalogStore:
/// чим саме є сховище, сервіс не знає. Інваріанти перевіряє сутність Product.
/// Про успішні зміни сервіс повідомляє подією <see cref="Changed"/> (і, за потреби, через
/// <see cref="INotificationSink"/>), але сам нічого не виводить і нікуди не пише.
/// </summary>
public sealed class CatalogService(ICatalogStore store, params INotificationSink[] sinks)
{
    private readonly ICatalogStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly INotificationSink[] _sinks = sinks ?? [];

    /// <summary>
    /// Сповіщення «у каталозі щось змінилось». Піднімається рівно один раз на кожну успішну операцію
    /// і лише ПІСЛЯ зміни стану; операція, що впала на інваріанті, сповіщення не дає.
    /// </summary>
    public event EventHandler<CatalogChangedEventArgs>? Changed;

    // Єдине місце підняття події: ?. — підписників може не бути, це нормальний стан сервісу.
    private void OnChanged(Product p, CatalogChangeKind kind, int delta)
    {
        var args = new CatalogChangedEventArgs(p.Id, kind, delta, p.Quantity, p.Price);
        Changed?.Invoke(this, args);
        foreach (INotificationSink sink in _sinks)
            sink.Notify(args);
    }

    public Product Add(string name, decimal price, int quantity, string? note = null,
        string unit = Product.DefaultUnit)
    {
        Product product = Product.Create(Guid.NewGuid().ToString("N")[..8], name, price, quantity, note, unit);
        _store.Add(product); // інваріанти вже перевірив Product.Create; сховище перевіряє лише унікальність id
        OnChanged(product, CatalogChangeKind.Added, quantity); // після зміни, не до
        return product;
    }

    /// <summary>
    /// Лабораторна 8: товар із заданим артикулом (SKU) — так приходять записи прайсу й постачань.
    /// Зайнятий артикул — порушення бізнес-правила (DomainException), а не збій сховища.
    /// </summary>
    public Product Add(string id, string name, string unit, int quantity, decimal price = 0m, string? note = null)
    {
        Product product = Product.Create(id, name, price, quantity, note, unit); // аргументи → ArgumentException
        if (_store.GetById(product.Id) is not null)
            throw new DomainException($"Товар з артикулом {product.Id} уже є в каталозі");
        _store.Add(product);
        OnChanged(product, CatalogChangeKind.Added, quantity);
        return product;
    }

    // ═════════════ Лабораторна 8: асинхронний імпорт ═════════════
    // Асинхронна лише межа введення-виведення (importer.LoadAsync / StreamAsync); сховище тижня 5
    // лишається синхронним (у пам'яті або локальний кеш) — асинхронним його зробить EF Core на тижні 11.

    /// <summary>
    /// Імпорт прайсу/постачання: імпортер приходить параметром (ручний DI тижня 5), подія Changed
    /// піднімається для кожного доданого запису (тиждень 6). Повертає кількість доданих записів.
    /// Повторний імпорт того самого файлу нічого не дублює (ідемпотентність): наявні id пропускаються.
    /// </summary>
    public Task<int> ImportAsync(ICatalogImporter importer, string path, CancellationToken ct = default) =>
        ImportAsync(importer, path, progress: null, ct);

    /// <summary>Те саме з повідомленням про хід (додаткове завдання 3): відсотки 0..100 оброблених записів.</summary>
    public async Task<int> ImportAsync(ICatalogImporter importer, string path, IProgress<int>? progress,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(importer);

        IReadOnlyList<Product> items = await importer.LoadAsync(path, ct); // ct іде далі — у файлове читання
        var added = 0;
        var lastPercent = -1;
        for (var i = 0; i < items.Count; i++)
        {
            ct.ThrowIfCancellationRequested(); // скасування між записами: уже додані лишаються, решта — ні
            if (TryAddImported(items[i]))
                added++;

            int percent = (i + 1) * 100 / items.Count;
            if (percent != lastPercent)
            {
                progress?.Report(percent);
                lastPercent = percent;
            }
        }
        if (items.Count == 0)
            progress?.Report(100);
        return added;
    }

    /// <summary>
    /// Додаткове завдання 1: потоковий імпорт через IAsyncEnumerable — записи додаються в міру розбору файлу.
    /// Токен передається ЛИШЕ через WithCancellation: до параметра імпортера його доставляє [EnumeratorCancellation].
    /// <paramref name="processed"/> отримує кількість уже оброблених записів (загальна кількість наперед невідома).
    /// </summary>
    public async Task<int> ImportStreamAsync(ICatalogImporter importer, string path, IProgress<int>? processed = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(importer);

        var added = 0;
        var count = 0;
        await foreach (Product item in importer.StreamAsync(path).WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (TryAddImported(item))
                added++;
            processed?.Report(++count);
        }
        return added;
    }

    /// <summary>
    /// Додаткове завдання 2: зв'язані токени — імпорт зупиняє і користувач (<paramref name="ct"/>, Ctrl+C),
    /// і власний тайм-аут. Якщо спрацював саме тайм-аут, викликач отримує TimeoutException
    /// (з OperationCanceledException у InnerException), а не «скасовано користувачем».
    /// </summary>
    public async Task<int> ImportWithTimeoutAsync(ICatalogImporter importer, string path, TimeSpan timeout,
        IProgress<int>? progress = null, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        try
        {
            return await ImportAsync(importer, path, progress, linked.Token);
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Імпорт {Path.GetFileName(path)} не завершився за {timeout.TotalMilliseconds:0} мс.", ex);
        }
    }

    // Ідемпотентність імпорту: запис з уже наявним id пропускається, події для нього немає.
    private bool TryAddImported(Product item)
    {
        if (_store.GetById(item.Id) is not null)
            return false;
        _store.Add(item);
        OnChanged(item, CatalogChangeKind.Added, item.Quantity);
        return true;
    }

    public void Receive(string id, int quantity)
    {
        Product product = GetOrThrow(id);
        product.RegisterArrival(quantity); // якщо інваріант кине виняток — події не буде
        _store.Update(product);
        OnChanged(product, CatalogChangeKind.Received, quantity);
    }

    public void Issue(string id, int quantity)
    {
        Product product = GetOrThrow(id);
        product.Issue(quantity);
        _store.Update(product);
        OnChanged(product, CatalogChangeKind.Issued, -quantity); // видача зменшує залишок
    }

    public void ChangePrice(string id, decimal newPrice)
    {
        Product product = GetOrThrow(id);
        product.ChangePrice(newPrice);
        _store.Update(product);
        OnChanged(product, CatalogChangeKind.Repriced, 0); // залишок не змінився
    }

    public void Remove(string id)
    {
        Product product = GetOrThrow(id);
        if (product.Quantity > 0)
            throw new DomainException(
                $"Не можна видалити товар {product.Id}: залишок {product.Quantity} має бути нульовим");
        if (!_store.Remove(product.Id))
            return; // запис уже зник зі сховища — зміни не сталося, сповіщати нема про що
        OnChanged(product, CatalogChangeKind.Removed, 0);
    }

    // ═════════════ Лабораторна 10: операції для HTTP API ═════════════
    // «Перевірити й записати» — дві дії зі сховищем. Lock робить їх однією: два одночасні POST з однаковим
    // артикулом не пройдуть обидва, а DELETE не вклиниться між перевіркою і записом у PUT.
    private readonly Lock _writeGate = new();

    /// <summary>POST: новий товар зі згенерованим id. Зайнятий артикул → DomainException (у Api — 409).</summary>
    public Product Register(string sku, string name, string unit, int quantity)
    {
        Product product;
        lock (_writeGate)
        {
            string id;
            do id = Guid.NewGuid().ToString("N")[..8];
            while (_store.GetById(id) is not null);

            product = Product.Create(id, name, 0m, quantity, note: null, unit, sku);
            EnsureSkuIsFree(product);
            _store.Add(product);
        }
        OnChanged(product, CatalogChangeKind.Added, quantity); // поза lock: обробник може бути повільним
        return product;
    }

    /// <summary>
    /// PUT: замінює запис новою валідною сутністю з тим самим id; null — такого id немає.
    /// Ціна, примітка і статус не входять у контракт API, тому зберігаються, а не обнуляються.
    /// </summary>
    public Product? Replace(string id, string sku, string name, string unit, int quantity)
    {
        Product replacement;
        int delta;
        lock (_writeGate)
        {
            Product? current = _store.GetById(id);
            if (current is null)
                return null;

            replacement = Product.FromDto(current.ToDto() with { Sku = sku, Name = name, Unit = unit, Quantity = quantity });
            EnsureSkuIsFree(replacement);
            delta = quantity - current.Quantity;
            _store.Update(replacement);
        }
        OnChanged(replacement, CatalogChangeKind.Updated, delta);
        return replacement;
    }

    /// <summary>
    /// DELETE: вилучає запис разом із залишком (списання); false — такого id немає.
    /// Відрізняється від <see cref="Remove"/>, який за правилом лабораторної 5 вимагає нульового залишку.
    /// </summary>
    public bool Delete(string id)
    {
        Product? current;
        lock (_writeGate)
        {
            current = _store.GetById(id);
            if (current is null || !_store.Remove(id))
                return false;
        }
        OnChanged(current, CatalogChangeKind.Removed, -current.Quantity);
        return true;
    }

    private void EnsureSkuIsFree(Product candidate)
    {
        if (_store.List().Any(p => p.Id != candidate.Id && p.Sku == candidate.Sku))
            throw new DomainException($"Артикул {candidate.Sku} уже використовує інший товар.");
    }

    public IReadOnlyList<Product> All() => _store.List();

    public Product? Find(string id) => _store.GetById(id);

    // Поруч із Find(string id): тут критерій задає той, хто викликає. Потрібне значення у відповідь,
    // тому це делегат Func, а не подія.
    public IReadOnlyList<Product> FindAll(Func<Product, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return _store.List().Where(predicate).ToList();
    }

    // Назва з лабораторної 5; залишена для сумісності, працює через FindAll.
    public IReadOnlyList<Product> Search(Func<Product, bool> predicate) => FindAll(predicate);

    private Product GetOrThrow(string id) =>
        _store.GetById(id) ?? throw new DomainException($"Немає запису з id={id}.");
}
