using System.Text.Encodings.Web;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Contracts;
using Core;
using Core.Abstractions;
using Core.Services;
using FluentValidation;
using Infrastructure;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Формат помилок RFC 9457. Порядок обробників = порядок реєстрації; що не обробив жоден — 500 без подробиць.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Помилка розбору запиту — завжди виняток (типово так лише в Development), щоб BadRequestHandler
// відповідав однаково в усіх середовищах.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

// Кирилиця й апостроф без escape-кодів. Відповіді мають тип application/json і в HTML не вбудовуються.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

// ── Лабораторна 11: SQLite через EF Core ──
// Рядок підключення — ConnectionStrings:AppDb (appsettings / змінна ConnectionStrings__AppDb / --ConnectionStrings:AppDb).
// Відносний шлях рахується від ContentRootPath. Опції будуються один раз (optionsLifetime: Singleton),
// уже з остаточною конфігурацією; сам DbContext — Scoped: свій екземпляр на кожен HTTP-запит.
builder.Services.AddDbContext<AppDbContext>(
    (sp, options) => options.UseSqlite(SqliteDatabase.ResolveConnectionString(
        sp.GetRequiredService<IConfiguration>().GetConnectionString(SqliteDatabase.ConnectionStringName),
        sp.GetRequiredService<IHostEnvironment>().ContentRootPath)),
    contextLifetime: ServiceLifetime.Scoped,
    optionsLifetime: ServiceLifetime.Singleton);

// Одне сховище на запит за трьома контрактами Core: синхронним ICatalogStore (тиждень 5, ним
// заповнюються демонстраційні дані) і асинхронними (додаткове завдання, ними працюють маршрути).
builder.Services.AddScoped<EfCatalogStore>();
builder.Services.AddScoped<ICatalogStore>(sp => sp.GetRequiredService<EfCatalogStore>());
builder.Services.AddScoped<IAsyncCatalogStore>(sp => sp.GetRequiredService<EfCatalogStore>());
builder.Services.AddScoped<IStockReceiptStore>(sp => sp.GetRequiredService<EfCatalogStore>());
builder.Services.AddScoped<AsyncCatalogService>(); // залежить від Scoped-сховища, тому теж Scoped
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddSingleton<IValidator<SaveProductRequest>, SaveProductRequestValidator>();
builder.Services.AddSingleton<IValidator<ReceiveStockRequest>, ReceiveStockRequestValidator>();

// ── Лабораторна 12: CORS для Blazor-клієнта ──
const string WebCorsPolicy = "web";
// Origin Web-клієнта — з конфігурації (Cors:WebOrigin), не з коду. Для Interactive Server CORS не потрібен:
// HTTP-запит до Api робить сервер Web (server-to-server), браузер бачить лише SignalR-з'єднання з Web.
// Політика потрібна, якщо клієнт стане WebAssembly (запити з браузера) або Api викликатиме JS з іншого origin.
// Origin читається під час побудови CorsOptions (як і рядок підключення вище), тобто вже з остаточної
// конфігурації: appsettings, змінна Cors__WebOrigin, аргумент --Cors:WebOrigin=... або налаштування тестів.
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
{
    string webOrigin = configuration["Cors:WebOrigin"] ?? "http://localhost:5090";
    options.AddPolicy(WebCorsPolicy, policy => policy
        .WithOrigins(webOrigin)
        .AllowAnyHeader()
        .AllowAnyMethod());
});

var app = builder.Build();

// Схема бази — міграціями, не EnsureCreated. У Development вони застосовуються під час запуску,
// у Production — окремою командою `dotnet ef database update` (або SQL-скриптом) до запуску Api.
using (IServiceScope scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Environment.IsDevelopment())
        db.Database.Migrate();

    // Демонстраційні дані — лише в порожню базу і лише якщо так задано (Development: true).
    if (app.Configuration.GetValue<bool>("Catalog:SeedSampleData") && !db.Products.Any())
    {
        ICatalogStore store = scope.ServiceProvider.GetRequiredService<ICatalogStore>();
        foreach (var product in SampleData.Products())
            store.Add(product);
    }
}

app.UseExceptionHandler();
app.UseStatusCodePages(); // порожні 404/405 теж отримують тіло ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();            // /openapi/v1.json
    app.MapScalarApiReference(); // /scalar/v1
}

app.UseCors(WebCorsPolicy); // до маршрутів: заголовки Access-Control-* отримують і відповіді /api/products

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapProducts();

app.Run();
