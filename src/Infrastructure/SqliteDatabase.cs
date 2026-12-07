using Microsoft.Data.Sqlite;

namespace Infrastructure;

/// <summary>Рядок підключення до SQLite з конфігурації ConnectionStrings:AppDb.</summary>
public static class SqliteDatabase
{
    public const string ConnectionStringName = "AppDb";
    public const string DefaultConnectionString = "Data Source=data/app.db";

    /// <summary>
    /// Відносний шлях до файлу перетворюється на абсолютний від <paramref name="contentRootPath"/>
    /// (каталог застосунку), а не від поточного каталогу: інакше `dotnet run` і `dotnet ef`, запущені
    /// з різних місць, працювали б із двома різними app.db. Каталог файлу створюється, якщо його немає.
    /// Шлях будується через Path, тож однаково працює у Windows, Linux і macOS.
    /// </summary>
    public static string ResolveConnectionString(string? configured, string contentRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);

        var builder = new SqliteConnectionStringBuilder(
            string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured);

        string source = builder.DataSource;
        if (source.Length == 0 || source == ":memory:" || builder.Mode == SqliteOpenMode.Memory)
            return builder.ConnectionString; // база в пам'яті: файлу й каталогу немає

        if (!Path.IsPathRooted(source))
            source = Path.Combine(contentRootPath, source);
        builder.DataSource = Path.GetFullPath(source);

        Directory.CreateDirectory(Path.GetDirectoryName(builder.DataSource)!);
        return builder.ConnectionString;
    }
}
