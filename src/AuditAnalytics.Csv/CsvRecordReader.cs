using System.Text;

namespace AuditAnalytics.Csv;

/// <summary>
/// Minimal streaming RFC 4180 parser: comma-separated fields, optional double quotes,
/// doubled quotes as escape, CRLF or LF line endings, newlines allowed inside quoted
/// fields. Malformed quoting is an error, never silently repaired (ADR-0014).
/// </summary>
internal sealed class CsvRecordReader(TextReader input)
{
    private const char Delimiter = ',';
    private const char Quote = '"';

    private readonly char[] _buffer = new char[16 * 1024];
    private int _position;
    private int _length;

    /// <summary>1-based number of the last record returned (the header is record 1).</summary>
    public int RecordNumber { get; private set; }

    /// <summary>The next record's fields, or null at end of input.</summary>
    public async ValueTask<string[]?> ReadRecordAsync(CancellationToken cancellationToken)
    {
        if (await PeekAsync(cancellationToken) is null)
        {
            return null;
        }

        RecordNumber++;
        var fields = new List<string>();
        var field = new StringBuilder();

        while (true)
        {
            var c = await ReadAsync(cancellationToken);

            if (c == Quote && field.Length == 0)
            {
                await ReadQuotedFieldAsync(field, cancellationToken);
                c = await ReadAsync(cancellationToken);
                if (c is not (null or Delimiter or '\n' or '\r'))
                {
                    throw Error($"unexpected character '{c}' after a closing quote");
                }
            }

            switch (c)
            {
                case Delimiter:
                    fields.Add(field.ToString());
                    field.Clear();
                    continue;
                case '\r':
                    if (await PeekAsync(cancellationToken) == '\n')
                    {
                        await ReadAsync(cancellationToken);
                    }

                    goto case null;
                case '\n':
                case null:
                    fields.Add(field.ToString());
                    return [.. fields];
                case Quote:
                    throw Error("a quote can only appear at the start of a field (or doubled inside a quoted field)");
                default:
                    field.Append(c.Value);
                    break;
            }
        }
    }

    private async ValueTask ReadQuotedFieldAsync(StringBuilder field, CancellationToken cancellationToken)
    {
        while (true)
        {
            var c = await ReadAsync(cancellationToken) ?? throw Error("a quoted field is not closed before the end of the file");

            if (c != Quote)
            {
                field.Append(c);
            }
            else if (await PeekAsync(cancellationToken) == Quote)
            {
                await ReadAsync(cancellationToken);
                field.Append(Quote);
            }
            else
            {
                return;
            }
        }
    }

    private async ValueTask<char?> PeekAsync(CancellationToken cancellationToken)
    {
        if (_position == _length)
        {
            _length = await input.ReadAsync(_buffer, cancellationToken);
            _position = 0;
        }

        return _length == 0 ? null : _buffer[_position];
    }

    private async ValueTask<char?> ReadAsync(CancellationToken cancellationToken)
    {
        var c = await PeekAsync(cancellationToken);
        if (c is not null)
        {
            _position++;
        }

        return c;
    }

    private LedgerFormatException Error(string reason) => new(RecordNumber, reason);
}
