namespace AuditAnalytics.Core.Detection;

/// <summary>
/// The test cannot be performed on this ledger, for example because its population is empty (ADR-0019).
/// Callers report the test as "not applicable" with <see cref="Exception.Message"/> as the reason.
/// </summary>
public sealed class DetectorNotApplicableException : InvalidOperationException
{
    public DetectorNotApplicableException()
    {
    }

    public DetectorNotApplicableException(string message)
        : base(message)
    {
    }

    public DetectorNotApplicableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
