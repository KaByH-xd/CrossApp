using Core.Domain;
using Core.Reports;

namespace Core.Tests;

/// <summary>Звіти тижня 7 — чисті функції: вхід TestData.Items(), без сховища, диска й консолі.</summary>
public class ReportServiceTests
{
    [Theory] // 3) звіт на кількох наборах
    [InlineData(10, 2)]  // SKU-LOW (5), SKU-TINY (3)
    [InlineData(1, 0)]   // нічого
    [InlineData(51, 4)]  // усі, крім SKU-BIG
    public void LowStock_CountsOnlyBelowThreshold(int threshold, int expected) =>
        Assert.Equal(expected, ReportService.LowStock(TestData.Items(), threshold).Count);

    [Fact] // 4) детермінований топ-N з тижня 7: SKU-MID і SKU-NEXT мають однаковий залишок — вирішує Id
    public void TopByQuantity_IsDeterministic() =>
        Assert.Equal(new[] { "SKU-BIG", "SKU-MID" },
            ReportService.TopByQuantity(TestData.Items(), 2).Select(l => l.Id));

    [Fact] // той самий результат за будь-якого порядку джерела
    public void TopByQuantity_DoesNotDependOnSourceOrder()
    {
        IReadOnlyList<StockLine> direct = ReportService.TopByQuantity(TestData.Items(), 3);
        IReadOnlyList<StockLine> reversed = ReportService.TopByQuantity(TestData.Items().Reverse(), 3);

        Assert.Equal(direct, reversed); // record порівнюються за значенням
    }

    [Fact] // OrdinalIgnoreCase: «уп» і «УП» — одна група
    public void ByUnit_GroupsUnitsIgnoringCase()
    {
        IReadOnlyList<GroupSummary> groups = ReportService.ByUnit(TestData.Items());

        Assert.Equal(
            new[] { new GroupSummary("шт", 2, 103), new GroupSummary("уп", 2, 55), new GroupSummary("м", 1, 50) },
            groups);
    }

    [Fact] // порожнє джерело: без InvalidOperationException з Average/Max
    public void Totals_OnEmptySource_ReturnsZeros() =>
        Assert.Equal((0, 0, 0d, 0), ReportService.Totals(Array.Empty<Product>()));
}
