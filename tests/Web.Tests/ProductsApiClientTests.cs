using System.Net;
using Contracts;
using Web.Contracts;
using Web.Services;

namespace Web.Tests;

/// <summary>
/// ProductsApiClient без мережі: які запити він формує і як перекладає відповіді Api
/// (200/201/204, 400 ValidationProblem, 404, 409, 500, недоступний Api, таймаут, скасування).
/// </summary>
public class ProductsApiClientTests
{
    private static readonly ProductDto Cement = new("A1", "A-100", "Цемент М400", "мішок", 40);

    private static ProductsApiClient Client(StubHttpHandler handler, TimeSpan? timeout = null) =>
        new(handler.CreateClient(timeout));

    [Fact]
    public async Task ListAsync_SendsPagingSearchAndSortToApi_AndMapsItems()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(new PagedResponse<ProductDto>([Cement], 11)));

        ProductPageModel page = await Client(handler).ListAsync(new ProductQuery(2, 5, " цемент ", "-quantity"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/api/products?page=2&pageSize=5&search=цемент&sort=-quantity", request.PathAndQuery);
        Assert.Equal("A-100", Assert.Single(page.Items).Sku);
        Assert.Equal((11, 3), (page.Total, page.TotalPages));
    }

    [Fact]
    public async Task ListAsync_WithoutSearchAndSort_DoesNotSendEmptyParameters()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(new PagedResponse<ProductDto>([], 0)));

        await Client(handler).ListAsync(new ProductQuery());

        Assert.Equal("/api/products?page=1&pageSize=10", Assert.Single(handler.Requests).PathAndQuery);
    }

    [Fact]
    public async Task FindAsync_404_ReturnsNull()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Status(HttpStatusCode.NotFound));

        Assert.Null(await Client(handler).FindAsync("NOPE"));
        Assert.Equal("/api/products/NOPE", Assert.Single(handler.Requests).PathAndQuery);
    }

    [Fact]
    public async Task FindAsync_Found_MapsDtoToFormModel()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(Cement));

        ProductModel? model = await Client(handler).FindAsync("A1");

        Assert.Equal(("A1", "A-100", "Цемент М400", "мішок", 40),
            (model!.Id, model.Sku, model.Name, model.Unit, model.Quantity));
    }

    [Fact]
    public async Task CreateAsync_PostsRequestWithoutId_AndReturnsOk()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(Cement, HttpStatusCode.Created));
        var model = new ProductModel { Id = "IGNORED", Sku = "A-100", Name = "Цемент", Unit = "мішок", Quantity = 40 };

        ApiResult result = await Client(handler).CreateAsync(model);

        Assert.True(result.Ok);
        Assert.Equal(201, result.Status);
        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Post, "/api/products"), (request.Method, request.PathAndQuery));
        Assert.Contains("\"sku\":\"A-100\"", request.Body); // camelCase, як очікує Api
        Assert.DoesNotContain("IGNORED", request.Body);
    }

    [Fact]
    public async Task UpdateAsync_PutsToProductAddress()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(Cement));

        ApiResult result = await Client(handler).UpdateAsync(new ProductModel { Id = "A1", Sku = "A-100", Name = "N", Unit = "u" });

        Assert.True(result.Ok);
        var request = Assert.Single(handler.Requests);
        Assert.Equal((HttpMethod.Put, "/api/products/A1"), (request.Method, request.PathAndQuery));
    }

    [Fact]
    public async Task Write_400ValidationProblem_ReturnsFieldErrors()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Problem(HttpStatusCode.BadRequest,
            """{"title":"One or more validation errors occurred.","status":400,"errors":{"Sku":["Артикул обов'язковий."],"Quantity":["Кількість не може бути від'ємною."]}}"""));

        ApiResult result = await Client(handler).CreateAsync(new ProductModel());

        Assert.False(result.Ok);
        Assert.Equal(ProductsApiClient.ValidationFailedMessage, result.Message);
        Assert.Equal(["Артикул обов'язковий."], result.Errors!["Sku"]);
        Assert.Equal(["Кількість не може бути від'ємною."], result.Errors["Quantity"]);
    }

    [Fact]
    public async Task Write_400WithoutFieldErrors_ShowsDetail()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Problem(HttpStatusCode.BadRequest,
            """{"title":"Некоректний запит.","status":400,"detail":"Тіло запиту не є коректним JSON."}"""));

        ApiResult result = await Client(handler).CreateAsync(new ProductModel());

        Assert.Equal("Тіло запиту не є коректним JSON.", result.Message);
        Assert.Null(result.Errors);
    }

    [Fact]
    public async Task Write_409_ShowsBusinessRuleFromDetail()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Problem(HttpStatusCode.Conflict,
            """{"title":"Порушено бізнес-правило.","status":409,"detail":"Артикул A-100 уже використовує інший товар."}"""));

        ApiResult result = await Client(handler).CreateAsync(new ProductModel());

        Assert.Equal((false, 409, "Артикул A-100 уже використовує інший товар."), (result.Ok, result.Status, result.Message));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, ProductsApiClient.NotFoundMessage)]
    [InlineData(HttpStatusCode.InternalServerError, "Сервер повернув 500.")]
    public async Task Write_OtherFailures_ReturnReadableMessage(HttpStatusCode status, string expected)
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Status(status));

        ApiResult result = await Client(handler).DeleteAsync("A1");

        Assert.Equal((false, (int)status, expected), (result.Ok, result.Status, result.Message));
        Assert.Equal(HttpMethod.Delete, Assert.Single(handler.Requests).Method);
    }

    [Fact]
    public async Task ApiUnavailable_ReadThrowsApiException_WriteReturnsMessage()
    {
        var handler = new StubHttpHandler((_, _) => throw new HttpRequestException("Connection refused"));
        ProductsApiClient client = Client(handler);

        var read = await Assert.ThrowsAsync<ApiException>(() => client.ListAsync(new ProductQuery()));
        ApiResult write = await client.CreateAsync(new ProductModel());

        Assert.Equal(ProductsApiClient.UnavailableMessage, read.Message);
        Assert.Equal((false, ProductsApiClient.UnavailableMessage), (write.Ok, write.Message));
    }

    [Fact]
    public async Task ListAsync_ServerError_ThrowsApiExceptionWithStatus()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Status(HttpStatusCode.InternalServerError));

        var error = await Assert.ThrowsAsync<ApiException>(() => Client(handler).ListAsync(new ProductQuery()));

        Assert.Equal((500, "Сервер повернув 500."), (error.Status, error.Message));
    }

    [Fact]
    public async Task ListAsync_NotJson_ThrowsApiException()
    {
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>не Api</html>")
        });

        var error = await Assert.ThrowsAsync<ApiException>(() => Client(handler).ListAsync(new ProductQuery()));

        Assert.Contains("неочікуваному форматі", error.Message);
    }

    [Fact]
    public async Task Timeout_IsReportedAsUnavailableApi_NotAsCancellation()
    {
        var handler = new StubHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return StubHttpHandler.Status(HttpStatusCode.OK);
        });

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Client(handler, TimeSpan.FromMilliseconds(100)).ListAsync(new ProductQuery()));

        Assert.Contains("не відповів", error.Message);
    }

    [Fact] // додаткове завдання 4: скасування від сторінки не маскується під «Api недоступний»
    public async Task CallerCancellation_PropagatesOperationCanceledException()
    {
        var handler = new StubHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return StubHttpHandler.Status(HttpStatusCode.OK);
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(handler).ListAsync(new ProductQuery(), cts.Token));
        Assert.True(Assert.Single(handler.Requests).Token.IsCancellationRequested);
    }

    [Fact]
    public async Task LowStockAsync_PassesThreshold()
    {
        var handler = new StubHttpHandler(_ => StubHttpHandler.Json(new List<ProductDto> { Cement with { Quantity = 2 } }));

        IReadOnlyList<ProductModel> low = await Client(handler).LowStockAsync(5);

        Assert.Equal("/api/products/low-stock?threshold=5", Assert.Single(handler.Requests).PathAndQuery);
        Assert.Equal(2, Assert.Single(low).Quantity);
    }
}
