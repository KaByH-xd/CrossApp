namespace Core.Configuration;

/// <summary>
/// Налаштування застосунку — звичайні класи (POCO). Core не знає, звідки беруться значення:
/// appsettings.json, змінні середовища чи user-secrets читає точка входу (Cli), а потім
/// розкладає їх у ці класи через config.Get&lt;AppOptions&gt;(). Значення за замовчуванням тут —
/// резерв на випадок, якщо ключа немає в жодному джерелі.
/// Секретів (Integration:ApiKey) тут свідомо немає: їх читають з IConfiguration точково й не зберігають.
/// </summary>
public sealed class AppOptions
{
    public StorageOptions Storage { get; init; } = new();
    public LoggingOptions Logging { get; init; } = new();
    public WarehouseOptions Warehouse { get; init; } = new();
    public string EnvironmentName { get; init; } = "Development";
}

/// <summary>Розділ Storage: де лежить файл каталогу.</summary>
public sealed class StorageOptions
{
    /// <summary>Від чого відраховувати відносний DataPath (абсолютний DataPath використовується як є).</summary>
    public StorageRoot Root { get; init; } = StorageRoot.AppBase;

    /// <summary>Каталог даних: відносний (від Root) або абсолютний.</summary>
    public string DataPath { get; init; } = "data";

    /// <summary>Ім'я файлу каталогу без каталогів.</summary>
    public string FileName { get; init; } = "items.json";

    /// <summary>
    /// Базовий каталог для відносного DataPath. Свідомо НЕ Environment.CurrentDirectory:
    /// робочий каталог залежить від того, звідки запущено процес, а файл даних має бути тим самим.
    /// </summary>
    public string ResolveBaseDirectory(string appBaseDirectory) => Root switch
    {
        StorageRoot.AppBase => appBaseDirectory,
        StorageRoot.LocalApplicationData =>
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        _ => throw new ArgumentOutOfRangeException(nameof(Root), Root, "Невідомий Storage:Root")
    };

    /// <summary>
    /// Повний шлях до файлу даних. Шлях будується лише через Path.Combine — роздільник каталогів
    /// (зворотна коса риска у Windows, пряма у Linux і macOS) підставляє сама платформа. Каталог створюється, якщо його немає.
    /// </summary>
    public string ResolveFullPath(string baseDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDir);
        if (string.IsNullOrWhiteSpace(DataPath))
            throw new ArgumentException("Storage:DataPath не може бути порожнім", nameof(DataPath));
        if (string.IsNullOrWhiteSpace(FileName) || Path.GetFileName(FileName) != FileName)
            throw new ArgumentException(
                $"Storage:FileName має бути ім'ям файлу без каталогів, отримано '{FileName}'", nameof(FileName));

        string root = Path.IsPathRooted(DataPath) ? DataPath : Path.Combine(baseDir, DataPath);
        Directory.CreateDirectory(root);
        return Path.GetFullPath(Path.Combine(root, FileName));
    }
}

/// <summary>Звідки відраховується відносний Storage:DataPath.</summary>
public enum StorageRoot
{
    /// <summary>AppContext.BaseDirectory — каталог збірки (Development).</summary>
    AppBase,

    /// <summary>
    /// Environment.SpecialFolder.LocalApplicationData — каталог даних користувача (Production):
    /// каталог встановлення (Program Files, /usr/lib) може бути доступний лише для читання.
    /// </summary>
    LocalApplicationData
}

/// <summary>Розділ Logging: мінімальний рівень повідомлень консолі.</summary>
public sealed class LoggingOptions
{
    public AppLogLevel MinimumLevel { get; init; } = AppLogLevel.Information;
}

public enum AppLogLevel
{
    Debug,
    Information,
    Warning,
    Error
}

/// <summary>Розділ Warehouse (варіант «Склад»).</summary>
public sealed class WarehouseOptions
{
    /// <summary>Одиниця виміру для записів, у яких її не вказано (Warehouse:DefaultUnit).</summary>
    public string DefaultUnit { get; init; } = Domain.Product.DefaultUnit;
}
