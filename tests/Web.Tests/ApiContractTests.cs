using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Web.Contracts;
using Web.Services;

namespace Web.Tests;

/// <summary>
/// Наскрізна перевірка «ProductsApiClient ↔ справжній Api ↔ SQLite»: Api працює в пам'яті
/// (WebApplicationFactory), база — тимчасовий файл. Так ловиться розбіжність контрактів (назви полів JSON,
/// ключі помилок 400, коди відповідей), якої не помітять тести з підставними відповідями.
/// Точка входу Api задається будь-яким його типом (BadRequestHandler), бо клас Program є і в Api, і у Web.
/// </summary>
public sealed class ApiContractTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "crossapp-web-tests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Api.Errors.BadRequestHandler> _api;
    private readonly ProductsApiClient _client;

    public ApiContractTests()
    {
        _api = new WebApplicationFactory<Api.Errors.BadRequestHandler>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development"); // міграції застосовуються під час запуску
            host.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AppDb"] = $"Data Source={Path.Combine(_root, "app.db")}",
                ["Catalog:SeedSampleData"] = "false"
            }));
        });
        _client = new ProductsApiClient(_api.CreateClient());
    }

    public void Dispose()
    {
        _api.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private static ProductModel Model(string sku, string name, int quantity) =>
        new() { Sku = sku, Name = name, Unit = "шт", Quantity = quantity };

    [Fact]
    public async Task CreateEditDelete_EndToEnd()
    {
        Assert.True((await _client.CreateAsync(Model("A-100", "Цемент", 40))).Ok);

        ProductModel created = Assert.Single((await _client.ListAsync(new ProductQuery())).Items);
        Assert.Equal(("A-100", 40), (created.Sku, created.Quantity));

        created.Quantity = 7;
        Assert.True((await _client.UpdateAsync(created)).Ok);
        Assert.Equal(7, (await _client.FindAsync(created.Id))!.Quantity);

        Assert.True((await _client.DeleteAsync(created.Id)).Ok);
        Assert.Null(await _client.FindAsync(created.Id));
        Assert.Equal(0, (await _client.ListAsync(new ProductQuery())).Total);
    }

    [Fact]
    public async Task Validation400_KeysMatchFormModelProperties()
    {
        ApiResult result = await _client.CreateAsync(new ProductModel { Name = "Цвяхи", Quantity = -1 });

        Assert.Equal((false, 400, ProductsApiClient.ValidationFailedMessage), (result.Ok, result.Status, result.Message));
        // ключі ValidationProblem мають збігатися з властивостями ProductModel — так форма ставить помилки біля полів
        string[] properties = typeof(ProductModel).GetProperties().Select(p => p.Name).ToArray();
        Assert.Equal(["Quantity", "Sku", "Unit"], result.Errors!.Keys.Order());
        Assert.All(result.Errors.Keys, key => Assert.Contains(key, properties));
    }

    [Fact]
    public async Task DuplicateSku_Returns409WithBusinessMessage()
    {
        await _client.CreateAsync(Model("A-100", "Цемент", 1));

        ApiResult result = await _client.CreateAsync(Model("a-100", "Дублікат", 1));

        Assert.Equal(409, result.Status);
        Assert.Contains("A-100", result.Message);
    }

    [Fact]
    public async Task UpdateOfDeletedProduct_Returns404Message()
    {
        ApiResult result = await _client.UpdateAsync(WithId(Model("A-100", "Цемент", 1), "NOPE"));

        Assert.Equal((404, ProductsApiClient.NotFoundMessage), (result.Status, result.Message));
    }

    [Fact] // додаткове завдання 2: пошук і сортування виконує Api
    public async Task SearchAndSort_AreAppliedByApi()
    {
        await _client.CreateAsync(Model("A-1", "Цемент", 5));
        await _client.CreateAsync(Model("B-2", "цвяхи", 50));
        await _client.CreateAsync(Model("C-3", "Фарба", 20));

        ProductPageModel byQuantityDesc = await _client.ListAsync(new ProductQuery(Sort: "-quantity"));
        ProductPageModel search = await _client.ListAsync(new ProductQuery(Search: "Ц", Sort: "name"));
        ProductPageModel secondPage = await _client.ListAsync(new ProductQuery(Page: 2, PageSize: 2, Sort: "quantity"));

        Assert.Equal(["B-2", "C-3", "A-1"], byQuantityDesc.Items.Select(p => p.Sku));
        Assert.Equal(["B-2", "A-1"], search.Items.Select(p => p.Sku)); // «цвяхи» < «Цемент»: пошук і порядок без урахування регістру
        Assert.Equal((3, 2), (secondPage.Total, secondPage.TotalPages));
        Assert.Equal("B-2", Assert.Single(secondPage.Items).Sku);
    }

    [Fact]
    public async Task UnknownSort_IsRejectedByApi()
    {
        var error = await Assert.ThrowsAsync<ApiException>(() => _client.ListAsync(new ProductQuery(Sort: "price")));

        Assert.Equal(400, error.Status);
    }

    [Fact]
    public async Task LowStock_UsesApiRule()
    {
        await _client.CreateAsync(Model("A-1", "Мало", 2));
        await _client.CreateAsync(Model("B-2", "Багато", 50));

        Assert.Equal("A-1", Assert.Single(await _client.LowStockAsync(5)).Sku);
    }

    private static ProductModel WithId(ProductModel model, string id)
    {
        model.Id = id;
        return model;
    }
}
