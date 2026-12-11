// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a configured resource limit was exceeded and the limit's action is to fail the
/// operation. It carries the name of the limit, the configured value and the observed value.
/// </summary>
public sealed class ResourceLimitExceededException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="limitName">The stable name of the limit that was exceeded (for example <c>MaxImagePixels</c>).</param>
    /// <param name="configuredValue">The configured limit, in the unit of the limit (bytes, items, pixels, milliseconds).</param>
    /// <param name="observedValue">The value that was observed and exceeded the limit, in the same unit.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="limitName"/> is <see langword="null"/>, empty or white space.</exception>
    public ResourceLimitExceededException(string limitName, long configuredValue, long observedValue, Exception? innerException = null)
        : base(CodeOf(limitName), BuildMessage(limitName, configuredValue, observedValue), null, innerException)
    {
        LimitName = limitName;
        ConfiguredValue = configuredValue;
        ObservedValue = observedValue;
    }

    /// <summary>Gets the stable name of the limit that was exceeded.</summary>
    public string LimitName { get; }

    /// <summary>Gets the configured limit.</summary>
    public long ConfiguredValue { get; }

    /// <summary>Gets the observed value that exceeded the limit.</summary>
    public long ObservedValue { get; }

    /// <summary>PS0512 for the time limit <c>MaxDuration</c> and PS0511 for every other limit (FR-DIA-111).</summary>
    private static DiagnosticCode CodeOf(string limitName)
    {
        return string.Equals(limitName, "MaxDuration", StringComparison.Ordinal)
            ? DiagnosticDescriptors.TimeLimitExceeded.Code
            : DiagnosticDescriptors.LimitExceeded.Code;
    }

    private static string BuildMessage(string limitName, long configuredValue, long observedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(limitName);
        return string.Create(CultureInfo.InvariantCulture, $"The limit '{limitName}' was exceeded: observed {observedValue}, configured {configuredValue}.");
    }
}
