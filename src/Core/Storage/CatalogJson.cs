using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Domain;
using Core.Dto;

namespace Core.Storage;

/// <summary>
/// Єдиний JSON-формат файлу каталогу (лабораторна 9): його пише FileCatalogStore і команда export,
/// його ж читають FileCatalogStore і асинхронний JsonCatalogImporter — один набір опцій на запис і читання.
/// На диск іде список ProductDto (формат даних), а не сама сутність Product.
/// </summary>
public static class CatalogJson
{
    /// <summary>
    /// • WriteIndented — файл зручно читати й порівнювати в diff;
    /// • CamelCase — ключі id, sku, name… (під час читання політика теж застосовується: властивість Sku
    ///   шукається за ключем "sku"; PropertyNameCaseInsensitive додатково приймає старі файли з "Sku");
    /// • UnsafeRelaxedJsonEscaping — кирилиця пишеться як є («Цемент»), а не Ц…; безпечно, бо файл
    ///   не вбудовується в HTML-сторінку;
    /// • WhenWritingNull — порожня примітка не засмічує файл "note": null.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string Serialize(IEnumerable<Product> products) =>
        JsonSerializer.Serialize(products.Select(p => p.ToDto()).ToList(), Options);

    /// <summary>
    /// Атомарний запис: спершу повний вміст іде в «файл.tmp», потім File.Move з overwrite замінює
    /// основний файл однією операцією файлової системи. Якщо процес упаде посеред запису,
    /// пошкодженим буде лише .tmp, а попередній items.json лишиться цілим.
    /// </summary>
    public static void WriteAtomic(string path, IEnumerable<Product> products)
    {
        string full = PrepareTarget(path);
        string tmp = full + ".tmp";
        try
        {
            File.WriteAllText(tmp, Serialize(products));
            File.Move(tmp, full, overwrite: true);
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }
    }

    /// <summary>Експорт усієї колекції (команда export): той самий атомарний запис, але асинхронно.</summary>
    public static async Task<int> ExportAsync(string path, IEnumerable<Product> products, CancellationToken ct = default)
    {
        List<ProductDto> dtos = products.Select(p => p.ToDto()).ToList();
        string full = PrepareTarget(path);
        string tmp = full + ".tmp";
        try
        {
            await using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None,
                             4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, dtos, Options, ct);
            }
            File.Move(tmp, full, overwrite: true);
            return dtos.Count;
        }
        catch
        {
            TryDelete(tmp); // і при скасуванні: недописаний .tmp не лишаємо
            throw;
        }
    }

    /// <summary>
    /// Читає файл каталогу. Відсутній файл — порожній каталог (перший запуск).
    /// Пошкоджений файл — StorageException із зрозумілим текстом і першопричиною в InnerException.
    /// </summary>
    public static IReadOnlyList<Product> Read(string path, string defaultUnit = Product.DefaultUnit)
    {
        if (!File.Exists(path))
            return [];

        List<ProductDto?> dtos;
        try
        {
            dtos = JsonSerializer.Deserialize<List<ProductDto?>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (JsonException ex)
        {
            throw new StorageException(
                $"Файл {path} має неправильний формат (рядок {ex.LineNumber + 1}); виправте або видаліть його.", ex);
        }

        var result = new List<Product>(dtos.Count);
        for (var i = 0; i < dtos.Count; i++)
        {
            try
            {
                ProductDto dto = dtos[i] ?? throw new DomainException("порожній запис (null)");
                result.Add(Product.FromDto(dto, defaultUnit)); // повторно перевіряє інваріанти
            }
            catch (Exception ex) when (ex is ArgumentException or DomainException)
            {
                // Файл сховища з недопустимим записом — пошкоджене сховище, а не помилка користувача.
                throw new StorageException($"Файл {path}, запис {i + 1}: {FirstLine(ex.Message)}", ex);
            }
        }
        return result;
    }

    private static string PrepareTarget(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!); // видалений data/ створюється заново
        return full;
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { /* .tmp прибере наступний успішний запис */ }
        catch (UnauthorizedAccessException) { }
    }

    private static string FirstLine(string message)
    {
        int index = message.IndexOfAny(['\r', '\n']);
        return index < 0 ? message : message[..index];
    }
}
