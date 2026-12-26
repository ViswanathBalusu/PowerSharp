// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// The limits of FR-AIS-131. The number of open decks and the size of a file are those of the session, the pixels those of the tools; this class has their
/// defaults for a server and enforces the time of a call.
/// </summary>
internal sealed class SessionLimits(TimeSpan callTimeout, TimeProvider clock)
{
    private const string OutOfTime = "PSA0507";

    private static readonly Lazy<PresentationSessionOptions> s_defaultSession = new(static () =>
        new PresentationSessionOptions { Operations = ImportOperations.Registry, LintRules = ExportLintModules.All, Limits = ResourceLimits.Untrusted with { MaxInputBytes = MaxFileBytes } });

    /// <summary>The default for the size of a file: 512 MiB.</summary>
    internal const long MaxFileBytes = 512L * 1024 * 1024;

    internal static TimeSpan DefaultCallTimeout { get; } = TimeSpan.FromSeconds(60);

    internal static TimeSpan DefaultIdleTimeout { get; } = TimeSpan.FromMinutes(30);

    internal static PresentationSessionOptions DefaultSession => s_defaultSession.Value;

    /// <summary>
    /// Runs a call. When its time is over, its token is cancelled: the tool takes its change back and stops, and the model gets the error of the time
    /// budget. A tool is never left running behind the answer.
    /// </summary>
    /// <remarks>The tool runs on another thread, because most tools compute without waiting: the transport must go on reading, or it would see a cancellation only after the call.</remarks>
    /// <exception cref="OperationCanceledException">The caller cancelled the call.</exception>
    internal ValueTask<ToolOutcome> RunAsync(Func<CancellationToken, ValueTask<ToolOutcome>> call, CancellationToken cancellationToken, TimeSpan? extra = null)
    {
        return RunAsync(call, static outcome => outcome.IsError, static outcome => outcome, cancellationToken, extra);
    }

    /// <summary>Runs a call whose result is of another type.</summary>
    /// <param name="call">The call.</param>
    /// <param name="isError">Whether a result is that of a failure.</param>
    /// <param name="expired">Makes the result of a call whose time is over.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="extra">What the call may take beyond the limit, because a model works for it, or <see langword="null"/>.</param>
    internal async ValueTask<TResult> RunAsync<TResult>(
        Func<CancellationToken, ValueTask<TResult>> call, Func<TResult, bool> isError, Func<ToolOutcome, TResult> expired, CancellationToken cancellationToken, TimeSpan? extra = null)
    {
        TimeSpan limit = callTimeout == Timeout.InfiniteTimeSpan || extra == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan : callTimeout + (extra ?? TimeSpan.Zero);
        using var time = new CancellationTokenSource(limit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, time.Token);
        try
        {
            TResult result = await Task.Run(() => call(either.Token).AsTask(), cancellationToken).ConfigureAwait(false);

            // A cancelled batch can also answer with a failure of its own.
            if (!isError(result))
            {
                return result;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return time.IsCancellationRequested ? expired(Expired(limit)) : result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && time.IsCancellationRequested)
        {
            return expired(Expired(limit));
        }
    }

    private static ToolOutcome Expired(TimeSpan limit)
    {
        string seconds = MessageText.Invariant((long)Math.Ceiling(limit.TotalSeconds));
        return ToolOutcome.Failure(ToolError.Of(OutOfTime, "The limit is " + seconds + " seconds.") with { Expected = [seconds + " seconds"] });
    }
}
