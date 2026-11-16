using Core.Domain;

namespace Core.Tests;

/// <summary>
/// Маленький фіксований набір для тестів — оголошений тут, а не взятий із SampleData:
/// зміна демонстраційних даних Cli не повинна ламати тести.
/// Кожен виклик створює НОВІ екземпляри (Product змінюваний) — тести не ділять стан.
///
///   SKU-BIG  100 шт │ SKU-MID 50 м │ SKU-NEXT 50 уп │ SKU-LOW 5 УП │ SKU-TINY 3 шт
/// SKU-MID і SKU-NEXT мають однаковий залишок — перевірка детермінованого другого ключа (Id).
/// </summary>
internal static class TestData
{
    public static IReadOnlyList<Product> Items() =>
    [
        Product.Create("SKU-BIG", "Кабель UTP", 1.20m, 100),
        Product.Create("SKU-MID", "Кабель ПВС", 2.80m, 50, unit: "м"),
        Product.Create("SKU-NEXT", "Саморізи", 74.00m, 50, unit: "уп"),
        Product.Create("SKU-LOW", "Дюбелі", 52.00m, 5, unit: "УП"),
        Product.Create("SKU-TINY", "Перфоратор", 2450.00m, 3),
    ];
}
