using Core.Domain;

namespace Core.Reports;

/// <summary>Сторінка каталогу: записи поточної сторінки й загальна кількість знайдених (до поділу на сторінки).</summary>
public sealed record ProductPage(IReadOnlyList<Product> Items, int Total)
{
    /// <summary>
    /// Пошук за артикулом або назвою (без урахування регістру) і поділ на сторінки (нумерація з 1).
    /// Порядок детермінований (Sku, потім унікальний Id), інакше запис міг би потрапити на дві сторінки.
    /// </summary>
    public static ProductPage From(IEnumerable<Product> source, int page, int pageSize, string? search = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        string term = search?.Trim() ?? "";
        List<Product> found = source
            .Where(p => p.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || p.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Sku, StringComparer.Ordinal).ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();

        long skip = (page - 1L) * pageSize; // long: велика сторінка не переповнить int
        IReadOnlyList<Product> items = skip >= found.Count
            ? []
            : found.Skip((int)skip).Take(pageSize).ToList();
        return new ProductPage(items, found.Count);
    }
}
