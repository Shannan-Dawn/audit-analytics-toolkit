namespace AuditAnalytics.Web.Api;

/// <summary>Upload limits (ADR-0020). A full-size generated ledger is a few megabytes.</summary>
public static class UploadLimits
{
    public const long MaxFileBytes = 20L * 1024 * 1024;

    public const long MaxRequestBytes = MaxFileBytes + (1024 * 1024);

    public const int MaxPreparedByLength = 100;
}
