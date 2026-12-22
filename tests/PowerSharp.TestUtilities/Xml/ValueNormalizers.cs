// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Testing.Harness;

/// <summary>The simple types whose values the semantic diff compares by value and not as written (FR-TST-113, FR-TST-116, FR-TST-117).</summary>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The members are XML Schema types, named as the tables and the specification name them.")]
public enum XmlValueKind
{
    /// <summary>Not listed in the tables, or a string or enumeration: compared character by character.</summary>
    Text,

    /// <summary><c>xsd:boolean</c>: <c>1</c> is <c>true</c>, <c>0</c> is <c>false</c>.</summary>
    Boolean,

    /// <summary><c>ST_OnOff</c> of the Transitional schemas: <c>xsd:boolean</c> and the words <c>on</c> and <c>off</c>.</summary>
    OnOff,

    /// <summary>The <c>xsd:integer</c> family of any range, also as the integer form of a union (<c>ST_Coordinate</c>).</summary>
    Integer,

    /// <summary><c>xsd:decimal</c>.</summary>
    Decimal,

    /// <summary><c>xsd:double</c> and <c>xsd:float</c>.</summary>
    Double,

    /// <summary><c>ST_Percentage</c> and its restrictions: an integer in thousandths of a percent (Transitional) or a number with a percent sign (Strict).</summary>
    Percentage,

    /// <summary><c>ST_HexColorRGB</c>: six hexadecimal digits.</summary>
    HexColor,

    /// <summary><c>xsd:hexBinary</c>: an even number of hexadecimal digits.</summary>
    HexBinary,

    /// <summary><c>ST_Guid</c>: a GUID in braces.</summary>
    Guid,

    /// <summary><c>ST_RelationshipId</c>: compared through the relationship mapping, never as written.</summary>
    RelationshipId,

    /// <summary>A list of namespace prefixes (<c>mc:Ignorable</c>, <c>mc:MustUnderstand</c>, <c>Requires</c>): compared as the set of the namespaces.</summary>
    NamespacePrefixes,

    /// <summary>A list of qualified names, also <c>prefix:*</c> (<c>mc:ProcessContent</c>): compared as the set of the expanded names.</summary>
    QualifiedNames,

    /// <summary>One qualified name (<c>xsi:type</c>): compared as the expanded name.</summary>
    QualifiedName,
}

/// <summary>
/// Brings a value to the canonical text of its type (T36.03.02, FR-TST-113). Two values of one kind are the same value exactly when their canonical texts are equal.
/// </summary>
/// <remarks>
/// Nothing is rounded, and no value is ever made valid: text that is not in the lexical space of its type is returned as it is, so it equals only itself. Numbers are handled as
/// digits, not as <see cref="double"/> or <see cref="long"/>, so two different numbers never meet through precision or overflow.
/// </remarks>
public static class ValueNormalizers
{
    /// <summary>Gives the canonical text of a value whose meaning does not depend on its context.</summary>
    /// <param name="kind">The type of the value.</param>
    /// <param name="value">The value as written.</param>
    /// <returns>The canonical text, or <paramref name="value"/> itself when it is not a value of the type or the kind needs a context (see the remarks of each kind).</returns>
    public static string Normalize(XmlValueKind kind, string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        // The whiteSpace facet of these types is "collapse" and none allows inner whitespace, so only the ends matter.
        string text = value.Trim(' ', '\t', '\r', '\n');
        return kind switch
        {
            XmlValueKind.Boolean => Boolean(text) ?? value,
            XmlValueKind.OnOff => text switch
            {
                "on" => "1",
                "off" => "0",
                _ => Boolean(text) ?? value,
            },
            XmlValueKind.Integer => Integer(text) ?? value,
            // Each canonical form is a valid form of its type, so it never equals text that is returned unchanged because it is not a value of the type.
            XmlValueKind.Decimal => Number(text, allowExponent: false)?.ToPlain() ?? value,
            XmlValueKind.Double => Number(text, allowExponent: true)?.ToScientific() ?? value,
            XmlValueKind.Percentage => Percentage(text)?.ToPercent() ?? value,
            XmlValueKind.HexColor => text.Length == 6 && IsHex(text) ? text.ToUpperInvariant() : value,
            XmlValueKind.HexBinary => text.Length % 2 == 0 && IsHex(text) ? text.ToUpperInvariant() : value,
            XmlValueKind.Guid => IsGuid(text) ? text.ToUpperInvariant() : value,
            _ => value,
        };
    }

