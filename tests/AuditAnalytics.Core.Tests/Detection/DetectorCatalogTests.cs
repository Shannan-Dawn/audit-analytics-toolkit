using AuditAnalytics.Core.Detection;
using static AuditAnalytics.Core.Tests.Detection.TestEntries;

namespace AuditAnalytics.Core.Tests.Detection;

public sealed class DetectorCatalogTests
{
    private static readonly IReadOnlyList<IDetector> _detectors = DetectorCatalog.Create(DetectorOptions.Default);

    [Fact]
    public void Catalogue_holds_the_eight_detectors_of_ADR_0016_with_unique_ids()
    {
        _detectors.Select(d => d.Descriptor.Id).Should().OnlyHaveUniqueItems().And.HaveCount(8);
    }

    [Fact]
    public void Every_descriptor_is_complete_for_the_working_paper()
    {
        foreach (var d in _detectors.Select(d => d.Descriptor))
        {
            new[] { d.Id, d.Name, d.Objective, d.Population, d.FindingIndicates, d.FindingDoesNotProve, d.FollowUp, d.WhenNotToUse }
                .Should().OnlyContain(text => !string.IsNullOrWhiteSpace(text), d.Id);
            d.Assertions.Should().NotBeEmpty(d.Id);
            d.Parameters.Should().NotBeEmpty(d.Id);
        }
    }

    [Fact]
    public void Approval_limits_from_the_engagement_reach_both_limit_based_detectors()
    {
        var options = DetectorOptions.Default with { ApprovalLimits = new ApprovalLimits([10_000m]) };
        var detectors = DetectorCatalog.Create(options);
        var ledger = new[] { Entry(9_800m, vendor: "V1", documentDate: "2025-03-03"), Entry(6_000m, vendor: "V1", documentDate: "2025-03-04") };

        var threshold = detectors.Single(d => d.Descriptor.Id == ThresholdHuggingDetector.Id).Run(ledger);
        var split = detectors.Single(d => d.Descriptor.Id == SplitPurchaseDetector.Id).Run(ledger);

        threshold.Findings.Should().ContainSingle().Which.Reason.Should().Contain("10,000.00");
        split.Findings.Should().ContainSingle().Which.Reason.Should().Contain("10,000.00");
    }
}
