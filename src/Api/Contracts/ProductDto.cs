using Core.Domain;

namespace Api.Contracts;

/// <summary>
/// Вихідний контракт API (його читатиме Blazor-клієнт тижня 12). Окремий від Core.Dto.ProductDto:
/// той описує формат файлу сховища, і зміна файлу не повинна змінювати HTTP-відповіді.
/// </summary>
public sealed record ProductDto(string Id, string Sku, string Name, string Unit, int Quantity)
{
    public static ProductDto From(Product product) =>
        new(product.Id, product.Sku, product.Name, product.Unit, product.Quantity);
}
