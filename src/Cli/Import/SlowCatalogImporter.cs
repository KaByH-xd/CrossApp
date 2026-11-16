using System.Runtime.CompilerServices;
using Core.Abstractions;
using Core.Domain;

/// <summary>
/// Лише для демонстрації скасування в Cli (у Core цього класу немає): декоратор імітує повільне джерело —
/// мережу тижня 13 — затримкою на кожному записі. Затримка — Task.Delay(…, ct), тобто теж реагує на токен:
/// Ctrl+C чи тайм-аут перериває очікування одразу, а не після чергового запису.
/// </summary>
internal sealed class SlowCatalogImporter(ICatalogImporter inner, TimeSpan delayPerRecord) : ICatalogImporter
{
    public async Task<IReadOnlyList<Product>> LoadAsync(string path, CancellationToken ct = default)
    {
        IReadOnlyList<Product> items = await inner.LoadAsync(path, ct);
        foreach (Product _ in items)
            await Task.Delay(delayPerRecord, ct); // «повільне читання» кожного запису
        return items;
    }

    public async IAsyncEnumerable<Product> StreamAsync(string path,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (Product item in inner.StreamAsync(path, ct))
        {
            await Task.Delay(delayPerRecord, ct);
            yield return item;
        }
    }
}
