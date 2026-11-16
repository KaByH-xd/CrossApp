namespace Core.Storage;

/// <summary>
/// Технічна помилка сховища чи імпорту (файл пошкоджено, JSON не розбирається).
/// Це НЕ доменна помилка: бізнес-правило тут не порушено, зламалась інфраструктура.
/// Початковий виняток (наприклад, JsonException з номером рядка й позицією) завжди зберігається
/// в <see cref="Exception.InnerException"/> — без нього діагностика втратила б причину.
/// </summary>
public sealed class StorageException : Exception
{
    public StorageException(string message) : base(message) { }

    public StorageException(string message, Exception inner) : base(message, inner) { }
}
