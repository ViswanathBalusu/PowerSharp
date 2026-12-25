// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The operation errors of limits, cancellation, time budgets and resources, PSA0501 to PSA0507 (spec 05 section 12.2, FR-DIA-312).
/// The engine maps the exceptions of a validator or applier with <see cref="TryMap"/>; PSA0502 is the engine's own, for the whole batch.
/// A validator that resolves a resource reports a failed outcome with <see cref="Report"/>.
/// </summary>
internal static class ResourceOperationErrors
{
    internal const string LimitExceeded = "PSA0501";

    internal const string Cancelled = "PSA0502";

    internal const string ResourceDenied = "PSA0503";

    internal const string ResourceNotFound = "PSA0504";

    internal const string ResourceTooLarge = "PSA0505";

    internal const string UnacceptableMediaType = "PSA0506";

    internal const string TimeBudgetExceeded = "PSA0507";

    /// <summary>
    /// Returns the error of an exception that stands for a limit or the time budget: <c>MaxDuration</c> is PSA0507, every other limit
    /// PSA0501. Returns <see langword="null"/> for any other exception, which the engine treats as an internal error.
    /// </summary>
    internal static OpError? TryMap(Exception exception, int operationIndex, string? operationId)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is ResourceLimitExceededException limit
            ? OfLimit(limit.LimitId, limit.ConfiguredValue, limit.ObservedValue, operationIndex, operationId, exception)
            : null;
    }

    /// <summary>Returns the error of a limit: PSA0507 for <c>MaxDuration</c>, whose values are milliseconds, and PSA0501 for every other.</summary>
    internal static OpError OfLimit(LimitId limit, long configuredValue, long observedValue, int operationIndex, string? operationId, Exception? exception)
    {
        bool isTime = limit == LimitIds.MaxDuration;
        string code = isTime ? TimeBudgetExceeded : LimitExceeded;
        string unit = isTime ? " ms" : string.Empty;
        string configured = Invariant(configuredValue) + unit;
        string observed = Invariant(observedValue) + unit;
        string name = limit.Name;
        return new OpError(
            code,
            operationIndex,
            operationId,
            OpError.PointerOf(operationIndex),
            PsaCodes.Format(code, "The limit " + name + " is " + configured + " and the operation reached " + observed + "."),
            null,
            [name + " = " + configured],
            observed,
            null,
            exception: exception);
    }

    /// <summary>Reports the error of a resource that an operation could not get (PSA0501 and PSA0503 to PSA0506).</summary>
    /// <param name="context">The validation of the operation.</param>
    /// <param name="relativePointer">The pointer of the member that names the resource, for example <c>/source</c>.</param>
    /// <param name="reference">The request that failed.</param>
    /// <param name="outcome">Its outcome.</param>
    /// <param name="options">The resolution options the request was made with.</param>
    /// <returns><see langword="false"/> when the outcome is no failure (resolved or skipped) and nothing was reported.</returns>
    internal static bool Report(
        ValidationContext context,
        string relativePointer,
        ResourceReference reference,
        ResourceOutcome outcome,
        ResourceResolutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(options);
        string target = ResourceOperationTargets.Shown(reference.Target);
        ResourceLimits limits = context.Scope.Limits;
        switch (outcome.Status)
        {
            case ResourceOutcomeStatus.Resolved:
            case ResourceOutcomeStatus.Skipped:
                return false;

            case ResourceOutcomeStatus.NotFound:
                Add(ResourceNotFound, "The target is " + target + ".", [], target);
                break;

            // The request's own timeout is not the time budget of the operation: the resource did not arrive.
            case ResourceOutcomeStatus.TimedOut:
                Add(ResourceNotFound, "The target " + target + " did not answer within " + MessageText.Invariant(options.PerResourceTimeout) + ".", [], target);
                break;

            case ResourceOutcomeStatus.TooLarge:
                string bytes = Invariant(limits.MaxExternalResourceBytes);
                Add(ResourceTooLarge, "The limit is " + bytes + " bytes.", [bytes + " bytes"], outcome.Length > 0 ? Invariant(outcome.Length) + " bytes" : null);
                break;

            case ResourceOutcomeStatus.UnacceptableMediaType:
                Add(UnacceptableMediaType, "The target is " + target + ".", [.. reference.AcceptedMediaTypes], MessageText.Sanitize(outcome.MediaType));
                break;

            case ResourceOutcomeStatus.QuotaReached:
                string most = Invariant(limits.MaxExternalResources);
                Add(LimitExceeded, "The limit MaxExternalResources is " + most + ".", ["MaxExternalResources = " + most], target);
                break;

            // Denied, a scheme that is not allowed, a target that is no URI, too many redirects and a failing resolver.
            default:
                Add(ResourceDenied, "The target is " + target + ".", [.. options.AllowedSchemes.Order(StringComparer.Ordinal)], target);
                break;
        }

        return true;

        void Add(string code, string detail, string[] expected, string? found)
        {
            context.Report(code, relativePointer, PsaCodes.Format(code, detail), expected: expected, found: found, hint: PsaCodes.DefaultHint(code));
        }
    }

    private static string Invariant(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>How a resource target is shown in messages of the agent interface.</summary>
internal static class ResourceOperationTargets
{
    /// <summary>Returns the target sanitized, and for an HTTP URL without credentials, query and fragment, which may hold secrets (FR-DIA-267).</summary>
    internal static string Shown(string target)
    {
        bool isUrl = Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https";
        return MessageText.Sanitize(isUrl ? uri!.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped) : target);
    }
}
