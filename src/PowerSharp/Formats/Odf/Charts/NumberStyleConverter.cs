// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>A number format that came from a data style, or goes into one.</summary>
/// <param name="Code">The format code.</param>
/// <param name="IsApproximated">Whether something of the other form is not in it.</param>
internal readonly record struct ConvertedNumberFormat(string Code, bool IsApproximated);

/// <summary>Converts the data styles of ODF to number format codes and back (FR-ODP-278, spec 23 section 6.9).</summary>
/// <remarks>
/// A code of several sections is several styles in ODF: the style that is named has the last section, and its <c>style:map</c> children name the styles of the
/// others with the condition of each.
/// </remarks>
internal static class NumberStyleConverter
{
    internal const string General = "General";

    // More decimal places than a number has are no format but damage.
    private const int MaxPlaces = 30;

    // The colors that a code can name (ECMA-376 Part 1 section 18.8.31).
    private static readonly (string Color, string Name, int Number)[] s_colors =
    [
        ("#000000", "[Black]", 1),
        ("#ffffff", "[White]", 2),
        ("#ff0000", "[Red]", 3),
        ("#00ff00", "[Green]", 4),
        ("#0000ff", "[Blue]", 5),
        ("#ffff00", "[Yellow]", 6),
        ("#ff00ff", "[Magenta]", 7),
        ("#00ffff", "[Cyan]", 8),
    ];

    /// <summary>Finds a data style and converts it.</summary>
    /// <param name="index">The styles.</param>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <param name="source">The part that names it.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="location">Where it is named, or <see langword="null"/>.</param>
    /// <returns>The format, or <see langword="null"/> when nothing is named or found (PS2306).</returns>
    public static ConvertedNumberFormat? Find(OdfStyleIndex index, string? name, OdfStyleSource source, OperationScope scope, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(scope);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (!index.TryFindResource(OdfNamespace.Number, name, source, out OdfStyleResource style))
        {
            scope.Diagnostics.Report(PowerSharp.Diagnostics.DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.dataStyle:" + name);
            return null;
        }

        return ToCode(style.Element, other => index.TryFindResource(OdfNamespace.Number, other, source, out OdfStyleResource found) ? found.Element : null, scope, location);
    }

    /// <summary>Converts a data style.</summary>
    /// <param name="style">The element, for example <c>number:number-style</c>.</param>
    /// <param name="find">Finds the styles that the conditions of this one name.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="location">Where the style is, or <see langword="null"/>.</param>
    /// <returns>The format.</returns>
    public static ConvertedNumberFormat ToCode(OdfStyleElement style, Func<string, OdfStyleElement?> find, OperationScope scope, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(scope);
        bool approximated = false;
        string own = Section(style, scope, location, ref approximated);
        string? positive = null;
        string? negative = null;
        string? zero = null;
        foreach (OdfStyleElement map in style.Children)
        {
            if (!map.Is(OdfNamespace.Style, "map") || map.GetAttribute(OdfNamespace.Style, "apply-style-name") is not { Length: > 0 } name || find(name) is not { } other || ReferenceEquals(other, style))
            {
                continue;
            }

            string section = Section(other, scope, location, ref approximated);
            switch (map.GetAttribute(OdfNamespace.Style, "condition")?.Replace(" ", string.Empty, StringComparison.Ordinal))
            {
                case "value()>=0":
                    positive ??= section;
                    zero ??= section;
                    break;
                case "value()>0":
                    positive ??= section;
                    break;
                case "value()<0":
                    negative ??= section;
                    break;
                case "value()<=0":
                    negative ??= section;
                    zero ??= section;
                    break;
                case "value()=0":
                    zero ??= section;
                    break;
                default:
                    approximated = true;
                    break;
            }
        }

        if (positive is null && negative is null && zero is null)
        {
            return new ConvertedNumberFormat(own, approximated);
        }

        // The minus sign of a second section is a literal in both models, and what no condition takes has the style itself.
        positive ??= own;
        negative ??= own;
        zero ??= own;
        return new ConvertedNumberFormat(positive + ";" + negative + (zero == positive ? string.Empty : ";" + zero), approximated);
    }

    /// <summary>Writes the data style of a format code, and the styles of its other sections before it.</summary>
    /// <param name="writer">The writer, inside the automatic styles.</param>
    /// <param name="name">The name of the style.</param>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> when the style says all that the code says.</returns>
    public static bool Write(XmlWriter writer, string name, string code)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(code);
        var format = NumberFormatCode.Parse(code);
        IReadOnlyList<NumberFormatSection> sections = format.Sections;
        bool exact = format.Errors.Count == 0 && !format.HasConditions;
        if (sections.Count == 1 || format.HasConditions)
        {
            return WriteSection(writer, name, sections[0], []) && exact;
        }

        // The last section of numbers is the style itself; a section for texts has no place in a style of numbers.
        exact &= sections.Count < 4;
        if (sections.Count == 2)
        {
            exact &= WriteSection(writer, name + "P0", sections[0], []);
            return WriteSection(writer, name, sections[1], [("value()>=0", name + "P0")]) && exact;
        }

        exact &= WriteSection(writer, name + "P0", sections[0], []);
        exact &= WriteSection(writer, name + "P1", sections[1], []);
        return WriteSection(writer, name, sections[2], [("value()>0", name + "P0"), ("value()<0", name + "P1")]) && exact;
    }

