using System.Diagnostics;
using System.Net;
using IncidentHub.Api.Data;
using IncidentHub.Api.Monitoring;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Tests;

public class SsrfGuardTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")] // cloud metadata
    [InlineData("100.64.0.1")] // carrier-grade NAT
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    public void Private_and_reserved_ipv4_addresses_are_blocked(string address)
    {
        Assert.False(SsrfGuard.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("93.184.216.34")]
    public void Public_ipv4_addresses_are_allowed(string address)
    {
        Assert.True(SsrfGuard.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("::1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1")]
    public void Private_ipv6_addresses_are_blocked(string address)
    {
        Assert.False(SsrfGuard.IsPublicAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("http://localhost:80/", false)]
    [InlineData("http://127.0.0.1/", false)]
    [InlineData("ftp://example.com/", false)]
    [InlineData("https://example.com:8443/", false)] // port not allowed by default
    [InlineData("https://user:pass@example.com/", false)]
    [InlineData("https://example.com/health", true)]
    [InlineData("http://example.com/", true)]
    public void Url_validation_rejects_unsafe_targets(string url, bool expected)
    {
        var result = SsrfGuard.TryValidateUrl(url, [80, 443], out _, out _);
        Assert.Equal(expected, result);
    }
}

public class MonitorCheckerTests
{
    private static Monitor CreateMonitor(int timeoutSeconds = 5) => new()
    {
        Name = "Test",
        Url = "https://example.com/health",
        Method = "GET",
        ExpectedStatusCode = 200,
        TimeoutSeconds = timeoutSeconds,
    };

    private static MonitorChecker CheckerWith(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        var client = new HttpClient(new StubHandler(handler));
        return new MonitorChecker(client);
    }

    [Fact]
    public async Task Successful_check_records_status_and_time()
    {
        var checker = CheckerWith((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        var result = await checker.CheckAsync(CreateMonitor(), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(200, result.HttpStatusCode);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task Unexpected_status_is_a_failure()
    {
        var checker = CheckerWith((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var result = await checker.CheckAsync(CreateMonitor(), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(500, result.HttpStatusCode);
        Assert.Contains("500", result.ErrorMessage);
    }

    [Fact]
    public async Task Timeout_is_a_failure_with_a_safe_message()
    {
        var checker = CheckerWith(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new UnreachableException();
        });

        var result = await checker.CheckAsync(CreateMonitor(timeoutSeconds: 1), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("Timed out.", result.ErrorMessage);
    }

    [Fact]
    public async Task Network_error_does_not_leak_the_url()
    {
        var checker = CheckerWith((_, _) =>
            throw new HttpRequestException("Connection refused for https://secret-host.example"));

        var result = await checker.CheckAsync(CreateMonitor(), CancellationToken.None);

        Assert.False(result.Success);
        Assert.DoesNotContain("secret-host", result.ErrorMessage);
    }

    [Fact]
    public async Task Blocked_address_message_is_clear()
    {
        var checker = CheckerWith((_, _) =>
            throw new HttpRequestException("Blocked: the host resolves only to private or reserved addresses."));

        var result = await checker.CheckAsync(CreateMonitor(), CancellationToken.None);

        Assert.Equal("Blocked: private or reserved address.", result.ErrorMessage);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return handler(request, cancellationToken);
        }
    }
}

public class ThresholdTests
{
    private static Monitor Monitor(int failureThreshold = 3, int recoveryThreshold = 2) => new()
    {
        FailureThreshold = failureThreshold,
        RecoveryThreshold = recoveryThreshold,
    };

    [Fact]
    public void One_failure_does_not_mark_down_before_threshold()
    {
        var monitor = Monitor();
        MonitorWorker.ApplyThresholds(monitor, false);
        Assert.NotEqual(MonitorStatus.Down, monitor.Status);

        MonitorWorker.ApplyThresholds(monitor, false);
        Assert.NotEqual(MonitorStatus.Down, monitor.Status);

        MonitorWorker.ApplyThresholds(monitor, false);
        Assert.Equal(MonitorStatus.Down, monitor.Status);
    }

    [Fact]
    public void Recovery_needs_consecutive_successes()
    {
        var monitor = Monitor();
        for (var i = 0; i < 3; i++)
        {
            MonitorWorker.ApplyThresholds(monitor, false);
        }

        MonitorWorker.ApplyThresholds(monitor, true);
        Assert.Equal(MonitorStatus.Down, monitor.Status);

        MonitorWorker.ApplyThresholds(monitor, true);
        Assert.Equal(MonitorStatus.Up, monitor.Status);
    }

    [Fact]
    public void Failure_resets_success_streak()
    {
        var monitor = Monitor();
        MonitorWorker.ApplyThresholds(monitor, true);
        MonitorWorker.ApplyThresholds(monitor, false);
        Assert.Equal(0, monitor.ConsecutiveSuccesses);
        Assert.Equal(1, monitor.ConsecutiveFailures);
    }
}

public class ServiceStatusCalculatorTests
{
    [Fact]
    public void No_monitors_means_unknown()
    {
        Assert.Equal(ServiceStatus.Unknown, ServiceStatusCalculator.Calculate([]));
    }

    [Fact]
    public void All_up_means_operational()
    {
        Assert.Equal(ServiceStatus.Operational,
            ServiceStatusCalculator.Calculate([MonitorStatus.Up, MonitorStatus.Up]));
    }

    [Fact]
    public void Any_down_means_major_outage()
    {
        Assert.Equal(ServiceStatus.MajorOutage,
            ServiceStatusCalculator.Calculate([MonitorStatus.Up, MonitorStatus.Down]));
    }

    [Fact]
    public void Mixed_up_and_unknown_means_degraded()
    {
        Assert.Equal(ServiceStatus.Degraded,
            ServiceStatusCalculator.Calculate([MonitorStatus.Up, MonitorStatus.Unknown]));
    }
}
