namespace Infrastructure.Persistence;

/// <summary>
/// Рядок таблиці Batches — незмінний журнал надходжень (варіант «Склад»). Пишеться під час створення
/// товару з ненульовим залишком і окремою операцією надходження; звичайний PUT партії не створює.
/// У Product не потрапляє: це аудит зберігання, а не частина доменної моделі.
/// </summary>
public sealed class BatchRow
{
    public int Id { get; set; }

    /// <summary>Зовнішній ключ на Products.Id.</summary>
    public string ProductId { get; set; } = "";

    public int Amount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>Сторона «один» зв'язку 1:N.</summary>
    public ProductRow Product { get; set; } = null!;
}
