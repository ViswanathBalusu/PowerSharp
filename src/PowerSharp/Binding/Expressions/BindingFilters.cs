// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Binding.Expressions;

/// <summary>
/// The formatting filters of the binding language (FR-ENH-046, T40.06.03): <c>number(format)</c>,
/// <c>percent(decimals)</c>, <c>currency(code)</c>, <c>date(format)</c>, <c>upper</c>, <c>lower</c> and
/// <c>truncate(n)</c>. See docs/binding/filters.md for the exact behaviour.
/// </summary>
/// <remarks>
/// <para>Filters are deterministic. They never read the current culture, the clock or the time zone: every piece of
/// culture data comes from the <see cref="CultureInfo"/> that the caller passes (<c>BindOptions.Culture</c>, the
/// invariant culture by default), and numbers without a format are written with the invariant digits of
/// <see cref="InvariantFormat"/> and only the separators of the given culture.</para>
/// <para>A filter that cannot run throws a <see cref="BindingFilterException"/> with the position of the offending
/// token. A path without a value is not an error: <see cref="Apply"/> returns <see langword="null"/> and the binder
/// decides (FR-ENH-050).</para>
/// </remarks>
internal static class BindingFilters
{
    /// <summary>The longest format string a filter accepts, in UTF-16 code units.</summary>
    internal const int MaxFormatLength = 64;

    /// <summary>The largest number of decimals <c>percent</c> accepts.</summary>
    internal const int MaxPercentDecimals = 20;

    private const int MaxStandardPrecisionDigits = 2;

    /// <summary>The ISO 8601 forms the <c>date</c> filter reads (extended format; <c>K</c> is an optional <c>Z</c> or <c>+hh:mm</c>).</summary>
    private static readonly string[] s_isoDateFormats =
    [
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
    ];

    private static readonly string[] s_names = ["number", "percent", "currency", "date", "upper", "lower", "truncate"];

    /// <summary>Gets the names of the filters, in the order the documentation lists them.</summary>
    public static IReadOnlyList<string> Names => s_names;

    /// <summary>Tells whether a filter name exists. Names are case sensitive.</summary>
    /// <param name="name">The filter name.</param>
    /// <returns><see langword="true"/> for one of <see cref="Names"/>.</returns>
    public static bool IsKnown(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Array.IndexOf(s_names, name) >= 0;
    }

    /// <summary>Checks the names and arguments of filters without running them.</summary>
    /// <param name="filters">The filters of a value tag.</param>
    /// <exception cref="BindingFilterException">A filter is unknown, or an argument has the wrong count, type or range.</exception>
    public static void Validate(IReadOnlyList<BindingFilterCall> filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        foreach (BindingFilterCall call in filters)
        {
            Validate(call);
        }
    }

    /// <summary>Checks the name and arguments of one filter without running it.</summary>
    /// <param name="call">The filter.</param>
    /// <exception cref="BindingFilterException">The filter is unknown, or an argument has the wrong count, type or range.</exception>
    public static void Validate(BindingFilterCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        switch (call.Name)
        {
            case "number":
                ExpectCount(call, 0, 1);
                if (call.Arguments.Count == 1)
                {
                    ExpectNumberFormat(call, call.Arguments[0]);
                }

                break;
            case "percent":
                ExpectCount(call, 0, 1);
                if (call.Arguments.Count == 1)
                {
                    ExpectInteger(call, call.Arguments[0], 0, MaxPercentDecimals, "the number of decimals");
                }

                break;
            case "currency":
                ExpectCount(call, 1, 1);
                ExpectCurrencyCode(call, call.Arguments[0]);
                break;
            case "date":
                ExpectCount(call, 0, 1);
                if (call.Arguments.Count == 1)
                {
                    ExpectFormatString(call, call.Arguments[0]);
                }

                break;
            case "upper":
            case "lower":
                ExpectCount(call, 0, 0);
                break;
            case "truncate":
                ExpectCount(call, 1, 1);
                ExpectInteger(call, call.Arguments[0], 0, int.MaxValue, "the length");
                break;
            default:
                throw new BindingFilterException(
                    call.Offset,
                    call.Name,
                    "unknown filter; the filters are " + string.Join(", ", s_names));
        }
    }

