using Core.Configuration;
using Core.Domain;
using Core.Dto;
using Core.Storage;

namespace Core.Tests;

/// <summary>
/// Лабораторна 9: шляхи з конфігурації, формат JSON і атомарний запис.
/// Тут без диска не обійтися (перевіряється саме файл), тому кожен тест працює у власному
/// тимчасовому каталозі під Path.GetTempPath() і видаляє його у finally — data/ репозиторію не чіпається.
/// </summary>
public class StorageTests
{
    private static string NewTempDir() =>
        Path.Combine(Path.GetTempPath(), "crossapp-tests", Guid.NewGuid().ToString("N"));

    private static void Cleanup(string dir)
    {
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }

    [Fact] // відносний DataPath відраховується від переданого базового каталогу, а не від робочого
    public void ResolveFullPath_RelativeDataPath_IsUnderBaseDirectory_AndDirectoryIsCreated()
    {
        string baseDir = NewTempDir();
        try
        {
            var storage = new StorageOptions { DataPath = "data", FileName = "items.json" };

            string full = storage.ResolveFullPath(baseDir);

            Assert.Equal(Path.Combine(baseDir, "data", "items.json"), full);
            Assert.True(Directory.Exists(Path.Combine(baseDir, "data")));
        }
        finally
        {
            Cleanup(baseDir);
        }
    }

    [Fact] // абсолютний DataPath (наприклад, з CROSSAPP_DATA_PATH) базовий каталог ігнорує
    public void ResolveFullPath_AbsoluteDataPath_IgnoresBaseDirectory()
    {
        string absolute = NewTempDir();
        try
        {
            var storage = new StorageOptions { DataPath = absolute, FileName = "items.json" };

            string full = storage.ResolveFullPath(Path.Combine(absolute, "ignored-base"));

            Assert.Equal(Path.Combine(absolute, "items.json"), full);
        }
        finally
        {
            Cleanup(absolute);
        }
    }

    [Theory] // FileName — лише ім'я файлу; каталог задається DataPath
    [InlineData("")]
    [InlineData("sub/items.json")]
    public void ResolveFullPath_InvalidFileName_ThrowsArgumentException(string fileName)
    {
        var storage = new StorageOptions { DataPath = "data", FileName = fileName };

        Assert.Throws<ArgumentException>(() => storage.ResolveFullPath(Path.GetTempPath()));
    }

    [Fact] // формат: camelCase, кирилиця без \uXXXX, поле sku; після запису не лишається .tmp
    public void FileStore_Add_WritesCamelCaseJsonWithReadableCyrillic_AndNoTmpFile()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "items.json");
        try
        {
            var store = new FileCatalogStore(path);
            store.Add(Product.Create("a1b2c3d4", "Цемент М400", 180m, 40, unit: "мішок", sku: "A-100"));

            string json = File.ReadAllText(path);

            Assert.Contains("\"sku\": \"A-100\"", json);
            Assert.Contains("\"name\": \"Цемент М400\"", json);
            Assert.DoesNotContain("\\u0426", json); // «Ц» не екрановано
            Assert.DoesNotContain("\"Name\"", json); // camelCase, а не PascalCase
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact] // новий екземпляр сховища читає те, що записав попередній (перезапуск програми)
    public void FileStore_Roundtrip_NewInstanceReadsSameData()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "items.json");
        try
        {
            var first = new FileCatalogStore(path);
            first.Add(Product.Create("a1b2c3d4", "Цемент М400", 180m, 40, unit: "мішок", sku: "A-100"));

            Product? loaded = new FileCatalogStore(path).GetById("A1B2C3D4");

            Assert.NotNull(loaded);
            Assert.Equal("A-100", loaded.Sku);
            Assert.Equal("мішок", loaded.Unit);
            Assert.Equal(40, loaded.Quantity);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact] // каталогу даних немає (видалили data/) — створюється під час першого запису
    public void FileStore_MissingDirectory_IsCreatedOnWrite()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "nested", "items.json");
        try
        {
            var store = new FileCatalogStore(path);
            Assert.Empty(store.List()); // відсутній файл — порожній каталог, без винятку

            store.Add(Product.Create("P-1", "Рулетка", 99m, 1));

            Assert.True(File.Exists(path));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact] // зіпсований файл — зрозумілий технічний виняток із першопричиною
    public void FileStore_CorruptedJson_ThrowsStorageException()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "items.json");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, "[ { \"id\": \"X\", ");

            var ex = Assert.Throws<StorageException>(() => new FileCatalogStore(path).List());

            Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact] // export → import: уся колекція проходить через JSON без втрат (DoD 1)
    public async Task ExportAsync_ThenImporterLoadAsync_ReturnsSameCollection()
    {
        string dir = NewTempDir();
        string path = Path.Combine(dir, "export.json");
        try
        {
            int exported = await CatalogJson.ExportAsync(path, TestData.Items());

            IReadOnlyList<Product> imported = await new JsonCatalogImporter().LoadAsync(path);

            Assert.Equal(5, exported);
            Assert.Equal(TestData.Items().Select(p => p.ToDto()), imported.Select(p => p.ToDto()));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            Cleanup(dir);
        }
    }

    [Fact] // старий запис без unit і sku: одиниця — з налаштування Warehouse:DefaultUnit, артикул = Id
    public void FromDto_WithoutUnitAndSku_UsesConfiguredDefaultUnit_AndIdAsSku()
    {
        Product product = Product.FromDto(new ProductDto("p-9", "Анкер", 10m), defaultUnit: "уп");

        Assert.Equal("уп", product.Unit);
        Assert.Equal("P-9", product.Sku);
    }

    [Fact]
    public void Create_WithBlankSku_ThrowsArgumentException() =>
        Assert.Throws<ArgumentException>(() => Product.Create("P-1", "Рулетка", 1m, sku: "  "));
}
