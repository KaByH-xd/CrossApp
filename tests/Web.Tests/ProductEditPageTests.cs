using System.Net;
using Bunit;
using Contracts;
using Web.Components.Pages;

namespace Web.Tests;

/// <summary>Форма /products/new і /products/{id}: DataAnnotations, помилки 400 від Api біля полів, 409, 404.</summary>
public class ProductEditPageTests : ComponentTestBase
{
    private const string ValidationProblem =
        """{"title":"One or more validation errors occurred.","status":400,"errors":{"Sku":["Артикул обов'язковий."],"Unit":["Одиниця виміру обов'язкова, до 20 символів."],"Quantity":["Кількість не може бути від'ємною."]}}""";

    [Fact]
    public void ClientValidation_BlocksRequest_AndShowsMessagesNextToFields()
    {
        UseApi(_ => StubHttpHandler.Status(HttpStatusCode.Created));
        var page = Render<ProductEdit>();

        page.Find("form").Submit();

        Assert.Contains("Артикул обов'язковий.", page.Find("#sku + .validation-message").TextContent);
        Assert.Contains("Назва обов'язкова.", page.Markup);
        Assert.Empty(Handler.Requests); // невалідна форма в Api не пішла
    }

    [Fact]
    public void Server400_ShowsGeneralMessageAndFieldErrors()
    {
        UseApi(_ => StubHttpHandler.Problem(HttpStatusCode.BadRequest, ValidationProblem));
        var page = Render<ProductEdit>();
        page.Find("#client-validation").Change(false); // вимкнути DataAnnotations — перевіряє лише Api
        page.Find("#name").Change("Цвяхи");
        page.Find("#quantity").Change("-1");

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Дані не пройшли перевірку.", page.Markup));
        Assert.Contains("Артикул обов'язковий.", page.Find("#sku + .validation-message").TextContent);
        Assert.Contains("Одиниця виміру обов'язкова", page.Find("#unit + .validation-message").TextContent);
        Assert.Contains("Кількість не може бути від'ємною.", page.Find("#quantity + .validation-message").TextContent);
        Assert.Contains("Sku: Артикул обов'язковий.", page.Find("ul.server-errors").TextContent);
        var request = Assert.Single(Handler.Requests);
        Assert.Equal((HttpMethod.Post, "/api/products"), (request.Method, request.PathAndQuery));
        Assert.Contains("\"quantity\":-1", request.Body);
    }

    [Fact]
    public void EditingFieldClearsItsServerError()
    {
        UseApi(_ => StubHttpHandler.Problem(HttpStatusCode.BadRequest, ValidationProblem));
        var page = Render<ProductEdit>();
        page.Find("#client-validation").Change(false);
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#sku + .validation-message")));

        page.Find("#sku").Change("A-100");

        Assert.Empty(page.FindAll("#sku + .validation-message"));
        Assert.NotEmpty(page.FindAll("#unit + .validation-message"));
    }

    [Fact]
    public void Server409_ShowsBusinessRuleMessage()
    {
        UseApi(_ => StubHttpHandler.Problem(HttpStatusCode.Conflict,
            """{"title":"Порушено бізнес-правило.","status":409,"detail":"Артикул A-100 уже використовує інший товар."}"""));
        var page = Render<ProductEdit>();
        Fill(page, "A-100", "Цемент", "мішок", "5");

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Артикул A-100 уже використовує інший товар.", page.Find(".alert-danger").TextContent));
    }

    [Fact]
    public void Create_Success_PostsAndReturnsToList()
    {
        UseApi(_ => StubHttpHandler.Json(new ProductDto("A1", "A-100", "Цемент", "мішок", 5), HttpStatusCode.Created));
        var page = Render<ProductEdit>();
        Fill(page, "a-100", "Цемент", "мішок", "5");

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.EndsWith("/products?saved=A-100", Navigation.Uri));
        Assert.Contains("\"sku\":\"a-100\"", Assert.Single(Handler.Requests).Body);
    }

    [Fact]
    public void Edit_LoadsProduct_AndSavesWithPut()
    {
        UseApi(request => request.Method == HttpMethod.Get
            ? StubHttpHandler.Json(new ProductDto("A1", "A-100", "Цемент", "мішок", 5))
            : StubHttpHandler.Json(new ProductDto("A1", "A-100", "Цемент", "мішок", 7)));
        var page = Render<ProductEdit>(p => p.Add(x => x.Id, "A1"));
        page.WaitForAssertion(() => Assert.Equal("A-100", page.Find("#sku").GetAttribute("value")));

        page.Find("#quantity").Change("7");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains(Handler.Requests, r => r.Method == HttpMethod.Put));
        var put = Handler.Requests.Single(r => r.Method == HttpMethod.Put);
        Assert.Equal("/api/products/A1", put.PathAndQuery);
        Assert.Contains("\"quantity\":7", put.Body);
    }

    [Fact]
    public void UnknownId_Shows404Message()
    {
        UseApi(_ => StubHttpHandler.Status(HttpStatusCode.NotFound));

        var page = Render<ProductEdit>(p => p.Add(x => x.Id, "NOPE"));

        page.WaitForAssertion(() => Assert.Contains("Товар з id «NOPE» не знайдено (404)", page.Markup));
        Assert.Empty(page.FindAll("form"));
    }

    [Fact]
    public void ApiUnavailable_OnSave_ShowsMessage()
    {
        UseApi((_, _) => throw new HttpRequestException("Connection refused"));
        var page = Render<ProductEdit>();
        Fill(page, "A-100", "Цемент", "мішок", "5");

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Api недоступний. Перевірте, чи запущено src/Api.", page.Markup));
    }

    private static void Fill(IRenderedComponent<ProductEdit> page, string sku, string name, string unit, string quantity)
    {
        page.Find("#sku").Change(sku);
        page.Find("#name").Change(name);
        page.Find("#unit").Change(unit);
        page.Find("#quantity").Change(quantity);
    }
}