    /// <summary>Evaluates a value tag: resolves its path and applies its filters.</summary>
    /// <param name="node">The value tag.</param>
    /// <param name="scope">The scope the tag occurs in.</param>
    /// <param name="culture">The culture of the formatting (<c>BindOptions.Culture</c>; <see cref="CultureInfo.InvariantCulture"/> by default).</param>
    /// <returns>The text to insert, or <see langword="null"/> when the path has no value.</returns>
    /// <exception cref="BindingFilterException">A filter is unknown or misused, or the value is not suitable.</exception>
    public static string? Evaluate(BindingValueNode node, BindingScope scope, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(scope);
        return Apply(PathResolver.Resolve(node.Path, scope), node.Filters, culture, node.Path.Offset);
    }

    /// <summary>Applies filters, left to right, to a resolved value and returns the text.</summary>
    /// <param name="value">The resolved value of the path.</param>
    /// <param name="filters">The filters in application order; none renders the value as plain text.</param>
    /// <param name="culture">The culture of the formatting.</param>
    /// <param name="valueOffset">The source offset of the path, reported when the value is an array or object.</param>
    /// <returns>
    /// The text, or <see langword="null"/> when <paramref name="value"/> is unresolved. JSON <c>null</c> gives the empty
    /// string through every filter.
    /// </returns>
    /// <exception cref="BindingFilterException">A filter is unknown or misused, or the value is not suitable.</exception>
    public static string? Apply(BindingValue value, IReadOnlyList<BindingFilterCall> filters, CultureInfo culture, int valueOffset = 0)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(culture);

        // Arguments are checked even when the path has no value, so a bad template fails the same way for every data set.
        Validate(filters);
        if (!value.IsResolved)
        {
            return null;
        }

        var current = Scalar.From(value, valueOffset);
        foreach (BindingFilterCall call in filters)
        {
            if (current.Kind == ScalarKind.Null)
            {
                // Missing data stays blank through the chain.
                continue;
            }

            current = Scalar.FromText(Run(call, current, culture));
        }

        return current.ToPlainText();
    }

    private static string Run(BindingFilterCall call, Scalar input, CultureInfo culture)
    {
        switch (call.Name)
        {
            case "number":
                return FormatNumber(call, input, call.Arguments.Count == 1 ? call.Arguments[0] : null, culture);
            case "percent":
                return FormatPercent(call, input, call.Arguments.Count == 1 ? (int)call.Arguments[0].Number : 0, culture);
            case "currency":
                return FormatCurrency(call, input, call.Arguments[0].Text!, culture);
            case "date":
                return FormatDate(call, input, call.Arguments.Count == 1 ? call.Arguments[0] : null, culture);
            case "upper":
                return culture.TextInfo.ToUpper(input.ToPlainText());
            case "lower":
                return culture.TextInfo.ToLower(input.ToPlainText());
            default:
                return Truncate(input.ToPlainText(), (int)call.Arguments[0].Number);
        }
    }

    // ---- number, percent, currency ----

#pragma warning disable PSR006 // FR-ENH-046: the culture is the one the caller passed (BindOptions.Culture), never the host culture.
    private static string FormatNumber(BindingFilterCall call, Scalar input, BindingArgument? format, CultureInfo culture)
    {
        Scalar number = input.AsNumber(call);
        if (format is null)
        {
            return WithSeparatorsOf(number.CanonicalNumberText(), culture.NumberFormat);
        }

        try
        {
            return number.IsDecimal
                ? number.DecimalValue.ToString(format.Text, culture)
                : number.DoubleValue.ToString(format.Text, culture);
        }
        catch (FormatException)
        {
            throw new BindingFilterException(format.Offset, call.Name, "the number format is not valid");
        }
    }

    private static string FormatPercent(BindingFilterCall call, Scalar input, int decimals, CultureInfo culture)
    {
        Scalar number = input.AsNumber(call);
        string format = "P" + decimals.ToString(CultureInfo.InvariantCulture);
        return number.IsDecimal
            ? number.DecimalValue.ToString(format, culture)
            : number.DoubleValue.ToString(format, culture);
    }

    private static string FormatCurrency(BindingFilterCall call, Scalar input, string codeText, CultureInfo culture)
    {
        Scalar number = input.AsNumber(call);
        string code = codeText.ToUpperInvariant();
        var info = (NumberFormatInfo)culture.NumberFormat.Clone();
        if (!IsCurrencyOfCulture(code, culture))
        {
            // A currency that is not the culture's own is written as its code, set off by a space.
            info.CurrencySymbol = code;
            info.CurrencyPositivePattern = SpacedPositivePattern(info.CurrencyPositivePattern);
            info.CurrencyNegativePattern = culture.Name.Length == 0 && info.CurrencyNegativePattern == 0
                ? 9
                : SpacedNegativePattern(info.CurrencyNegativePattern);
        }

        string format = "C" + MinorUnits(code).ToString(CultureInfo.InvariantCulture);
        return number.IsDecimal
            ? number.DecimalValue.ToString(format, info)
            : number.DoubleValue.ToString(format, info);
    }
