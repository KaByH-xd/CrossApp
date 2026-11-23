using System.Runtime.CompilerServices;
using System.Text.Json;
using Core.Abstractions;
using Core.Domain;
using Core.Dto;

namespace Core.Storage;

/// <summary>
/// Асинхронний імпорт прайсу/постачання з JSON-файлу зі списком <see cref="ProductDto"/>
/// (той самий формат, що пише FileCatalogStore).
///
/// Справжнє асинхронне введення-виведення: FileStream(useAsync: true) + JsonSerializer.DeserializeAsync —
/// поки диск читає дані, потік не блокується. Task.Run навколо File.ReadAllText тут немає.
///
/// Класифікація помилок:
///  • некоректний запис (порушений інваріант Product) → <see cref="DomainException"/> з номером запису;
///  • файл не є JSON-списком (синтаксис) → <see cref="StorageException"/> з JsonException у InnerException;
///  • файлу немає → FileNotFoundException без змін (технічна помилка, маскувати як доменну не треба);
///  • скасування → OperationCanceledException проходить наскрізь, нічим не обгортається.
/// </summary>
/// <remarks>
/// Лабораторна 9: формат той самий, що й у файлі сховища (<see cref="CatalogJson.Options"/>), тож файл,
/// записаний командою export, імпортується без змін; <paramref name="defaultUnit"/> — Warehouse:DefaultUnit.
/// </remarks>
public sealed class JsonCatalogImporter(string defaultUnit = Product.DefaultUnit) : ICatalogImporter
{
    private const int BufferSize = 4096;

    private static JsonSerializerOptions Options => CatalogJson.Options; // camelCase + без урахування регістру

    public async Task<IReadOnlyList<Product>> LoadAsync(string path, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ct.ThrowIfCancellationRequested(); // уже скасований токен — навіть не відкриваємо файл

        await using var stream = OpenRead(path);
        return await LoadAsync(stream, Path.GetFileName(path), ct);
    }

    /// <summary>
    /// Розбір із довільного потоку (файл, MemoryStream у тестах, HTTP-відповідь на тижні 13).
    /// <paramref name="sourceName"/> потрібен лише для тексту повідомлень.
    /// </summary>
    public async Task<IReadOnlyList<Product>> LoadAsync(Stream stream, string sourceName, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        List<ProductDto?> dtos;
        try
        {
            dtos = await JsonSerializer.DeserializeAsync<List<ProductDto?>>(stream, Options, ct)
                   ?? throw new DomainException($"Файл {sourceName} не містить списку.");
        }
        catch (JsonException ex)
        {
            throw Corrupted(sourceName, ex);
        }

        var result = new List<Product>(dtos.Count);
        for (var i = 0; i < dtos.Count; i++)
        {
            ct.ThrowIfCancellationRequested(); // кооперативне скасування: перевірка на кожному записі
            result.Add(ToProduct(dtos[i], i + 1));
        }
        return result;
    }

    // Додаткове завдання 1: [EnumeratorCancellation] з'єднує токен параметра з токеном,
    // переданим через WithCancellation(...) у await foreach, — спрацює будь-який із них.
    public async IAsyncEnumerable<Product> StreamAsync(string path,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ct.ThrowIfCancellationRequested();

        await using var stream = OpenRead(path);
        await foreach (Product product in StreamAsync(stream, Path.GetFileName(path), ct))
            yield return product;
    }

    public async IAsyncEnumerable<Product> StreamAsync(Stream stream, string sourceName,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // DeserializeAsyncEnumerable читає масив поелементно: запис віддається, щойно його розібрано.
        // yield не можна писати всередині try/catch, тому MoveNextAsync обгорнуто окремо.
        await using IAsyncEnumerator<ProductDto?> items = JsonSerializer
            .DeserializeAsyncEnumerable<ProductDto?>(stream, Options, ct)
            .GetAsyncEnumerator(ct);

        for (var number = 1; ; number++)
        {
            ProductDto? dto;
            try
            {
                if (!await items.MoveNextAsync())
                    yield break;
                dto = items.Current;
            }
            catch (JsonException ex)
            {
                throw Corrupted(sourceName, ex);
            }

            ct.ThrowIfCancellationRequested();
            yield return ToProduct(dto, number);
        }
    }

    // Порушення інваріантів Product (ArgumentException, DomainException) — це «погані дані»:
    // перетворюємо на DomainException з номером запису, зберігаючи початковий виняток як InnerException.
    private Product ToProduct(ProductDto? dto, int number)
    {
        try
        {
            if (dto is null)
                throw new DomainException("порожній запис (null)");
            return Product.FromDto(dto, defaultUnit);
        }
        catch (ArgumentException ex)
        {
            throw new DomainException($"Запис {number}: {Clean(ex)}", ex);
        }
        catch (DomainException ex)
        {
            throw new DomainException($"Запис {number}: {ex.Message}", ex);
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);

    private static StorageException Corrupted(string sourceName, JsonException ex) =>
        new($"Файл {sourceName} пошкоджено: це не JSON-список товарів (рядок {ex.LineNumber + 1}).", ex);

    // Message у ArgumentException містить « (Parameter 'x')» і для ArgumentOutOfRangeException —
    // другий рядок «Actual value was ...»; для повідомлення користувачу лишаємо лише суть.
    private static string Clean(ArgumentException ex)
    {
        string message = ex.Message;
        int newLine = message.IndexOfAny(['\r', '\n']);
        if (newLine >= 0)
            message = message[..newLine];
        return ex.ParamName is null ? message : message.Replace($" (Parameter '{ex.ParamName}')", "");
    }
}
