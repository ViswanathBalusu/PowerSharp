// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Ai;

/// <summary>
/// One run of a feature: its budget and what it has made so far. Every feature runs in <see cref="RunAsync"/>, so that all of them fail in the same way (spec 39 FR-AIS-071).
/// </summary>
internal sealed class FeatureRun
{
    private readonly string _feature;

    private FeatureRun(string feature, UsageMeter meter)
    {
        _feature = feature;
        Meter = meter;
    }

    /// <summary>Gets what counts the calls of the run.</summary>
    internal UsageMeter Meter { get; }

    /// <summary>Gets or sets what the feature has made so far, in the type of its result. A feature sets it as soon as a caller could use it.</summary>
    internal object? PartialResult { get; set; }

    /// <summary>Runs a feature.</summary>
    /// <typeparam name="T">The type of its result.</typeparam>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="options">The options, which are validated here.</param>
    /// <param name="run">The feature.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The result.</returns>
    /// <exception cref="PowerSharpAiException">The feature could not finish.</exception>
    internal static async Task<T> RunAsync<T>(string feature, AiFeatureOptions options, Func<FeatureRun, Task<T>> run, CancellationToken cancellationToken)
    {
        options.Validate();
        using var meter = new UsageMeter(options);
        var current = new FeatureRun(feature, meter);
        try
        {
            return await run(current).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not PowerSharpAiException && !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            AiFailureCause cause = ReferenceEquals(exception, meter.FailedCall) ? AiFailureCause.Client : AiFailureCause.Feature;
            throw new PowerSharpAiException(feature, cause, meter.Summary, current.PartialResult, innerException: exception);
        }
    }

    /// <summary>Gets the value of an answer.</summary>
    /// <param name="answer">The answer, as <see cref="RepairLoop"/> ends with it.</param>
    /// <returns>The value.</returns>
    /// <exception cref="PowerSharpAiException">There is none: no answer fitted the schema, or the budget is used up.</exception>
    internal JsonElement Require(StructuredAnswer answer)
    {
        if (answer.Value is { } value)
        {
            return value;
        }

        UsageSummary usage = Meter.Summary;
        throw new PowerSharpAiException(_feature, usage.ExceededLimit is null ? AiFailureCause.InvalidAnswer : AiFailureCause.Budget, usage, PartialResult, answer.Errors);
    }
}
