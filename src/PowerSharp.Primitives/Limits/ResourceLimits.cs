// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The named, configurable limits that bound what one operation may read, build, render or take from the outside (spec 05
/// section 3.3 and section 8.1, FR-DIA-130): sizes, counts, depths, pixels, pooled memory and time. Hostile or broken files
/// must not be able to exhaust memory, CPU or disk, and every parser checks the limits that concern it.
/// </summary>
/// <remarks>
/// <para>
/// There is one <see langword="init"/> property per limit; the properties, their documentation, <see cref="Get"/> and the
/// per-limit part of <see cref="Validate"/> are generated from the catalog <c>eng/limits/limits.json</c> by
/// <c>tools/CodeGen/Limits.cs</c>, so that the documented and the implemented values cannot diverge (FR-DIA-137, SR-DIA-007).
/// The record is immutable: callers customize a copy with a <see langword="with"/> expression (FR-DIA-134), and
/// <see cref="Validate"/> checks the result.
/// </para>
/// <para>
/// A new instance carries the values of the <see cref="Server"/> preset (FR-DIA-131), so <c>new ResourceLimits()</c> equals
/// <see cref="Server"/>; <see cref="Untrusted"/> and <see cref="TrustedDesktop"/> are the other named presets, generated from the
/// same catalog. The limit <see cref="MaxPerSlideOutputs"/> has no
/// value of its own unless it is set: it equals <see cref="MaxSlides"/>, also in a copy with another <see cref="MaxSlides"/>.
/// </para>
/// </remarks>
public sealed partial record ResourceLimits
{
    private ActionOverrideDictionary? _actionOverrides;

    /// <summary>
    /// Gets the actions that replace the default action of single limits, by limit (FR-DIA-135). Only a limit for which the catalog of
    /// spec 05 section 8.1 lists both actions can be switched between <see cref="LimitAction.Fail"/> and
    /// <see cref="LimitAction.Clamp"/>; an entry with an action that the limit does not allow, with a name that is not a limit or
    /// with an undefined action is rejected when it is set. The value is a copy that no caller can change; the default is empty.
    /// <see cref="GetAction"/> gives the action that applies to a limit.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A key is not the identifier of a limit, or an action is not allowed for its limit; <see cref="ArgumentException.ParamName"/> is
    /// <c>ActionOverrides</c>.
    /// </exception>
    public IReadOnlyDictionary<LimitId, LimitAction> ActionOverrides
    {
        get => (IReadOnlyDictionary<LimitId, LimitAction>?)_actionOverrides ?? ActionOverrideDictionary.Empty;
        init => _actionOverrides = ActionOverrideDictionary.Create(value, nameof(ActionOverrides));
    }

    /// <summary>Checks the limits.</summary>
    /// <remarks>
    /// Every limit must be positive, <see cref="MaxCompressionRatio"/> must be at least 1, <see cref="MaxEntryUncompressedBytes"/> must
    /// not exceed <see cref="MaxTotalUncompressedBytes"/>, and <see cref="MaxXmlPartBytes"/> must not exceed
    /// <see cref="MaxEntryUncompressedBytes"/> (FR-DIA-133). An unset <see cref="MaxDuration"/> is valid.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A limit is invalid; <see cref="ArgumentException.ParamName"/> is its name. When a limit exceeds the limit it is bounded by,
    /// the name is that of the limit that is too large.
    /// </exception>
    public void Validate()
    {
        ValidateEachLimit();

        if (MaxCompressionRatio < 1d)
        {
            ThrowInvalid(nameof(MaxCompressionRatio), FormattableString.Invariant($"The value must be at least 1, but is {MaxCompressionRatio}."));
        }

        RequireNotAbove(MaxEntryUncompressedBytes, nameof(MaxEntryUncompressedBytes), MaxTotalUncompressedBytes, nameof(MaxTotalUncompressedBytes));
        RequireNotAbove(MaxXmlPartBytes, nameof(MaxXmlPartBytes), MaxEntryUncompressedBytes, nameof(MaxEntryUncompressedBytes));
    }

    private static void RequireNotAbove(long value, string name, long bound, string boundName)
    {
        if (value > bound)
        {
            ThrowInvalid(name, FormattableString.Invariant($"The value {value} must not exceed {boundName}, which is {bound}."));
        }
    }

    private static void RequirePositive(long value, string name)
    {
        if (value <= 0)
        {
            ThrowInvalid(name, FormattableString.Invariant($"The value must be greater than zero, but is {value}."));
        }
    }

    private static void RequirePositive(double value, string name)
    {
        if (!(value > 0d) || double.IsInfinity(value))
        {
            ThrowInvalid(name, FormattableString.Invariant($"The value must be a finite number greater than zero, but is {value}."));
        }
    }

    private static void RequirePositive(TimeSpan? value, string name)
    {
        if (value is { } duration && duration <= TimeSpan.Zero)
        {
            ThrowInvalid(name, string.Create(CultureInfo.InvariantCulture, $"The value must be greater than zero or null (no limit), but is {duration}."));
        }
    }

    /// <summary>Converts a ratio to the whole number of <see cref="Get"/>: rounded down, saturating.</summary>
    private static long ToLong(double value)
    {
        double floor = Math.Floor(value);
        if (double.IsNaN(floor))
        {
            return 0;
        }

        return floor >= long.MaxValue ? long.MaxValue : floor <= long.MinValue ? long.MinValue : (long)floor;
    }

    /// <summary>Converts a duration to the milliseconds of <see cref="Get"/>: rounded up, and <see cref="long.MaxValue"/> when unset.</summary>
    private static long ToMilliseconds(TimeSpan? value)
    {
        if (value is not { } duration)
        {
            return long.MaxValue;
        }

        long ticks = duration.Ticks;
        long milliseconds = ticks / TimeSpan.TicksPerMillisecond;
        return ticks % TimeSpan.TicksPerMillisecond > 0 ? milliseconds + 1 : milliseconds;
    }

    [DoesNotReturn]
    private static void ThrowInvalid(string name, string message)
    {
        throw new ArgumentException(message, name);
    }
}
