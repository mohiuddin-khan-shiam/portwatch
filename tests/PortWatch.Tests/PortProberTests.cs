using System.Net;
using System.Net.Sockets;
using PortWatch.Core;
using Xunit;

namespace PortWatch.Tests;

public sealed class PortProberTests
{
    [Fact]
    public async Task ProbeAsync_OpenLoopbackListener_ReturnsOpenWithLatency()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var prober = new PortProber();
        var result = await prober.ProbeAsync("127.0.0.1", port, timeoutMs: 2000, count: 1, name: "loopback");

        Assert.True(result.IsReachable);
        Assert.Equal(ProbeStatus.Open, result.Status);
        Assert.Equal("loopback", result.Name);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(1, result.Succeeded);
        Assert.NotNull(result.AvgLatencyMs);
        Assert.True(result.AvgLatencyMs >= 0);
        Assert.Equal("127.0.0.1", result.ResolvedAddress);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task ProbeAsync_ClosedLoopbackPort_ReturnsUnreachable()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        var prober = new PortProber();
        var result = await prober.ProbeAsync("127.0.0.1", port, timeoutMs: 1000, count: 1);

        Assert.False(result.IsReachable);
        Assert.Equal(0, result.Succeeded);
        Assert.Null(result.AvgLatencyMs);
        Assert.Contains(result.Status, new[] { ProbeStatus.Closed, ProbeStatus.TimedOut, ProbeStatus.Error });
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task ProbeAsync_MultiSample_ComputesMinAvgMax()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var prober = new PortProber();
        var result = await prober.ProbeAsync("127.0.0.1", port, timeoutMs: 2000, count: 3);

        Assert.True(result.IsReachable);
        Assert.Equal(3, result.Attempts);
        Assert.Equal(3, result.Succeeded);
        Assert.Equal(3, result.Samples.Count);
        Assert.NotNull(result.MinLatencyMs);
        Assert.NotNull(result.AvgLatencyMs);
        Assert.NotNull(result.MaxLatencyMs);
        Assert.True(result.MinLatencyMs <= result.AvgLatencyMs);
        Assert.True(result.AvgLatencyMs <= result.MaxLatencyMs);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public async Task ProbeAsync_InvalidPort_ThrowsArgumentOutOfRangeException(int invalidPort)
    {
        var prober = new PortProber();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => prober.ProbeAsync("127.0.0.1", invalidPort));
    }

    [Theory]
    [InlineData("localhost:5432", "localhost", 5432)]
    [InlineData("127.0.0.1:8080", "127.0.0.1", 8080)]
    [InlineData("[::1]:9000", "::1", 9000)]
    public void ParseEndpoint_ValidSpecs_Succeeds(string spec, string expectedHost, int expectedPort)
    {
        var (host, port) = PortProber.ParseEndpoint(spec);
        Assert.Equal(expectedHost, host);
        Assert.Equal(expectedPort, port);
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("localhost:99999")]
    [InlineData("::1:8080")]
    [InlineData("[::1]")]
    public void ParseEndpoint_InvalidSpecs_ThrowsFormatException(string spec)
    {
        Assert.Throws<FormatException>(() => PortProber.ParseEndpoint(spec));
    }

    [Fact]
    public void LoadTargetsFromJson_SupportsWrapperObjectAndArray()
    {
        const string wrapped = """
            {
              "services": [
                { "name": "api", "host": "127.0.0.1", "port": 8080, "timeoutMs": 1500 },
                { "name": "db", "host": "localhost", "port": 5432 }
              ]
            }
            """;

        const string array = """
            [
              { "name": "cache", "host": "127.0.0.1", "port": 6379 }
            ]
            """;

        var fromWrapped = PortProber.LoadTargetsFromJson(wrapped);
        var fromArray = PortProber.LoadTargetsFromJson(array);

        Assert.Equal(2, fromWrapped.Count);
        Assert.Equal("api", fromWrapped[0].Name);
        Assert.Equal(1500, fromWrapped[0].TimeoutMs);
        Assert.Equal(2000, fromWrapped[1].TimeoutMs);

        Assert.Single(fromArray);
        Assert.Equal("cache", fromArray[0].Name);
        Assert.Equal(6379, fromArray[0].Port);
    }

    [Fact]
    public async Task ProbeBatchAsync_PreservesOrderWithMixedResults()
    {
        using var openListener = new TcpListener(IPAddress.Loopback, 0);
        openListener.Start();
        var openPort = ((IPEndPoint)openListener.LocalEndpoint).Port;

        int closedPort;
        using (var tempListener = new TcpListener(IPAddress.Loopback, 0))
        {
            tempListener.Start();
            closedPort = ((IPEndPoint)tempListener.LocalEndpoint).Port;
            tempListener.Stop();
        }

        var targets = new[]
        {
            new ServiceTarget("first-closed", "127.0.0.1", closedPort, 500),
            new ServiceTarget("second-open", "127.0.0.1", openPort, 1000)
        };

        var prober = new PortProber();
        var results = await prober.ProbeBatchAsync(targets, maxConcurrency: 2);

        Assert.Equal(2, results.Count);
        Assert.Equal("first-closed", results[0].Name);
        Assert.False(results[0].IsReachable);
        Assert.Equal("second-open", results[1].Name);
        Assert.True(results[1].IsReachable);
    }
}