    /// <summary>
    /// Rounds a value to the precision the model stores (spec 04: a percentage is a whole number of thousandths of a percent), to the nearest with ties away from zero.
    /// </summary>
    /// <param name="kind">The type of the value.</param>
    /// <param name="value">The value as written.</param>
    /// <returns>The canonical text of the rounded value, or <see langword="null"/> when the kind has no model precision or the value is not of the type.</returns>
    public static string? RoundToModelPrecision(XmlValueKind kind, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (kind != XmlValueKind.Percentage || Percentage(value.Trim(' ', '\t', '\r', '\n')) is not { } number || number.Exponent < -1000)
        {
            return null;
        }

        if (number.Exponent >= 0)
        {
            return number.ToPercent();
        }

        var divisor = BigInteger.Pow(10, -number.Exponent);
        var quotient = BigInteger.DivRem(number.Digits, divisor, out BigInteger remainder);
        if (remainder * 2 >= divisor)
        {
            quotient += BigInteger.One;
        }

        return new Scaled(number.IsNegative, quotient, 0).ToPercent();
    }

    /// <summary>Tells whether two numbers differ by no more than a tolerance (FR-TST-118).</summary>
    /// <param name="kind">The type of the values.</param>
    /// <param name="expected">The one value as written.</param>
    /// <param name="actual">The other value as written.</param>
    /// <param name="tolerance">The largest difference that is accepted.</param>
    /// <returns><see langword="true"/> when both are numbers and their exact difference is at most <paramref name="tolerance"/> (in the unit of the canonical value: for a percentage, thousandths of a percent).</returns>
    public static bool IsWithinTolerance(XmlValueKind kind, string expected, string actual, decimal tolerance)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (kind is not (XmlValueKind.Integer or XmlValueKind.Decimal or XmlValueKind.Double or XmlValueKind.Percentage)
            || OfKind(expected) is not { } e
            || OfKind(actual) is not { } a
            || Number(tolerance.ToString(CultureInfo.InvariantCulture), allowExponent: false) is not { } t)
        {
            return false;
        }

        // Exact arithmetic in the smallest unit of the three: a tolerance is never wider than it says. Absurd exponents are refused, not expanded.
        int unit = Math.Min(Math.Min(e.Exponent, a.Exponent), t.Exponent);
        return Math.Max(Math.Max(e.Exponent, a.Exponent), t.Exponent) - unit <= 1000
            && BigInteger.Abs(e.InUnitsOf(unit) - a.InUnitsOf(unit)) <= t.InUnitsOf(unit);

