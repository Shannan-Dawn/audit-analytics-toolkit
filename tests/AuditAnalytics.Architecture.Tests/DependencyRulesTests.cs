using AuditAnalytics.Core.Calendar;

namespace AuditAnalytics.Architecture.Tests;

/// <summary>
/// Guards the dependency rules from docs/DECISIONS.md (ADR-0003, ADR-0009):
/// the domain library must not depend on the web host, and it must never be
/// able to read the generator's ground-truth labels.
/// </summary>
public sealed class DependencyRulesTests
{
    private static readonly string[] _forbiddenForCore =
    [
        "AuditAnalytics.Csv",
        "AuditAnalytics.Generator",
        "AuditAnalytics.Evaluation",
        "AuditAnalytics.Reporting",
        "AuditAnalytics.Web",
        "AuditAnalytics.Cli",
        "Microsoft.AspNetCore",
    ];

    [Fact]
    public void Core_does_not_reference_file_format_generator_web_or_reporting_assemblies()
    {
        var referenced = typeof(BelgianPublicHolidays).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty);

        referenced.Should().NotContain(name =>
            _forbiddenForCore.Any(forbidden => name.StartsWith(forbidden, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The compiler drops references that are never used, so the assembly check above cannot see
    /// a reference that was added but not used yet. This check reads the project file itself.
    /// Core may only use the packages in <see cref="_allowedCorePackages"/> (ADR-0017).
    /// </summary>
    [Fact]
    public void Core_project_file_has_no_project_references_and_only_allowed_packages()
    {
        var projectFile = Path.Combine(FindRepositoryRoot(), "src", "AuditAnalytics.Core", "AuditAnalytics.Core.csproj");
        var project = System.Xml.Linq.XDocument.Load(projectFile);

        project.Descendants("ProjectReference").Should().BeEmpty();
        project.Descendants("PackageReference")
            .Select(p => (string?)p.Attribute("Include"))
            .Should().BeSubsetOf(_allowedCorePackages);
    }

    private static readonly string?[] _allowedCorePackages = ["MathNet.Numerics"];

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AuditAnalytics.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (AuditAnalytics.slnx) not found above the test output directory.");
    }
}
