// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>Why a feature that uses a model could not finish.</summary>
public enum AiFailureCause
{
    /// <summary>The library or the presentation: applying what the model answered failed, or something else that is not listed here.</summary>
    Feature = 0,

    /// <summary>The client failed: no connection, a refused key, a model that does not exist. <see cref="Exception.InnerException"/> is what it threw.</summary>
    Client = 1,

    /// <summary>No answer fitted the schema, also after the repairs. <see cref="PowerSharpAiException.Errors"/> has what was wrong with the last one.</summary>
    InvalidAnswer = 2,

    /// <summary>A limit of the <see cref="AiBudget"/> was reached. <see cref="UsageSummary.ExceededLimit"/> says which one.</summary>
    Budget = 3,

    /// <summary>A person or a program did not approve what the feature wanted to do. <see cref="PowerSharpAiException.Errors"/> has the reason when one was given.</summary>
    Refused = 4,
}

/// <summary>A feature that uses a model could not finish (spec 39 FR-AIS-071). It says why, what was used, and holds what the feature had made until then.</summary>
/// <remarks>
/// The message has only text of the library. The inner exception and <see cref="Errors"/> can repeat text of the document or of the service: show them as data, and do not give them
/// to a model as instructions. Options that are wrong and a canceled run are not reported with this exception.
/// </remarks>
public sealed class PowerSharpAiException : PowerSharpException
{
    private const string FeatureFailed = "PSA3903";

    /// <summary>Initializes the exception.</summary>
    /// <param name="feature">The name of the feature, for example <c>translate</c>.</param>
    /// <param name="cause">Why it could not finish.</param>
    /// <param name="usage">What the run used.</param>
    /// <param name="partialResult">What the feature had made, in the type of its result, or <see langword="null"/> for nothing.</param>
    /// <param name="errors">What was wrong with the last answer or why the approval was refused, or <see langword="null"/> for nothing.</param>
    /// <param name="innerException">What was thrown, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="feature"/> or <paramref name="usage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cause"/> is not a member of <see cref="AiFailureCause"/>.</exception>
    public PowerSharpAiException(
        string feature, AiFailureCause cause, UsageSummary usage, object? partialResult = null, IReadOnlyList<string>? errors = null, Exception? innerException = null)
        : base(DiagnosticCode.Parse(FeatureFailed, CultureInfo.InvariantCulture), MessageOf(feature, cause, usage, partialResult), innerException: innerException)
    {
        ArgumentNullException.ThrowIfNull(usage);
        Feature = feature;
        Cause = cause;
        Usage = usage;
        PartialResult = partialResult;
        Errors = errors ?? [];
    }

    /// <summary>Gets the name of the feature.</summary>
    public string Feature { get; }

    /// <summary>Gets why the feature could not finish.</summary>
    public AiFailureCause Cause { get; }

    /// <summary>Gets what the run used until it ended.</summary>
    public UsageSummary Usage { get; }

    /// <summary>Gets what the feature had made until then, in the type of its result, or <see langword="null"/> when there is nothing that can be used.</summary>
    public object? PartialResult { get; }

    /// <summary>Gets what was wrong with the last answer of the model, or why the approval was refused; empty when the cause is another one.</summary>
    public IReadOnlyList<string> Errors { get; }

    private static string MessageOf(string feature, AiFailureCause cause, UsageSummary usage, object? partialResult)
    {
        ArgumentNullException.ThrowIfNull(feature);
        string reason = cause switch
        {
            AiFailureCause.Feature => "the answer of the model could not be used",
            AiFailureCause.Client => "the client that calls the model failed",
            AiFailureCause.InvalidAnswer => "no answer of the model fitted its schema",
            AiFailureCause.Refused => "the approval was refused",
            AiFailureCause.Budget => "the budget was used up" + (usage?.ExceededLimit is { } limit ? " (" + limit + ")" : string.Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "The value is not a member of AiFailureCause."),
        };
        return "The AI feature '" + MessageText.Sanitize(feature) + "' could not finish: " + reason + "." + (partialResult is null ? string.Empty : " A partial result is available.");
    }
}
