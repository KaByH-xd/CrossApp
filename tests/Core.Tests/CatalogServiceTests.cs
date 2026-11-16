using Core.Events;
using Core.Services;
using Core.Storage;
using Core.Tests.Fakes;

namespace Core.Tests;

/// <summary>
/// Сервіс із сховищем у пам'яті (тиждень 5): ні диска, ні консолі. Кожен тест створює
/// власні сховище й сервіс — порядок запуску не впливає на результат.
/// </summary>
public class CatalogServiceTests
{
    [Fact] // 1) інваріант: відмова і незмінний стан
    public void Receive_WithNegativeQuantity_Throws_AndKeepsState()
    {
        // Arrange
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        var p = service.Add("SKU-1", "Кабель", "м", 10);

        // Act + Assert: конкретний тип — ArgumentOutOfRangeException (Assert.Throws перевіряє тип точно)
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Receive(p.Id, -5));
        Assert.Equal(10, store.GetById(p.Id)!.Quantity);
    }

    [Theory] // варіант «Склад»: DomainException «кількість не може бути 0» — і для приходу, і для видачі
    [InlineData(true)]
    [InlineData(false)]
    public void ZeroQuantity_ThrowsDomainException_KeepsState_AndRaisesNoEvent(bool receive)
    {
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        var p = service.Add("SKU-0", "Гвинт", "шт", 10);
        var events = 0;
        service.Changed += (_, _) => events++;

        var ex = Assert.Throws<DomainException>(() =>
        {
            if (receive) service.Receive(p.Id, 0);
            else service.Issue(p.Id, 0);
        });

        Assert.Contains("кількість не може бути 0", ex.Message);
        Assert.Equal(10, store.GetById(p.Id)!.Quantity);
        Assert.Equal(0, events);
    }

    [Fact]
    public void Issue_MoreThanStock_ThrowsDomainException_AndKeepsState()
    {
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        var p = service.Add("SKU-3", "Дюбель", "уп", 4);

        Assert.Throws<DomainException>(() => service.Issue(p.Id, 5));
        Assert.Equal(4, store.GetById(p.Id)!.Quantity);
    }

    [Fact] // 2) подія з тижня 6 як спосіб перевірки
    public void Add_RaisesChangedExactlyOnce()
    {
        var service = new CatalogService(new InMemoryCatalogStore());
        var events = new List<CatalogChangedEventArgs>();
        service.Changed += (_, e) => events.Add(e);

        service.Add("SKU-2", "Гвинт", "шт", 7);

        Assert.Single(events);
        Assert.Equal(CatalogChangeKind.Added, events[0].Kind);
        Assert.Equal(7, events[0].Delta);
    }

    [Fact]
    public void Add_WithExistingSku_ThrowsDomainException_AndRaisesNoSecondEvent()
    {
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        service.Add("SKU-4", "Рулетка", "шт", 1);
        var events = 0;
        service.Changed += (_, _) => events++;

        Assert.Throws<DomainException>(() => service.Add("sku-4", "Копія", "шт", 2)); // id нормалізується
        Assert.Equal(0, events);
        Assert.Single(store.List());
    }

    [Fact]
    public void Receive_UnknownId_ThrowsDomainException()
    {
        var service = new CatalogService(new InMemoryCatalogStore());

        Assert.Throws<DomainException>(() => service.Receive("NO-SUCH", 1));
    }

    [Fact]
    public void Remove_WithStock_ThrowsDomainException_AndKeepsRecord()
    {
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        var p = service.Add("SKU-5", "Рівень", "шт", 2);

        Assert.Throws<DomainException>(() => service.Remove(p.Id));
        Assert.NotNull(store.GetById(p.Id));
    }

    [Fact] // імпорт: подія на КОЖЕН доданий запис, наявні id пропускаються (ідемпотентність)
    public async Task ImportAsync_AddsOnlyNewItems_AndRaisesEventPerAddedItem()
    {
        var store = new InMemoryCatalogStore([Core.Domain.Product.Create("SKU-MID", "Уже є", 1m, 1)]);
        var service = new CatalogService(store);
        var added = new List<string>();
        service.Changed += (_, e) => { if (e.Kind == CatalogChangeKind.Added) added.Add(e.Id); };

        int count = await service.ImportAsync(new FakeImporter(TestData.Items()), "price.json");

        Assert.Equal(4, count);
        Assert.Equal(["SKU-BIG", "SKU-NEXT", "SKU-LOW", "SKU-TINY"], added);
        Assert.Equal(5, store.List().Count);
        Assert.Equal(1, store.GetById("SKU-MID")!.Quantity); // наявний запис не перезаписано
    }

    [Fact]
    public async Task ImportAsync_Twice_SecondRunAddsNothing()
    {
        var service = new CatalogService(new InMemoryCatalogStore());
        var importer = new FakeImporter(TestData.Items());

        int first = await service.ImportAsync(importer, "price.json");
        int second = await service.ImportAsync(new FakeImporter(TestData.Items()), "price.json");

        Assert.Equal(5, first);
        Assert.Equal(0, second);
    }

    [Fact] // CancellationToken не лише в сигнатурі: ImportAsync передає ТОЙ САМИЙ токен в імпортер
    public async Task ImportAsync_PassesTokenToImporter()
    {
        using var cts = new CancellationTokenSource();
        var importer = new FakeImporter(TestData.Items());
        var service = new CatalogService(new InMemoryCatalogStore());

        await service.ImportAsync(importer, "price.json", cts.Token);

        Assert.Equal(cts.Token, importer.ReceivedToken);
    }

    [Fact] // додаткове 3: IProgress<int> — зростаючі відсотки, останнє значення 100
    public async Task ImportAsync_ReportsIncreasingProgress_EndingAt100()
    {
        var service = new CatalogService(new InMemoryCatalogStore());
        var reports = new List<int>();

        await service.ImportAsync(new FakeImporter(TestData.Items()), "price.json",
            new SyncProgress<int>(reports.Add));

        Assert.Equal([20, 40, 60, 80, 100], reports);
    }
}
