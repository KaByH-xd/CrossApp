using Microsoft.Data.Sqlite;

namespace Infrastructure.Tests;

/// <summary>Завдання 4: рядок підключення з конфігурації, відносний шлях → абсолютний від ContentRootPath.</summary>
public sealed class SqliteDatabaseTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "crossapp-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("Data Source=data/app.db")]
    [InlineData(null)] // ключа немає — типовий data/app.db
    [InlineData("  ")]
    public void RelativePath_BecomesAbsoluteUnderContentRoot_AndDirectoryIsCreated(string? configured)
    {
        string result = SqliteDatabase.ResolveConnectionString(configured, _root);

        string expected = Path.Combine(_root, "data", "app.db");
        Assert.Equal(expected, new SqliteConnectionStringBuilder(result).DataSource);
        Assert.True(Directory.Exists(Path.GetDirectoryName(expected)));
    }

    [Fact] // поточний каталог процесу на результат не впливає
    public void Result_DoesNotDependOnCurrentDirectory()
    {
        string before = Environment.CurrentDirectory;
        try
        {
            string first = SqliteDatabase.ResolveConnectionString("Data Source=data/app.db", _root);
            Environment.CurrentDirectory = Path.GetTempPath();
            string second = SqliteDatabase.ResolveConnectionString("Data Source=data/app.db", _root);
            Assert.Equal(first, second);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    [Fact]
    public void AbsolutePath_IsKept_AndOtherKeywordsSurvive()
    {
        string absolute = Path.Combine(_root, "elsewhere", "catalog.db");

        string result = SqliteDatabase.ResolveConnectionString($"Data Source={absolute};Cache=Shared", _root);

        var builder = new SqliteConnectionStringBuilder(result);
        Assert.Equal((absolute, SqliteCacheMode.Shared), (builder.DataSource, builder.Cache));
        Assert.True(Directory.Exists(Path.GetDirectoryName(absolute)));
    }

    [Fact]
    public void InMemoryDatabase_IsLeftAsIs()
    {
        Assert.Equal("Data Source=:memory:", SqliteDatabase.ResolveConnectionString("Data Source=:memory:", _root));
        Assert.False(Directory.Exists(_root));
    }
}
