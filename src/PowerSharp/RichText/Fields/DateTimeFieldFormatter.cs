// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// Writes the value of date and time fields (spec 11 section 6.4.2, FR-TXT-163, FR-TXT-165). The names come from the generated tables, never from the culture data of
/// the platform, so the result is the same on every machine and with invariant globalization.
/// </summary>
internal static class DateTimeFieldFormatter
{
    /// <summary>Formats a time.</summary>
    /// <param name="type">A date and time field type; <c>datetime</c> and <c>datetimeFigureOut</c> are written like <c>datetime1</c>.</param>
    /// <param name="local">The local time.</param>
    /// <param name="language">The BCP 47 tag of the language, or <see langword="null"/> for <c>en-US</c>.</param>
    /// <param name="patterns">The table, or <see langword="null"/> for that of the library.</param>
    /// <returns>The text.</returns>
    internal static string Format(FieldType type, DateTime local, string? language, FieldDateTimePatterns? patterns = null)
    {
        FieldDateTimeLanguage formats = (patterns ?? FieldDateTimePatterns.Default).Find(language);
        int number = type.DateTimeFormatNumber is { } declared and > 0 ? declared : 1;
        if (formats.EnglishFormats?.Contains(number) == true)
        {
            FieldDateTimeLanguage english = (patterns ?? FieldDateTimePatterns.Default).Find(null);
            return Write(formats.Patterns[number - 1], local, english);
        }

        return Write(formats.Patterns[number - 1], local, formats);
    }

    // The custom format syntax of .NET, as far as the patterns use it: d, M, y, H, h, m, s and t, text in single quotes, and a backslash before a literal character; in addition L for
    // a month written on its own and T for the English designators. Every other character is written as it is; the separators are not replaced by those of a culture.
    private static string Write(string pattern, DateTime time, FieldDateTimeLanguage language)
    {
        CalendarNameSet names = language.Names;
        var text = new StringBuilder(pattern.Length + 16);
        int position = 0;
        while (position < pattern.Length)
        {
            char symbol = pattern[position];
            if (symbol == '\'')
            {
                int end = pattern.IndexOf('\'', position + 1);
                end = end < 0 ? pattern.Length : end;
                _ = text.Append(pattern, position + 1, end - position - 1);
                position = end + 1;
                continue;
            }

            if (symbol == '\\' && position + 1 < pattern.Length)
            {
                _ = text.Append(pattern[position + 1]);
                position += 2;
                continue;
            }

            int length = 1;
            while (position + length < pattern.Length && pattern[position + length] == symbol)
            {
                length++;
            }

            position += length;
            _ = symbol switch
            {
                'd' when length >= 4 => text.Append(names.Days[(int)time.DayOfWeek]),
                'd' when length == 3 => text.Append(names.AbbreviatedDays[(int)time.DayOfWeek]),
                'd' => Append(text, time.Day, length),
                'M' when length >= 4 => text.Append(names.Months[time.Month - 1]),
                'M' when length == 3 => text.Append(names.AbbreviatedMonths[time.Month - 1]),
                'M' => Append(text, time.Month, length),
                'L' when length >= 4 => text.Append(names.StandAloneMonths[time.Month - 1]),
                'L' => text.Append(names.AbbreviatedStandAloneMonths[time.Month - 1]),
                'y' when length <= 2 => Append(text, time.Year % 100, length),
                'y' => Append(text, time.Year, length),
                'H' => Append(text, time.Hour, length),
                'h' => Append(text, time.Hour % 12 == 0 ? 12 : time.Hour % 12, length),
                'm' => Append(text, time.Minute, length),
                's' => Append(text, time.Second, length),
                't' => text.Append(time.Hour < 12 ? language.Am : language.Pm),
                'T' => text.Append(time.Hour < 12 ? "AM" : "PM"),
                _ => text.Append(symbol, length),
            };
        }

        return text.ToString();
    }

    private static StringBuilder Append(StringBuilder text, int value, int digits)
    {
        return text.Append(value.ToString("D" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
    }
}
