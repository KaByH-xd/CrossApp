using System.Text.Json.Serialization;

namespace Core.Dto;

/// <summary>
/// Формат даних товару (файл сховища, імпорт, експорт). JsonPropertyOrder задає порядок полів у файлі:
/// id, sku, name, unit, quantity — як вимагає лабораторна 9 для домену «Склад», далі price, status, note.
/// Unit і Sku можуть бути відсутні в старих файлах: тоді Product.FromDto підставляє одиницю
/// за замовчуванням (Warehouse:DefaultUnit) і артикул = Id.
/// </summary>
public record ProductDto(
    [property: JsonPropertyOrder(0)] string Id,
    [property: JsonPropertyOrder(2)] string Name,
    [property: JsonPropertyOrder(5)] decimal Price,
    [property: JsonPropertyOrder(7)] string? Note = null,
    [property: JsonPropertyOrder(4)] int Quantity = 0,
    [property: JsonPropertyOrder(6)] string Status = "Active",
    [property: JsonPropertyOrder(3)] string? Unit = null,
    [property: JsonPropertyOrder(1)] string? Sku = null);
