// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp;

/// <summary>
/// The content of the date-and-time item of a slide or a notes slide (<see cref="SlideHeaderFooter.DateTime"/>, spec 07 section 3.4, FR-DOM-124): a fixed text, or a field
/// that PowerPoint keeps up to date.
/// </summary>
public sealed record DateTimeItem
{
    private DateTimeItem(string? text, FieldType? field, string? language)
    {
        Text = text;
        Field = field;
        Language = language;
    }

    /// <summary>Gets the fixed text, or <see langword="null"/> for an automatic date.</summary>
    public string? Text { get; }

    /// <summary>Gets the field type of an automatic date (<c>datetime</c>, <c>datetime1</c> to <c>datetime13</c> or <c>datetimeFigureOut</c>), or <see langword="null"/> for a fixed text.</summary>
    public FieldType? Field { get; }

    /// <summary>Gets the language tag of an automatic date, or <see langword="null"/> to inherit it.</summary>
    public string? Language { get; }

    /// <summary>Gives a date written as a fixed text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static DateTimeItem Fixed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new DateTimeItem(text, null, null);
    }

    /// <summary>Gives an automatic date (<c>a:fld</c>).</summary>
    /// <param name="field">A date and time field type, for example <c>FieldType.DateTimeFormat(2)</c>.</param>
    /// <param name="language">The BCP 47 language tag the date is written in, or <see langword="null"/> to inherit it.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException">The type is not one of a date and time, or the language is not a language tag.</exception>
    public static DateTimeItem Auto(FieldType field, string? language = null)
    {
        if (field.Kind != FieldKind.DateTime)
        {
            throw new ArgumentException("'" + field.Token + "' is not a date and time field type.", nameof(field));
        }

        // The setter checks the syntax of the tag, before any page is changed.
        _ = new RunProperties { Language = language };
        return new DateTimeItem(null, field, language);
    }

    // What a file holds, whose language tag is kept as written.
    internal static DateTimeItem Read(FieldType field, string? language)
    {
        return new DateTimeItem(null, field, language);
    }
}
