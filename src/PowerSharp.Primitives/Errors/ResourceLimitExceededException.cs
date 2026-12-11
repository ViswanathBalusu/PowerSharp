// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a configured resource limit was exceeded and the limit's action is to fail the operation
/// (FR-DIA-111). It carries the identifier of the limit, the configured value and the observed value.
/// </summary>
/// <remarks>
/// <para>
/// The code is PS0512 (<see cref="DiagnosticDescriptors.TimeLimitExceeded"/>) for the time limit <see cref="LimitIds.MaxDuration"/> and
/// PS0511 (<see cref="DiagnosticDescriptors.LimitExceeded"/>) for every other limit. The message is the message of that code's diagnostic,
/// so the exception and the diagnostic that is delivered before it is thrown (FR-DIA-112, <see cref="DiagnosticsReporter.ThrowLimitExceeded"/>)
/// say the same thing (FR-DIA-114).
/// </para>
/// <para>
/// <see cref="ConfiguredValue"/> and <see cref="ObservedValue"/> are in the unit of the limit: bytes, items, pixels, levels of nesting, or
/// milliseconds for <see cref="LimitIds.MaxDuration"/>.
/// </para>
/// </remarks>
public sealed class ResourceLimitExceededException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="limitId">The limit that was exceeded, for example <see cref="LimitIds.MaxImagePixels"/>.</param>
    /// <param name="configuredValue">The configured limit, in the unit of the limit (bytes, items, pixels, milliseconds).</param>
    /// <param name="observedValue">The value that was observed and exceeded the limit, in the same unit.</param>
    /// <param name="location">Where the limit was exceeded, or <see langword="null"/> when it is not tied to a place.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="limitId"/> is <c>default(LimitId)</c> or its name is empty or white space.</exception>
    public ResourceLimitExceededException(
        LimitId limitId,
        long configuredValue,
        long observedValue,
        DiagnosticLocation? location = null,
        Exception? innerException = null)
        : base(DescriptorOf(limitId).Code, BuildMessage(limitId, configuredValue, observedValue), location, innerException)
    {
        LimitId = limitId;
        ConfiguredValue = configuredValue;
        ObservedValue = observedValue;
    }

    /// <summary>Gets the identifier of the limit that was exceeded.</summary>
    public LimitId LimitId { get; }

    /// <summary>Gets the configured limit, in the unit of the limit.</summary>
    public long ConfiguredValue { get; }

    /// <summary>Gets the observed value that exceeded the limit, in the unit of the limit.</summary>
    public long ObservedValue { get; }

    /// <summary>PS0512 for the time limit <c>MaxDuration</c> and PS0511 for every other limit (FR-DIA-111).</summary>
    /// <param name="limitId">The limit.</param>
    /// <returns>The descriptor of the code.</returns>
    /// <exception cref="ArgumentException"><paramref name="limitId"/> has no name.</exception>
    internal static DiagnosticDescriptor DescriptorOf(LimitId limitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(limitId.Name, nameof(limitId));
        return limitId == LimitIds.MaxDuration ? DiagnosticDescriptors.TimeLimitExceeded : DiagnosticDescriptors.LimitExceeded;
    }

    /// <summary>The template arguments of the diagnostic that matches a limit failure (the placeholders of PS0511 or PS0512).</summary>
    /// <param name="limitId">The limit.</param>
    /// <param name="configuredValue">The configured value.</param>
    /// <param name="observedValue">The observed value.</param>
    /// <returns>The arguments, by placeholder name.</returns>
    internal static KeyValuePair<string, string>[] ArgumentsOf(LimitId limitId, long configuredValue, long observedValue)
    {
        if (limitId == LimitIds.MaxDuration)
        {
            return [new KeyValuePair<string, string>("maxDuration", MessageText.Invariant(DurationOf(configuredValue)))];
        }

        return
        [
            new KeyValuePair<string, string>("limit", limitId.Name),
            new KeyValuePair<string, string>("configured", MessageText.Invariant(configuredValue)),
            new KeyValuePair<string, string>("observed", MessageText.Invariant(observedValue)),
        ];
    }

    private static string BuildMessage(LimitId limitId, long configuredValue, long observedValue)
    {
        DiagnosticDescriptor descriptor = DescriptorOf(limitId);
        return descriptor.MessageTemplate.Format(ArgumentsOf(limitId, configuredValue, observedValue));
    }

    /// <summary>The configured <c>MaxDuration</c> in milliseconds as a duration, held inside the range of <see cref="TimeSpan"/>.</summary>
    private static TimeSpan DurationOf(long milliseconds)
    {
        if (milliseconds <= 0)
        {
            return TimeSpan.Zero;
        }

        return milliseconds >= (long)TimeSpan.MaxValue.TotalMilliseconds ? TimeSpan.MaxValue : TimeSpan.FromMilliseconds(milliseconds);
    }
}
