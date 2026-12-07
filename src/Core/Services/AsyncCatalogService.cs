using Core.Abstractions;
using Core.Domain;

namespace Core.Services;

/// <summary>
/// Лабораторна 11, додаткове завдання: операції Api над каталогом через асинхронний контракт.
/// Живе стільки ж, скільки HTTP-запит (Scoped), бо таким є сховище на EF Core.
/// Lock тижня 10 тут не потрібен і не допоміг би: запити мають різні екземпляри сервісу.
/// Тому перевірка артикула — для зрозумілого повідомлення, а гарантія — унікальний індекс у базі:
/// якщо два запити перевірили артикул одночасно, другий отримає від сховища DomainException.
/// </summary>
public sealed class AsyncCatalogService(IAsyncCatalogStore store, IStockReceiptStore receipts, TimeProvider clock)
{
    /// <summary>POST: новий товар зі згенерованим id. Зайнятий артикул → DomainException (у Api — 409).</summary>
    public async Task<Product> RegisterAsync(string sku, string name, string unit, int quantity,
        CancellationToken ct = default)
    {
        string id;
        do id = CatalogRules.NewId();
        while (await store.GetByIdAsync(id, ct) is not null);

        Product product = Product.Create(id, name, 0m, quantity, note: null, unit, sku);
        await EnsureSkuIsFreeAsync(product, ct);
        await store.AddAsync(product, ct);
        return product;
    }

    /// <summary>PUT: null — такого id немає (або його видалили між читанням і записом).</summary>
    public async Task<Product?> ReplaceAsync(string id, string sku, string name, string unit, int quantity,
        CancellationToken ct = default)
    {
        if (await store.GetByIdAsync(id, ct) is not { } current)
            return null;

        Product replacement = CatalogRules.Replace(current, sku, name, unit, quantity);
        await EnsureSkuIsFreeAsync(replacement, ct);
        return await store.UpdateAsync(replacement, ct) ? replacement : null;
    }

    /// <summary>DELETE: товар зникає разом із журналом партій (каскад у базі); false — такого id немає.</summary>
    public Task<bool> DeleteAsync(string id, CancellationToken ct = default) => store.RemoveAsync(id, ct);

    /// <summary>
    /// Надходження партії. Правила тижня 3 (кількість не 0, товар активний, без переповнення)
    /// перевіряє сама сутність — RegisterArrival; сховище потім однією транзакцією збільшує залишок
    /// і пише рядок журналу. null — такого товару немає.
    /// </summary>
    public async Task<Product?> ReceiveAsync(string id, int amount, CancellationToken ct = default)
    {
        if (await store.GetByIdAsync(id, ct) is not { } product)
            return null;

        product.RegisterArrival(amount);
        if (!await receipts.AddReceiptAsync(product.Id, amount, clock.GetUtcNow(), ct))
            return null;
        return await store.GetByIdAsync(product.Id, ct);
    }

    /// <summary>Журнал партій товару; null — такого товару немає.</summary>
    public Task<IReadOnlyList<StockReceipt>?> ReceiptsAsync(string id, CancellationToken ct = default) =>
        receipts.ListReceiptsAsync(id, ct);

    private async Task EnsureSkuIsFreeAsync(Product candidate, CancellationToken ct)
    {
        if (await store.GetBySkuAsync(candidate.Sku, ct) is { } owner && owner.Id != candidate.Id)
            throw CatalogRules.SkuTaken(candidate.Sku);
    }
}
