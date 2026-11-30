using Api.Contracts;
using Api.Validation;
using Core.Abstractions;
using Core.Domain;
using Core.Reports;
using Core.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

/// <summary>
/// Маршрути /api/products. Сховище й сервіс приходять параметрами з DI, назовні йде лише ProductDto.
/// Читання бере ICatalogStore, зміни — CatalogService (бізнес-правила, події). ICatalogStore синхронний
/// (лабораторна 9, і приклади лабораторної 10), тому обробники не загортають його у Task штучно.
/// </summary>
public static class ProductEndpoints
{
    public const int MaxPageSize = 100;

    public static void MapProducts(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/products").WithTags("Products");

        group.MapGet("/", GetPage).WithName("GetProducts")
            .WithSummary("Список товарів: сторінки й пошук за артикулом або назвою");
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
                                        + "Зайнятий артикул — 409.";
                return Task.CompletedTask;
            });
        group.MapPut("/{id}", Replace).WithName("ReplaceProduct")
            .WithSummary("Замінити товар")
            .AddEndpointFilter<ValidationFilter<SaveProductRequest>>()
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete("/{id}", Delete).WithName("DeleteProduct")
            .WithSummary("Видалити товар");
    }

    private static Results<Ok<PagedResponse<ProductDto>>, ValidationProblem> GetPage(
        ICatalogStore store, int page = 1, int pageSize = 20, string? search = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
            errors["page"] = ["Номер сторінки — від 1."];
        if (pageSize is < 1 or > MaxPageSize)
            errors["pageSize"] = [$"Розмір сторінки — від 1 до {MaxPageSize}."];
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        ProductPage result = ProductPage.From(store.List(), page, pageSize, search);
        return TypedResults.Ok(new PagedResponse<ProductDto>(
            result.Items.Select(ProductDto.From).ToList(), result.Total));
    }

    private static Results<Ok<List<ProductDto>>, ValidationProblem> GetLowStock(
        ICatalogStore store, int threshold = 5)
    {
        if (threshold < 0)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["threshold"] = ["Поріг не може бути від'ємним."]
            });

        // Звіт тижня 7 вирішує, що і в якому порядку; тут лише мапінг у контракт API.
        Dictionary<string, Product> byId = store.List().ToDictionary(p => p.Id);
        return TypedResults.Ok(ReportService.LowStock(byId.Values, threshold)
            .Select(line => ProductDto.From(byId[line.Id])).ToList());
    }

    private static Results<Ok<ProductDto>, NotFound> GetById(string id, ICatalogStore store) =>
        store.GetById(id) is { } found
            ? TypedResults.Ok(ProductDto.From(found))
            : TypedResults.NotFound();

    // Quantity!.Value безпечно: ValidationFilter уже відхилив запит без кількості.
    private static Results<Created<ProductDto>, ValidationProblem> Create(
        SaveProductRequest request, CatalogService service)
    {
        Product created = service.Register(request.Sku, request.Name, request.Unit, request.Quantity!.Value);
        return TypedResults.Created($"/api/products/{created.Id}", ProductDto.From(created));
    }

    private static Results<Ok<ProductDto>, NotFound, ValidationProblem> Replace(
        string id, SaveProductRequest request, CatalogService service) =>
        service.Replace(id, request.Sku, request.Name, request.Unit, request.Quantity!.Value) is { } replaced
            ? TypedResults.Ok(ProductDto.From(replaced))
            : TypedResults.NotFound();

    private static Results<NoContent, NotFound> Delete(string id, CatalogService service) =>
        service.Delete(id) ? TypedResults.NoContent() : TypedResults.NotFound();
}
