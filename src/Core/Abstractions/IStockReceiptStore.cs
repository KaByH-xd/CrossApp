using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Журнал надходжень (варіант «Склад», лабораторна 11): кожна прийнята партія — незмінний запис,
/// а залишок товару — поточне значення. Окремий контракт, бо звичайне оновлення товару партії не створює.
/// </summary>
public interface IStockReceiptStore
{
    /// <summary>
    /// Однією транзакцією збільшує залишок товару на <paramref name="amount"/> і записує партію.
    /// false — такого товару немає. Правила домену (кількість, статус) перевіряє викликач.
    /// </summary>
    Task<bool> AddReceiptAsync(string productId, int amount, DateTimeOffset receivedAt, CancellationToken ct = default);

    /// <summary>Партії товару в порядку надходження; null — такого товару немає.</summary>
    Task<IReadOnlyList<StockReceipt>?> ListReceiptsAsync(string productId, CancellationToken ct = default);
}
