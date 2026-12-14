using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Contracts;
using Core.Abstractions;
using Core.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Api.Tests;

/// <summary>
/// Додаткове завдання 4 (тиждень 10): справжній конвеєр Api у пам'яті (без порту й мережі).
/// Тиждень 11: сховище справжнє — SQLite у тимчасовому файлі, схему створюють міграції під час запуску
/// в Development. xUnit створює новий екземпляр класу на кожен тест, тож у кожного тесту власна база.
/// </summary>
public sealed class ProductEndpointsTests : IDisposable
{
    private const string Url = "/api/products";
    private static readonly SaveProductRequest Cement = new("A-100", "Цемент М400", "мішок", 40);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "crossapp-api-tests", Guid.NewGuid().ToString("N"));
    private readonly List<WebApplicationFactory<Program>> _factories = [];
    private readonly HttpClient _client;

    public ProductEndpointsTests() => _client = CreateClient("Development");

    private string DatabasePath => Path.Combine(_root, "data", "app.db");

    public void Dispose()
    {
        _factories.ForEach(f => f.Dispose());
        SqliteConnection.ClearAllPools(); // відпустити файл бази, щоб його можна було видалити
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    /// <summary>
    /// Api з базою в тимчасовому каталозі тесту (ConnectionStrings:AppDb — як у appsettings, лише шлях інший)
    /// і без демонстраційних даних. <paramref name="replace"/> підміняє залежності, як ConfigureTestServices.
    /// </summary>
    private HttpClient CreateClient(string environment, Action<IServiceCollection>? replace = null) =>
        CreateFactory(environment, replace).CreateClient();

    private WebApplicationFactory<Program> CreateFactory(string environment, Action<IServiceCollection>? replace = null,
        string? databasePath = null, bool seed = false, IReadOnlyDictionary<string, string?>? settings = null)
    {
        WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment(environment);
            host.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AppDb"] = $"Data Source={databasePath ?? DatabasePath}",
                ["Catalog:SeedSampleData"] = seed ? "true" : "false"
            }));
            if (settings is not null)
                host.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            if (replace is not null)
                host.ConfigureTestServices(replace); // остання реєстрація перемагає
        });
        _factories.Add(factory);
        return factory;
    }

    private async Task<ProductDto> CreateAsync(SaveProductRequest request)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Url, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductDto>())!;
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string[]> ErrorKeysAsync(HttpResponseMessage response) =>
        (await ReadProblemAsync(response)).GetProperty("errors").EnumerateObject().Select(p => p.Name).Order().ToArray();

    [Fact]
    public async Task Post_Returns201_AndLocationLeadsToCreatedProduct()
    {
        HttpResponseMessage post = await _client.PostAsJsonAsync(Url, Cement);
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);

        HttpResponseMessage get = await _client.GetAsync(post.Headers.Location);

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        ProductDto? product = await get.Content.ReadFromJsonAsync<ProductDto>();
        Assert.Equal(new ProductDto(product!.Id, "A-100", "Цемент М400", "мішок", 40), product);
    }

    [Fact] // контракт: рівно п'ять полів, camelCase, кирилиця без escape-кодів
    public async Task Response_ContainsOnlyContractFields_InReadableJson()
    {
        ProductDto created = await CreateAsync(Cement);

        string json = await _client.GetStringAsync($"{Url}/{created.Id}");

        string expected = "{\"id\":\"" + created.Id
                          + "\",\"sku\":\"A-100\",\"name\":\"Цемент М400\",\"unit\":\"мішок\",\"quantity\":40}";
        Assert.Equal(expected, json);
    }

    [Fact]
    public async Task Crud_FullCycle_GetAfterDeleteReturns404()
    {
        string url = $"{Url}/{(await CreateAsync(Cement)).Id}";

        HttpResponseMessage put = await _client.PutAsJsonAsync(url, Cement with { Name = "Цемент М500", Quantity = 35 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        ProductDto? updated = await _client.GetFromJsonAsync<ProductDto>(url);
        Assert.Equal(("Цемент М500", 35), (updated!.Name, updated.Quantity));

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task UnknownId_Returns404ProblemDetails(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{Url}/nope");
        if (method == "PUT")
            request.Content = JsonContent.Create(Cement);

        HttpResponseMessage response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(404, (await ReadProblemAsync(response)).GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("""{"sku":"","name":"X","unit":"","quantity":-1}""", "Quantity,Sku,Unit")]
    [InlineData("""{"sku":"  ","name":" ","unit":"шт","quantity":0}""", "Name,Sku")]
    [InlineData("""{}""", "Name,Quantity,Sku,Unit")]
    [InlineData("""{"sku":null,"name":"X","unit":"шт","quantity":1}""", "Sku")]
    public async Task Post_InvalidFields_Returns400WithFieldNames(string body, string expectedKeys)
    {
        HttpResponseMessage response = await _client.PostAsync(Url, Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(expectedKeys.Split(','), await ErrorKeysAsync(response));
    }

    [Theory] // межі довжини: рівно максимум — можна, на один символ більше — 400
    [InlineData(50, 200, 20, HttpStatusCode.Created)]
    [InlineData(51, 200, 20, HttpStatusCode.BadRequest)]
    [InlineData(50, 201, 20, HttpStatusCode.BadRequest)]
    [InlineData(50, 200, 21, HttpStatusCode.BadRequest)]
    public async Task Post_ChecksLengthLimits(int sku, int name, int unit, HttpStatusCode expected)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Url,
            new SaveProductRequest(new string('s', sku), new string('n', name), new string('u', unit), 0));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory] // тіло не розібралося: 400 і в Development, і в Production, без внутрішніх деталей
    [InlineData("Development", "", "Request")]
    [InlineData("Development", "null", "Request")]
    [InlineData("Development", "{ broken", null)]
    [InlineData("Development", """{"sku":"A","name":"X","unit":"шт","quantity":"abc"}""", "Quantity")]
    [InlineData("Production", "", "Request")]
    [InlineData("Production", """{"sku":"A","name":"X","unit":"шт","quantity":"abc"}""", "Quantity")]
    public async Task Post_UnreadableBody_Returns400(string environment, string body, string? expectedKey)
    {
        HttpClient client = CreateClient(environment);

        HttpResponseMessage response = await client.PostAsync(Url, Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("Exception", await response.Content.ReadAsStringAsync());
        string key = Assert.Single(await ErrorKeysAsync(response));
        if (expectedKey is not null)
            Assert.Equal(expectedKey, key);
    }

    [Fact]
    public async Task Post_WithoutJsonContentType_Returns415()
    {
        HttpResponseMessage response = await _client.PostAsync(Url, new StringContent("{}", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Put_WithEmptyName_Returns400_AndKeepsProduct()
    {
        ProductDto created = await CreateAsync(Cement);

        HttpResponseMessage response = await _client.PutAsJsonAsync($"{Url}/{created.Id}", Cement with { Name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["Name"], await ErrorKeysAsync(response));
        Assert.Equal(created, await _client.GetFromJsonAsync<ProductDto>($"{Url}/{created.Id}"));
    }

    [Fact] // PUT ідемпотентний: другий такий самий запит дає той самий стан (і не конфліктує сам із собою)
    public async Task Put_Twice_GivesSameResult()
    {
        string url = $"{Url}/{(await CreateAsync(Cement)).Id}";
        SaveProductRequest change = Cement with { Quantity = 7 };

        string first = await (await _client.PutAsJsonAsync(url, change)).Content.ReadAsStringAsync();
        HttpResponseMessage second = await _client.PutAsJsonAsync(url, change);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(first, await second.Content.ReadAsStringAsync());
    }

    [Fact] // додаткове 3: DomainException → 409
    public async Task DuplicateSku_Returns409_ForPostAndPut()
    {
        await CreateAsync(Cement);
        ProductDto other = await CreateAsync(Cement with { Sku = "B-200" });

        HttpResponseMessage post = await _client.PostAsJsonAsync(Url, Cement with { Sku = "a-100" });
        HttpResponseMessage put = await _client.PutAsJsonAsync($"{Url}/{other.Id}", Cement);

        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
        Assert.Contains("A-100", (await ReadProblemAsync(post)).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
    }

    [Fact] // додаткове 1
    public async Task Get_PagesAndSearches()
    {
        foreach (int i in Enumerable.Range(1, 5))
            await CreateAsync(new SaveProductRequest($"C-{i}", $"Кабель {i}", "м", i));
        await CreateAsync(Cement);

        var page = await _client.GetFromJsonAsync<PagedResponse<ProductDto>>(
            $"{Url}?page=2&pageSize=2&search={Uri.EscapeDataString("КАБЕЛЬ")}");

        Assert.Equal(5, page!.Total);
        Assert.Equal(["C-3", "C-4"], page.Items.Select(p => p.Sku));
    }

    [Theory] // лабораторна 12, додаткове 2: сортування на боці Api
    [InlineData("", "A-100,S-1,S-2")]
    [InlineData("?sort=-sku", "S-2,S-1,A-100")]
    [InlineData("?sort=quantity", "S-2,S-1,A-100")]
    [InlineData("?sort=-QUANTITY", "A-100,S-1,S-2")]
    [InlineData("?sort=name", "S-1,S-2,A-100")]
    public async Task Get_Sorts(string query, string expected)
    {
        await CreateAsync(new SaveProductRequest("S-2", "Брус", "м", 1));
        await CreateAsync(new SaveProductRequest("S-1", "Анкер", "шт", 10));
        await CreateAsync(Cement); // «Цемент М400», 40

        var page = await _client.GetFromJsonAsync<PagedResponse<ProductDto>>(Url + query);

        Assert.Equal(expected, string.Join(',', page!.Items.Select(p => p.Sku)));
    }

    [Theory]
    [InlineData("?sort=price", "sort")]
    [InlineData("?sort=-", "sort")]
    [InlineData("?page=0", "page")]
    [InlineData("?pageSize=0", "pageSize")]
    [InlineData("?pageSize=101", "pageSize")]
    [InlineData("?page=abc", "Request")]
    [InlineData("/low-stock?threshold=-1", "threshold")]
    public async Task Get_InvalidQuery_Returns400(string query, string expectedKey)
    {
        HttpResponseMessage response = await _client.GetAsync(Url + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([expectedKey], await ErrorKeysAsync(response));
    }

    [Theory] // варіант «Склад»: строго менше за поріг, типовий поріг — 5
    [InlineData("", "L-1")]
    [InlineData("?threshold=6", "L-1,L-5")]
    [InlineData("?threshold=0", "")]
    public async Task LowStock_ReturnsProductsBelowThreshold(string query, string expected)
    {
        await CreateAsync(new SaveProductRequest("L-5", "П'ять", "шт", 5));
        await CreateAsync(new SaveProductRequest("L-1", "Один", "шт", 1));
        await CreateAsync(Cement);

        var items = await _client.GetFromJsonAsync<List<ProductDto>>($"{Url}/low-stock{query}");

        Assert.Equal(expected, string.Join(',', items!.Select(p => p.Sku)));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task UnexpectedException_Returns500_WithoutDetails(string environment)
    {
        HttpClient client = CreateClient(environment,
            services => services.AddScoped<IAsyncCatalogStore>(_ => new FailingStore()));

        HttpResponseMessage response = await client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"status\":500", body);
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain(FailingStore.Secret, body);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApiAndScalar_AreAvailableOnlyInDevelopment(string environment, HttpStatusCode expected)
    {
        HttpClient client = CreateClient(environment);

        Assert.Equal(expected, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(expected, (await client.GetAsync("/scalar/v1")).StatusCode);
    }

    [Fact]
    public async Task OpenApi_DescribesAllRoutesAndStatusCodes()
    {
        JsonElement paths = (await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json")).GetProperty("paths");

        string[] actual = paths.EnumerateObject()
            .Where(p => p.Name.StartsWith(Url))
            .SelectMany(p => p.Value.EnumerateObject().Select(m =>
                $"{m.Name} {p.Name.TrimEnd('/')} {string.Join(',', m.Value.GetProperty("responses").EnumerateObject().Select(r => r.Name).Order())}"))
            .Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(
        [
            "delete /api/products/{id} 204,404",
            "get /api/products 200,400",
            "get /api/products/low-stock 200,400",
            "get /api/products/{id} 200,404",
            "get /api/products/{id}/receipts 200,404",
            "post /api/products 201,400,409",
            "post /api/products/{id}/receipts 200,400,404,409",
            "put /api/products/{id} 200,400,404,409"
        ], actual);
    }

    // ═════════════ Лабораторна 11: SQLite ═════════════

    [Fact] // завдання 8 / DoD 2: POST, «Ctrl+C», новий запуск з тим самим файлом — GET списку бачить запис
    public async Task Data_SurvivesApiRestart()
    {
        ProductDto created = await CreateAsync(Cement);
        _factories[0].Dispose(); // зупинка першого екземпляра Api

        HttpClient restarted = CreateClient("Development");
        var page = await restarted.GetFromJsonAsync<PagedResponse<ProductDto>>(Url);

        Assert.Equal(created, Assert.Single(page!.Items));
        Assert.True(File.Exists(DatabasePath)); // база саме там, куди вказує ConnectionStrings:AppDb
    }

    [Fact] // самоперевірка 5: одночасні POST з одним артикулом — один 201, решта 409, жодного 500
    public async Task ParallelPostsWithSameSku_OneCreated_OthersConflict()
    {
        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => _client.PostAsJsonAsync(Url, Cement with { Name = $"Цемент {i}" })));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact] // варіант «Склад», 1:N: створення пише першу партію, надходження — наступні, PUT — жодної
    public async Task Receipts_AreJournaled_AndIncreaseQuantity()
    {
        ProductDto created = await CreateAsync(Cement);
        string url = $"{Url}/{created.Id}";

        HttpResponseMessage receive = await _client.PostAsJsonAsync($"{url}/receipts", new ReceiveStockRequest(10));
        await _client.PutAsJsonAsync(url, Cement with { Quantity = 20 });

        Assert.Equal(HttpStatusCode.OK, receive.StatusCode);
        Assert.Equal(50, (await receive.Content.ReadFromJsonAsync<ProductDto>())!.Quantity);
        var receipts = await _client.GetFromJsonAsync<List<StockReceiptDto>>($"{url}/receipts");
        Assert.Equal([40, 10], receipts!.Select(r => r.Amount));
        Assert.Equal(20, (await _client.GetFromJsonAsync<ProductDto>(url))!.Quantity);
    }

    [Theory]
    [InlineData("""{"amount":0}""", "Amount")]
    [InlineData("""{"amount":-3}""", "Amount")]
    [InlineData("""{}""", "Amount")]
    public async Task Receive_InvalidAmount_Returns400(string body, string expectedKey)
    {
        ProductDto created = await CreateAsync(Cement);

        HttpResponseMessage response = await _client.PostAsync($"{Url}/{created.Id}/receipts", Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([expectedKey], await ErrorKeysAsync(response));
    }

    [Fact]
    public async Task Receipts_ForUnknownProduct_Return404()
    {
        Assert.Equal(HttpStatusCode.NotFound,
            (await _client.PostAsJsonAsync($"{Url}/nope/receipts", new ReceiveStockRequest(1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Url}/nope/receipts")).StatusCode);
    }

    [Fact] // DELETE видаляє і журнал (каскад); новий товар із тим самим артикулом починає журнал з нуля
    public async Task Delete_RemovesReceipts()
    {
        ProductDto first = await CreateAsync(Cement);
        await _client.DeleteAsync($"{Url}/{first.Id}");

        ProductDto second = await CreateAsync(Cement with { Quantity = 0 });

        Assert.Empty((await _client.GetFromJsonAsync<List<StockReceiptDto>>($"{Url}/{second.Id}/receipts"))!);
    }

    [Fact] // у Development демонстраційні дані потрапляють у порожню базу один раз, не при кожному запуску
    public async Task SampleData_IsSeededOnlyIntoEmptyDatabase()
    {
        WebApplicationFactory<Program> Seeded() => CreateFactory("Development", seed: true);

        int first = (await Seeded().CreateClient().GetFromJsonAsync<PagedResponse<ProductDto>>(Url))!.Total;
        int second = (await Seeded().CreateClient().GetFromJsonAsync<PagedResponse<ProductDto>>(Url))!.Total;

        Assert.Equal((20, 20), (first, second));
    }

    [Fact] // Production не застосовує міграції сам: без `database update` — 500 без подробиць, а не текст SQLite
    public async Task Production_WithoutMigrations_Returns500WithoutDatabaseDetails()
    {
        HttpClient client = CreateFactory("Production", databasePath: Path.Combine(_root, "prod", "app.db")).CreateClient();

        HttpResponseMessage response = await client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("no such table", body);
        Assert.DoesNotContain("SQLite", body);
    }

    // ═════════════ Лабораторна 12: CORS для Web-клієнта ═════════════

    private static HttpRequestMessage Preflight(string origin, string method = "POST")
    {
        var request = new HttpRequestMessage(HttpMethod.Options, Url);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return request;
    }

    [Theory] // origin Web з appsettings.json (Cors:WebOrigin) дозволено для будь-якого методу і заголовка
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Cors_Preflight_FromWebOrigin_IsAllowed(string method)
    {
        HttpResponseMessage response = await _client.SendAsync(Preflight("http://localhost:5090", method));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:5090", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains(method, response.Headers.GetValues("Access-Control-Allow-Methods").Single());
    }

    [Fact]
    public async Task Cors_SimpleGet_FromWebOrigin_GetsAllowOriginHeader()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.Add("Origin", "http://localhost:5090");

        HttpResponseMessage response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("http://localhost:5090", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact] // чужий origin: Api відповідає, але без дозволу — браузер такий запит заблокує
    public async Task Cors_OtherOrigin_IsNotAllowed()
    {
        HttpResponseMessage response = await _client.SendAsync(Preflight("http://evil.test"));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact] // origin — з конфігурації, а не з коду: інший Cors:WebOrigin замінює типовий
    public async Task Cors_Origin_ComesFromConfiguration()
    {
        HttpClient client = CreateFactory("Development",
            settings: new Dictionary<string, string?> { ["Cors:WebOrigin"] = "http://web.test:7000" }).CreateClient();

        HttpResponseMessage configured = await client.SendAsync(Preflight("http://web.test:7000"));
        HttpResponseMessage old = await client.SendAsync(Preflight("http://localhost:5090"));

        Assert.Equal("http://web.test:7000", configured.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(old.Headers.Contains("Access-Control-Allow-Origin"));
    }

    /// <summary>Сховище, що завжди падає: у тексті винятку — «внутрішній шлях», якого клієнт бачити не повинен.</summary>
    private sealed class FailingStore : IAsyncCatalogStore
    {
        public const string Secret = "internal-db-path";

        private static Task<T> Fail<T>() => Task.FromException<T>(new InvalidOperationException(Secret));

        public Task<IReadOnlyList<Product>> ListAsync(CancellationToken ct = default) => Fail<IReadOnlyList<Product>>();
        public Task<Product?> GetByIdAsync(string id, CancellationToken ct = default) => Fail<Product?>();
        public Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default) => Fail<Product?>();
        public Task AddAsync(Product item, CancellationToken ct = default) => Fail<bool>();
        public Task<bool> UpdateAsync(Product item, CancellationToken ct = default) => Fail<bool>();
        public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => Fail<bool>();
    }
}
