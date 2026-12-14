using System.Xml.Linq;
using Web.Services;

namespace Web.Tests;

/// <summary>
/// Лабораторна 12, DoD 5 і питання самоперевірки 1–2: Web — лише HTTP-клієнт Api.
/// Він не посилається на Infrastructure/EF Core/Core і не містить адреси Api в коді.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] ForbiddenForWeb =
        ["Infrastructure", "Core", "Api", "Microsoft.EntityFrameworkCore", "Microsoft.Data.Sqlite"];

    [Fact]
    public void WebAssembly_DoesNotReferenceInfrastructureCoreOrEf()
    {
        string[] references = typeof(ProductsApiClient).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

        Assert.Contains("Contracts", references);
        Assert.DoesNotContain(references, name => ForbiddenForWeb.Any(f => name == f || name.StartsWith(f + ".", StringComparison.Ordinal)));
    }

    [Fact]
    public void WebProject_ReferencesOnlySharedContracts()
    {
        XDocument project = XDocument.Load(Path.Combine(SolutionDirectory(), "src", "Web", "Web.csproj"));

        string[] references = project.Descendants("ProjectReference").Select(r => (string)r.Attribute("Include")!).ToArray();

        Assert.Equal(["../Contracts/Contracts.csproj"], references);
        Assert.Empty(project.Descendants("PackageReference"));
    }

    [Fact] // додаткове завдання 3: спільні DTO не тягнуть за собою ні домен, ні пакети
    public void ContractsProject_HasNoReferences()
    {
        XDocument project = XDocument.Load(Path.Combine(SolutionDirectory(), "src", "Contracts", "Contracts.csproj"));

        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("PackageReference"));
    }

    [Fact] // самоперевірка 1: адреса Api — лише в appsettings.json
    public void WebSources_DoNotContainLocalhostAddresses()
    {
        string web = Path.Combine(SolutionDirectory(), "src", "Web");
        string[] offenders = Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("localhost", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(web, f))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void WebAppSettings_DefineApiBaseUrl()
    {
        string json = File.ReadAllText(Path.Combine(SolutionDirectory(), "src", "Web", "appsettings.json"));

        Assert.Contains("\"BaseUrl\": \"http://localhost:5080\"", json);
    }

    private static string SolutionDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrossApp.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Не знайдено CrossApp.slnx над каталогом тестів.");
    }
}
