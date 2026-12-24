// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Logging;

namespace PowerSharp.AgentServer.Http;

/// <summary>
/// Says whether the process lives (<c>/healthz</c>) and whether it can do its work (<c>/readyz</c>: the stores can be written and there is a model). Everybody can ask, so the
/// answers have two words and nothing else (FR-AGT-364). The stores are tried at most every few seconds, however often somebody asks.
/// </summary>
internal sealed class HealthEndpoints(ServerOptions options, bool hasModel, RunLimiter limiter, TimeProvider clock, ILogger logger)
{
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private long _checkedAt;
    private bool? _isWritable;

    internal void Map(IEndpointRouteBuilder endpoints)
    {
        var open = new EndpointRules { IsPublic = true };
        _ = endpoints.MapGet("/healthz", (RequestDelegate)(context => ApiServices.WriteJsonAsync(context, StatusCodes.Status200OK, """{"status":"ok"}"""u8.ToArray()))).WithRules(open);
        _ = endpoints.MapGet("/readyz", (RequestDelegate)WriteReadyAsync).WithRules(open);
    }

    private Task WriteReadyAsync(HttpContext context)
    {
        string? missing = limiter.IsStopping ? "stopping" : !IsWritable() ? "stores" : !hasModel ? "model" : null;
        return missing is null
            ? ApiServices.WriteJsonAsync(context, StatusCodes.Status200OK, """{"status":"ready"}"""u8.ToArray())
            : ApiServices.WriteJsonAsync(context, StatusCodes.Status503ServiceUnavailable, System.Text.Encoding.UTF8.GetBytes("{\"status\":\"notReady\",\"missing\":\"" + missing + "\"}"));
    }

    private bool IsWritable()
    {
        lock (_lock)
        {
            if (_isWritable is not { } known || clock.GetElapsedTime(_checkedAt) >= s_interval)
            {
                known = TryWrite();
                _isWritable = known;
                _checkedAt = clock.GetTimestamp();
            }

            return known;
        }
    }

    private bool TryWrite()
    {
        try
        {
            string path = Path.Combine(options.DataRoot, ".ready-" + Guid.NewGuid().ToString("N"));
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            file.WriteByte(1);
            file.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ServerLog.StoresNotReady(logger, exception.GetType().Name);
            return false;
        }
    }
}