    private static string Section(OdfStyleElement style, OperationScope scope, DiagnosticLocation? location, ref bool approximated)
    {
        if (DataStyleReader.TryRead(style, scope, location, out OdfDataStyleDescription date))
        {
            return DateSection(date, ref approximated);
        }

        if (style.Is(OdfNamespace.Number, "boolean-style"))
        {
            approximated = true;
            return General;
        }

        var code = new StringBuilder();
        foreach (OdfStyleElement child in style.Children)
        {
            if (child.Is(OdfNamespace.Style, "text-properties"))
            {
                string? color = child.GetAttribute(OdfNamespace.Fo, "color");
                foreach ((string value, string name, _) in s_colors)
                {
                    if (string.Equals(color, value, StringComparison.OrdinalIgnoreCase))
                    {
                        _ = code.Append(name);
                    }
                }

                continue;
            }

            if (child.Namespace != OdfNamespace.Number)
            {
                continue;
            }

            switch (child.LocalName)
            {
                case "number":
                    AppendNumber(code, child, scope, location, ref approximated);
                    break;
                case "scientific-number":
                    AppendDigits(code, child, scope, location, ref approximated);
                    _ = code.Append("E+").Append('0', Math.Max(ReadCount(child, "min-exponent-digits", scope, location) ?? 2, 1));
                    approximated |= ReadCount(child, "exponent-interval", scope, location) > 1;
                    break;
                case "fraction":
                    AppendFraction(code, child, scope, location);
                    break;
                case "currency-symbol":
                    AppendLiteral(code, child.Text);
                    break;
                case "text" or "fill-character":
                    if (child.LocalName == "fill-character" && child.Text.Length > 0)
                    {
                        _ = code.Append('*').Append(child.Text[0]);
                    }
                    else if (style.LocalName == "percentage-style" && child.Text.Contains('%', StringComparison.Ordinal))
                    {
                        // The sign that makes a percentage of the number.
                        int sign = child.Text.IndexOf('%', StringComparison.Ordinal);
                        AppendLiteral(code, child.Text[..sign]);
                        _ = code.Append('%');
                        AppendLiteral(code, child.Text[(sign + 1)..]);
                    }
                    else
                    {
                        AppendLiteral(code, child.Text);
                    }

                    break;
                case "text-content":
                    _ = code.Append('@');
                    break;
                default:
                    approximated = true;
                    break;
            }
        }

        return code.Length == 0 ? General : code.ToString();
    }

    private static void AppendNumber(StringBuilder code, OdfStyleElement number, OperationScope scope, DiagnosticLocation? location, ref bool approximated)
    {
        // A number without decimal places shows as many as it needs, which is what General does.
        bool isGrouped = ReadFlag(number, "grouping", scope, location);
        if (number.GetAttribute(OdfNamespace.Number, "decimal-places") is null && !isGrouped && (ReadCount(number, "min-integer-digits", scope, location) ?? 1) <= 1)
        {
            _ = code.Append(General);
            return;
        }

        AppendDigits(code, number, scope, location, ref approximated);
        if (OdfNumber.TryReadDouble(number.GetAttribute(OdfNamespace.Number, "display-factor"), scope, "number:display-factor", location, out double factor))
        {
            for (; factor >= 1000 && factor % 1000 == 0; factor /= 1000)
            {
                _ = code.Append(',');
            }

            approximated |= factor != 1;
        }

        approximated |= number.FindChild(OdfNamespace.Number, "embedded-text") is not null;
    }

