namespace Contracts;

/// <summary>
/// Тіло POST і PUT /api/products. Id тут немає: його призначає сервер (а для PUT він у маршруті).
/// Quantity — int?, щоб відрізнити пропущене поле від нуля: інакше PUT без quantity мовчки обнулив би залишок.
/// Правила перевірки — у SaveProductRequestValidator (Api); клієнт має власні DataAnnotations (Web.Contracts.ProductModel).
/// </summary>
public sealed record SaveProductRequest(string Sku, string Name, string Unit, int? Quantity);
