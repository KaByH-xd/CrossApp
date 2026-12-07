using System.Xml.Linq;
using Core.Domain;

namespace Core.Tests;

/// <summary>
/// Лабораторна 11, DoD 5: напрямок залежностей Core ← Infrastructure ← Api.
/// Core не знає ні про EF Core, ні про ASP.NET, ні про інші проєкти рішення.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] Forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.Data.Sqlite", "Microsoft.AspNetCore", "Infrastructure", "Api"];

    [Fact]
    public void CoreAssembly_DoesNotReferenceEfCoreOrOuterLayers()
    {
        string[] references = typeof(Product).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

        Assert.DoesNotContain(references, name => Forbidden.Any(f => name.StartsWith(f, StringComparison.Ordinal)));
    }

    [Fact] // самоперевірка 1: у csproj Core немає жодного пакета (і посилань на інші проєкти)
    public void CoreProject_HasNoPackageOrProjectReferences()
    {
        XDocument project = XDocument.Load(Path.Combine(SolutionDirectory(), "src", "Core", "Core.csproj"));

        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Empty(project.Descendants("ProjectReference"));
    }

    private static string SolutionDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrossApp.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Не знайдено CrossApp.slnx над каталогом тестів.");
    }
}