    private static void AppendDigits(StringBuilder code, OdfStyleElement number, OperationScope scope, DiagnosticLocation? location, ref bool approximated)
    {
        int integers = ReadCount(number, "min-integer-digits", scope, location) ?? 1;
        bool isGrouped = ReadFlag(number, "grouping", scope, location);
        int digits = isGrouped ? Math.Max(integers, 4) : Math.Max(integers, 1);
        for (int left = digits; left > 0; left--)
        {
            _ = code.Append(left <= integers ? '0' : '#');
            _ = isGrouped && left > 1 && left % 3 == 1 ? code.Append(',') : code;
        }

        int places = ReadCount(number, "decimal-places", scope, location) ?? 0;
        if (places == 0)
        {
            return;
        }

        string? replacement = number.GetAttribute(OdfNamespace.Number, "decimal-replacement");
        int fixedPlaces = Math.Min(ReadCount(number, "min-decimal-places", scope, location) ?? (replacement is "" ? 0 : places), places);
        approximated |= replacement is { Length: > 0 };
        _ = code.Append('.').Append('0', fixedPlaces).Append('#', places - fixedPlaces);
    }

    private static void AppendFraction(StringBuilder code, OdfStyleElement fraction, OperationScope scope, DiagnosticLocation? location)
    {
        if (ReadCount(fraction, "min-integer-digits", scope, location) is { } integers)
        {
            _ = integers == 0 ? code.Append('#') : code.Append('0', integers);
            _ = code.Append(' ');
        }

        _ = code.Append('?', Math.Max(ReadCount(fraction, "min-numerator-digits", scope, location) ?? 1, 1)).Append('/');
        if (OdfNumber.TryReadInt32(fraction.GetAttribute(OdfNamespace.Number, "denominator-value"), scope, "number:denominator-value", location, out int denominator) && denominator > 0)
        {
            _ = code.Append(denominator.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            _ = code.Append('?', Math.Max(ReadCount(fraction, "min-denominator-digits", scope, location) ?? 1, 1));
        }
    }

    private static string DateSection(OdfDataStyleDescription style, ref bool approximated)
    {
        var code = new StringBuilder();
        bool isElapsed = !style.TruncateOnOverflow;
        foreach (OdfDataStyleComponent part in style.Components)
        {
            switch (part.Kind)
            {
                case OdfDateTimeComponentKind.Year:
                    _ = code.Append(part.IsLong ? "yyyy" : "yy");
                    break;
                case OdfDateTimeComponentKind.Month:
                    _ = code.Append((part.IsTextual, part.IsLong) switch
                    {
                        (true, true) => "mmmm",
                        (true, false) => "mmm",
                        (false, true) => "mm",
                        _ => "m",
                    });
                    break;
                case OdfDateTimeComponentKind.Day:
                    _ = code.Append(part.IsLong ? "dd" : "d");
                    break;
                case OdfDateTimeComponentKind.DayOfWeek:
                    _ = code.Append(part.IsLong ? "dddd" : "ddd");
                    break;
                case OdfDateTimeComponentKind.Hours:
                    AppendClock(code, part.IsLong ? "hh" : "h", ref isElapsed);
                    break;
                case OdfDateTimeComponentKind.Minutes:
                    AppendClock(code, part.IsLong ? "mm" : "m", ref isElapsed);
                    break;
                case OdfDateTimeComponentKind.Seconds:
                    AppendClock(code, part.IsLong ? "ss" : "s", ref isElapsed);
                    _ = part.DecimalPlaces > 0 ? code.Append('.').Append('0', Math.Min(part.DecimalPlaces, 3)) : code;
                    break;
                case OdfDateTimeComponentKind.AmPm:
                    _ = code.Append("AM/PM");
                    break;
                case OdfDateTimeComponentKind.Text:
                    AppendLiteral(code, part.Text);
                    break;
                default:
                    approximated = true;
                    break;
            }
        }

        return code.Length == 0 ? General : code.ToString();
    }

    // The first unit of an elapsed time counts on.
    private static void AppendClock(StringBuilder code, string letters, ref bool isElapsed)
    {
        _ = isElapsed ? code.Append('[').Append(letters).Append(']') : code.Append(letters);
        isElapsed = false;
    }

    // The characters that a code shows without quotes; all others are quoted.
    private static void AppendLiteral(StringBuilder code, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        bool isPlain = true;
        foreach (char character in text)
        {
            isPlain &= character is ' ' or '-' or '/' or ':' or '(' or ')' or '+' or '$';
        }

        if (isPlain)
        {
            _ = code.Append(text);
            return;
        }

        int start = 0;
        while (start < text.Length)
        {
            int quote = text.IndexOf('"', start);
            int end = quote < 0 ? text.Length : quote;
            _ = end > start ? code.Append('"').Append(text, start, end - start).Append('"') : code;
            _ = quote < 0 ? code : code.Append("\\\"");
            start = end + 1;
        }
    }

    private static int? ReadCount(OdfStyleElement element, string name, OperationScope scope, DiagnosticLocation? location)
    {
        return OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Number, name), scope, "number:" + name, location, out int count) ? Math.Clamp(count, 0, MaxPlaces) : null;
    }

    private static bool ReadFlag(OdfStyleElement element, string name, OperationScope scope, DiagnosticLocation? location)
    {
        return OdfBoolean.TryRead(element.GetAttribute(OdfNamespace.Number, name), scope, "number:" + name, location, out bool flag) && flag;
    }

    private static bool WriteSection(XmlWriter writer, string name, NumberFormatSection section, (string Condition, string Style)[] maps)
    {
        string? currency = null;
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Locale && token.Text is { Length: > 0 } symbol)
            {
                currency ??= symbol;
            }
            else if (token.Kind == NumberFormatTokenKind.Literal && token.Text is { Length: 1 } text && char.GetUnicodeCategory(text[0]) == UnicodeCategory.CurrencySymbol)
            {
                currency ??= text;
            }
        }

        bool isElapsed = section.Kind == NumberFormatSectionKind.DateTime && HasElapsed(section);
        string element = section.Kind switch
        {
            NumberFormatSectionKind.DateTime => HasDate(section) ? "date-style" : "time-style",
            NumberFormatSectionKind.Text => "text-style",
            NumberFormatSectionKind.Numeric when section.IsPercent => "percentage-style",
            NumberFormatSectionKind.Numeric when currency is not null => "currency-style",
            _ => "number-style",
        };
        MasterPageWriter.Start(writer, OdfNamespace.Number, element);
        MasterPageWriter.Attribute(writer, OdfNamespace.Style, "name", name);
        if (maps.Length == 0 && name.Contains('P', StringComparison.Ordinal))
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "volatile", "true");
        }

        if (isElapsed && element == "time-style")
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "truncate-on-overflow", "false");
        }

        bool exact = section.PercentCount <= 1 && (section.ColorNumber is null or <= 8) && (!isElapsed || element == "time-style");
        foreach ((string color, _, int number) in s_colors)
        {
            if (section.ColorNumber == number)
            {
                MasterPageWriter.Start(writer, OdfNamespace.Style, "text-properties");
                MasterPageWriter.Attribute(writer, OdfNamespace.Fo, "color", color);
                writer.WriteEndElement();
            }
        }

        exact &= section.Kind == NumberFormatSectionKind.DateTime ? WriteDateParts(writer, section) : WriteNumberParts(writer, section, currency);
        foreach ((string condition, string style) in maps)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Style, "map");
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "condition", condition);
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "apply-style-name", style);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        return exact;
    }

    private static bool HasDate(NumberFormatSection section)
    {
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind is NumberFormatTokenKind.Year or NumberFormatTokenKind.Month or NumberFormatTokenKind.Day)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasElapsed(NumberFormatSection section)
    {
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Elapsed)
            {
                return true;
            }
        }

        return false;
    }

    private static bool WriteDateParts(XmlWriter writer, NumberFormatSection section)
    {
        bool exact = true;
        var literal = new StringBuilder();
        ReadOnlySpan<NumberFormatToken> tokens = section.Tokens;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind == NumberFormatTokenKind.Literal)
            {
                _ = literal.Append(token.Text);
                continue;
            }

            if (token.Kind is NumberFormatTokenKind.DecimalPoint or NumberFormatTokenKind.FractionalSeconds or NumberFormatTokenKind.Locale or NumberFormatTokenKind.Ignored)
            {
                // The fraction belongs to the seconds before it.
                exact &= token.Kind is not NumberFormatTokenKind.Locale;
                continue;
            }

            FlushText(writer, literal);
            char unit = token.Kind == NumberFormatTokenKind.Elapsed ? token.Char : '\0';
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Year:
                    WriteDatePart(writer, "year", token.Count > 2);
                    break;
                case NumberFormatTokenKind.Month:
                    exact &= token.Count != 5;
                    WriteDatePart(writer, "month", token.Count is 2 or >= 4, isTextual: token.Count >= 3);
                    break;
                case NumberFormatTokenKind.Day:
                    WriteDatePart(writer, token.Count > 2 ? "day-of-week" : "day", token.Count is 2 or >= 4);
                    break;
                case NumberFormatTokenKind.Hour:
                case NumberFormatTokenKind.Elapsed when unit == 'h':
                    WriteDatePart(writer, "hours", token.Count > 1);
                    break;
                case NumberFormatTokenKind.Minute:
                case NumberFormatTokenKind.Elapsed when unit == 'm':
                    WriteDatePart(writer, "minutes", token.Count > 1);
                    break;
                case NumberFormatTokenKind.Second:
                case NumberFormatTokenKind.Elapsed when unit == 's':
                    int places = 0;
                    for (int next = i + 1; next < tokens.Length && tokens[next].Kind is NumberFormatTokenKind.DecimalPoint or NumberFormatTokenKind.FractionalSeconds; next++)
                    {
                        places = tokens[next].Kind == NumberFormatTokenKind.FractionalSeconds ? tokens[next].Count : places;
                    }

                    WriteDatePart(writer, "seconds", token.Count > 1, places: places);
                    break;
                case NumberFormatTokenKind.AmPm:
                    MasterPageWriter.Start(writer, OdfNamespace.Number, "am-pm");
                    writer.WriteEndElement();
                    exact &= token.Count == 2;
                    break;
                default:
                    exact = false;
                    break;
            }
        }

        FlushText(writer, literal);
        return exact;
    }

    private static void WriteDatePart(XmlWriter writer, string name, bool isLong, bool isTextual = false, int places = 0)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Number, name);
        if (isLong)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "style", "long");
        }

        if (isTextual)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "textual", "true");
        }

        if (places > 0)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "decimal-places", OdfNumber.Format(places));
        }

        writer.WriteEndElement();
    }

    private static bool WriteNumberParts(XmlWriter writer, NumberFormatSection section, string? currency)
    {
        bool exact = true;
        bool isWritten = false;
        bool hasSymbol = false;
        var literal = new StringBuilder();
        foreach (NumberFormatToken token in section.Tokens)
        {
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Literal when currency is not null && !hasSymbol && token.Text == currency && section is { Kind: NumberFormatSectionKind.Numeric, IsPercent: false }:
                case NumberFormatTokenKind.Locale when token.Text is { Length: > 0 } && section is { Kind: NumberFormatSectionKind.Numeric, IsPercent: false } && !hasSymbol:
                    FlushText(writer, literal);
                    WriteText(writer, "currency-symbol", token.Text!);
                    hasSymbol = true;
                    break;
                case NumberFormatTokenKind.Literal:
                case NumberFormatTokenKind.Locale when token.Text is { Length: > 0 }:
                    _ = literal.Append(token.Text);
                    break;
                case NumberFormatTokenKind.Percent:
                    _ = literal.Append('%');
                    break;
                case NumberFormatTokenKind.TextValue:
                    FlushText(writer, literal);
                    MasterPageWriter.Start(writer, OdfNamespace.Number, "text-content");
                    writer.WriteEndElement();
                    break;
                case NumberFormatTokenKind.General:
                    FlushText(writer, literal);
                    MasterPageWriter.Start(writer, OdfNamespace.Number, "number");
                    MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-integer-digits", "1");
                    writer.WriteEndElement();
                    break;
                case NumberFormatTokenKind.Digit:
                case NumberFormatTokenKind.DecimalPoint:
                case NumberFormatTokenKind.Grouping:
                case NumberFormatTokenKind.Scaling:
                case NumberFormatTokenKind.Exponent:
                case NumberFormatTokenKind.FractionSlash:
                    if (!isWritten)
                    {
                        // The number is one element, whatever stands between its digits. The space of a fraction belongs to the number.
                        if (section.Kind == NumberFormatSectionKind.Fraction && token.Part == NumberFormatDigitPart.Numerator && literal is { Length: 1 } && literal[0] == ' ')
                        {
                            _ = literal.Clear();
                        }

                        FlushText(writer, literal);
                        exact &= WriteNumber(writer, section);
                        isWritten = true;
                    }

                    break;
                default:
                    exact = false;
                    break;
            }

            if (section.Kind == NumberFormatSectionKind.Fraction && isWritten && token.Part != NumberFormatDigitPart.Denominator && literal.Length > 0)
            {
                // The space between the whole number and the numerator.
                _ = literal.Clear();
            }
        }

        FlushText(writer, literal);
        return exact;
    }

    private static bool WriteNumber(XmlWriter writer, NumberFormatSection section)
    {
        int integers = 0;
        int places = 0;
        int fixedPlaces = 0;
        int exponents = 0;
        int numerators = 0;
        int denominators = 0;
        int denominator = 0;
        bool hasWhole = false;
        bool exact = true;
        foreach (NumberFormatToken token in section.Tokens)
        {
            if (token.Kind == NumberFormatTokenKind.FractionSlash)
            {
                denominator = token.Count;
            }

            if (token.Kind != NumberFormatTokenKind.Digit)
            {
                continue;
            }

            switch (token.Part)
            {
                case NumberFormatDigitPart.Fraction:
                    places++;
                    fixedPlaces = token.Char == '#' ? fixedPlaces : places;
                    exact &= token.Char != '?';
                    break;
                case NumberFormatDigitPart.Exponent:
                    exponents++;
                    break;
                case NumberFormatDigitPart.Numerator:
                    numerators++;
                    break;
                case NumberFormatDigitPart.Denominator:
                    denominators++;
                    break;
                default:
                    hasWhole = true;
                    integers += token.Char == '0' ? 1 : 0;
                    break;
            }
        }

        string element = section.Kind switch
        {
            NumberFormatSectionKind.Scientific => "scientific-number",
            NumberFormatSectionKind.Fraction => "fraction",
            _ => "number",
        };
        MasterPageWriter.Start(writer, OdfNamespace.Number, element);
        if (section.Kind == NumberFormatSectionKind.Fraction)
        {
            if (hasWhole)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-integer-digits", OdfNumber.Format(integers));
            }

            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-numerator-digits", OdfNumber.Format(Math.Max(numerators, 1)));
            if (denominator > 0)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "denominator-value", OdfNumber.Format(denominator));
            }

            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-denominator-digits", OdfNumber.Format(Math.Max(denominators, 1)));
        }
        else
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "decimal-places", OdfNumber.Format(places));
            if (fixedPlaces < places)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-decimal-places", OdfNumber.Format(fixedPlaces));
            }

            MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-integer-digits", OdfNumber.Format(integers));
            if (section.Kind == NumberFormatSectionKind.Scientific)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "min-exponent-digits", OdfNumber.Format(Math.Max(exponents, 1)));
            }

            if (section.HasGrouping)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "grouping", "true");
            }

            if (section.ScalingCount > 0 && section.ScalingCount <= 5)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Number, "display-factor", OdfNumber.Format(DeterministicMath.Pow(1000, section.ScalingCount)));
            }
        }

        writer.WriteEndElement();
        return exact && section.ScalingCount <= 5;
    }

    private static void FlushText(XmlWriter writer, StringBuilder literal)
    {
        if (literal.Length > 0)
        {
            WriteText(writer, "text", literal.ToString());
            _ = literal.Clear();
        }
    }

    private static void WriteText(XmlWriter writer, string element, string text)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Number, element);
        writer.WriteString(text);
        writer.WriteEndElement();
    }
}
