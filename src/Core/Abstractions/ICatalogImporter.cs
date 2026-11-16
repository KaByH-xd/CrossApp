using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Асинхронний контракт імпорту каталогу (прайс / постачання) з зовнішнього джерела.
/// Тривале введення-виведення (файл зараз, HTTP на тижні 13) — тому Task і CancellationToken.
/// Сервіс отримує імпортер параметром (ручний DI тижня 5), а не створює його сам.
/// </summary>
public interface ICatalogImporter
{
    /// <summary>
    /// Читає джерело повністю й повертає перевірені сутності.
    /// DomainException — некоректний запис (з його номером); OperationCanceledException — скасування.
    /// </summary>
    Task<IReadOnlyList<Product>> LoadAsync(string path, CancellationToken ct = default);

    /// <summary>
    /// Додаткове завдання 1: потоковий варіант — записи віддаються по одному, щойно їх розібрано,
    /// без побудови всього списку в пам'яті. Токен приходить і через параметр, і через WithCancellation.
    /// </summary>
    IAsyncEnumerable<Product> StreamAsync(string path, CancellationToken ct = default);
}
