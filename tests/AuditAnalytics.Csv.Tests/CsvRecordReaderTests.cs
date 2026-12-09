namespace AuditAnalytics.Csv.Tests;

public sealed class CsvRecordReaderTests
{
    private static async Task<List<string[]>> ParseAsync(string text)
    {
        var reader = new CsvRecordReader(new StringReader(text));
        var records = new List<string[]>();
        while (await reader.ReadRecordAsync(TestContext.Current.CancellationToken) is { } record)
        {
            records.Add(record);
        }

        return records;
    }

    [Fact]
    public async Task Splits_plain_fields_on_commas_and_records_on_newlines()
    {
        var records = await ParseAsync("a,b,c\n1,2,3\n");

        records.Should().BeEquivalentTo(new[] { new[] { "a", "b", "c" }, new[] { "1", "2", "3" } }, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Accepts_crlf_and_a_missing_final_newline()
    {
        var records = await ParseAsync("a,b\r\n1,2");

        records.Should().HaveCount(2);
        records[1].Should().Equal("1", "2");
    }

    [Fact]
    public async Task Quoted_fields_may_contain_commas_newlines_and_doubled_quotes()
    {
        var records = await ParseAsync("\"x, y\",\"line1\nline2\",\"say \"\"hi\"\"\"\n");

        records.Should().ContainSingle().Which.Should().Equal("x, y", "line1\nline2", "say \"hi\"");
    }

    [Fact]
    public async Task Empty_fields_are_empty_strings()
    {
        var records = await ParseAsync(",a,,\n");

        records.Should().ContainSingle().Which.Should().Equal("", "a", "", "");
    }

    [Fact]
    public async Task Empty_input_has_no_records()
    {
        (await ParseAsync("")).Should().BeEmpty();
    }

    [Fact]
    public async Task Unterminated_quote_is_an_error_with_the_record_number()
    {
        var act = () => ParseAsync("a,b\n\"open,2\n");

        (await act.Should().ThrowAsync<LedgerFormatException>())
            .Where(e => e.Row == 2 && e.Message.Contains("quote", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Text_after_a_closing_quote_is_an_error()
    {
        var act = () => ParseAsync("\"a\"b,c\n");

        await act.Should().ThrowAsync<LedgerFormatException>();
    }

    [Fact]
    public async Task Quote_inside_an_unquoted_field_is_an_error()
    {
        var act = () => ParseAsync("ab\"c,d\n");

        await act.Should().ThrowAsync<LedgerFormatException>();
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("", "")]
    public void Writer_quotes_only_when_needed(string field, string expected)
    {
        CsvRecordWriter.Escape(field).Should().Be(expected);
    }
}
