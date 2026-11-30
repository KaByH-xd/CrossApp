namespace Api.Contracts;

/// <summary>
/// Вхідний контракт для POST і PUT. Правила — у SaveProductRequestValidator (додаткове завдання 2).
/// Id тут немає: його призначає сервер. Quantity — int?, щоб відрізнити пропущене поле від нуля:
/// інакше PUT без quantity мовчки обнулив би залишок.
/// </summary>
public sealed record SaveProductRequest(string Sku, string Name, string Unit, int? Quantity);
