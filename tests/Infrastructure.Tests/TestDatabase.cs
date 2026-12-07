using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

/// <summary>
/// Окремий файл SQLite на кожен тест у тимчасовому каталозі. Схему створюють ті самі міграції,
/// що й у застосунку (Migrate), а не EnsureCreated, — тож тести перевіряють і міграції.
/// Кожен NewContext() — новий DbContext, як новий HTTP-запит: дані між ними йдуть лише через файл.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "crossapp-tests", Guid.NewGuid().ToString("N"));

    public string FilePath => Path.Combine(Directory, "data", "app.db");

    public string ConnectionString { get; }

    public TestDatabase(bool migrate = true)
    {
        // Той самий шлях, що в Api: відносний "data/app.db" від кореня застосунку.
        ConnectionString = SqliteDatabase.ResolveConnectionString("Data Source=data/app.db", Directory);
        if (migrate)
        {
            using AppDbContext db = NewContext();
            db.Database.Migrate();
        }
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(ConnectionString).Options);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools(); // пул тримає файл відкритим, без цього його не видалити
        try { System.IO.Directory.Delete(Directory, recursive: true); }
        catch (IOException) { } // тимчасовий каталог; не вдалося — не причина валити тест
    }
}
