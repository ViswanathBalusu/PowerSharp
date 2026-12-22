// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>
/// The checks that the options of every web exporter share (spec 30 IR-WEB-002): the HTML, HTML5, Markdown, XAML and GIF options records call
/// these from their <c>Validate()</c>, each with the name of the property it checks, so that a value that cannot work is refused where the
/// options are validated and the message and the <see cref="ArgumentException.ParamName"/> say which property it was.
/// </summary>
/// <remarks>
/// <para>
/// Every helper throws a plain <see cref="ArgumentException"/> whose <see cref="ArgumentException.ParamName"/> is the property name that the
/// caller passes (the convention of the other <c>Validate()</c> methods of the library) and whose message states the rule and, for a number, the
/// value found. A message never repeats document or user text beyond a number, so it is safe to show. None of the checks changes a value.
/// </para>
/// <para>
/// The ranges are those of IR-WEB-002: JPEG quality 1 to 100; sufficient resolution 36 to 2400 or none; <c>MaxEmbeddedBytes</c> 0 to 2 GiB; GIF
/// transition rate 1 to 50; frame rate 1 to 120; <c>MaxFrames</c> 1 to 1,000,000; file names as relative export paths (the rules of
/// <see cref="ExportPathValidator"/>); a slide number format with at most one <c>{0}</c> and one <c>{1}</c>; a stylesheet of at most 1 MiB; and
/// language tags that are well-formed BCP 47 (RFC 5646).
/// </para>
/// </remarks>
internal static class WebOptionsValidation
{
    /// <summary>The lowest JPEG quality.</summary>
    public const int MinJpegQuality = 1;

    /// <summary>The highest JPEG quality.</summary>
    public const int MaxJpegQuality = 100;

    /// <summary>The lowest sufficient resolution, in dots per inch.</summary>
    public const float MinSufficientResolution = 36f;

    /// <summary>The highest sufficient resolution, in dots per inch.</summary>
    public const float MaxSufficientResolution = 2400f;

    /// <summary>The largest <c>MaxEmbeddedBytes</c>: 2 GiB.</summary>
    public const long MaxEmbeddedBytesLimit = 2L * 1024 * 1024 * 1024;

    /// <summary>The lowest GIF transition rate, in frames per second.</summary>
    public const int MinGifTransitionRate = 1;

    /// <summary>The highest GIF transition rate, in frames per second.</summary>
    public const int MaxGifTransitionRate = 50;

    /// <summary>The lowest frame rate, in frames per second.</summary>
    public const int MinFrameRate = 1;

    /// <summary>The highest frame rate, in frames per second.</summary>
    public const int MaxFrameRate = 120;

    /// <summary>The lowest <c>MaxFrames</c>.</summary>
    public const int MinMaxFrames = 1;

    /// <summary>The highest <c>MaxFrames</c>.</summary>
    public const int MaxMaxFrames = 1_000_000;

    /// <summary>The largest stylesheet, in bytes of UTF-8: 1 MiB.</summary>
    public const int MaxCssBytes = 1024 * 1024;

    /// <summary>The longest slide number format, in characters (the request parameter of spec 30 section 9).</summary>
    public const int MaxSlideNumberFormatLength = 64;

    /// <summary>Checks a JPEG quality: 1 to 100.</summary>
    /// <param name="value">The quality.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireJpegQuality(int value, string property)
    {
        RequireRange(value, MinJpegQuality, MaxJpegQuality, "The JPEG quality", property);
    }

    /// <summary>Checks a sufficient resolution: none, or 36 to 2400 dots per inch.</summary>
    /// <param name="value">The resolution, or <see langword="null"/> for none.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is not a number or is outside the range.</exception>
    public static void RequireSufficientResolution(float? value, string property)
    {
        if (value is not { } resolution)
        {
            return;
        }

        // NaN fails both comparisons of the range test, so it is refused with the rest.
        if (!(resolution >= MinSufficientResolution && resolution <= MaxSufficientResolution))
        {
            throw Invalid(property, "The sufficient resolution must be 36 to 2400 dpi or null, but is " + Describe(resolution) + ".");
        }
    }

    /// <summary>Checks <c>MaxEmbeddedBytes</c>: 0 to 2 GiB.</summary>
    /// <param name="value">The limit in bytes.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireMaxEmbeddedBytes(long value, string property)
    {
        RequireRange(value, 0L, MaxEmbeddedBytesLimit, "MaxEmbeddedBytes", property);
    }

    /// <summary>Checks a GIF transition rate: 1 to 50 frames per second.</summary>
    /// <param name="value">The rate.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireGifTransitionRate(int value, string property)
    {
        RequireRange(value, MinGifTransitionRate, MaxGifTransitionRate, "The GIF transition rate", property);
    }

    /// <summary>Checks a frame rate: 1 to 120 frames per second.</summary>
    /// <param name="value">The rate.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireFrameRate(int value, string property)
    {
        RequireRange(value, MinFrameRate, MaxFrameRate, "The frame rate", property);
    }

    /// <summary>Checks <c>MaxFrames</c>: 1 to 1,000,000.</summary>
    /// <param name="value">The limit.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireMaxFrames(int value, string property)
    {
        RequireRange(value, MinMaxFrames, MaxMaxFrames, "MaxFrames", property);
    }

    /// <summary>Checks that a text is a relative export path (<see cref="ExportPathValidator"/>); a file name is one too.</summary>
    /// <param name="value">The path; it must not be <see langword="null"/>.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is <see langword="null"/> or breaks a rule of the validator; the message names the rule and does not repeat the path.</exception>
    public static void RequireRelativePath(string? value, string property)
    {
        if (!ExportPathValidator.TryValidate(value, out string? problem))
        {
            throw Invalid(property, "The value is not a relative export path: " + problem);
        }
    }

