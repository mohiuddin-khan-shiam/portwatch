using System.Text.Json;
using PortWatch.Core;
using Xunit;

namespace PortWatch.Tests;

public sealed class ReportFormatterTests
{
    private static BatchReport CreateSampleReport()
    {
        var now = new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        var openSample = new ProbeSample(1, ProbeStatus.Open, 4.20, null, now);
        var closedSample = new ProbeSample(1, ProbeStatus.Closed, null, "ConnectionRefused", now);

        var results = new List<ProbeResult>
        {
            new("api|prod", "127.0.0.1", 8080, ProbeStatus.Open, 4.20, 4.20, 4.20, 1, 1, "127.0.0.1", null, new[] { openSample }),
            new("db", "127.0.0.1", 5432, ProbeStatus.Closed, null, null, null, 1, 0, null, "ConnectionRefused", new[] { closedSample })
        };

        return ReportFormatter.BuildReport(results);
    }

    [Fact]
    public void BuildReport_ComputesAccurateSummary()
    {
        var report = CreateSampleReport();

        Assert.Equal(2, report.Summary.Total);
        Assert.Equal(1, report.Summary.Reachable);
        Assert.Equal(1, report.Summary.Unreachable);
        Assert.Equal(4.20, report.Summary.AvgLatencyMs);
    }

    [Fact]
    public void FormatReport_Json_ReturnsValidCamelCasePayload()
    {
        var report = CreateSampleReport();
        var json = ReportFormatter.FormatReport(report, OutputFormat.Json);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(2, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(1, root.GetProperty("summary").GetProperty("reachable").GetInt32());
        Assert.Equal("open", root.GetProperty("results")[0].GetProperty("status").GetString());
        Assert.Equal("closed", root.GetProperty("results")[1].GetProperty("status").GetString());
    }

    [Fact]
    public void FormatReport_Markdown_EscapesPipeCharacters()
    {
        var report = CreateSampleReport();
        var md = ReportFormatter.FormatReport(report, OutputFormat.Markdown);

        Assert.Contains("| Target | Endpoint | Status |", md);
        Assert.Contains(@"api\|prod", md);
        Assert.Contains("**Summary:** 1/2 reachable", md);
    }

    [Fact]
    public void FormatReport_Text_ContainsHeadersAndSummary()
    {
        var report = CreateSampleReport();
        var text = ReportFormatter.FormatReport(report, OutputFormat.Text);

        Assert.Contains("TARGET", text);
        Assert.Contains("api|prod", text);
        Assert.Contains("Summary: 1/2 reachable, 1 unreachable", text);
    }

    [Fact]
    public void FormatReadiness_SupportsAllFormats()
    {
        var ready = new ReadinessResult("127.0.0.1", 8080, true, 2, 245.5, 3.1, ProbeStatus.Open, null);

        Assert.Contains("READY: 127.0.0.1:8080", ReportFormatter.FormatReadiness(ready, OutputFormat.Text));
        Assert.Contains("| READY |", ReportFormatter.FormatReadiness(ready, OutputFormat.Markdown));

        using var doc = JsonDocument.Parse(ReportFormatter.FormatReadiness(ready, OutputFormat.Json));
        Assert.True(doc.RootElement.GetProperty("ready").GetBoolean());
        Assert.Equal(2, doc.RootElement.GetProperty("attempts").GetInt32());
    }

    [Fact]
    public void FormatListeners_EmptyList_ReturnsFriendlyOutput()
    {
        var empty = Array.Empty<ListenerInfo>();

        Assert.Contains("No matching listeners", ReportFormatter.FormatListeners(empty, OutputFormat.Text));
        Assert.Contains("No matching listeners", ReportFormatter.FormatListeners(empty, OutputFormat.Markdown));
        Assert.Equal("[]", ReportFormatter.FormatListeners(empty, OutputFormat.Json).Trim());
    }
}
