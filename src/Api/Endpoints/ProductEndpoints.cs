using Api.Validation;
using Contracts;
using Core.Abstractions;
using Core.Domain;
using Core.Reports;
using Core.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

/// <summary>
/// Маршрути /api/products. Сховище й сервіс приходять параметрами з DI, назовні йде лише ProductDto.
/// Лабораторна 11: маршрути, DTO і JSON — ті самі, що на тижні 10; змінилося лише сховище (SQLite)
/// і те, що виклики тепер асинхронні (додаткове завдання): обробник чекає на базу через await
/// і передає CancellationToken запиту — якщо клієнт розірвав з'єднання, SQL-команда скасовується.
/// </summary>
public static class ProductEndpoints
{
    public const int MaxPageSize = 100;

    public static void MapProducts(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/products").WithTags("Products");

        group.MapGet("/", GetPage).WithName("GetProducts")
            .WithSummary("Список товарів: сторінки, пошук за артикулом або назвою, сортування (sort)");
        group.MapGet("/low-stock", GetLowStock).WithName("GetLowStock")
            .WithSummary("Товари із залишком, меншим за поріг");
        group.MapGet("/{id}", GetById).WithName("GetProductById")
            .WithSummary("Товар за id");
        group.MapPost("/", Create).WithName("CreateProduct")
            .WithSummary("Створити товар")
            .AddEndpointFilter<ValidationFilter<SaveProductRequest>>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer((operation, _, _) => // замість застарілого WithOpenApi()
            {
                operation.Description = "Id призначає сервер. Адреса нового товару — у заголовку Location. "
                                        + "Зайнятий артикул — 409. Ненульовий залишок записується як перша партія.";
                return Task.CompletedTask;
            });
        group.MapPut("/{id}", Replace).WithName("ReplaceProduct")
            .WithSummary("Замінити товар")
            .AddEndpointFilter<ValidationFilter<SaveProductRequest>>()
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete("/{id}", Delete).WithName("DeleteProduct")
            .WithSummary("Видалити товар (разом із журналом партій)");

        // Лабораторна 11, варіант «Склад»: зв'язок 1:N Products → Batches через HTTP.
        group.MapPost("/{id}/receipts", Receive).WithName("ReceiveStock")
            .WithSummary("Прийняти партію: залишок зростає, у журнал додається рядок")
            .AddEndpointFilter<ValidationFilter<ReceiveStockRequest>>()
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapGet("/{id}/receipts", GetReceipts).WithName("GetReceipts")
            .WithSummary("Журнал надходжень товару");
    }

    private static async Task<Results<Ok<PagedResponse<ProductDto>>, ValidationProblem>> GetPage(
        IAsyncCatalogStore store, CancellationToken ct, int page = 1, int pageSize = 20, string? search = null,
        string? sort = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
            errors["page"] = ["Номер сторінки — від 1."];
        if (pageSize is < 1 or > MaxPageSize)
            errors["pageSize"] = [$"Розмір сторінки — від 1 до {MaxPageSize}."];
        if (!ProductSortParser.TryParse(sort, out ProductSortField sortBy, out bool descending))
            errors["sort"] = [$"Сортування — одне з полів {string.Join(", ", ProductSortKeys.Fields)}; префікс «-» — за спаданням."];
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        // Пошук без урахування регістру й для кирилиці: SQLite-функції lower/LIKE так уміють лише з латиницею,
        // тому фільтр, сортування (лаб. 12) і сторінки рахує ProductPage у пам'яті (для навчального каталогу це прийнятно).
        // Головне для клієнта: усе це робить Api, а Blazor лише передає query-параметри й показує результат.
        ProductPage result = ProductPage.From(await store.ListAsync(ct), page, pageSize, search, sortBy, descending);
        return TypedResults.Ok(new PagedResponse<ProductDto>(
            result.Items.Select(p => p.ToContract()).ToList(), result.Total));
    }

    private static async Task<Results<Ok<List<ProductDto>>, ValidationProblem>> GetLowStock(
        IAsyncCatalogStore store, CancellationToken ct, int threshold = 5)
    {
        if (threshold < 0)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["threshold"] = ["Поріг не може бути від'ємним."]
            });

        // Звіт тижня 7 вирішує, що і в якому порядку; тут лише мапінг у контракт API.
        Dictionary<string, Product> byId = (await store.ListAsync(ct)).ToDictionary(p => p.Id);
        return TypedResults.Ok(ReportService.LowStock(byId.Values, threshold)
            .Select(line => byId[line.Id].ToContract()).ToList());
    }

    private static async Task<Results<Ok<ProductDto>, NotFound>> GetById(
        string id, IAsyncCatalogStore store, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(found.ToContract())
            : TypedResults.NotFound();

    // Quantity!.Value безпечно: ValidationFilter уже відхилив запит без кількості.
    private static async Task<Results<Created<ProductDto>, ValidationProblem>> Create(
        SaveProductRequest request, AsyncCatalogService service, CancellationToken ct)
    {
        Product created = await service.RegisterAsync(request.Sku, request.Name, request.Unit,
            request.Quantity!.Value, ct);
        return TypedResults.Created($"/api/products/{created.Id}", created.ToContract());
    }

    private static async Task<Results<Ok<ProductDto>, NotFound, ValidationProblem>> Replace(
        string id, SaveProductRequest request, AsyncCatalogService service, CancellationToken ct) =>
        await service.ReplaceAsync(id, request.Sku, request.Name, request.Unit, request.Quantity!.Value, ct)
            is { } replaced
            ? TypedResults.Ok(replaced.ToContract())
            : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> Delete(
        string id, AsyncCatalogService service, CancellationToken ct) =>
        await service.DeleteAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    // Amount!.Value безпечно: ValidationFilter відхилив запит без кількості або з кількістю ≤ 0.
    private static async Task<Results<Ok<ProductDto>, NotFound, ValidationProblem>> Receive(
        string id, ReceiveStockRequest request, AsyncCatalogService service, CancellationToken ct) =>
        await service.ReceiveAsync(id, request.Amount!.Value, ct) is { } product
            ? TypedResults.Ok(product.ToContract())
            : TypedResults.NotFound();

    private static async Task<Results<Ok<List<StockReceiptDto>>, NotFound>> GetReceipts(
        string id, AsyncCatalogService service, CancellationToken ct) =>
        await service.ReceiptsAsync(id, ct) is { } receipts
            ? TypedResults.Ok(receipts.Select(r => r.ToContract()).ToList())
            : TypedResults.NotFound();
}
