using Core.Abstractions;
using Core.Domain;
using Core.Events;
using Core.Reports;
using Core.Services;
using Core.Storage;

namespace Core.Tests;

/// <summary>Лабораторна 10: операції Core, на яких стоїть HTTP API, — без HTTP і ASP.NET.</summary>
public class CatalogCrudTests
{
    [Fact] // PUT не має в контракті ціни, примітки й статусу — вони не повинні зникнути
    public void Replace_KeepsFieldsOutsideApiContract_AndRaisesUpdated()
    {
        Product original = Product.Create("P-1", "Кабель", 12.5m, 10, "бухта", "м", "SKU-1");
        original.ChangeStatus(ProductStatus.Suspended);
        var store = new InMemoryCatalogStore([original]);
        var service = new CatalogService(store);
        var events = new List<CatalogChangedEventArgs>();
        service.Changed += (_, e) => events.Add(e);

        service.Replace("p-1", "SKU-2", "Кабель ПВС", "уп", 4);

        Product actual = store.GetById("P-1")!;
        Assert.Equal(("SKU-2", "Кабель ПВС", "уп", 4), (actual.Sku, actual.Name, actual.Unit, actual.Quantity));
        Assert.Equal((12.5m, "бухта", ProductStatus.Suspended), (actual.Price, actual.Note, actual.Status));
        CatalogChangedEventArgs e = Assert.Single(events);
        Assert.Equal((CatalogChangeKind.Updated, -6), (e.Kind, e.Delta));
    }

    [Fact]
    public void Replace_UnknownId_ReturnsNull_AndRaisesNoEvent()
    {
        var service = new CatalogService(new InMemoryCatalogStore());
        var events = 0;
        service.Changed += (_, _) => events++;

        Assert.Null(service.Replace("NOPE", "S", "Назва", "шт", 1));
        Assert.Equal(0, events);
    }

    [Fact]
    public void Delete_RemovesProductWithStock_Once()
    {
        var service = new CatalogService(new InMemoryCatalogStore(TestData.Items()));
        var events = new List<CatalogChangedEventArgs>();
        service.Changed += (_, e) => events.Add(e);

        Assert.True(service.Delete("SKU-BIG"));
        Assert.False(service.Delete("SKU-BIG"));

        CatalogChangedEventArgs e = Assert.Single(events);
        Assert.Equal((CatalogChangeKind.Removed, -100), (e.Kind, e.Delta));
    }

    [Fact] // гонка створюється примусово: без lock обидва потоки зустрілися б на перевірці артикула і обидва пройшли
    public async Task Register_SameSkuInParallel_SucceedsExactlyOnce()
    {
        using var store = new RendezvousStore();
        var service = new CatalogService(store);

        bool TryRegister()
        {
            try { service.Register("SAME", "Товар", "шт", 1); return true; }
            catch (DomainException) { return false; }
        }

        bool[] succeeded = await Task.WhenAll(
            Task.Factory.StartNew(TryRegister, TaskCreationOptions.LongRunning),
            Task.Factory.StartNew(TryRegister, TaskCreationOptions.LongRunning));

        Assert.Single(succeeded, ok => ok);
    }

    [Fact] // Singleton в Api: одночасні записи не губляться (Dictionary без lock тут втрачає записи або падає)
    public async Task InMemoryStore_ParallelWrites_LoseNothing()
    {
        const int threads = 8, perThread = 20_000;
        Product[][] batches = Enumerable.Range(0, threads).Select(t => Enumerable.Range(0, perThread)
            .Select(i => Product.Create($"P-{t}-{i}", "Товар", 1m)).ToArray()).ToArray();
        var store = new InMemoryCatalogStore();
        using var start = new Barrier(threads);

        await Task.WhenAll(batches.Select(batch => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait(); // усі потоки починають запис одночасно
            foreach (Product p in batch)
                store.Add(p);
        }, TaskCreationOptions.LongRunning)));

        Assert.Equal(threads * perThread, store.List().Count);
        Assert.All(batches, batch => Assert.All(batch, p => Assert.Same(p, store.GetById(p.Id))));
    }

    /// <summary>
    /// Перевірка артикула (List) чекає на другий потік. Якщо вона під lock, другий потік сюди не дійде
    /// й очікування завершиться за тайм-аутом; без lock обидва побачать порожній каталог.
    /// </summary>
    private sealed class RendezvousStore : ICatalogStore, IDisposable
    {
        private readonly InMemoryCatalogStore _inner = new();
        private readonly Barrier _meeting = new(2);

        public IReadOnlyList<Product> List()
        {
            IReadOnlyList<Product> snapshot = _inner.List();
            _meeting.SignalAndWait(TimeSpan.FromMilliseconds(300));
            return snapshot;
        }

        public Product? GetById(string id) => _inner.GetById(id);
        public void Add(Product item) => _inner.Add(item);
        public void Update(Product item) => _inner.Update(item);
        public bool Remove(string id) => _inner.Remove(id);
        public void Dispose() => _meeting.Dispose();
    }

    [Theory]
    [InlineData(1, 2, null, "SKU-BIG,SKU-LOW", 5)]
    [InlineData(3, 2, null, "SKU-TINY", 5)]
    [InlineData(4, 2, null, "", 5)]
    [InlineData(int.MaxValue, 100, null, "", 5)] // множення сторінок не переповнює int
    [InlineData(1, 10, " кабель ", "SKU-BIG,SKU-MID", 2)]
    [InlineData(1, 10, "sku-t", "SKU-TINY", 1)]
    public void ProductPage_PagesAndSearches(int page, int size, string? search, string expected, int total)
    {
        ProductPage result = ProductPage.From(TestData.Items(), page, size, search);

        Assert.Equal(expected, string.Join(',', result.Items.Select(p => p.Sku)));
        Assert.Equal(total, result.Total);
    }

    // Лабораторна 12, додаткове завдання 2: сортування на боці Api (у Core). Нічия за полем — за артикулом.
    [Theory]
    [InlineData(ProductSortField.Sku, false, "SKU-BIG,SKU-LOW,SKU-MID,SKU-NEXT,SKU-TINY")]
    [InlineData(ProductSortField.Sku, true, "SKU-TINY,SKU-NEXT,SKU-MID,SKU-LOW,SKU-BIG")]
    [InlineData(ProductSortField.Quantity, false, "SKU-TINY,SKU-LOW,SKU-MID,SKU-NEXT,SKU-BIG")]
    [InlineData(ProductSortField.Quantity, true, "SKU-BIG,SKU-MID,SKU-NEXT,SKU-LOW,SKU-TINY")]
    [InlineData(ProductSortField.Name, false, "SKU-LOW,SKU-BIG,SKU-MID,SKU-TINY,SKU-NEXT")]
    public void ProductPage_Sorts(ProductSortField field, bool descending, string expected)
    {
        ProductPage result = ProductPage.From(TestData.Items(), 1, 10, sortBy: field, descending: descending);

        Assert.Equal(expected, string.Join(',', result.Items.Select(p => p.Sku)));
    }

    [Fact]
    public void ProductPage_SortsBeforePaging()
    {
        ProductPage second = ProductPage.From(TestData.Items(), 2, 2, sortBy: ProductSortField.Quantity, descending: true);

        Assert.Equal("SKU-NEXT,SKU-LOW", string.Join(',', second.Items.Select(p => p.Sku)));
    }
}
