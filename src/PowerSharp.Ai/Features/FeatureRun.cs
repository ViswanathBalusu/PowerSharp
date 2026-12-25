// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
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

    /// <summary>Gets the name of the feature.</summary>
    internal string Feature => _feature;

    /// <summary>Gets what counts the calls of the run.</summary>
    internal UsageMeter Meter { get; }

    /// <summary>Gets or sets what the feature has made so far, in the type of its result. A feature sets it as soon as a caller could use it.</summary>
    internal object? PartialResult { get; set; }

    /// <summary>Gets or sets what makes the partial result when the run fails, for a feature that would do needless work if it made one after each call. It gives <see langword="null"/> for none.</summary>
    internal Func<object?>? MakePartialResult { get; set; }

    /// <summary>Gets or sets what the run has made for its result, such as a copy of the presentation. It is disposed when the run ends without a result and without a partial one.</summary>
    internal IDisposable? Owned { get; set; }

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
        using Activity? activity = AiTelemetry.StartFeature(feature);
        using var meter = new UsageMeter(options);
        var current = new FeatureRun(feature, meter);
        bool isHandedOver = false;
        try
        {
            T result = await run(current).ConfigureAwait(false);
            isHandedOver = true;
            return result;
        }
        catch (PowerSharpAiException exception)
        {
            _ = AiTelemetry.Fail(activity, exception);
            isHandedOver = exception.PartialResult is not null;
            throw;
        }
        catch (Exception exception) when (exception is not PowerSharpAiException && !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            AiFailureCause cause = ReferenceEquals(exception, meter.FailedCall) ? AiFailureCause.Client : AiFailureCause.Feature;
            _ = AiTelemetry.Fail(activity, exception);
            object? partial = current.TakePartialResult();
            isHandedOver = partial is not null;
            throw new PowerSharpAiException(feature, cause, meter.Summary, partial, innerException: exception);
        }
        finally
        {
            if (!isHandedOver)
            {
                current.Owned?.Dispose();
            }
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
        throw new PowerSharpAiException(_feature, usage.ExceededLimit is null ? AiFailureCause.InvalidAnswer : AiFailureCause.Budget, usage, TakePartialResult(), answer.Errors);
    }

    /// <summary>Makes the exception of a run that nobody approved. The feature has changed nothing then.</summary>
    /// <param name="reason">The reason, or <see langword="null"/>.</param>
    internal PowerSharpAiException Refused(string? reason)
    {
        return new PowerSharpAiException(_feature, AiFailureCause.Refused, Meter.Summary, errors: string.IsNullOrWhiteSpace(reason) ? [] : [reason]);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The run has failed already, and its cause must not be hidden by a partial result that cannot be made.")]
    private object? TakePartialResult()
    {
        if (MakePartialResult is not { } make)
        {
            return PartialResult;
        }

        MakePartialResult = null;
        try
        {
            return PartialResult = make();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
