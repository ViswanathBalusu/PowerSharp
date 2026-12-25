// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>The limits of the timing tree of one page (FR-ANI-800). The number of nodes is <c>MaxTimingNodes</c> of the operation; the others are fixed.</summary>
internal sealed record TimingLimits
{
    public const int DefaultMaxDepth = 64;
    public const int DefaultMaxKeyframes = 1_000;
    public const int DefaultMaxFormulaLength = 4_096;
    public const int DefaultMaxBuildEntries = 2_000;

    /// <summary>Gets the most time nodes.</summary>
    public long MaxNodes { get; init; } = 100_000;

    /// <summary>Gets the deepest nesting of time nodes.</summary>
    public int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>Gets the most keyframes of a behavior.</summary>
    public int MaxKeyframes { get; init; } = DefaultMaxKeyframes;

    /// <summary>Gets the most points of a motion path.</summary>
    public int MaxPathPoints { get; init; } = MotionPath.DefaultMaxPoints;

    /// <summary>Gets the most characters of a formula.</summary>
    public int MaxFormulaLength { get; init; } = DefaultMaxFormulaLength;

    /// <summary>Gets the most entries of the build list.</summary>
    public int MaxBuildEntries { get; init; } = DefaultMaxBuildEntries;

    /// <summary>Takes the limit that spec 05 has from the limits of an operation.</summary>
    /// <param name="limits">The limits of the operation.</param>
    /// <returns>The limits.</returns>
    public static TimingLimits From(ResourceLimits limits)
    {
        return new TimingLimits { MaxNodes = limits.MaxTimingNodes };
    }
}

/// <summary>What the readers of the timing tree share: where relationships and colors lead, the reports, and the values of attributes.</summary>
internal sealed class TimingReadContext
{
    /// <summary>Gets the context that reads elements a second time: what the first read resolved is noted on them, and nothing is reported again.</summary>
    public static TimingReadContext Again { get; } = new();

    /// <summary>Gets what gives the audio that a relationship leads to.</summary>
    public Func<string, BlobId?>? FindSound { get; init; }

    /// <summary>Gets what reads a color element.</summary>
    public Func<XElement, ColorSpec?>? ReadColor { get; init; }

    /// <summary>Gets what tells whether the page has a shape.</summary>
    public Func<uint, bool>? HasShape { get; init; }

    /// <summary>Gets what tells whether a shape of the page is a sound or a video.</summary>
    public Func<uint, bool>? IsMediaFrame { get; init; }

    /// <summary>Gets what reports a finding.</summary>
    public Action<DiagnosticDescriptor, string>? Report { get; init; }

    /// <summary>Gets the limits.</summary>
    public TimingLimits Limits { get; init; } = new();

    /// <summary>Gets the text of an attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/> when the element does not declare it.</returns>
    public static string? Text(TimingElement element, XName name)
    {
        return element.Attribute(name);
    }

    /// <summary>Reports an attribute whose value is not valid (PS2003). The element keeps it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The name of the attribute.</param>
    public void Invalid(TimingElement element, XName name)
    {
        Report?.Invoke(DiagnosticDescriptors.InvalidAttributeValue, element.Name.LocalName + "@" + name.LocalName);
    }

    /// <summary>Gets a token, which is not empty.</summary>
    public string? Token(TimingElement element, XName name)
    {
        if (Text(element, name)?.Trim() is not { } token)
        {
            return null;
        }

        if (token.Length == 0)
        {
            Invalid(element, name);
            return null;
        }

        return token;
    }

    /// <summary>Gets a member of an enumeration whose tokens are listed in the order of its members.</summary>
    public TEnum? Enum<TEnum>(TimingElement element, XName name, string[] tokens)
        where TEnum : struct, Enum
    {
        if (Token(element, name) is not { } token)
        {
            return null;
        }

        int index = Array.IndexOf(tokens, token);
        if (index < 0)
        {
            Invalid(element, name);
            return null;
        }

        return Unsafe.As<int, TEnum>(ref index);
    }

    public bool? Boolean(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out bool value) => TransitionElements.TryParseBoolean(text, out value));
    }

    public int? Integer(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value));
    }

    public uint? Unsigned(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out uint value) => uint.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value));
    }

    public float? Single(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value));
    }

    public TimeValue? Time(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out TimeValue value) => TimeValue.TryParse(text, CultureInfo.InvariantCulture, out value));
    }

    public RepeatCount? Repeat(TimingElement element, XName name)
    {
        return Parse(element, name, static (ReadOnlySpan<char> text, out RepeatCount value) => RepeatCount.TryParse(text, CultureInfo.InvariantCulture, out value));
    }

    public KeyTime? Key(TimingElement element, XName name)
    {
        return Parse<KeyTime>(element, name, TryParseKeyTime);
    }

    private static bool TryParseKeyTime(ReadOnlySpan<char> text, out KeyTime value)
    {
        if (text is not [.., '%'])
        {
            return KeyTime.TryParse(text, CultureInfo.InvariantCulture, out value);
        }

        bool isValid = TryParsePercentage(text, out Ratio ratio) && ratio.Units is >= 0 and <= Ratio.UnitsPerWhole;
        value = isValid ? KeyTime.FromRatio(ratio) : default;
        return isValid;
    }

    public Angle? Angle(TimingElement element, XName name)
    {
        return Integer(element, name) is { } units ? new Angle(units) : null;
    }

    /// <summary>Gets a percentage, in the integer form of the Transitional class or in the form with a sign of the Strict class (SR-ANI-014).</summary>
    public Ratio? Percentage(TimingElement element, XName name)
    {
        return Parse<Ratio>(element, name, TryParsePercentage);
    }

    private static bool TryParsePercentage(ReadOnlySpan<char> text, out Ratio value)
    {
        value = default;
        if (text is not [.., '%'])
        {
            bool isInteger = int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int units);
            value = new Ratio(units);
            return isInteger;
        }

        if (!decimal.TryParse(text[..^1], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal percent) || Math.Abs(percent) > int.MaxValue / 1000)
        {
            return false;
        }

        value = new Ratio((int)Math.Round(percent * 1000m, MidpointRounding.AwayFromZero));
        return true;
    }

    private T? Parse<T>(TimingElement element, XName name, TryParse<T> parse)
        where T : struct
    {
        if (!element.TryGetAttribute(name, out ReadOnlySpan<char> text))
        {
            return null;
        }

        if (parse(text.Trim(), out T value))
        {
            return value;
        }

        Invalid(element, name);
        return null;
    }

    private delegate bool TryParse<T>(ReadOnlySpan<char> text, out T value);
}
