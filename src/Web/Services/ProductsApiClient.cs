using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Contracts;
using Web.Contracts;

namespace Web.Services;

/// <summary>
/// Типізований клієнт Api товарів (лабораторна 12). HttpClient із BaseAddress приходить із DI
/// (AddHttpClient&lt;ProductsApiClient&gt; у Program.cs), тому адреси тут відносні: «api/products».
/// JSON — через System.Net.Http.Json (camelCase, як віддає Api). Помилки HTTP перекладаються
/// в повідомлення для користувача: читання кидає <see cref="ApiException"/>, запис повертає <see cref="ApiResult"/>.
/// Скасування (CancellationToken) не перехоплюється — OperationCanceledException іде до сторінки.
/// </summary>
public sealed class ProductsApiClient(HttpClient http)
{
    public const string UnavailableMessage = "Api недоступний. Перевірте, чи запущено src/Api.";
    public const string ValidationFailedMessage = "Дані не пройшли перевірку.";
    public const string NotFoundMessage = "Товар не знайдено: можливо, його вже видалили.";

    private const string Products = "api/products";

    // ═════════════ Читання ═════════════

    /// <summary>Сторінка списку: пошук, сортування й поділ на сторінки виконує Api.</summary>
    public async Task<ProductPageModel> ListAsync(ProductQuery query, CancellationToken ct = default)
    {
        PagedResponse<ProductDto> page = await GetAsync<PagedResponse<ProductDto>>(query.ToRelativeUrl(Products), ct)
                                         ?? throw new ApiException("Api повернув порожню відповідь.");
        return new ProductPageModel(page.Items.Select(ProductModel.From).ToList(), page.Total, query.Page, query.PageSize);
    }

    /// <summary>Товар за id; 404 — null (сторінка покаже «не знайдено»), інші помилки — ApiException.</summary>
    public async Task<ProductModel?> FindAsync(string id, CancellationToken ct = default)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, $"{Products}/{Uri.EscapeDataString(id)}", null, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw new ApiException((await DescribeAsync(response, ct)).Message!, (int)response.StatusCode);
        return await ReadAsync<ProductDto>(response, ct) is { } dto ? ProductModel.From(dto) : null;
    }

    /// <summary>Товари із залишком, меншим за поріг. Правило «мало» вирішує Api (звіт Core), не сторінка.</summary>
    public async Task<IReadOnlyList<ProductModel>> LowStockAsync(int threshold, CancellationToken ct = default) =>
        (await GetAsync<List<ProductDto>>($"{Products}/low-stock?threshold={threshold}", ct) ?? [])
        .Select(ProductModel.From).ToList();

    // ═════════════ Запис ═════════════

    public Task<ApiResult> CreateAsync(ProductModel model, CancellationToken ct = default) =>
        WriteAsync(HttpMethod.Post, Products, JsonContent.Create(model.ToRequest()), ct);

    public Task<ApiResult> UpdateAsync(ProductModel model, CancellationToken ct = default) =>
        WriteAsync(HttpMethod.Put, $"{Products}/{Uri.EscapeDataString(model.Id)}", JsonContent.Create(model.ToRequest()), ct);

    public Task<ApiResult> DeleteAsync(string id, CancellationToken ct = default) =>
        WriteAsync(HttpMethod.Delete, $"{Products}/{Uri.EscapeDataString(id)}", null, ct);

    // ═════════════ Спільне ═════════════

    private async Task<T?> GetAsync<T>(string url, CancellationToken ct)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, url, null, ct);
        if (!response.IsSuccessStatusCode)
            throw new ApiException((await DescribeAsync(response, ct)).Message!, (int)response.StatusCode);
        return await ReadAsync<T>(response, ct);
    }

    private async Task<ApiResult> WriteAsync(HttpMethod method, string url, HttpContent? content, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage response = await SendAsync(method, url, content, ct);
            return response.IsSuccessStatusCode
                ? ApiResult.Success((int)response.StatusCode)
                : await DescribeAsync(response, ct);
        }
        catch (ApiException ex) // Api недоступний або не відповів вчасно
        {
            return new ApiResult(false, ex.Message, Status: ex.Status);
        }
    }

    /// <summary>Мережеві збої (немає з'єднання, таймаут) → ApiException з повідомленням для користувача.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex) // відмова в з'єднанні, DNS, обірване з'єднання
        {
            throw new ApiException(UnavailableMessage, inner: ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) // спрацював HttpClient.Timeout
        {
            throw new ApiException($"Api не відповів за {http.Timeout.TotalSeconds:0} с. Перевірте, чи запущено src/Api.",
                inner: ex);
        }
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct);
        }
        catch (JsonException ex)
        {
            throw new ApiException("Api повернув відповідь у неочікуваному форматі.", (int)response.StatusCode, ex);
        }
    }

    /// <summary>
    /// Невдала відповідь → ApiResult: 400 — «Дані не пройшли перевірку.» і помилки полів із ValidationProblem;
    /// 404 — «не знайдено»; 409 — текст бізнес-правила з detail; інше (зокрема 500) — лише код.
    /// </summary>
    private static async Task<ApiResult> DescribeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        int status = (int)response.StatusCode;
        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                return new ApiResult(false, NotFoundMessage, Status: status);
            case HttpStatusCode.BadRequest:
            {
                ValidationProblemResponse? problem = await TryReadProblemAsync(response, ct);
                return problem?.Errors is { Count: > 0 } errors
                    ? new ApiResult(false, ValidationFailedMessage, errors, status)
                    : new ApiResult(false, problem?.Detail ?? problem?.Title ?? ValidationFailedMessage, Status: status);
            }
            case HttpStatusCode.Conflict:
            {
                ValidationProblemResponse? problem = await TryReadProblemAsync(response, ct);
                return new ApiResult(false, problem?.Detail ?? problem?.Title ?? "Конфлікт даних.", Status: status);
            }
            default:
                return new ApiResult(false, $"Сервер повернув {status}.", Status: status);
        }
    }

    private static async Task<ValidationProblemResponse?> TryReadProblemAsync(HttpResponseMessage response,
        CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ValidationProblemResponse>(ct);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) // не JSON або інший тип вмісту
        {
            return null;
        }
    }
}
