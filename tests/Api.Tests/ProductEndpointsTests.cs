using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Api.Contracts;
using Core.Abstractions;
using Core.Domain;
using Core.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Api.Tests;

/// <summary>
/// Додаткове завдання 4: справжній конвеєр Api у пам'яті (без порту й мережі).
/// xUnit створює новий екземпляр класу на кожен тест, тож у кожного тесту власне порожнє сховище.
/// </summary>
public sealed class ProductEndpointsTests : IDisposable
{
    private const string Url = "/api/products";
    private static readonly SaveProductRequest Cement = new("A-100", "Цемент М400", "мішок", 40);

    private readonly List<WebApplicationFactory<Program>> _factories = [];
    private readonly HttpClient _client;

    public ProductEndpointsTests() => _client = CreateClient("Development", new InMemoryCatalogStore());

    public void Dispose() => _factories.ForEach(f => f.Dispose());

    private HttpClient CreateClient(string environment, ICatalogStore store)
    {
        WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment(environment);
            host.ConfigureTestServices(services => services.AddSingleton(store)); // остання реєстрація перемагає
        });
        _factories.Add(factory);
        return factory.CreateClient();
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
        HttpClient client = CreateClient(environment, new InMemoryCatalogStore());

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

    [Theory]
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
        HttpClient client = CreateClient(environment, new FailingStore());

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
        HttpClient client = CreateClient(environment, new InMemoryCatalogStore());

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
            "post /api/products 201,400,409",
            "put /api/products/{id} 200,400,404,409"
        ], actual);
    }

    /// <summary>Сховище, що завжди падає: у тексті винятку — «внутрішній шлях», якого клієнт бачити не повинен.</summary>
    private sealed class FailingStore : ICatalogStore
    {
        public const string Secret = "internal-db-path";

        private static InvalidOperationException Fail() => new(Secret);

        public IReadOnlyList<Product> List() => throw Fail();
        public Product? GetById(string id) => throw Fail();
        public void Add(Product item) => throw Fail();
        public void Update(Product item) => throw Fail();
        public bool Remove(string id) => throw Fail();
    }
}
