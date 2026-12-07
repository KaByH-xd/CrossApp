using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Infrastructure.Tests;

/// <summary>Міграції й схема: чиста база відтворюється з Migrations/, модель не розійшлася з міграціями.</summary>
public sealed class MigrationTests : IDisposable
{
    private readonly TestDatabase _database = new(migrate: false);

    public void Dispose() => _database.Dispose();

    [Fact] // самоперевірка 3: видалили app.db → database update → схема на місці без правок коду
    public void Migrate_OnEmptyFile_CreatesBothTablesAndHistory()
    {
        using AppDbContext db = _database.NewContext();

        db.Database.Migrate();

        // __EFMigrationsLock — службова таблиця EF Core 9+: блокування, щоб два процеси не застосовували міграції одночасно.
        Assert.Equal(["Batches", "Products", "__EFMigrationsHistory", "__EFMigrationsLock"], Tables());
        Assert.Equal(["InitialCreate"], db.Database.GetAppliedMigrations().Select(m => m[(m.IndexOf('_') + 1)..]));
        Assert.Empty(db.Database.GetPendingMigrations());
    }

    [Fact] // змінили модель і забули `migrations add` — цей тест упаде
    public void Model_HasNoChangesMissingFromMigrations()
    {
        using AppDbContext db = _database.NewContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact] // DoD 3: 1:N описаний у моделі — зовнішній ключ Batches.ProductId → Products.Id з каскадом
    public void Model_DescribesOneToManyWithCascade()
    {
        using AppDbContext db = _database.NewContext();

        IForeignKey fk = Assert.Single(db.Model.FindEntityType(typeof(BatchRow))!.GetForeignKeys());

        Assert.Equal(typeof(ProductRow), fk.PrincipalEntityType.ClrType);
        Assert.Equal(["ProductId"], fk.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);
        Assert.True(fk.IsRequired);
        Assert.Equal(nameof(ProductRow.Batches), fk.PrincipalToDependent!.Name);
    }

    [Fact] // і в самій базі SQLite: індекс унікальний, FK — ON DELETE CASCADE
    public void Database_HasUniqueSkuIndexAndCascadeForeignKey()
    {
        using (AppDbContext db = _database.NewContext())
            db.Database.Migrate();

        Assert.Equal("1", Scalar("SELECT \"unique\" FROM pragma_index_list('Products') WHERE name = 'IX_Products_Sku'"));
        Assert.Equal("Products|ProductId|Id|CASCADE",
            Scalar("SELECT \"table\" || '|' || \"from\" || '|' || \"to\" || '|' || on_delete FROM pragma_foreign_key_list('Batches')"));
    }

    private string[] Tables()
    {
        using var connection = new SqliteConnection(_database.ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
        var names = new List<string>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
            names.Add(reader.GetString(0));
        return names.Order(StringComparer.Ordinal).ToArray();
    }

    private string? Scalar(string sql)
    {
        using var connection = new SqliteConnection(_database.ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }
}
