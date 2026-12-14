namespace Web.Contracts;

/// <summary>Налаштування інтерфейсу (секція «Ui» appsettings.json Web).</summary>
public sealed class UiOptions
{
    public const string Section = "Ui";

    /// <summary>Поріг «мало на складі»: Api повертає товари із залишком, меншим за нього, — їх рядки підсвічуються.</summary>
    public int LowStockThreshold { get; set; } = 5;

    /// <summary>Записів на сторінці таблиці (Api дозволяє 1..100).</summary>
    public int PageSize { get; set; } = 10;
}
