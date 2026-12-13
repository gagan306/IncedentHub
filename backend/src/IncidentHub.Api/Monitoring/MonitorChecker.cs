using System.Diagnostics;
using IncidentHub.Api.Data;
using Monitor = IncidentHub.Api.Data.Monitor;

namespace IncidentHub.Api.Monitoring;

public record CheckResult(bool Success, int? HttpStatusCode, int ResponseTimeMs, string? ErrorMessage);

/// <summary>Runs one HTTP check for a monitor and returns a safe result.</summary>
public sealed class MonitorChecker(HttpClient httpClient)
{
    public async Task<CheckResult> CheckAsync(Monitor monitor, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(monitor.TimeoutSeconds));

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(monitor.Method), monitor.Url);
            request.Headers.UserAgent.ParseAdd("IncidentHub-Monitor/1.0");
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            stopwatch.Stop();
            var statusCode = (int)response.StatusCode;
            var success = statusCode == monitor.ExpectedStatusCode;
            var error = success ? null : $"HTTP {statusCode} (expected {monitor.ExpectedStatusCode})";
            return new CheckResult(success, statusCode, (int)stopwatch.ElapsedMilliseconds, error);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return new CheckResult(false, null, (int)stopwatch.ElapsedMilliseconds, "Timed out.");
        }
        catch (HttpRequestException error)
        {
            stopwatch.Stop();
            return new CheckResult(false, null, (int)stopwatch.ElapsedMilliseconds, SafeMessage(error));
        }
        catch (Exception)
        {
            stopwatch.Stop();
            return new CheckResult(false, null, (int)stopwatch.ElapsedMilliseconds, "Check failed.");
        }
    }

    /// <summary>Short message that never includes the full URL or credentials.</summary>
    private static string SafeMessage(HttpRequestException error)
    {
        if (error.Message.StartsWith("Blocked", StringComparison.Ordinal))
        {
            return "Blocked: private or reserved address.";
        }

        return error.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => "DNS lookup failed.",
            HttpRequestError.ConnectionError => "Connection failed.",
            HttpRequestError.SecureConnectionError => "TLS connection failed.",
            HttpRequestError.InvalidResponse => "Invalid HTTP response.",
            _ => "Request failed.",
        };
    }
}
