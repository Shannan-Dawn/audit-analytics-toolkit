namespace AuditAnalytics.Csv;

/// <summary>Writes RFC 4180 records with LF line endings, quoting a field only when needed.</summary>
internal sealed class CsvRecordWriter(TextWriter output)
{
    public async ValueTask WriteRecordAsync(IReadOnlyList<string> fields, CancellationToken cancellationToken)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                await output.WriteAsync(',');
            }

            await output.WriteAsync(Escape(fields[i]).AsMemory(), cancellationToken);
        }

        await output.WriteAsync('\n');
    }

    public static string Escape(string field) =>
        field.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : field;
}
