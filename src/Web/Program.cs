using Web.Components;
using Web.Contracts;
using Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Blazor Web App, режим Interactive Server: компоненти виконуються на сервері Web,
// браузер отримує зміни DOM через SignalR-з'єднання (/_blazor).
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ── Лабораторна 12: адреса Api — лише з конфігурації (Api:BaseUrl), у .razor/.cs її немає ──
// Перевизначення: змінна середовища Api__BaseUrl або аргумент --Api:BaseUrl=...
string apiBaseUrl = builder.Configuration["Api:BaseUrl"] is { Length: > 0 } configured
    ? configured
    : throw new InvalidOperationException("Не задано Api:BaseUrl (appsettings.json Web або змінна Api__BaseUrl).");
if (!Uri.TryCreate(apiBaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out Uri? apiBase))
    throw new InvalidOperationException($"Api:BaseUrl «{apiBaseUrl}» не є абсолютною адресою.");
int timeoutSeconds = builder.Configuration.GetValue("Api:TimeoutSeconds", 10);

// Типізований HttpClient: фабрика керує пулом обробників (без вичерпання сокетів і з оновленням DNS),
// а ProductsApiClient отримує готовий клієнт із BaseAddress. Шлях «/» у кінці потрібен, щоб відносні
// адреси «api/products» дописувалися до BaseUrl, а не замінювали його останній сегмент.
builder.Services.AddHttpClient<ProductsApiClient>(client =>
{
    client.BaseAddress = apiBase;
    client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
});

builder.Services.Configure<UiOptions>(builder.Configuration.GetSection(UiOptions.Section));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// UseHttpsRedirection прибрано: у лабораторній Web слухає лише http, порт 5090 (див. launchSettings).

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
