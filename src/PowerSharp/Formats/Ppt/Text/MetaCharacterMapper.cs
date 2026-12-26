// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>What text needs to know about its page.</summary>
/// <param name="HeadersFooters">The settings that govern the page.</param>
/// <param name="SlideNumber">The text of a slide-number field.</param>
/// <param name="Now">The local time that date fields show.</param>
internal sealed record TextPageContext(HeadersFooters HeadersFooters, string SlideNumber, DateTime Now)
{
    /// <summary>The text of a slide-number field of a master or layout, as PowerPoint writes it.</summary>
    internal const string AnyNumber = "\u2039#\u203A";
}

/// <summary>A meta-character: a character of the text that stands for a field.</summary>
/// <param name="Position">The position in the text.</param>
/// <param name="RecordType">The type of its record.</param>
/// <param name="FormatIndex">The date format, 0 to 12.</param>
/// <param name="CustomFormat">The custom date format, or <see langword="null"/>.</param>
internal readonly record struct MetaCharacter(int Position, ushort RecordType, int FormatIndex, string? CustomFormat);

/// <summary>Maps meta-characters to fields and texts (T22.06.06, FR-PPT-104 to FR-PPT-106).</summary>
internal static class MetaCharacterMapper
{
    /// <summary>The name of the preserved record that keeps a custom date format.</summary>
    internal const string CustomFormatRecordName = "RTFDateTimeMCAtom.format";

    /// <summary>The number of date formats of the binary file.</summary>
    internal const int DateFormatCount = 13;

    private const int CustomFormatBytes = 128;

    /// <summary>Reads the meta-characters of a text.</summary>
    /// <param name="source">The text.</param>
    /// <param name="textLength">The number of characters; a position behind them is left out.</param>
    /// <returns>The meta-characters in the order of their positions, one for each position.</returns>
    internal static List<MetaCharacter> Read(TextSource source, int textLength)
    {
        var result = new List<MetaCharacter>(source.MetaCharacters.Count);
        foreach (RecordEntry record in source.MetaCharacters)
        {
            if (!source.Reader.TryGetBody(record, 4, out ReadOnlySequence<byte> body))
            {
                continue;
            }

            var cursor = new TextAtomCursor(TextAtomCursor.ToSpan(body));
            uint position = cursor.ReadUInt32();
            if (position >= (uint)textLength)
            {
                continue;
            }

            int index = record.Header.Type == (ushort)RecordType.DateTimeMetaCharAtom ? cursor.ReadByte() : 0;
            string? format = record.Header.Type == (ushort)RecordType.RtfDateTimeMetaCharAtom ? ReadFormat(ref cursor) : null;
            result.Add(new MetaCharacter((int)position, record.Header.Type, index, format));
        }

        result.Sort(static (a, b) => a.Position.CompareTo(b.Position));
        for (int i = result.Count - 1; i > 0; i--)
        {
            if (result[i].Position == result[i - 1].Position)
            {
                result.RemoveAt(i);
            }
        }

        return result;
    }

    /// <summary>Gives what stands at a meta-character.</summary>
    /// <param name="meta">The meta-character.</param>
    /// <param name="properties">The run properties at its position, which are copied.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The context of the load.</param>
    /// <returns>A field, a run with the header, footer or fixed date, or <see langword="null"/> when the text is empty.</returns>
    internal static InlineItem? Create(in MetaCharacter meta, RunProperties properties, TextPageContext page, TextMappingContext context)
    {
        HeadersFooters settings = page.HeadersFooters;
        switch (meta.RecordType)
        {
            case (ushort)RecordType.SlideNumberMetaCharAtom:
                return new TextField(FieldType.SlideNumber, properties) { CachedText = page.SlideNumber };
            case (ushort)RecordType.DateTimeMetaCharAtom:
                return CreateDate(meta.FormatIndex, properties, page);
            case (ushort)RecordType.GenericDateMetaCharAtom:
                return settings.HasUserDate && !settings.HasTodayDate
                    ? CreateText(settings.UserDate, properties)
                    : CreateDate(settings.DateFormat, properties, page);
            case (ushort)RecordType.HeaderMetaCharAtom:
                return CreateText(settings.Header, properties);
            case (ushort)RecordType.FooterMetaCharAtom:
                return CreateText(settings.Footer, properties);
            default:
                TextField field = CreateDate(FindNearestFormat(meta.CustomFormat ?? string.Empty), properties, page);
                field.Preserved.Add(PreservedPayload.CreateRecord(
                    PreservedAnchor.PartLevel, CustomFormatRecordName, Encoding.Unicode.GetBytes(meta.CustomFormat ?? string.Empty)));
                context.ReportLater(static (report, target) => report.CustomDateFormat(target));
                return field;
        }
    }

