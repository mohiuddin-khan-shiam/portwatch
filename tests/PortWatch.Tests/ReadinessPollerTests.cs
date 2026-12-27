using System.Net;
using System.Net.Sockets;
using PortWatch.Core;
using Xunit;

namespace PortWatch.Tests;

public sealed class ReadinessPollerTests
{
    [Fact]
    public async Task WaitForReadyAsync_ImmediatelyOpen_SucceedsOnFirstAttempt()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var poller = new ReadinessPoller();
        var options = new ReadinessOptions(TimeoutMs: 3000, InitialDelayMs: 50, MaxDelayMs: 200, BackoffFactor: 1.5, ConnectTimeoutMs: 500);
        var result = await poller.WaitForReadyAsync("127.0.0.1", port, options);

        Assert.True(result.Ready);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(ProbeStatus.Open, result.LastStatus);
        Assert.NotNull(result.FinalLatencyMs);
        Assert.Null(result.LastError);
    }

    [Fact]
    public async Task WaitForReadyAsync_DelayedListener_SucceedsAfterRetry()
    {
        int port;
        using (var probeListener = new TcpListener(IPAddress.Loopback, 0))
        {
            probeListener.Start();
            port = ((IPEndPoint)probeListener.LocalEndpoint).Port;
            probeListener.Stop();
        }

        using var delayedListener = new TcpListener(IPAddress.Loopback, port);
        var startTask = Task.Run(async () =>
        {
            await Task.Delay(180);
            delayedListener.Start();
        });

        try
        {
            var poller = new ReadinessPoller();
            var options = new ReadinessOptions(TimeoutMs: 5000, InitialDelayMs: 50, MaxDelayMs: 150, BackoffFactor: 1.5, ConnectTimeoutMs: 400);
            var result = await poller.WaitForReadyAsync("127.0.0.1", port, options);

            Assert.True(result.Ready);
            Assert.True(result.Attempts >= 1);
            Assert.Equal(ProbeStatus.Open, result.LastStatus);
        }
        finally
        {
            await startTask;
            delayedListener.Stop();
        }
    }

    [Fact]
    public async Task WaitForReadyAsync_ClosedPort_TimesOutCleanly()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        var poller = new ReadinessPoller();
        var options = new ReadinessOptions(TimeoutMs: 350, InitialDelayMs: 50, MaxDelayMs: 100, BackoffFactor: 1.5, ConnectTimeoutMs: 200);
        var result = await poller.WaitForReadyAsync("127.0.0.1", port, options);

        Assert.False(result.Ready);
        Assert.True(result.Attempts >= 1);
        Assert.NotNull(result.LastError);
        Assert.Null(result.FinalLatencyMs);
    }

    [Fact]
    public async Task WaitForReadyAsync_CanceledToken_ThrowsOperationCanceledException()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var poller = new ReadinessPoller();
        var options = new ReadinessOptions(TimeoutMs: 5000, InitialDelayMs: 50, MaxDelayMs: 200, BackoffFactor: 1.5, ConnectTimeoutMs: 500);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            poller.WaitForReadyAsync("127.0.0.1", port, options, cancellationToken: cts.Token));
    }
}
