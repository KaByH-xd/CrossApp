using Microsoft.AspNetCore.WebUtilities;

namespace Web.Contracts;

/// <summary>
/// Параметри списку (додаткове завдання 2): сторінка, пошук і сортування виконує Api,
/// клієнт лише передає їх query-параметрами GET /api/products.
/// </summary>
public sealed record ProductQuery(int Page = 1, int PageSize = 10, string? Search = null, string? Sort = null)
{
    public string ToRelativeUrl(string path)
    {
        var query = new Dictionary<string, string?>
        {
            ["page"] = Page.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["pageSize"] = PageSize.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (!string.IsNullOrWhiteSpace(Search))
            query["search"] = Search.Trim();
        if (!string.IsNullOrWhiteSpace(Sort))
            query["sort"] = Sort.Trim();
        return QueryHelpers.AddQueryString(path, query); // значення екрануються (пробіли, кирилиця)
    }
}

/// <summary>Сторінка товарів для таблиці: записи, загальна кількість знайдених і номер сторінки.</summary>
public sealed record ProductPageModel(IReadOnlyList<ProductModel> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => Math.Max(1, (Total + PageSize - 1) / PageSize);
}
