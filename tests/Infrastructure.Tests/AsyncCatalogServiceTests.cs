using Core;
using Core.Domain;
using Core.Services;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

/// <summary>
/// Додаткове завдання: асинхронний контракт (IAsyncCatalogStore, IStockReceiptStore) і сервіс Api
/// над справжньою SQLite. Кожен виклик — окремий DbContext, як окремий HTTP-запит.
/// </summary>
public sealed class AsyncCatalogServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private readonly TestDatabase _database = new();
    private readonly List<AppDbContext> _contexts = [];

    public void Dispose()
    {
        _contexts.ForEach(c => c.Dispose());
        _database.Dispose();
    }

    // «Новий запит»: новий DbContext, сховище і сервіс.
    private (AsyncCatalogService Service, EfCatalogStore Store) Request()
    {
        AppDbContext db = _database.NewContext();
        _contexts.Add(db);
        var store = new EfCatalogStore(db, new FixedClock(Now));
        return (new AsyncCatalogService(store, store, new FixedClock(Now)), store);
    }

    [Fact]
    public async Task Register_Replace_Delete_FullCycle()
    {
        Product created = await Request().Service.RegisterAsync("a-100", "Цемент М400", "мішок", 40);

        Product? replaced = await Request().Service.ReplaceAsync(created.Id.ToLowerInvariant(), "A-100", "Цемент М500", "мішок", 35);
        Assert.Equal(("Цемент М500", 35), (replaced!.Name, replaced.Quantity));
        Assert.Equal("Цемент М500", (await Request().Store.GetByIdAsync(created.Id))!.Name);

        Assert.True(await Request().Service.DeleteAsync(created.Id));
        Assert.False(await Request().Service.DeleteAsync(created.Id));
        Assert.Null(await Request().Store.GetByIdAsync(created.Id));
        Assert.Null(await Request().Service.ReplaceAsync(created.Id, "A-100", "X", "шт", 1));
    }

    [Fact] // PUT не має ціни, примітки й статусу в контракті — після перезапуску вони мають лишитися
    public async Task Replace_KeepsFieldsOutsideApiContract()
    {
        Product original = Product.Create("P-1", "Кабель", 12.5m, 10, "бухта", "м", "SKU-1");
        original.ChangeStatus(ProductStatus.Suspended);
        await Request().Store.AddAsync(original);

        await Request().Service.ReplaceAsync("p-1", "SKU-2", "Кабель ПВС", "уп", 4);

        Product actual = (await Request().Store.GetByIdAsync("P-1"))!;
        Assert.Equal((12.5m, "бухта", ProductStatus.Suspended), (actual.Price, actual.Note, actual.Status));
        Assert.Equal(("SKU-2", 4), (actual.Sku, actual.Quantity));
    }

    [Fact]
    public async Task Register_TakenSku_ThrowsDomainException_ButPutOfSameProductIsFine()
    {
        Product first = await Request().Service.RegisterAsync("A-100", "Перший", "шт", 1);

        await Assert.ThrowsAsync<DomainException>(() => Request().Service.RegisterAsync("a-100", "Другий", "шт", 1));
        Assert.NotNull(await Request().Service.ReplaceAsync(first.Id, "A-100", "Перший, нова назва", "шт", 2));
    }

    [Fact] // гонка: обидва запити перевірили артикул до запису — рятує унікальний індекс у базі
    public async Task Add_SameSkuAfterBothChecked_SecondGetsDomainException()
    {
        var (_, storeA) = Request();
        var (_, storeB) = Request();
        Assert.Null(await storeA.GetBySkuAsync("RACE")); // обидва «бачать» вільний артикул
        Assert.Null(await storeB.GetBySkuAsync("RACE"));

        await storeA.AddAsync(Product.Create("R-1", "Перший", 1m, sku: "RACE"));

        await Assert.ThrowsAsync<DomainException>(() => storeB.AddAsync(Product.Create("R-2", "Другий", 1m, sku: "RACE")));
    }

    [Fact] // 1:N через операцію надходження: залишок зростає, журнал поповнюється
    public async Task Receive_IncreasesQuantity_AndAppendsBatch()
    {
        Product created = await Request().Service.RegisterAsync("A-100", "Цемент", "мішок", 40);

        Product? after = await Request().Service.ReceiveAsync(created.Id, 10);
        await Request().Service.ReceiveAsync(created.Id, 5);

        Assert.Equal(50, after!.Quantity);
        Assert.Equal(55, (await Request().Store.GetByIdAsync(created.Id))!.Quantity);
        IReadOnlyList<StockReceipt> receipts = (await Request().Service.ReceiptsAsync(created.Id))!;
        Assert.Equal([40, 10, 5], receipts.Select(r => r.Amount));
        Assert.All(receipts, r => Assert.Equal(Now, r.ReceivedAt));
    }

    [Fact] // правила домену діють і тут: призупинений товар не приймає партій, журнал не змінюється
    public async Task Receive_ForSuspendedProduct_ThrowsDomainException_AndWritesNothing()
    {
        Product product = Product.Create("S-1", "Призупинений", 1m, 3, sku: "S-1");
        product.ChangeStatus(ProductStatus.Suspended);
        await Request().Store.AddAsync(product);

        await Assert.ThrowsAsync<DomainException>(() => Request().Service.ReceiveAsync("S-1", 10));

        Assert.Equal(3, (await Request().Store.GetByIdAsync("S-1"))!.Quantity);
        Assert.Single((await Request().Service.ReceiptsAsync("S-1"))!);
    }

    [Fact]
    public async Task Receive_And_Receipts_ForUnknownProduct_ReturnNull()
    {
        Assert.Null(await Request().Service.ReceiveAsync("NOPE", 1));
        Assert.Null(await Request().Service.ReceiptsAsync("NOPE"));
        Assert.False(await Request().Store.AddReceiptAsync("NOPE", 1, Now));
    }

    [Fact] // кілька одночасних надходжень: Quantity = Quantity + n рахує база, жодне не губиться
    public async Task ParallelReceipts_LoseNothing()
    {
        Product created = await Request().Service.RegisterAsync("P-1", "Товар", "шт", 0);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            AppDbContext db = _database.NewContext();
            await using (db)
                await new EfCatalogStore(db).AddReceiptAsync(created.Id, 1, Now);
        })));

        Assert.Equal(20, (await Request().Store.GetByIdAsync(created.Id))!.Quantity);
        Assert.Equal(20, (await Request().Service.ReceiptsAsync(created.Id))!.Count);
    }

    [Fact] // скасований запит скасовує і звернення до бази
    public async Task CancelledToken_CancelsDatabaseCall()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Request().Store.ListAsync(cts.Token));
    }
}