    /// <summary>Finds the predefined format that shows the same parts as a custom one.</summary>
    /// <param name="format">The custom format; <c>d</c>, <c>M</c> and <c>y</c> are parts of a date, <c>h</c>, <c>H</c>, <c>m</c> and <c>s</c> of a time.</param>
    /// <returns>The index, 0 to 12.</returns>
    internal static int FindNearestFormat(string format)
    {
        int days = 0;
        int months = 0;
        int firstDay = -1;
        int firstMonth = -1;
        bool hours24 = false;
        bool hours12 = false;
        bool seconds = false;
        bool quoted = false;
        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            if (c is '\'' or '"')
            {
                quoted = !quoted;
                continue;
            }

            if (quoted)
            {
                continue;
            }

            switch (c)
            {
                case 'd' or 'D':
                    days++;
                    firstDay = firstDay < 0 ? i : firstDay;
                    break;
                case 'M':
                    months++;
                    firstMonth = firstMonth < 0 ? i : firstMonth;
                    break;
                case 'H':
                    hours24 = true;
                    break;
                case 'h':
                    hours12 = true;
                    break;
                case 's' or 'S':
                    seconds = true;
                    break;
                default:
                    break;
            }
        }

        bool time = hours24 || hours12;
        if (time)
        {
            // datetime8 and datetime9 show date and time, datetime10 and 11 a time of 24 hours, datetime12 and 13 one of 12 hours.
            int withoutSeconds = days + months > 0 ? 7 : hours24 ? 9 : 11;
            return seconds ? withoutSeconds + 1 : withoutSeconds;
        }

        return (days, months) switch
        {
            ( >= 3, _) => 1,
            (0, >= 4) => 5,
            (0, 3) => 6,
            ( > 0, >= 4) => firstDay < firstMonth ? 2 : 3,
            ( > 0, 3) => 4,
            _ => 0,
        };
    }

    /// <summary>Gives the field type of a date format.</summary>
    /// <param name="index">The format; one that is not defined is the first.</param>
    /// <returns><c>datetime1</c> to <c>datetime13</c>, and <c>datetimeFigureOut</c> for 13 (measured with PowerPoint 16.0 build 20625).</returns>
    internal static FieldType ToFieldType(int index)
    {
        return index == DateFormatCount ? FieldType.DateTimeFigureOut : FieldType.DateTimeFormat(index is >= 0 and < DateFormatCount ? index + 1 : 1);
    }

    private static TextField CreateDate(int index, RunProperties properties, TextPageContext page)
    {
        FieldType type = ToFieldType(index);
        return new TextField(type, properties) { CachedText = DateTimeFieldFormatter.Format(type, page.Now, properties.Language) };
    }

    private static Run? CreateText(string? text, RunProperties properties)
    {
        return string.IsNullOrEmpty(text) ? null : new Run(TextBodyFiller.ToRunText(text), properties);
    }

    private static string ReadFormat(ref TextAtomCursor cursor)
    {
        var text = new StringBuilder();
        for (int i = 0; i < CustomFormatBytes / 2 && cursor.Remaining >= 2; i++)
        {
            char c = (char)cursor.ReadUInt16();
            if (c == '\0')
            {
                break;
            }

            _ = text.Append(c);
        }

        return text.ToString();
    }
}