        Scaled? OfKind(string value)
        {
            string text = Normalize(kind, value);
            return kind switch
            {
                XmlValueKind.Percentage => Percentage(text),
                XmlValueKind.Integer => Integer(text) is null ? null : Number(text, allowExponent: false),
                _ => Number(text, allowExponent: kind == XmlValueKind.Double),
            };
        }
    }

    /// <summary>Gives the set of namespaces of a prefix list as sorted text.</summary>
    /// <param name="value">The prefixes, separated by whitespace.</param>
    /// <param name="element">The element the attribute is on, whose declarations bind the prefixes.</param>
    /// <returns>The distinct namespaces in ordinal order; a prefix that is not bound is named as such, so it never equals a namespace.</returns>
    public static string NamespaceSet(string value, NormalizedXmlElement element)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(element);
        return Set(value, prefix => element.ResolvePrefix(prefix) ?? Unbound(prefix));
    }

    /// <summary>Gives the set of expanded names of a list of qualified names as sorted text.</summary>
    /// <param name="value">The qualified names, separated by whitespace; the local part may be <c>*</c>.</param>
    /// <param name="element">The element the attribute is on.</param>
    /// <returns>The distinct expanded names in ordinal order.</returns>
    public static string QualifiedNameSet(string value, NormalizedXmlElement element)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(element);
        return Set(value, name =>
        {
            int colon = name.IndexOf(':', StringComparison.Ordinal);
            string prefix = colon < 0 ? string.Empty : name[..colon];
            return "{" + (element.ResolvePrefix(prefix) ?? Unbound(prefix)) + "}" + name[(colon + 1)..];
        });
    }

    private static string Set(string value, Func<string, string> resolve)
    {
        return string.Join(' ', value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(resolve).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    private static string Unbound(string prefix)
    {
        return "(unbound prefix '" + prefix + "')";
    }

    private static string? Boolean(string text)
    {
        return text switch
        {
            "1" or "true" => "1",
            "0" or "false" => "0",
            _ => null,
        };
    }

    private static string? Integer(string text)
    {
        ReadOnlySpan<char> digits = Sign(text, out bool negative);
        if (digits.IsEmpty || digits.IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return null;
        }

        if (digits.Length == text.Length && digits[0] != '0')
        {
            return text;
        }

        digits = digits.TrimStart('0');
        return digits.IsEmpty ? "0" : (negative ? "-" : string.Empty) + digits.ToString();
    }

    private static ReadOnlySpan<char> Sign(ReadOnlySpan<char> text, out bool negative)
    {
        negative = !text.IsEmpty && text[0] == '-';
        return !text.IsEmpty && text[0] is '-' or '+' ? text[1..] : text;
    }

    // ST_Percentage: the integer form counts thousandths of a percent; the form with a sign counts percent. Both become a number of thousandths of a percent.
    private static Scaled? Percentage(string text)
    {
        if (text.EndsWith('%'))
        {
            // The pattern -?[0-9]+(\.[0-9]+)?% of the schema: no plus sign and a digit on each side of the point.
            string number = text[..^1];
            bool matches = number.Length > 0 && number[0] != '+' && char.IsAsciiDigit(number[^1]) && char.IsAsciiDigit(number[0] == '-' && number.Length > 1 ? number[1] : number[0]);
            return matches && Number(number, allowExponent: false) is { } percent ? percent with { Exponent = percent.Exponent + 3 } : null;
        }

        return Integer(text) is null ? null : Number(text, allowExponent: false);
    }

    private static Scaled? Number(string text, bool allowExponent)
    {
        int exponent = 0;
        ReadOnlySpan<char> mantissa = text;
        int e = mantissa.IndexOfAny('e', 'E');
        if (e >= 0)
        {
            ReadOnlySpan<char> exponentDigits = Sign(mantissa[(e + 1)..], out bool negativeExponent);
            if (!allowExponent || exponentDigits.IsEmpty || exponentDigits.Length > 6 || exponentDigits.IndexOfAnyExceptInRange('0', '9') >= 0)
            {
                return null;
            }

            exponent = int.Parse(exponentDigits, NumberStyles.None, CultureInfo.InvariantCulture) * (negativeExponent ? -1 : 1);
            mantissa = mantissa[..e];
        }

        mantissa = Sign(mantissa, out bool negative);
        int point = mantissa.IndexOf('.');
        ReadOnlySpan<char> whole = point < 0 ? mantissa : mantissa[..point];
        ReadOnlySpan<char> fraction = point < 0 ? default : mantissa[(point + 1)..];
        if (whole.Length + fraction.Length is 0 or > 1000 || whole.IndexOfAnyExceptInRange('0', '9') >= 0 || fraction.IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return null;
        }

        return new Scaled(negative, BigInteger.Parse(string.Concat(whole, fraction), NumberStyles.None, CultureInfo.InvariantCulture), exponent - fraction.Length);
    }

    private static bool IsHex(string text)
    {
        return text.Length > 0 && text.All(char.IsAsciiHexDigit);
    }

    private static bool IsGuid(string text)
    {
        // Not Guid.TryParse, which takes more forms than ST_Guid has.
        const string Pattern = "{xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx}";
        return text.Length == Pattern.Length && text.Zip(Pattern).All(static pair => pair.Second == 'x' ? char.IsAsciiHexDigit(pair.First) : pair.First == pair.Second);
    }

    // The number (-1 when negative) * Digits * 10^Exponent.
    private readonly record struct Scaled(bool IsNegative, BigInteger Digits, int Exponent)
    {
        public BigInteger InUnitsOf(int unit)
        {
            return (IsNegative ? -Digits : Digits) * BigInteger.Pow(10, Exponent - unit);
        }

        // Digits without trailing zeros and the power of ten, so that each number has one text: 1.50 is 15E-1, 100 is 1E2, 7 is 7. A double has a negative zero.
        public string ToScientific()
        {
            if (Digits.IsZero)
            {
                return IsNegative ? "-0" : "0";
            }

            (string digits, int exponent) = Trimmed();
            return (IsNegative ? "-" : string.Empty) + digits + (exponent == 0 ? string.Empty : "E" + exponent.ToString(CultureInfo.InvariantCulture));
        }

        // The shortest form without an exponent. Only for numbers read without an exponent, so the number of zeros is bounded by the length of their text.
        public string ToPlain()
        {
            if (Digits.IsZero)
            {
                return "0";
            }

            (string digits, int exponent) = Trimmed();
            if (exponent >= 0)
            {
                digits += new string('0', exponent);
            }
            else
            {
                digits = digits.PadLeft(1 - exponent, '0');
                digits = digits[..^-exponent] + "." + digits[^-exponent..];
            }

            return (IsNegative ? "-" : string.Empty) + digits;
        }

        // The number counts thousandths of a percent; the form with a percent sign can state each one.
        public string ToPercent()
        {
            return (this with { Exponent = Exponent - 3 }).ToPlain() + "%";
        }

        private (string Digits, int Exponent) Trimmed()
        {
            string digits = Digits.ToString(CultureInfo.InvariantCulture);
            string trimmed = digits.TrimEnd('0');
            return (trimmed, Exponent + digits.Length - trimmed.Length);
        }
    }
}
