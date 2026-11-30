using System.Text.Encodings.Web;
using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core;
using Core.Abstractions;
using Core.Services;
using Core.Storage;
using FluentValidation;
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

// Singleton: дані живуть у пам'яті, тож усім запитам потрібен один і той самий екземпляр (він потокобезпечний).
// Сервіс теж Singleton: його lock має бути спільним для всіх запитів.
builder.Services.AddSingleton<ICatalogStore>(sp => new InMemoryCatalogStore(
    sp.GetRequiredService<IConfiguration>().GetValue<bool>("Catalog:SeedSampleData") ? SampleData.Products() : null));
builder.Services.AddSingleton(sp => new CatalogService(sp.GetRequiredService<ICatalogStore>()));
builder.Services.AddSingleton<IValidator<SaveProductRequest>, SaveProductRequestValidator>();

var app = builder.Build();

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
