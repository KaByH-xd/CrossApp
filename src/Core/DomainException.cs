namespace Core;

/// <summary>
/// Порушення бізнес-правила складу: «кількість не може бути 0», «не можна видати більше, ніж є»,
/// «товар призупинено», «склад заповнений», «запис імпорту некоректний» тощо.
/// Некоректні аргументи методу (від'ємне число, порожній рядок, null) лишаються
/// ArgumentException / ArgumentOutOfRangeException, а збої файлів і серіалізації — технічними
/// винятками (IOException, <see cref="Storage.StorageException"/>).
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }

    public DomainException(string message, Exception inner) : base(message, inner) { }
}
