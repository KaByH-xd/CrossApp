using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Web.Tests;

/// <summary>
/// Підставний обробник HTTP: замість мережі — функція «запит → відповідь». Записує кожен запит
/// (метод, адреса, тіло, токен скасування), щоб тест міг перевірити, що саме клієнт надіслав в Api.
/// </summary>
public sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    public const string BaseUrl = "http://api.test/";

    public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : this((request, _) => Task.FromResult(respond(request)))
    {
    }

    public List<Recorded> Requests { get; } = [];

    public sealed record Recorded(HttpMethod Method, string PathAndQuery, string? Body, CancellationToken Token);

    public HttpClient CreateClient(TimeSpan? timeout = null) =>
        new(this) { BaseAddress = new Uri(BaseUrl), Timeout = timeout ?? TimeSpan.FromSeconds(100) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        lock (Requests)
            Requests.Add(new Recorded(request.Method, Uri.UnescapeDataString(request.RequestUri!.PathAndQuery), body, ct));
        return await respond(request, ct);
    }

    // ── Готові відповіді ──

    public static HttpResponseMessage Json<T>(T value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(value) };

    public static HttpResponseMessage Problem(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/problem+json") };

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status);
}
