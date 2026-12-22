// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.ExceptionServices;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Runs a typed convenience method as the operation that mirrors it, so that both take the same path through the engine (FR-ARC-090,
/// FR-AIX-144). The batch is one operation, atomic and without lint.
/// </summary>
/// <remarks>
/// A rejected operation is an <see cref="InvalidOperationException"/> with the code and message of its first error, so a typed method that
/// promises an exception type of its own checks its arguments before it calls the bridge. An unexpected exception of the operation
/// (<c>PSA3809</c>) is rethrown as it was.
/// </remarks>
internal static class TypedApiBridge
{
    private static readonly ApplyOptions s_options = new(ReturnDiff: false, Lint: false);

    /// <summary>Applies one operation and returns its result.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="engine">The engine, or <see langword="null"/> for the one of the core operations.</param>
    public static OperationResult Run(Presentation presentation, DeckOperation operation, OperationEngine? engine = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(operation);
        ApplyResult result = engine is null ? presentation.Apply([operation], s_options) : engine.Apply(presentation, [operation], s_options);
        if (result.Succeeded)
        {
            return result.Operations[0];
        }

        OpError error = result.Errors[0];
        if (error.Code == PsaCodes.InternalError && error.Exception is { } inner)
        {
            ExceptionDispatchInfo.Capture(inner).Throw();
        }

        throw new InvalidOperationException(error.Code + ": " + error.Message);
    }
}
