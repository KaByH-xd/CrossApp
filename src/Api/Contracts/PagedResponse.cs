namespace Api.Contracts;

/// <summary>Сторінка списку (додаткове завдання 1): записи сторінки й загальна кількість знайдених.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Total);
