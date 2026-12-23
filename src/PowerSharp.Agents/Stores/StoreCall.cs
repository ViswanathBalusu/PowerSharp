// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Calls of a store, which a deployer may have written: whatever it throws becomes <c>PSA4114</c>, and its own words stay in the inner exception.</summary>
internal static class StoreCall
{
    internal static async ValueTask<TResult> RunAsync<TResult>(Func<ValueTask<TResult>> call, CancellationToken cancellationToken)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            throw HostErrors.Store(cause: exception);
        }
    }

    internal static async ValueTask RunAsync(Func<ValueTask> call, CancellationToken cancellationToken)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            throw HostErrors.Store(cause: exception);
        }
    }

    // A cancellation that nobody asked for is a failure as well, for example a time limit of the store.
    private static bool IsFailure(Exception exception, CancellationToken cancellationToken)
    {
        return exception is not AgentHostException && !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested);
    }
}
