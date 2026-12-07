using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Лабораторна 11, додаткове завдання: асинхронний контракт сховища для Api. Кожна операція,
/// що йде в базу даних, повертає Task і приймає CancellationToken: потік сервера не блокується
/// під час очікування диска, а скасований HTTP-запит скасовує і SQL-команду.
/// Синхронний <see cref="ICatalogStore"/> лишається без змін: ним користуються Cli і сервіс тижнів 5–10.
/// </summary>
public interface IAsyncCatalogStore
{
    /// <summary>Усі товари, упорядковані за артикулом.</summary>
    Task<IReadOnlyList<Product>> ListAsync(CancellationToken ct = default);

    /// <summary>Товар за id (регістр не важливий) або null.</summary>
    Task<Product?> GetByIdAsync(string id, CancellationToken ct = default);

    /// <summary>Товар із таким артикулом (регістр не важливий) або null.</summary>
    Task<Product?> GetBySkuAsync(string sku, CancellationToken ct = default);

    /// <summary>
    /// Додає товар. Зайнятий id — InvalidOperationException; зайнятий артикул — DomainException
    /// (сховище гарантує унікальність навіть тоді, коли два запити перевірили артикул одночасно).
    /// </summary>
    Task AddAsync(Product item, CancellationToken ct = default);

    /// <summary>Зберігає новий стан товару; false — такого id уже немає. Зайнятий артикул — DomainException.</summary>
    Task<bool> UpdateAsync(Product item, CancellationToken ct = default);

    /// <summary>Видаляє товар разом із його журналом надходжень; false — такого id не було.</summary>
    Task<bool> RemoveAsync(string id, CancellationToken ct = default);
}
