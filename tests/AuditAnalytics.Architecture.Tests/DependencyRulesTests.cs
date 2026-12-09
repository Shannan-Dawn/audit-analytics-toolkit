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

    /// <summary>
    /// The UI and API show what a real user would have: no ground truth (ADR-0020). The rule is
    /// checked transitively over project references, so routing through another project fails too.
    /// </summary>
    [Theory]
    [InlineData("AuditAnalytics.Web")]
    [InlineData("AuditAnalytics.Reporting")]
    public void User_facing_projects_cannot_reach_the_generator_or_the_evaluation(string project)
    {
        ReachableProjects(project).Should().NotContain(["AuditAnalytics.Generator", "AuditAnalytics.Evaluation"]);
    }

    /// <summary>SixLabors.Fonts 2.x and later use the Six Labors Split License, not an OSI licence (ADR-0019).</summary>
    [Fact]
    public void Reporting_resolves_SixLabors_Fonts_1_x_under_Apache_2()
    {
        var assets = Path.Combine(FindRepositoryRoot(), "src", "AuditAnalytics.Reporting", "obj", "project.assets.json");
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(assets));

        var fonts = json.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(p => p.Name)
            .Where(n => n.StartsWith("SixLabors.Fonts/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        fonts.Should().NotBeEmpty().And.OnlyContain(n => n.StartsWith("SixLabors.Fonts/1.", StringComparison.OrdinalIgnoreCase));
    }

    private static HashSet<string> ReachableProjects(string start)
    {
        var root = FindRepositoryRoot();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([start]);
        while (queue.TryDequeue(out var name))
        {
            var file = Path.Combine(root, "src", name, name + ".csproj");
            foreach (var reference in System.Xml.Linq.XDocument.Load(file).Descendants("ProjectReference"))
            {
                var referenced = Path.GetFileNameWithoutExtension((string)reference.Attribute("Include")!);
                if (seen.Add(referenced))
                {
                    queue.Enqueue(referenced);
                }
            }
        }

        return seen;
    }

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