    /// <summary>Checks that a text is a relative export path, or <see langword="null"/> when the property is optional.</summary>
    /// <param name="value">The path, or <see langword="null"/>.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is not <see langword="null"/> and breaks a rule of the validator.</exception>
    public static void RequireOptionalRelativePath(string? value, string property)
    {
        if (value is not null)
        {
            RequireRelativePath(value, property);
        }
    }

    /// <summary>
    /// Checks a slide number format: at most <see cref="MaxSlideNumberFormatLength"/> characters, written as a composite format string in which
    /// <c>{0}</c> (the number) and <c>{1}</c> (the count) each appear at most once and <c>{{</c> and <c>}}</c> stand for the braces themselves.
    /// A lone brace, a placeholder with another index, an alignment or a format specifier is refused, so the format can always be applied.
    /// </summary>
    /// <param name="value">The format; it must not be <see langword="null"/>. An empty format is valid and shows nothing.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is <see langword="null"/> or breaks a rule above.</exception>
    public static void RequireSlideNumberFormat(string? value, string property)
    {
        if (value is null)
        {
            throw Invalid(property, "The slide number format must not be null.");
        }

        if (value.Length > MaxSlideNumberFormatLength)
        {
            throw Invalid(property, "The slide number format takes more than 64 characters.");
        }

        bool sawNumber = false;
        bool sawCount = false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '{')
            {
                if (i + 1 < value.Length && value[i + 1] == '{')
                {
                    i++;
                }
                else if (i + 2 < value.Length && value[i + 2] == '}' && value[i + 1] is '0' or '1')
                {
                    bool number = value[i + 1] == '0';
                    if (number ? sawNumber : sawCount)
                    {
                        throw Invalid(property, "The slide number format uses {" + (number ? "0" : "1") + "} more than once.");
                    }

                    sawNumber |= number;
                    sawCount |= !number;
                    i += 2;
                }
                else
                {
                    throw Invalid(property, "The slide number format has a '{' that is not '{{', '{0}' or '{1}'.");
                }
            }
            else if (c == '}')
            {
                if (i + 1 < value.Length && value[i + 1] == '}')
                {
                    i++;
                }
                else
                {
                    throw Invalid(property, "The slide number format has a '}' that is not part of '}}', '{0}' or '{1}'.");
                }
            }
        }
    }

    /// <summary>Checks an appended stylesheet: at most 1 MiB of UTF-8, or <see langword="null"/> for none. Its content is sanitized later, not here.</summary>
    /// <param name="value">The stylesheet, or <see langword="null"/>.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The stylesheet takes more than 1 MiB.</exception>
    public static void RequireCss(string? value, string property)
    {
        if (value is null)
        {
            return;
        }

        // A UTF-16 code unit takes 1 to 3 bytes of UTF-8 (a surrogate pair takes 4 for 2 units), so most texts are decided without counting.
        bool tooLong = value.Length > MaxCssBytes
            || (value.Length > MaxCssBytes / 3 && Encoding.UTF8.GetByteCount(value) > MaxCssBytes);
        if (tooLong)
        {
            throw Invalid(property, "The stylesheet takes more than 1 MiB.");
        }
    }

    /// <summary>Checks a language: well-formed BCP 47 (RFC 5646), or <see langword="null"/> or empty for the language of the deck.</summary>
    /// <param name="value">The language tag, or <see langword="null"/> or empty.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is not empty and not a well-formed BCP 47 language tag.</exception>
    public static void RequireLanguage(string? value, string property)
    {
        if (!string.IsNullOrEmpty(value) && !LanguageTag.IsWellFormed(value))
        {
            throw Invalid(property, "The value is not a well-formed BCP 47 language tag.");
        }
    }

    /// <summary>Checks that a property has a value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is <see langword="null"/>.</exception>
    public static void RequireNotNull(object? value, string property)
    {
        if (value is null)
        {
            throw Invalid(property, "The value must not be null.");
        }
    }

    /// <summary>Checks that an enumeration value is a member.</summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is not a member of <typeparamref name="TEnum"/>.</exception>
    public static void RequireDefined<TEnum>(TEnum value, string property)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw Invalid(property, "The value is not a member of " + typeof(TEnum).Name + ".");
        }
    }

    /// <summary>Checks that a number is in a range (both ends included).</summary>
    /// <param name="value">The value.</param>
    /// <param name="minimum">The lowest valid value.</param>
    /// <param name="maximum">The highest valid value.</param>
    /// <param name="what">What the value is, which starts the message.</param>
    /// <param name="property">The name of the property that holds it.</param>
    /// <exception cref="ArgumentException">The value is outside the range.</exception>
    public static void RequireRange(long value, long minimum, long maximum, string what, string property)
    {
        if (value < minimum || value > maximum)
        {
            throw Invalid(
                property,
                what + " must be " + minimum.ToString(CultureInfo.InvariantCulture) + " to " + maximum.ToString(CultureInfo.InvariantCulture)
                + ", but is " + value.ToString(CultureInfo.InvariantCulture) + ".");
        }
    }

    private static string Describe(float value)
    {
        return float.IsFinite(value) ? value.ToString("R", CultureInfo.InvariantCulture) : "not a finite number";
    }

    private static ArgumentException Invalid(string property, string message)
    {
        return new ArgumentException(message, property);
    }
}
