// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives;

/// <summary>
/// The base of the top-level options records that start an operation (<c>LoadOptions</c>, <c>SaveOptions</c>,
/// <c>CreateOptions</c> and the export and import options of the other packages). It fixes the conventions of
/// spec 01 section 7 in one place.
/// </summary>
/// <remarks>
/// <para>The conventions every options type follows:</para>
/// <list type="bullet">
/// <item><description>The type is a <see langword="sealed"/> record with <see langword="init"/> properties, so options are immutable and are changed with <c>with</c> expressions.</description></item>
/// <item><description>Shared settings are composed as members (<c>Diagnostics</c>, <c>Fonts</c>, <c>Blobs</c>, <c>TimeProvider</c>), not inherited from an unrelated base. This base only carries the validation contract.</description></item>
/// <item><description><see cref="Validate"/> throws <see cref="ArgumentException"/> whose <see cref="ArgumentException.ParamName"/> is the name of the invalid property, and validates the composed options too.</description></item>
/// <item><description>The <see cref="System.Threading.CancellationToken"/> is a method parameter, never an option. Time comes from the <see cref="TimeProvider"/> member (default <see cref="TimeProvider.System"/>), never from the clock directly.</description></item>
/// </list>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR001",
    Justification = "Closed abstract base of the sealed options records of spec 01 section 7, not a model hierarchy. Raised by T01.03.03 for the owner of T01.08.01 to confirm or replace (no [ModelHierarchy] attribute exists yet).")]
public abstract record OptionsBase
{
    /// <summary>Initializes a new instance. Only the sealed options records of PowerSharp derive from this type.</summary>
    protected OptionsBase()
    {
    }

    /// <summary>Checks the options and the options composed into them.</summary>
    /// <exception cref="ArgumentException">
    /// A property has an invalid value. <see cref="ArgumentException.ParamName"/> is the name of the property.
    /// </exception>
    public abstract void Validate();

    /// <summary>Throws the <see cref="ArgumentException"/> that <see cref="Validate"/> reports for an invalid property.</summary>
    /// <param name="propertyName">The name of the invalid property.</param>
    /// <param name="message">What is wrong with the value and what is allowed.</param>
    /// <exception cref="ArgumentException">Always.</exception>
    [DoesNotReturn]
    protected static void ThrowInvalid(string propertyName, string message)
    {
        throw new ArgumentException(message, propertyName);
    }

    /// <summary>Throws the <see cref="ArgumentException"/> of <see cref="Validate"/> when a property that must not be null is null.</summary>
    /// <param name="value">The property value.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see langword="null"/>.</exception>
    protected static void RequireNotNull([NotNull] object? value, string propertyName)
    {
        if (value is null)
        {
            ThrowInvalid(propertyName, "The value must not be null.");
        }
    }

    /// <summary>Throws the <see cref="ArgumentException"/> of <see cref="Validate"/> when an integer property is below its minimum.</summary>
    /// <param name="value">The property value.</param>
    /// <param name="minimum">The smallest allowed value.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is less than <paramref name="minimum"/>.</exception>
    protected static void RequireAtLeast(long value, long minimum, string propertyName)
    {
        if (value < minimum)
        {
            ThrowInvalid(propertyName, FormattableString.Invariant($"The value must be at least {minimum}, but is {value}."));
        }
    }
}
