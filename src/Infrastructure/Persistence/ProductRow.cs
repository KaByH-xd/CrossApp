using Core.Domain;

namespace Infrastructure.Persistence;

/// <summary>
/// Рядок таблиці Products — модель зберігання, а не доменна сутність. Публічні сетери й навігація
/// потрібні EF; правил тут немає. У домен рядок потрапляє лише через Product.Create (EfCatalogStore.ToDomain).
/// Ціна, примітка і статус зберігаються теж: їх немає в контракті API, але Product і Cli ними користуються,
/// і PUT має їх зберегти, а не втратити після перезапуску.
/// </summary>
public sealed class ProductRow
{
    public string Id { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";

    /// <summary>Поточний залишок: надходження збільшує, видача й PUT змінюють, а журнал Batches лишається.</summary>
    public int Quantity { get; set; }

    public decimal Price { get; set; }
    public string? Note { get; set; }
    public ProductStatus Status { get; set; }

    /// <summary>Сторона «багато» зв'язку 1:N: прийняті партії цього товару.</summary>
    public List<BatchRow> Batches { get; set; } = [];
}
