// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PowerSharp.AgentServer.Composition;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Logging;

namespace PowerSharp.AgentServer.Lifetime;

/// <summary>
/// Stops the server in order (FR-AGT-364): no more runs, time for those that go on, then the host, which cancels the rest, ends the event streams and saves the workspaces,
/// and last the stores, which give the data root free. It works before the web server stops, because that waits for its connections, and event streams never end by themselves.
/// </summary>
internal sealed class GracefulShutdown(HostComposition composition, RunLimiter limiter, ServerOptions options, TimeProvider clock, ILogger<GracefulShutdown> logger) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public async Task StoppingAsync(CancellationToken cancellationToken)
    {
        Task idle = limiter.StopRunsAsync();
        ServerLog.Stopping(logger, limiter.Runs);
        try
        {
            // A second signal of the operator ends the wait, and the workspaces are saved all the same.
            await idle.WaitAsync(options.ShutdownTimeout, clock, cancellationToken);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            // The host cancels them.
        }

        try
        {
            await composition.DisposeAsync();
            ServerLog.Stopped(logger);
        }
        catch (Exception exception)
        {
            ServerLog.StopFailed(logger, exception.GetType().Name);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
