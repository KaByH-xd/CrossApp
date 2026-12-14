using Contracts;
using Core.Reports;

namespace Api.Endpoints;

/// <summary>
/// Розбір query-параметра sort (додаткове завдання 2): «quantity» — за зростанням, «-quantity» — за спаданням.
/// Порожнє значення — типовий порядок (артикул за зростанням). Невідоме поле — false (обробник поверне 400).
/// </summary>
public static class ProductSortParser
{
    public static bool TryParse(string? value, out ProductSortField field, out bool descending)
    {
        field = ProductSortField.Sku;
        descending = false;
        string text = value?.Trim() ?? "";
        if (text.Length == 0)
            return true;

        if (text.StartsWith(ProductSortKeys.DescendingPrefix, StringComparison.Ordinal))
        {
            descending = true;
            text = text[ProductSortKeys.DescendingPrefix.Length..];
        }

        switch (text.ToLowerInvariant())
        {
            case ProductSortKeys.Sku: field = ProductSortField.Sku; return true;
            case ProductSortKeys.Name: field = ProductSortField.Name; return true;
            case ProductSortKeys.Quantity: field = ProductSortField.Quantity; return true;
            default: return false;
        }
    }
}
