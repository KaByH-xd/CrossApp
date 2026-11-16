using System.Runtime.CompilerServices;
using Core.Abstractions;
using Core.Domain;

namespace Core.Tests.Fakes;

/// <summary>Імпортер у пам'яті: віддає заданий список, без диска. Запам'ятовує отриманий токен.</summary>
internal sealed class FakeImporter(IReadOnlyList<Product> items) : ICatalogImporter
{
    public CancellationToken ReceivedToken { get; private set; }

    public Task<IReadOnlyList<Product>> LoadAsync(string path, CancellationToken ct = default)
    {
        ReceivedToken = ct;
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(items);
    }

    public async IAsyncEnumerable<Product> StreamAsync(string path,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ReceivedToken = ct; // сюди токен доходить через WithCancellation завдяки [EnumeratorCancellation]
        foreach (Product item in items)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return item;
        }
    }
}

/// <summary>«Нескінченне» джерело: чекає, доки токен не скасують (мережа, що не відповідає).</summary>
internal sealed class HangingImporter : ICatalogImporter
{
    public async Task<IReadOnlyList<Product>> LoadAsync(string path, CancellationToken ct = default)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return [];
    }

    public async IAsyncEnumerable<Product> StreamAsync(string path,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.Delay(Timeout.Infinite, ct);
        yield break;
    }
}

/// <summary>
/// Синхронний IProgress: Report виконується одразу (Progress&lt;T&gt; викликав би обробник
/// асинхронно в пулі — тест міг би перевірити список раніше, ніж туди щось потрапило).
/// </summary>
internal sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
