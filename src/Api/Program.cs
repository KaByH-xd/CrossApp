using System.Text.Encodings.Web;
using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core;
using Core.Abstractions;
using Core.Services;
using FluentValidation;
using Infrastructure;
using Infrastructure.Persistence;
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

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapProducts();

app.Run();
