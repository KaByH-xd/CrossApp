using System.ComponentModel.DataAnnotations;
using Contracts;

namespace Web.Contracts;

/// <summary>
/// Модель форми товару. Клас із set-властивостями, бо EditForm прив'язує поля двосторонньо.
/// DataAnnotations — перша лінія перевірки (до запиту); остаточно перевіряє Api (FluentValidation),
/// тому обмеження тут збігаються з серверними: артикул до 50, назва до 200, одиниця до 20, кількість ≥ 0.
/// </summary>
public sealed class ProductModel
{
    /// <summary>Порожній для нового товару (id призначає Api), інакше — id з маршруту /products/{id}.</summary>
    public string Id { get; set; } = "";

    [Required(ErrorMessage = "Артикул обов'язковий.")]
    [StringLength(50, ErrorMessage = "Артикул — до 50 символів.")]
    public string Sku { get; set; } = "";

    [Required(ErrorMessage = "Назва обов'язкова.")]
    [StringLength(200, ErrorMessage = "Назва — до 200 символів.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Одиниця виміру обов'язкова.")]
    [StringLength(20, ErrorMessage = "Одиниця виміру — до 20 символів.")]
    public string Unit { get; set; } = "";

    [Range(0, int.MaxValue, ErrorMessage = "Кількість не може бути від'ємною.")]
    public int Quantity { get; set; }

    public static ProductModel From(ProductDto dto) => new()
    {
        Id = dto.Id,
        Sku = dto.Sku,
        Name = dto.Name,
        Unit = dto.Unit,
        Quantity = dto.Quantity
    };

    /// <summary>Тіло POST/PUT. Id не передається: для POST його призначає сервер, для PUT він у маршруті.</summary>
    public SaveProductRequest ToRequest() => new(Sku, Name, Unit, Quantity);
}
