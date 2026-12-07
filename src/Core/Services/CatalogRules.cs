using Core.Domain;

namespace Core.Services;

/// <summary>
/// Правила, спільні для синхронного <see cref="CatalogService"/> (Cli, тижні 5–10)
/// і асинхронного <see cref="AsyncCatalogService"/> (Api, тиждень 11), щоб вони не розійшлися.
/// </summary>
internal static class CatalogRules
{
    /// <summary>Новий технічний id: 8 шістнадцяткових символів (Product переведе їх у верхній регістр).</summary>
    public static string NewId() => Guid.NewGuid().ToString("N")[..8];

    /// <summary>
    /// PUT: нова валідна сутність із тим самим id. Ціна, примітка і статус не входять у контракт API,
    /// тому переносяться з поточного стану, а не обнуляються.
    /// </summary>
    public static Product Replace(Product current, string sku, string name, string unit, int quantity) =>
        Product.FromDto(current.ToDto() with { Sku = sku, Name = name, Unit = unit, Quantity = quantity });

    public static DomainException SkuTaken(string sku) => new($"Артикул {sku} уже використовує інший товар.");
}
