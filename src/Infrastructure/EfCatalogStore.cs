using Core;
using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

/// <summary>
/// Сховище каталогу на EF Core + SQLite. Реалізує незмінений синхронний <see cref="ICatalogStore"/>
/// (основне завдання) і асинхронні контракти Api (додаткове завдання) над тим самим AppDbContext.
/// Читання — AsNoTracking (лише SELECT, без знімків для відстеження змін), запис — SaveChanges.
/// Id і артикул у базі вже у верхньому регістрі (так їх нормалізує Product), тому пошук приводить
/// аргумент до того самого вигляду: у SQLite порівняння рядків чутливе до регістру.
/// </summary>
public sealed class EfCatalogStore(AppDbContext db, TimeProvider? clock = null)
    : ICatalogStore, IAsyncCatalogStore, IStockReceiptStore
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // ═════════════ Мапінг: рядок ↔ сутність ═════════════

    /// <summary>
    /// Рядок → Product лише через фабрику домену: Product.Create перевіряє інваріанти
    /// (а статус відновлює ChangeStatus із його правилами переходів). Приватний конструктор
    /// і присвоєння полів в обхід перевірок не використовуються.
    /// </summary>
    internal static Product ToDomain(ProductRow row)
    {
        Product product = Product.Create(row.Id, row.Name, row.Price, row.Quantity, row.Note, row.Unit, row.Sku);
        if (row.Status != ProductStatus.Active)
            product.ChangeStatus(row.Status);
        return product;
    }

    private static void CopyTo(Product item, ProductRow row)
    {
        row.Sku = item.Sku;
        row.Name = item.Name;
        row.Unit = item.Unit;
        row.Quantity = item.Quantity;
        row.Price = item.Price;
        row.Note = item.Note;
        row.Status = item.Status;
    }

    // Початковий залишок нового товару — перша партія журналу.
    private ProductRow NewRow(Product item)
    {
        var row = new ProductRow { Id = item.Id };
        CopyTo(item, row);
        if (item.Quantity > 0)
            row.Batches.Add(new BatchRow { Amount = item.Quantity, ReceivedAt = _clock.GetUtcNow() });
        return row;
    }

    private static string Key(string value) => value.Trim().ToUpperInvariant();

    private IQueryable<ProductRow> Ordered() =>
        db.Products.AsNoTracking().OrderBy(p => p.Sku).ThenBy(p => p.Id);

    // ═════════════ ICatalogStore (синхронний контракт тижня 5) ═════════════

    // OrderBy виконує SQLite; AsEnumerable — межа: далі мапінг у домен іде в пам'яті (LINQ to Objects).
    public IReadOnlyList<Product> List() => Ordered().AsEnumerable().Select(ToDomain).ToList();

    public Product? GetById(string id) =>
        db.Products.AsNoTracking().SingleOrDefault(p => p.Id == Key(id)) is { } row ? ToDomain(row) : null;

    public void Add(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        db.Products.Add(NewRow(item));
        Save(item);
    }

    public void Update(Product item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ProductRow row = db.Products.SingleOrDefault(p => p.Id == item.Id)
                         ?? throw new InvalidOperationException($"Немає запису з id={item.Id}.");
        CopyTo(item, row); // відстежуваний рядок: SaveChanges сам складе UPDATE лише змінених стовпців
        Save(item);
    }

    public bool Remove(string id)
    {
        ProductRow? row = db.Products.SingleOrDefault(p => p.Id == Key(id));
        if (row is null)
            return false;
        db.Products.Remove(row); // партії видалить база: ON DELETE CASCADE
        db.SaveChanges();
        return true;
    }

    // ═════════════ IAsyncCatalogStore (додаткове завдання) ═════════════

    public async Task<IReadOnlyList<Product>> ListAsync(CancellationToken ct = default) =>
        (await Ordered().ToListAsync(ct)).Select(ToDomain).ToList();

    public async Task<Product?> GetByIdAsync(string id, CancellationToken ct = default) =>
        await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == Key(id), ct) is { } row
            ? ToDomain(row)
            : null;

    public async Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) =>
        await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Sku == Key(sku), ct) is { } row
            ? ToDomain(row)
            : null;

    public async Task AddAsync(Product item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        db.Products.Add(NewRow(item));
        await SaveAsync(item, ct);
    }

    public async Task<bool> UpdateAsync(Product item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (await db.Products.SingleOrDefaultAsync(p => p.Id == item.Id, ct) is not { } row)
            return false;
        CopyTo(item, row);
        await SaveAsync(item, ct);
        return true;
    }

    // Один DELETE без попереднього SELECT; партії видаляє каскад у базі.
    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default) =>
        await db.Products.Where(p => p.Id == Key(id)).ExecuteDeleteAsync(ct) > 0;

    // ═════════════ IStockReceiptStore: журнал надходжень (1:N) ═════════════

    public async Task<bool> AddReceiptAsync(string productId, int amount, DateTimeOffset receivedAt,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        string key = Key(productId);

        // Залишок збільшує сама база (Quantity = Quantity + amount), тож два одночасні надходження
        // не перезапишуть одне одного. Партія і залишок — в одній транзакції: або обидва, або нічого.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        int changed = await db.Products.Where(p => p.Id == key)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Quantity, p => p.Quantity + amount), ct);
        if (changed == 0)
            return false;

        db.Batches.Add(new BatchRow { ProductId = key, Amount = amount, ReceivedAt = receivedAt });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<StockReceipt>?> ListReceiptsAsync(string productId, CancellationToken ct = default)
    {
        string key = Key(productId);
        if (!await db.Products.AnyAsync(p => p.Id == key, ct))
            return null;

        // Дочірня таблиця запитується окремо (Where + Select), а не через навігацію Product.
        // Сортування за Id: SQLite не вміє ORDER BY для DateTimeOffset, а Id росте разом із часом запису.
        return await db.Batches.AsNoTracking()
            .Where(b => b.ProductId == key)
            .OrderBy(b => b.Id)
            .Select(b => new StockReceipt(b.Id, b.Amount, b.ReceivedAt))
            .ToListAsync(ct);
    }

    // ═════════════ Збереження і помилки бази ═════════════

    private void Save(Product item)
    {
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException ex) when (Translate(ex, item) is { } mapped)
        {
            db.ChangeTracker.Clear(); // невдалий запис не повинен повторитися з наступним SaveChanges
            throw mapped;
        }
    }

    private async Task SaveAsync(Product item, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Translate(ex, item) is { } mapped)
        {
            db.ChangeTracker.Clear();
            throw mapped;
        }
    }

    /// <summary>
    /// UNIQUE на артикулі — порушення бізнес-правила (DomainException, у Api — 409, а не 500).
    /// UNIQUE на первинному ключі — те, що контракт ICatalogStore називає InvalidOperationException.
    /// Інші помилки бази не перекладаються.
    /// </summary>
    private static Exception? Translate(DbUpdateException ex, Product item)
    {
        const int sqliteConstraint = 19; // SQLITE_CONSTRAINT
        if (ex.InnerException is not SqliteException { SqliteErrorCode: sqliteConstraint } sqlite)
            return null;
        if (sqlite.Message.Contains("Products.Sku", StringComparison.Ordinal))
            return new DomainException($"Артикул {item.Sku} уже використовує інший товар.", ex);
        if (sqlite.Message.Contains("Products.Id", StringComparison.Ordinal))
            return new InvalidOperationException($"Запис з id={item.Id} уже існує.", ex);
        return null;
    }
}
