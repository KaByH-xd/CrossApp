using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Web.Contracts;
using Web.Services;

namespace Web.Tests;

/// <summary>
/// Спільне для bUnit-тестів сторінок: ProductsApiClient поверх підставного HTTP-обробника
/// і налаштування Ui (поріг «мало» = 5, сторінка = 10 записів).
/// </summary>
public abstract class ComponentTestBase : BunitContext
{
    protected StubHttpHandler Handler { get; private set; } = null!;

    protected void UseApi(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        Handler = new StubHttpHandler(respond);
        Services.AddSingleton(new ProductsApiClient(Handler.CreateClient()));
        Services.AddSingleton(Options.Create(new UiOptions { LowStockThreshold = 5, PageSize = 10 }));
    }

    protected void UseApi(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        UseApi((request, _) => Task.FromResult(respond(request)));

    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    protected IReadOnlyList<StubHttpHandler.Recorded> RequestsTo(string pathPrefix)
    {
        lock (Handler.Requests)
            return Handler.Requests.Where(r => r.PathAndQuery.StartsWith(pathPrefix, StringComparison.Ordinal)).ToList();
    }
}
