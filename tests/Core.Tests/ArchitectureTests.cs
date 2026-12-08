using System.Reflection;
using Core.Domain;

namespace Core.Tests;

public sealed class ArchitectureTests
{
    private static readonly string[] ForbiddenPrefixes =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Data.Sqlite",
        "Microsoft.AspNetCore",
        "Scalar.AspNetCore",
        "FluentValidation",
        "Infrastructure",
        "Api",
        "Web",
        "Cli"
    ];

    private static readonly Assembly CoreAssembly = typeof(Order).Assembly;

    [Fact]
    public void Core_DoesNotReferenceInfrastructureOrWebAssemblies()
    {
        var violations = CoreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? "")
            .Where(name => ForbiddenPrefixes.Any(prefix =>
                name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_PublicTypes_LiveInCoreNamespace()
    {
        var outsiders = CoreAssembly.GetExportedTypes()
            .Where(t => t.Namespace is null || !(t.Namespace == "Core" || t.Namespace.StartsWith("Core.", StringComparison.Ordinal)))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(outsiders);
    }
}
