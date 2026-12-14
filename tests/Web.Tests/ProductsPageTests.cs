using System.Net;
using Bunit;
using Contracts;
using Web.Components.Pages;

namespace Web.Tests;

/// <summary>Сторінка /products: стани (завантаження, порожньо, помилка), підсвітка, сортування, видалення, скасування.</summary>
public class ProductsPageTests : ComponentTestBase
{
    private static readonly List<ProductDto> Stock =
    [
        new("A1", "A-100", "Цемент М400", "мішок", 40),
        new("B2", "B-200", "Цвяхи 100 мм", "кг", 3)
    ];

    private static HttpResponseMessage Default(HttpRequestMessage request, List<ProductDto> items) =>
        request.RequestUri!.AbsolutePath.EndsWith("/low-stock", StringComparison.Ordinal)
            ? StubHttpHandler.Json(items.Where(p => p.Quantity < 5).ToList())
            : StubHttpHandler.Json(new PagedResponse<ProductDto>(items, items.Count));

    [Fact]
    public void ShowsTableFromApi_AndHighlightsLowStockRows()
    {
        UseApi(request => Default(request, Stock));

        var page = Render<Products>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));
        var rows = page.FindAll("tbody tr");
        Assert.Contains("A-100", rows[0].TextContent);
        Assert.DoesNotContain("low-stock", rows[0].ClassName ?? "");
        Assert.Contains("low-stock", rows[1].ClassName); // 3 < 5 — за даними /low-stock
        Assert.Contains("мало", rows[1].TextContent);
        Assert.Contains("знайдено 2", page.Markup);
    }

    [Fact]
    public void EmptyCatalog_ShowsEmptyText()
    {
        UseApi(request => Default(request, []));

        var page = Render<Products>();

        page.WaitForAssertion(() => Assert.Contains("Записів ще немає.", page.Markup));
        Assert.Empty(page.FindAll("table"));
    }

    [Fact]
    public void ApiUnavailable_ShowsMessageInsteadOfTable()
    {
        UseApi((_, _) => throw new HttpRequestException("Connection refused"));

        var page = Render<Products>();

        page.WaitForAssertion(() => Assert.Contains("Api недоступний. Перевірте, чи запущено src/Api.", page.Markup));
        Assert.Empty(page.FindAll("table"));
    }

    [Fact]
    public void WhileWaiting_ShowsLoadingText()
    {
        var never = new TaskCompletionSource<HttpResponseMessage>();
        UseApi((_, _) => never.Task);

        var page = Render<Products>();

        Assert.Contains("Завантаження…", page.Markup);
    }

    [Fact] // додаткове завдання 2: сортування робить Api, сторінка лише передає sort у запиті
    public void ClickOnQuantityHeader_RequestsSortedPageFromApi()
    {
        UseApi(request => Default(request, Stock));
        Navigation.NavigateTo("products");
        var page = Render<Products>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        page.Find("button.sort-quantity").Click();
        Assert.EndsWith("/products?sort=quantity", Navigation.Uri);
        page.WaitForAssertion(() => Assert.Contains(RequestsTo("/api/products?"), r => r.PathAndQuery.EndsWith("&sort=quantity")));

        page.Find("button.sort-quantity").Click(); // повторно — за спаданням
        Assert.EndsWith("/products?sort=-quantity", Navigation.Uri);
        page.WaitForAssertion(() => Assert.Contains(RequestsTo("/api/products?"), r => r.PathAndQuery.EndsWith("&sort=-quantity")));
    }

    [Fact] // додаткове завдання 2: пошук теж на боці Api
    public void Search_SendsSearchParameterToApi()
    {
        UseApi(request => Default(request, Stock));
        var page = Render<Products>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        page.Find("input[type=search]").Change("цвяхи");
        page.Find("form[role=search]").Submit();

        page.WaitForAssertion(() => Assert.Contains(RequestsTo("/api/products?"), r => r.PathAndQuery.EndsWith("&search=цвяхи")));
    }

    [Fact] // додаткове завдання 1: підтвердження, DELETE і оновлення списку без перезавантаження сторінки
    public void Delete_AsksForConfirmation_ThenDeletesAndReloadsList()
    {
        var items = new List<ProductDto>(Stock);
        UseApi(request =>
        {
            if (request.Method == HttpMethod.Delete)
            {
                items.RemoveAll(p => request.RequestUri!.AbsolutePath.EndsWith("/" + p.Id, StringComparison.Ordinal));
                return StubHttpHandler.Status(HttpStatusCode.NoContent);
            }
            return Default(request, items);
        });
        var page = Render<Products>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        page.FindAll("button.ask-delete")[0].Click();
        Assert.Contains("Видалити A-100?", page.Markup);
        Assert.Empty(RequestsTo("/api/products/A1")); // до підтвердження нічого не видалено

        page.Find("button.confirm-delete").Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("tbody tr")));
        Assert.Equal(HttpMethod.Delete, Assert.Single(RequestsTo("/api/products/A1")).Method);
        Assert.Contains("Товар A-100 видалено.", page.Markup);
        Assert.Equal(2, RequestsTo("/api/products?").Count); // перше завантаження + перечитування після DELETE
    }

    [Fact]
    public void Delete_CanBeCancelled()
    {
        UseApi(request => Default(request, Stock));
        var page = Render<Products>();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("tbody tr").Count));

        page.FindAll("button.ask-delete")[0].Click();
        page.FindAll("tbody tr")[0].QuerySelectorAll("button")[1].Click(); // «Скасувати»

        Assert.DoesNotContain("Видалити A-100?", page.Markup);
        Assert.DoesNotContain(Handler.Requests, r => r.Method == HttpMethod.Delete);
    }

    [Fact] // додаткове завдання 4: новий запит скасовує попередній, вихід зі сторінки — поточний
    public async Task NewQueryCancelsPreviousRequest_AndDisposeCancelsCurrent()
    {
        UseApi(async (request, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct); // Api «думає», доки запит не скасують
            return Default(request, Stock);
        });
        var page = Render<Products>();
        page.WaitForAssertion(() => Assert.Equal(2, Handler.Requests.Count)); // список + low-stock

        Navigation.NavigateTo("products?search=x");
        page.WaitForAssertion(() => Assert.Equal(4, Handler.Requests.Count));

        var requests = Handler.Requests.ToList();
        Assert.All(requests.Take(2), r => Assert.True(r.Token.IsCancellationRequested));
        Assert.All(requests.Skip(2), r => Assert.False(r.Token.IsCancellationRequested));

        await DisposeComponentsAsync();
        Assert.All(requests.Skip(2), r => Assert.True(r.Token.IsCancellationRequested));
    }
}