#pragma warning restore PSR006

    /// <summary>Tells whether a currency code is the currency of the region of the culture, so the culture's own symbol and patterns apply.</summary>
    private static bool IsCurrencyOfCulture(string code, CultureInfo culture)
    {
        if (culture.IsNeutralCulture || culture.Name.Length == 0)
        {
            return false;
        }

        try
        {
            return string.Equals(new RegionInfo(culture.Name).ISOCurrencySymbol, code, StringComparison.Ordinal);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static int SpacedPositivePattern(int pattern)
    {
        // 0 "$n" and 1 "n$" become 2 "$ n" and 3 "n $"; the others already separate the symbol.
        return pattern switch
        {
            0 => 2,
            1 => 3,
            _ => pattern,
        };
    }

    private static int SpacedNegativePattern(int pattern)
    {
        // The patterns without a space between symbol and number become their spaced counterparts.
        return pattern switch
        {
            0 => 14,
            1 => 9,
            2 => 12,
            3 => 11,
            4 => 15,
            5 => 8,
            6 => 13,
            7 => 10,
            _ => pattern,
        };
    }

    /// <summary>The number of minor-unit digits of a currency by ISO 4217 (two unless listed).</summary>
    private static int MinorUnits(string code)
    {
        switch (code)
        {
            case "BIF":
            case "CLP":
            case "DJF":
            case "GNF":
            case "ISK":
            case "JPY":
            case "KMF":
            case "KRW":
            case "PYG":
            case "RWF":
            case "UGX":
            case "UYI":
            case "VND":
            case "VUV":
            case "XAF":
            case "XOF":
            case "XPF":
                return 0;
            case "BHD":
            case "IQD":
            case "JOD":
            case "KWD":
            case "LYD":
            case "OMR":
            case "TND":
                return 3;
            case "CLF":
            case "UYW":
                return 4;
            default:
                return 2;
        }
    }

    /// <summary>Replaces the point and minus sign of invariant number text with those of the culture.</summary>
    private static string WithSeparatorsOf(string canonical, NumberFormatInfo info)
    {
        var builder = new StringBuilder(canonical.Length + 2);
        foreach (char c in canonical)
        {
            switch (c)
            {
                case '.':
                    builder.Append(info.NumberDecimalSeparator);
                    break;
                case '-':
                    builder.Append(info.NegativeSign);
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    // ---- date ----

    private static string FormatDate(BindingFilterCall call, Scalar input, BindingArgument? format, CultureInfo culture)
    {
        if (input.Kind != ScalarKind.String
            || !DateTimeOffset.TryParseExact(input.Text!, s_isoDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date))
        {
            throw new BindingFilterException(call.Offset, call.Name, "the value is not an ISO 8601 date or date and time string");
        }

        if (format is null)
        {
            // The default is ISO 8601 in the Gregorian calendar, whatever the culture.
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        try
        {
            return date.ToString(format.Text, culture);
        }
        catch (FormatException)
        {
            throw new BindingFilterException(format.Offset, call.Name, "the date format is not valid");
        }
        catch (ArgumentOutOfRangeException)
        {
            // A culture whose calendar cannot represent the date (for example an Um Al-Qura calendar before 1900).
            throw new BindingFilterException(call.Offset, call.Name, "the date is outside the range of the calendar of the culture");
        }
    }

    // ---- truncate ----

    private static string Truncate(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // Count Unicode scalar values, so a surrogate pair is never cut in half.
        int count = 0;
        int index = 0;
        while (index < text.Length && count < length)
        {
            index += char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
            count++;
        }

        return text.Substring(0, index);
    }

    // ---- argument checks ----

    private static void ExpectCount(BindingFilterCall call, int minimum, int maximum)
    {
        if (call.Arguments.Count >= minimum && call.Arguments.Count <= maximum)
        {
            return;
        }

        string expected = minimum == maximum
            ? (minimum == 0 ? "no arguments" : "exactly " + Plural(minimum))
            : "at most " + Plural(maximum);
        throw new BindingFilterException(call.Offset, call.Name, "expected " + expected + " but found " + Plural(call.Arguments.Count));
    }

    private static string Plural(int count)
    {
        return count == 1 ? "1 argument" : count.ToString(CultureInfo.InvariantCulture) + " arguments";
    }

    private static void ExpectFormatString(BindingFilterCall call, BindingArgument argument)
    {
        if (argument.Kind != BindingArgumentKind.String)
        {
            throw new BindingFilterException(argument.Offset, call.Name, "the format must be a string");
        }

        if (argument.Text!.Length == 0 || argument.Text.Length > MaxFormatLength)
        {
            throw new BindingFilterException(
                argument.Offset,
                call.Name,
                "the format must have 1 to " + MaxFormatLength.ToString(CultureInfo.InvariantCulture) + " characters");
        }
    }

    private static void ExpectNumberFormat(BindingFilterCall call, BindingArgument argument)
    {
        ExpectFormatString(call, argument);

        // A standard format ("N2", "F10") has a precision of at most two digits: a huge precision would allocate without bound.
        string text = argument.Text!;
        if (text.Length > 1 && char.IsAsciiLetter(text[0]) && IsAllAsciiDigits(text, 1) && text.Length - 1 > MaxStandardPrecisionDigits)
        {
            throw new BindingFilterException(argument.Offset, call.Name, "the precision of a standard number format has at most 2 digits");
        }
    }

    private static bool IsAllAsciiDigits(string text, int start)
    {
        for (int i = start; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static void ExpectCurrencyCode(BindingFilterCall call, BindingArgument argument)
    {
        if (argument.Kind != BindingArgumentKind.String)
        {
            throw new BindingFilterException(argument.Offset, call.Name, "the currency code must be a string");
        }

        string text = argument.Text!;
        if (text.Length != 3 || !char.IsAsciiLetter(text[0]) || !char.IsAsciiLetter(text[1]) || !char.IsAsciiLetter(text[2]))
        {
            throw new BindingFilterException(argument.Offset, call.Name, "the currency code must be three ASCII letters (ISO 4217)");
        }
    }

    private static void ExpectInteger(BindingFilterCall call, BindingArgument argument, int minimum, int maximum, string what)
    {
        if (argument.Kind != BindingArgumentKind.Number)
        {
            throw new BindingFilterException(argument.Offset, call.Name, what + " must be a number");
        }

        decimal number = argument.Number;
        if (number != decimal.Truncate(number) || number < minimum || number > maximum)
        {
            throw new BindingFilterException(
                argument.Offset,
                call.Name,
                what + " must be a whole number from " + minimum.ToString(CultureInfo.InvariantCulture) + " to " + maximum.ToString(CultureInfo.InvariantCulture));
        }
    }

    // ---- values ----

    private enum ScalarKind
    {
        Null,
        Boolean,
        Number,
        String,
    }

    /// <summary>The value a filter sees: JSON null, a boolean, a number or a string. Arrays and objects are not scalars.</summary>
    private readonly struct Scalar
    {
        private readonly bool _boolean;

        private Scalar(ScalarKind kind, bool boolean, bool isDecimal, decimal decimalValue, double doubleValue, string? text)
        {
            Kind = kind;
            _boolean = boolean;
            IsDecimal = isDecimal;
            DecimalValue = decimalValue;
            DoubleValue = doubleValue;
            Text = text;
        }

        public ScalarKind Kind { get; }

        public bool IsDecimal { get; }

        public decimal DecimalValue { get; }

        public double DoubleValue { get; }

        public string? Text { get; }

        public static Scalar FromText(string text)
        {
            return new Scalar(ScalarKind.String, false, false, 0m, 0d, text);
        }

        public static Scalar From(BindingValue value, int offset)
        {
            switch (value.Kind)
            {
                case BindingValueKind.Index:
                    return FromDecimal(value.IndexValue);
                case BindingValueKind.Boolean:
                    return new Scalar(ScalarKind.Boolean, value.BooleanValue, false, 0m, 0d, null);
                case BindingValueKind.Json:
                    return FromElement(value.Element, offset);
                default:
                    return new Scalar(ScalarKind.Null, false, false, 0m, 0d, null);
            }
        }

        /// <summary>Gets the value as a number, reading a string in the invariant JSON number form.</summary>
        public Scalar AsNumber(BindingFilterCall call)
        {
            switch (Kind)
            {
                case ScalarKind.Number:
                    return this;
                case ScalarKind.String:
                    if (TryParseNumber(Text!, out Scalar parsed))
                    {
                        return parsed;
                    }

                    throw new BindingFilterException(call.Offset, call.Name, "the string value is not a number");
                default:
                    throw new BindingFilterException(call.Offset, call.Name, "the value is not a number");
            }
        }

        /// <summary>Renders the value as plain text: invariant, with no culture.</summary>
        public string ToPlainText()
        {
            switch (Kind)
            {
                case ScalarKind.Boolean:
                    return _boolean ? "true" : "false";
                case ScalarKind.Number:
                    return CanonicalNumberText();
                case ScalarKind.String:
                    return Text!;
                default:
                    return string.Empty;
            }
        }

        /// <summary>The shortest invariant digits of the number (<see cref="InvariantFormat"/>).</summary>
        public string CanonicalNumberText()
        {
            Span<char> buffer = stackalloc char[40];
            int written;
            if (IsDecimal)
            {
                _ = InvariantFormat.TryFormat(DecimalValue, buffer, out written);
            }
            else
            {
                _ = InvariantFormat.TryFormat(DoubleValue, DoubleField.XsdDouble, buffer, out written);
            }

            return new string(buffer.Slice(0, written));
        }

        private static Scalar FromDecimal(decimal value)
        {
            return new Scalar(ScalarKind.Number, false, true, value, 0d, null);
        }

        private static Scalar FromDouble(double value)
        {
            return new Scalar(ScalarKind.Number, false, false, 0m, value, null);
        }

        private static Scalar FromElement(JsonElement element, int offset)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    return FromText(element.GetString()!);
                case JsonValueKind.True:
                    return new Scalar(ScalarKind.Boolean, true, false, 0m, 0d, null);
                case JsonValueKind.False:
                    return new Scalar(ScalarKind.Boolean, false, false, 0m, 0d, null);
                case JsonValueKind.Number:
                    if (element.TryGetDecimal(out decimal exact))
                    {
                        return FromDecimal(exact);
                    }

                    if (element.TryGetDouble(out double approximate) && double.IsFinite(approximate))
                    {
                        return FromDouble(approximate);
                    }

                    throw new BindingFilterException(offset, string.Empty, "the number is outside the range of a double");
                case JsonValueKind.Array:
                case JsonValueKind.Object:
                    throw new BindingFilterException(offset, string.Empty, "the value is an array or an object, but a string, number, boolean or null is needed");
                default:
                    // JSON null and an undefined element.
                    return new Scalar(ScalarKind.Null, false, false, 0m, 0d, null);
            }
        }

        private static bool TryParseNumber(string text, out Scalar number)
        {
            const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
            if (decimal.TryParse(text, Styles, CultureInfo.InvariantCulture, out decimal exact))
            {
                number = FromDecimal(exact);
                return true;
            }

            if (double.TryParse(text, Styles, CultureInfo.InvariantCulture, out double approximate) && double.IsFinite(approximate))
            {
                number = FromDouble(approximate);
                return true;
            }

            number = default;
            return false;
        }
    }
}
