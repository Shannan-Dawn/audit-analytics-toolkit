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
}
