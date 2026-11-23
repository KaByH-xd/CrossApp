using System.Globalization;
using Core.Dto;

namespace Core.Domain;

/// <summary>
/// Товар на складі. Сутність із поведінкою: стан змінюється лише методами,
/// які перевіряють інваріанти. Створити товар можна тільки через <see cref="Create"/>.
/// </summary>
public sealed class Product
{
    /// <summary>Одиниця виміру за замовчуванням (і для старих даних, де одиниці ще не було).</summary>
    public const string DefaultUnit = "шт";

    private int _quantity;

    public string Id { get; }

    /// <summary>
    /// Артикул (SKU, лабораторна 9): код товару, під яким його знає склад і постачальник.
    /// Id — технічний ключ запису; якщо артикул не задано, він збігається з Id.
    /// </summary>
    public string Sku { get; }
    public string Name { get; }
    public string? Note { get; }
    public string Unit { get; }
    public decimal Price { get; private set; }
    public int Quantity => _quantity;
    public ProductStatus Status { get; private set; }

    private Product(string id, string sku, string name, decimal price, int quantity, string? note, string unit)
    {
        Id = id;
        Sku = sku;
        Name = name;
        Unit = unit;
        Price = price;
        _quantity = quantity;
        Note = note;
        Status = ProductStatus.Active;
    }

    // Єдиний спосіб створити товар: усі перевірки виконуються ДО створення об'єкта.
    public static Product Create(string id, string name, decimal price, int quantity = 0, string? note = null,
        string unit = DefaultUnit, string? sku = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Ідентифікатор товару не може бути порожнім", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException($"Назва товару {id.Trim()} не може бути порожньою", nameof(name));
        if (price < 0)
            throw new ArgumentOutOfRangeException(nameof(price), price,
                $"Ціна товару {id.Trim()} не може бути від'ємною");
        if (quantity < 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity,
                $"Початковий залишок товару {id.Trim()} не може бути від'ємним");
        if (string.IsNullOrWhiteSpace(unit))
            throw new ArgumentException($"Одиниця виміру товару {id.Trim()} не може бути порожньою", nameof(unit));
        if (sku is not null && string.IsNullOrWhiteSpace(sku))
            throw new ArgumentException($"Артикул товару {id.Trim()} не може бути порожнім", nameof(sku));

        return new Product(
            id.Trim().ToUpperInvariant(),
            (sku ?? id).Trim().ToUpperInvariant(), // не задано → артикул = Id
            name.Trim(),
            price,
            quantity,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            unit.Trim());
    }

    public void RegisterArrival(int amount)
    {
        // Від'ємне число — некоректний аргумент (ArgumentOutOfRangeException);
        // нуль — порушення правила складу «кількість не може бути 0» (DomainException): рух без кількості.
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), amount,
                "Кількість приходу не може бути від'ємною");
        if (amount == 0)
            throw new DomainException($"Прихід товару {Id}: кількість не може бути 0");
        EnsureActive("прихід");
        if (amount > int.MaxValue - _quantity)
            throw new DomainException(
                $"Не можна прийняти {amount}: залишок {Id} = {_quantity} перевищить допустимий максимум {int.MaxValue}");

        _quantity += amount;
    }

    public void Issue(int amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), amount,
                "Кількість видачі не може бути від'ємною");
        if (amount == 0)
            throw new DomainException($"Видача товару {Id}: кількість не може бути 0");
        EnsureActive("видачу");
        if (amount > _quantity)
            throw new DomainException(
                $"Не можна видати {amount}: залишок {Id} = {_quantity}");

        _quantity -= amount;
    }

    public void ChangePrice(decimal newPrice)
    {
        if (newPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(newPrice), newPrice,
                "Нова ціна не може бути від'ємною");
        EnsureActive("зміну ціни");

        Price = newPrice;
    }

    public void ChangeStatus(ProductStatus target)
    {
        if (!Enum.IsDefined(target))
            throw new ArgumentOutOfRangeException(nameof(target), target,
                "Невідомий статус товару");
        if (!IsTransitionAllowed(Status, target))
            throw new DomainException(
                $"Товар {Id}: перехід зі статусу {Status} у {target} неможливий");

        Status = target;
    }

    // Допустимі переходи між статусами; Discontinued — кінцевий стан.
    private static bool IsTransitionAllowed(ProductStatus from, ProductStatus to) => (from, to) switch
    {
        (ProductStatus.Active, ProductStatus.Suspended) => true,
        (ProductStatus.Active, ProductStatus.Discontinued) => true,
        (ProductStatus.Suspended, ProductStatus.Active) => true,
        (ProductStatus.Suspended, ProductStatus.Discontinued) => true,
        _ => false
    };

    private void EnsureActive(string operation)
    {
        if (Status != ProductStatus.Active)
            throw new DomainException(
                $"Товар {Id} має статус {Status}: {operation} неможлива");
    }

    // Мапінг у формат даних (DTO) і назад — його використає сховище п'ятого тижня.
    public ProductDto ToDto() => new(Id, Name, Price, Note, Quantity, Status.ToString(), Unit, Sku);

    // Відновлення проходить ТІ САМІ перевірки, що й створення: через Create і ChangeStatus.
    // defaultUnit (лабораторна 9) — одиниця для записів без неї; Cli бере її з конфігурації Warehouse:DefaultUnit.
    public static Product FromDto(ProductDto dto, string defaultUnit = DefaultUnit)
    {
        ArgumentNullException.ThrowIfNull(dto);

        if (!Enum.TryParse(dto.Status, ignoreCase: true, out ProductStatus status) || !Enum.IsDefined(status))
            throw new ArgumentException(
                $"Товар {dto.Id}: невідомий статус '{dto.Status}'", nameof(dto));

        // Файли, записані до лабораторної 7, одиниці не містять — для них береться одиниця за замовчуванням;
        // файли до лабораторної 9 не мають артикула — тоді він дорівнює Id.
        string unit = string.IsNullOrWhiteSpace(dto.Unit) ? defaultUnit : dto.Unit;
        Product product = Create(dto.Id, dto.Name, dto.Price, dto.Quantity, dto.Note, unit, dto.Sku);
        if (status != ProductStatus.Active)
            product.ChangeStatus(status);
        return product;
    }

    public override string ToString() =>
        $"{Id} {Name} — {Price.ToString("F2", CultureInfo.InvariantCulture)}, залишок {Quantity} {Unit} [{Status}]";
}
