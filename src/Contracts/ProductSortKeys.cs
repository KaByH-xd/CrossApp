namespace Contracts;

/// <summary>
/// Значення query-параметра <c>sort</c> для GET /api/products (лабораторна 12, додаткове завдання 2).
/// Поле — sku, name або quantity; префікс «-» означає спадання (наприклад, <c>-quantity</c>).
/// Без параметра — за артикулом за зростанням. Інше значення Api відхиляє з 400.
/// Ключі спільні: Api за ними розбирає запит, Web — будує посилання й заголовки таблиці.
/// </summary>
public static class ProductSortKeys
{
    public const string Sku = "sku";
    public const string Name = "name";
    public const string Quantity = "quantity";
    public const string DescendingPrefix = "-";

    public static IReadOnlyList<string> Fields { get; } = [Sku, Name, Quantity];

    public static string Descending(string field) => DescendingPrefix + field;
}
