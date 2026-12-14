namespace Contracts;

/// <summary>Сторінка списку: записи сторінки й загальна кількість знайдених (до поділу на сторінки).</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Total);
