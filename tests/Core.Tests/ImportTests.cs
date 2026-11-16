using System.Text;
using System.Text.Json;
using Core.Domain;
using Core.Services;
using Core.Storage;
using Core.Tests.Fakes;

namespace Core.Tests;

/// <summary>
/// Асинхронний імпорт, скасування, класифікація помилок.
/// Диск використовує лише один тест (тимчасовий файл у Path.GetTempPath(), видаляється у finally);
/// решта розбирає JSON із MemoryStream або бере дані з імпортера в пам'яті.
/// Каталог data/ репозиторію тести не читають.
/// </summary>
public class ImportTests
{
    private const string ValidJson = """
        [
          { "Id": "I-1", "Name": "Рулетка", "Price": 99.0, "Quantity": 20 },
          { "Id": "I-2", "Name": "Рукавиці", "Price": 35.0, "Quantity": 150, "Unit": "уп" },
          { "Id": "I-3", "Name": "Валик", "Price": 120.0, "Quantity": 25, "Status": "Suspended" }
        ]
        """;

    private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact] // 5) скасування: уже скасований токен — файл навіть не відкривається
    public async Task ImportAsync_WhenAlreadyCancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var service = new CatalogService(new InMemoryCatalogStore());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ImportAsync(new JsonCatalogImporter(), "any.json", cts.Token));
    }

    [Fact] // 6) тимчасовий файл із некоректним записом → DomainException з номером запису
    public async Task LoadAsync_FileWithInvalidRecord_ThrowsDomainException_WithRecordNumber()
    {
        string path = Path.Combine(Path.GetTempPath(), $"core-tests-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, """
                [
                  { "Id": "T-1", "Name": "Норма", "Price": 1.0, "Quantity": 1 },
                  { "Id": "T-2", "Name": "Від'ємна ціна", "Price": -5.0, "Quantity": 1 }
                ]
                """);

            var ex = await Assert.ThrowsAsync<DomainException>(
                () => new JsonCatalogImporter().LoadAsync(path));

            Assert.StartsWith("Запис 2:", ex.Message);
            Assert.IsType<ArgumentOutOfRangeException>(ex.InnerException); // причина збережена
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LoadAsync_FromStream_ReturnsValidatedProducts()
    {
        await using var stream = Json(ValidJson);

        IReadOnlyList<Product> items = await new JsonCatalogImporter().LoadAsync(stream, "memory.json");

        Assert.Equal(["I-1", "I-2", "I-3"], items.Select(p => p.Id));
        Assert.Equal("уп", items[1].Unit);
        Assert.Equal(Product.DefaultUnit, items[0].Unit); // одиниці немає → «шт»
        Assert.Equal(ProductStatus.Suspended, items[2].Status);
    }

    [Fact] // JSON «null» замість списку — погані дані, тобто доменна помилка
    public async Task LoadAsync_NullDocument_ThrowsDomainException()
    {
        await using var stream = Json("null");

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => new JsonCatalogImporter().LoadAsync(stream, "empty.json"));
        Assert.Contains("не містить списку", ex.Message);
    }

    [Fact] // зламаний синтаксис — технічна помилка; JsonException збережено як InnerException
    public async Task LoadAsync_MalformedJson_ThrowsStorageException_WithInnerJsonException()
    {
        await using var stream = Json("[ { \"Id\": \"X\", ");

        var ex = await Assert.ThrowsAsync<StorageException>(
            () => new JsonCatalogImporter().LoadAsync(stream, "broken.json"));
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact] // додаткове 1: токен із WithCancellation доходить до ітератора через [EnumeratorCancellation]
    public async Task StreamAsync_CancelledViaWithCancellation_StopsEnumeration()
    {
        await using var stream = Json(ValidJson);
        using var cts = new CancellationTokenSource();
        var received = new List<string>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (Product p in new JsonCatalogImporter().StreamAsync(stream, "memory.json")
                               .WithCancellation(cts.Token))
            {
                received.Add(p.Id);
                await cts.CancelAsync(); // скасування після першого запису
            }
        });

        Assert.Equal(["I-1"], received);
    }

    [Fact] // скасування посередині потокового імпорту: уже додані записи лишаються, решта — ні
    public async Task ImportStreamAsync_CancelledMidway_KeepsOnlyProcessedItems()
    {
        using var cts = new CancellationTokenSource();
        var store = new InMemoryCatalogStore();
        var service = new CatalogService(store);
        var importer = new FakeImporter(TestData.Items());
        var progress = new SyncProgress<int>(n => { if (n == 2) cts.Cancel(); });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ImportStreamAsync(importer, "price.json", progress, cts.Token));

        Assert.Equal(2, store.List().Count);
        Assert.True(importer.ReceivedToken.IsCancellationRequested); // токен дійшов до імпортера
    }

    [Fact] // додаткове 2: зв'язані токени — доводимо, що спрацював САМЕ тайм-аут
    public async Task ImportWithTimeoutAsync_WhenTimeoutElapses_ThrowsTimeoutException()
    {
        using var user = new CancellationTokenSource(); // користувач нічого не скасовує
        var service = new CatalogService(new InMemoryCatalogStore());

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => service.ImportWithTimeoutAsync(
            new HangingImporter(), "slow.json", TimeSpan.FromMilliseconds(50), ct: user.Token));

        Assert.False(user.IsCancellationRequested);
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);
    }

    [Fact] // ...а скасування користувачем лишається скасуванням, а не тайм-аутом
    public async Task ImportWithTimeoutAsync_WhenUserCancels_ThrowsOperationCanceled()
    {
        using var user = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var service = new CatalogService(new InMemoryCatalogStore());

        // ThrowsAnyAsync<OperationCanceledException> не прийме TimeoutException — тип і є перевіркою.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ImportWithTimeoutAsync(
            new HangingImporter(), "slow.json", TimeSpan.FromMinutes(5), ct: user.Token));

        Assert.True(user.IsCancellationRequested);
    }
}
