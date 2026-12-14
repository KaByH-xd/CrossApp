using Core.Domain;

namespace Core.Reports;

/// <summary>Сторінка каталогу: записи поточної сторінки й загальна кількість знайдених (до поділу на сторінки).</summary>
public sealed record ProductPage(IReadOnlyList<Product> Items, int Total)
{
    /// <summary>
    /// Пошук за артикулом або назвою (без урахування регістру), сортування і поділ на сторінки (нумерація з 1).
    /// Порядок детермінований: після вибраного поля — Sku, потім унікальний Id, інакше запис із однаковим
    /// значенням поля міг би потрапити на дві сторінки. Типово — за артикулом за зростанням (як до лаб. 12).
    /// </summary>
    public static ProductPage From(IEnumerable<Product> source, int page, int pageSize, string? search = null,
        ProductSortField sortBy = ProductSortField.Sku, bool descending = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        string term = search?.Trim() ?? "";
        IEnumerable<Product> filtered = source
            .Where(p => p.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || p.Name.Contains(term, StringComparison.OrdinalIgnoreCase));

        List<Product> found = Sort(filtered, sortBy, descending)
            .ThenBy(p => p.Sku, StringComparer.Ordinal).ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();

        long skip = (page - 1L) * pageSize; // long: велика сторінка не переповнить int
        IReadOnlyList<Product> items = skip >= found.Count
            ? []
            : found.Skip((int)skip).Take(pageSize).ToList();
        return new ProductPage(items, found.Count);
    }

    // Назва — без урахування регістру й за правилами культури (кирилиця), артикул — порядково (як ключ).
    private static IOrderedEnumerable<Product> Sort(IEnumerable<Product> items, ProductSortField field, bool descending) =>
        field switch
        {
            ProductSortField.Sku => descending
                ? items.OrderByDescending(p => p.Sku, StringComparer.Ordinal)
                : items.OrderBy(p => p.Sku, StringComparer.Ordinal),
            ProductSortField.Name => descending
                ? items.OrderByDescending(p => p.Name, StringComparer.InvariantCultureIgnoreCase)
                : items.OrderBy(p => p.Name, StringComparer.InvariantCultureIgnoreCase),
            ProductSortField.Quantity => descending
                ? items.OrderByDescending(p => p.Quantity)
                : items.OrderBy(p => p.Quantity),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Невідоме поле сортування.")
        };
}
