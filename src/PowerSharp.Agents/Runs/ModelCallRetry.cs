// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Calls a model again after a failure (FR-AGT-099), as often as <see cref="RunBudget.MaxModelRetries"/> allows and only when nothing of the answer has reached a
/// subscriber. The wait doubles each time.
/// </summary>
internal sealed class ModelCallRetry(AgentHostOptions options, RunCancellation cancellation, RunBudgetTracker budget)
{
    private static readonly TimeSpan s_firstDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_maxDelay = TimeSpan.FromSeconds(30);

    /// <summary>Calls the model.</summary>
    /// <param name="call">Makes one call.</param>
    /// <param name="hasEmitted">Tells whether a part of the answer of the last call was emitted.</param>
    /// <exception cref="AgentHostException">The model does not work (<c>PSA4109</c>), or the call itself ended the run.</exception>
    internal async ValueTask<ModelAnswer> CallAsync(Func<ValueTask<ModelAnswer>> call, Func<bool> hasEmitted)
    {
        TimeSpan delay = s_firstDelay;
        for (int failures = 0; ; failures++)
        {
            try
            {
                return await call().ConfigureAwait(false);
            }
            catch (AgentHostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                if (hasEmitted() || failures >= options.Budget.MaxModelRetries || !budget.HasModelCall)
                {
                    throw HostErrors.Model(exception);
                }
            }

            var wait = Task.Delay(delay, options.TimeProvider, cancellation.Token);
            cancellation.Checkpoint("retry");
            await wait.ConfigureAwait(false);
            delay = delay * 2 < s_maxDelay ? delay * 2 : s_maxDelay;
        }
    }
}
