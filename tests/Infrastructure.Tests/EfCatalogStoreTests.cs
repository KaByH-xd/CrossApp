using Core;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

/// <summary>EfCatalogStore за незміненим синхронним ICatalogStore: справжній файл SQLite, без моків.</summary>
public sealed class EfCatalogStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 30, 0, TimeSpan.Zero);
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static Product Cement(int quantity = 40) =>
        Product.Create("c-1", "Цемент М400", 125.50m, quantity, "палета 40 мішків", "мішок", "a-100");

    [Fact] // DoD 2: те, що записав один DbContext, читає інший — дані в файлі, а не в пам'яті об'єкта
    public void Add_ThenNewContext_ReadsSameProduct_ThroughProductCreate()
    {
        Product original = Cement();
        original.ChangeStatus(ProductStatus.Suspended);
        using (StoreScope writer = _database.Scope())
            writer.Add(original);

        using StoreScope reader = _database.Scope();
        Product actual = reader.GetById("c-1")!; // регістр id не важливий

        Assert.Equal(("C-1", "A-100", "Цемент М400", "мішок", 40),
            (actual.Id, actual.Sku, actual.Name, actual.Unit, actual.Quantity));
        Assert.Equal((125.50m, "палета 40 мішків", ProductStatus.Suspended), (actual.Price, actual.Note, actual.Status));
    }

    [Fact] // рядок, що порушує інваріант домену, не стає Product: мапінг іде через Product.Create
    public void ToDomain_RejectsRowThatBreaksDomainInvariant()
    {
        var row = new ProductRow { Id = "X-1", Sku = "X-1", Name = "Брак", Unit = "шт", Quantity = -5 };

        Assert.Throws<ArgumentOutOfRangeException>(() => EfCatalogStore.ToDomain(row));
    }

    [Fact]
    public void List_IsOrderedBySku_AndDoesNotTrackRows()
    {
        using AppDbContext db = _database.NewContext();
        var store = new EfCatalogStore(db);
        store.Add(Product.Create("2", "Б", 1m, sku: "B"));
        store.Add(Product.Create("1", "В", 1m, sku: "C"));
        store.Add(Product.Create("3", "А", 1m, sku: "A"));
        db.ChangeTracker.Clear();

        IReadOnlyList<Product> all = store.List();

        Assert.Equal(["A", "B", "C"], all.Select(p => p.Sku));
        Assert.Empty(db.ChangeTracker.Entries()); // AsNoTracking: читання не створює знімків для відстеження
    }

    [Fact] // варіант «Склад»: початковий залишок — перша партія; Update партії не додає
    public void Add_WritesFirstBatch_UpdateDoesNot()
    {
        using (StoreScope store = _database.Scope(new FixedClock(Now)))
        {
            Product product = Cement();
            store.Add(product);
            product.Issue(15);
            store.Update(product);
        }

        using AppDbContext db = _database.NewContext();
        BatchRow batch = Assert.Single(db.Batches.AsNoTracking());
        Assert.Equal(("C-1", 40, Now), (batch.ProductId, batch.Amount, batch.ReceivedAt));
        Assert.Equal(25, db.Products.AsNoTracking().Single().Quantity); // залишок — поточний, журнал — незмінний
    }

    [Fact]
    public void Add_WithZeroQuantity_WritesNoBatch()
    {
        using (StoreScope store = _database.Scope())
            store.Add(Cement(quantity: 0));

        using AppDbContext db = _database.NewContext();
        Assert.Empty(db.Batches);
    }

    [Fact] // самоперевірка 5: повторний артикул — керована DomainException, а не сирий UNIQUE constraint
    public void Add_DuplicateSku_ThrowsDomainException_AndStoreStaysUsable()
    {
        using StoreScope store = _database.Scope();
        store.Add(Cement());

        var ex = Assert.Throws<DomainException>(() => store.Add(Product.Create("c-2", "Інший", 1m, sku: "A-100")));
        Assert.Contains("A-100", ex.Message);

        store.Add(Product.Create("c-3", "Третій", 1m, sku: "B-200")); // невдалий запис не завис у ChangeTracker
        Assert.Equal(2, store.List().Count);
    }

    [Fact] // контракт ICatalogStore: зайнятий id — InvalidOperationException
    public void Add_DuplicateId_ThrowsInvalidOperation()
    {
        using StoreScope store = _database.Scope();
        store.Add(Cement());

        Assert.Throws<InvalidOperationException>(() => store.Add(Product.Create("C-1", "Дубль", 1m, sku: "Z-1")));
    }

    [Fact]
    public void Update_MissingProduct_ThrowsInvalidOperation()
    {
        using StoreScope store = _database.Scope();

        Assert.Throws<InvalidOperationException>(() => store.Update(Cement()));
    }

    [Fact] // DeleteBehavior.Cascade: товар зникає разом зі своїм журналом
    public void Remove_DeletesProductAndItsBatches()
    {
        using (StoreScope store = _database.Scope())
        {
            store.Add(Cement());
            store.Add(Product.Create("k-1", "Кабель", 1m, 7, sku: "K-1"));

            Assert.True(store.Remove("c-1"));
            Assert.False(store.Remove("c-1"));
        }

        using AppDbContext db = _database.NewContext();
        Assert.Equal(["K-1"], db.Products.Select(p => p.Id));
        Assert.Equal(["K-1"], db.Batches.Select(b => b.ProductId));
    }
}

/// <summary>Годинник із фіксованим часом: тести не залежать від того, коли їх запущено.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>
/// Сховище разом зі своїм DbContext, що звільняються наприкінці блоку using — як у Api, де це
/// робить DI наприкінці HTTP-запиту. Методи просто передаються EfCatalogStore.
/// </summary>
internal sealed class StoreScope(AppDbContext db, TimeProvider? clock) : IDisposable
{
    private readonly EfCatalogStore _store = new(db, clock);

    public IReadOnlyList<Product> List() => _store.List();
    public Product? GetById(string id) => _store.GetById(id);
    public void Add(Product item) => _store.Add(item);
    public void Update(Product item) => _store.Update(item);
    public bool Remove(string id) => _store.Remove(id);
    public void Dispose() => db.Dispose();
}

internal static class TestDatabaseExtensions
{
    public static StoreScope Scope(this TestDatabase database, TimeProvider? clock = null) =>
        new(database.NewContext(), clock);
}
