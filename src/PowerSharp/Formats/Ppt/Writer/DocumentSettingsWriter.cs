// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes headers and footers, comments, custom shows, the slide show, view and print settings and the line break rules (FR-PPT-335), each the inverse of its reader.
/// </summary>
/// <remarks>
/// A setting that the presentation does not declare is not written where the format allows that, so that a reader finds it undeclared again.
/// </remarks>
internal static class DocumentSettingsWriter
{
    private const ushort DateFlag = 1 << 0;
    private const ushort TodayFlag = 1 << 1;
    private const ushort UserDateFlag = 1 << 2;
    private const ushort SlideNumberFlag = 1 << 3;
    private const ushort FooterFlag = 1 << 5;
    private const ushort ViewInstance = 1;
    private const ushort GuideInstance = 7;
    private const ushort KinsokuInstance = 2;
    private const ushort KinsokuAtomInstance = 3;
    private const int ViewInfoLength = 52;
    private const int ShowInfoLength = 80;
    private const int ShowNameLength = 64;
    private const int MaxShowNameLength = (ShowNameLength / 2) - 1;
    private const int MaxCommentLength = 32_000;
    private const int MaxAuthorLength = 52;
    private const int MaxInitialsLength = 9;
    private const uint CustomKinsoku = 2;

    // What PowerPoint 16.0 writes for a window that nobody resized: 15 % for the thumbnails and 83 % for the slide.
    private const int RatioDenominator = 1_000_000_000;

    /// <summary>Writes the <c>HeadersFooters</c> container of the slides or notes pages of the document. The pages have the items themselves, so it turns none on.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    /// <param name="instance"><see cref="HeadersFooters.SlidesInstance"/> or <see cref="HeadersFooters.NotesInstance"/>.</param>
    internal static void WriteHeadersFooters(RecordWriter writer, int instance)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginContainer((ushort)RecordType.HeadersFooters, (ushort)instance);
        WriteHeadersFootersAtom(writer, MetaCharacterMapper.DateFormatCount, TodayFlag);
        writer.EndContainer();
    }

    /// <summary>Writes the <c>HeadersFooters</c> container of a slide that shows an item, for a file without round-trip records.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="items">The items of the slide.</param>
    internal static void WritePageHeadersFooters(RecordWriter writer, SlideHeaderFooter items)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(items);
        DateTimeItem? date = items.IsDateTimeVisible ? items.DateTime : null;
        string? userDate = date?.Text;
        int flags = (items.IsDateTimeVisible ? DateFlag : 0) | (userDate is null ? TodayFlag : UserDateFlag) | (items.IsSlideNumberVisible ? SlideNumberFlag : 0)
            | (items.IsFooterVisible ? FooterFlag : 0);
        if ((flags & (DateFlag | SlideNumberFlag | FooterFlag)) == 0)
        {
            return;
        }

        int format = date?.Field?.DateTimeFormatNumber is { } number and >= 1 and <= MetaCharacterMapper.DateFormatCount ? number - 1 : MetaCharacterMapper.DateFormatCount;
        writer.BeginContainer((ushort)RecordType.HeadersFooters);
        WriteHeadersFootersAtom(writer, userDate is null ? format : 0, (ushort)flags);
        WriteText(writer, 0, userDate);
        WriteText(writer, 2, items.IsFooterVisible ? items.FooterText : null);
        writer.EndContainer();
    }

    /// <summary>
    /// Writes the comments of a slide. The replies to a modern comment are quoted below its text (FR-PPT-364); the replies to a legacy comment, which are comments of the
    /// file too, and those that have no room below the text follow as comments of their own.
    /// </summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT10</c> tag of the slide.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="omitsReplies">Whether the replies to modern comments are left out.</param>
    internal static void WriteComments(RecordWriter writer, Slide slide, bool omitsReplies)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.CommentsOrNull is not { } comments)
        {
            return;
        }

        foreach (Comment comment in comments)
        {
            bool isModern = comment.Storage == CommentStorage.Modern;
            string text = isModern && !omitsReplies ? Quote(comment) : comment.Text;
            bool isQuoted = isModern && text.Length <= MaxCommentLength;
            WriteComment(writer, comment, isQuoted ? text : comment.Text, comment.Position ?? default);
            if (isQuoted)
            {
                continue;
            }

            foreach (Comment reply in comment.Replies)
            {
                WriteComment(writer, reply, reply.Text, comment.Position ?? default);
            }
        }
    }

    /// <summary>Writes the <c>CommentIndex10</c> container of each comment author.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT10</c> tag of the document.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void WriteCommentAuthors(RecordWriter writer, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (CommentAuthor author in presentation.CommentAuthors)
        {
            int last = 0;
            foreach (Comment comment in author.Comments)
            {
                last = Math.Max(last, comment.RefNumber);
            }

            writer.BeginContainer((ushort)RecordType.CommentIndex10);
            ProgTagWriter.WriteString(writer, 0, Cut(author.Name, MaxAuthorLength));
            writer.BeginAtom((ushort)RecordType.CommentIndex10Atom);
            writer.WriteInt32(author.ColorIndex);
            writer.WriteInt32(last);
            writer.EndAtom();
            writer.EndContainer();
        }
    }

    /// <summary>Writes the <c>SlideShowDocInfoAtom</c> when the presentation declares slide show settings, and the <c>NamedShows</c>.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    /// <param name="context">The save.</param>
    internal static void WriteShows(RecordWriter writer, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        WriteShowSettings(writer, context.Presentation.SlideShowForReading, context);
        if (context.Presentation.CustomShowsOrNull is not { Count: > 0 } shows)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.NamedShows);
        foreach (CustomShow show in shows)
        {
            writer.BeginContainer((ushort)RecordType.NamedShow);
            ProgTagWriter.WriteString(writer, 0, Cut(show.Name, MaxShowNameLength));
            writer.BeginAtom((ushort)RecordType.NamedShowSlidesAtom);
            foreach (Slide slide in show.Slides)
            {
                if (context.Plan.Find(slide) is { } page)
                {
                    writer.WriteUInt32(page.RecordId);
                }
            }

            writer.EndAtom();
            writer.EndContainer();
        }

        writer.EndContainer();
    }

    /// <summary>Writes the <c>PrintOptionsAtom</c> when the presentation declares print settings.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    /// <param name="settings">The settings.</param>
    internal static void WritePrintOptions(RecordWriter writer, PrintSettings settings)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings is { What: null, ColorMode: null, PrintHiddenSlides: null, ScaleToFitPaper: null, FrameSlides: null })
        {
            return;
        }

        int flags = settings.EffectiveColorMode switch
        {
            PrintColorMode.BlackAndWhite => 3,
            PrintColorMode.Grayscale => 1,
            _ => 0,
        };
        flags |= (settings.EffectiveScaleToFitPaper ? 4 : 0) | (settings.EffectiveFrameSlides ? 8 : 0) | (settings.EffectivePrintHiddenSlides ? 16 : 0);
        writer.BeginAtom(PrintOptionsInfo.RecordTypeValue);
        writer.WriteByte((byte)flags);
        writer.WriteUInt32(settings.EffectiveWhat switch
        {
            PrintWhat.Handouts1 => 10,
            PrintWhat.Handouts2 => 2,
            PrintWhat.Handouts3 => 3,
            PrintWhat.Handouts4 => 8,
            PrintWhat.Handouts6 => 4,
            PrintWhat.Handouts9 => 9,
            PrintWhat.Notes => 5,
            PrintWhat.Outline => 6,
            _ => 1u,
        });
        writer.EndAtom();
    }

    /// <summary>Writes the containers of the views that the presentation has settings for, in the order of PowerPoint 16.0.</summary>
    /// <param name="writer">The writer, in the document information list.</param>
    /// <param name="views">The settings.</param>
    internal static void WriteViews(RecordWriter writer, ViewProperties views)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(views);
        if (views.Normal is { } normal)
        {
            WriteNormalView(writer, normal);
        }

        WriteView(writer, RecordType.NotesTextViewInfo9, views.NotesText, isDraft: false);
        WriteSlideView(writer, 0, views.Slide);
        WriteView(writer, RecordType.OutlineViewInfo, views.Outline, isDraft: false);
        WriteSlideView(writer, 1, views.Notes);
        WriteView(writer, RecordType.SorterViewInfo, views.Sorter, views.Sorter?.ShowFormatting == false);
    }

    /// <summary>Writes the settings that are in the data of the <c>___PPT10</c> tag of the document: the grid, the subset flag and the privacy flag.</summary>
    /// <param name="writer">The writer, in the data.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void WriteDocumentFlags(RecordWriter writer, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.ViewPropertiesForReading.GridSpacing is { } grid)
        {
            // The unit is 1/1024 of a master unit, of which an inch has 576.
            writer.BeginAtom((ushort)RecordType.GridSpacing10Atom);
            writer.WriteInt32(ToGrid(grid.Width));
            writer.WriteInt32(ToGrid(grid.Height));
            writer.EndAtom();
        }

        if (presentation.Settings.SaveSubsetFonts == true)
        {
            SlideWriter.WriteNumber(writer, RecordType.FontEmbedFlags10Atom, 1);
        }

        if (presentation.Settings.RemovePersonalInfoOnSave == true)
        {
            SlideWriter.WriteNumber(writer, RecordType.FilterPrivacyFlags10Atom, 1);
        }
    }

    /// <summary>Writes the <c>KinsokuContainer</c> of the environment.</summary>
    /// <param name="writer">The writer, in the environment.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void WriteKinsoku(RecordWriter writer, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(presentation);
        uint level = presentation.Kinsoku is not null ? CustomKinsoku : presentation.Settings.EffectiveStrictFirstAndLastChars ? 1u : 0u;
        WriteKinsoku(writer, level, presentation.Kinsoku);
    }

    /// <summary>Writes the <c>Kinsoku9Container</c> when the presentation has rules of its own; it says which language they are for.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT9</c> tag of the document.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void WriteKinsoku9(RecordWriter writer, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.Kinsoku is not { } rules)
        {
            return;
        }

        // Two bits each for Korean, Simplified Chinese, Traditional Chinese and Japanese.
        int shift = rules.Language is not { } language ? 6
            : language.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? 0
            : language.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase) ? 2
            : language.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? 4
            : 6;
        const int JapaneseShift = 6;
        uint japanese = shift != JapaneseShift && presentation.Settings.EffectiveStrictFirstAndLastChars ? 1u << JapaneseShift : 0;
        WriteKinsoku(writer, (CustomKinsoku << shift) | japanese, rules);
    }

    private static void WriteKinsoku(RecordWriter writer, uint level, KinsokuSettings? rules)
    {
        writer.BeginContainer((ushort)RecordType.Kinsoku, KinsokuInstance);
        writer.BeginAtom((ushort)RecordType.KinsokuAtom, instance: KinsokuAtomInstance);
        writer.WriteUInt32(level);
        writer.EndAtom();
        if (rules is not null)
        {
            ProgTagWriter.WriteString(writer, 0, rules.InvalidLineStartChars);
            ProgTagWriter.WriteString(writer, 1, rules.InvalidLineEndChars);
        }

        writer.EndContainer();
    }

    private static void WriteHeadersFootersAtom(RecordWriter writer, int format, ushort flags)
    {
        writer.BeginAtom((ushort)RecordType.HeadersFootersAtom);
        writer.WriteUInt16((ushort)format);
        writer.WriteUInt16(flags);
        writer.EndAtom();
    }

    private static void WriteText(RecordWriter writer, ushort instance, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            ProgTagWriter.WriteString(writer, instance, text);
        }
    }

    // The text of a comment with each reply on lines of its own that begin with "> ", as in a mail.
    private static string Quote(Comment comment)
    {
        var text = new StringBuilder(comment.Text);
        foreach (Comment reply in comment.Replies)
        {
            _ = text.Append("\n> ").Append(reply.Author.Name).Append(": ").Append(reply.Text.Replace("\n", "\n> ", StringComparison.Ordinal));
        }

        return text.ToString();
    }

    private static void WriteComment(RecordWriter writer, Comment comment, string text, Point2D position)
    {
        writer.BeginContainer((ushort)RecordType.Comment10);
        ProgTagWriter.WriteString(writer, 0, Cut(comment.Author.Name, MaxAuthorLength));
        ProgTagWriter.WriteString(writer, 1, Cut(text.Replace('\n', '\r'), MaxCommentLength));
        ProgTagWriter.WriteString(writer, 2, Cut(comment.Author.Initials, MaxInitialsLength));
        writer.BeginAtom((ushort)RecordType.Comment10Atom);
        writer.WriteInt32(comment.RefNumber);

        // A SYSTEMTIME: year, month, day of the week, day, hour, minute, second and millisecond. Zeros stand for no date.
        DateTime? created = comment.Created?.DateTime;
        foreach (int part in (ReadOnlySpan<int>)[
            created?.Year ?? 0, created?.Month ?? 0, (int)(created?.DayOfWeek ?? 0), created?.Day ?? 0, created?.Hour ?? 0, created?.Minute ?? 0, created?.Second ?? 0, created?.Millisecond ?? 0])
        {
            writer.WriteUInt16((ushort)part);
        }

        (long x, long y) = MasterUnits.FromPoint(position);
        writer.WriteInt32(ToInt32(x));
        writer.WriteInt32(ToInt32(y));
        writer.EndAtom();
        writer.EndContainer();
    }

    private static void WriteShowSettings(RecordWriter writer, SlideShowSettings settings, PptWriteContext context)
    {
        bool isDefault = settings is
        {
            Mode: SlideShowMode.Presenter,
            Loop: null,
            ShowNarration: null,
            ShowAnimation: null,
            UseTimings: null,
            PenColor: null,
            KioskRestart: null,
            ShowScrollbar: null,
            Range.Kind: SlideShowRangeKind.All,
        };
        if (isDefault)
        {
            return;
        }

        Span<byte> body = stackalloc byte[ShowInfoLength];
        body.Clear();
        ColorIndexStruct pen = settings.PenColor is { } color
            ? TextValueConverter.ToColor(color, context.Presentation.Masters.Count > 0 ? context.Presentation.Masters[0].GetEffectiveTheme() : null)
            : new ColorIndexStruct(0xFF, 0, 0, ColorIndexStruct.SRgb);
        (body[0], body[1], body[2], body[3]) = (pen.Red, pen.Green, pen.Blue, pen.Index);
        BinaryPrimitives.WriteInt32LittleEndian(body[4..], settings.KioskRestart is { } restart ? (int)Math.Clamp(restart.TotalMilliseconds, 0, int.MaxValue - 1) : int.MaxValue);
        SlideShowRange range = settings.Range;
        BinaryPrimitives.WriteInt16LittleEndian(body[8..], ToInt16(range.Start));
        BinaryPrimitives.WriteInt16LittleEndian(body[10..], ToInt16(range.End));
        if (range.Show is { } show)
        {
            _ = Encoding.Unicode.GetBytes(Cut(show.Name, MaxShowNameLength), body.Slice(12, ShowNameLength));
        }

        int flags = (settings.EffectiveUseTimings ? 0x001 : 0)
            | (settings.EffectiveShowAnimation ? 0 : 0x002)
            | (range.Kind == SlideShowRangeKind.Slides ? 0x004 : 0)
            | (range.Kind == SlideShowRangeKind.CustomShow ? 0x008 : 0)
            | (settings.Mode == SlideShowMode.Browsed ? 0x010 : 0)
            | (settings.Mode == SlideShowMode.Kiosk ? 0x020 : 0)
            | (settings.EffectiveShowNarration ? 0 : 0x040)
            | (settings.EffectiveLoop ? 0x080 : 0)
            | (settings.EffectiveShowScrollbar ? 0 : 0x100);
        BinaryPrimitives.WriteUInt16LittleEndian(body[76..], (ushort)flags);
        writer.WriteAtom((ushort)RecordType.SlideShowDocInfoAtom, body, version: 1);
    }

    private static void WriteNormalView(RecordWriter writer, NormalViewProperties view)
    {
        writer.BeginContainer((ushort)RecordType.NormalViewSetInfo9, ViewInstance);
        writer.BeginAtom((ushort)RecordType.NormalViewSetInfo9Atom);
        WriteRatio(writer, view.RestoredLeft?.Size ?? new Ratio(15_000));
        WriteRatio(writer, view.RestoredTop?.Size ?? new Ratio(83_000));
        writer.WriteByte((byte)view.EffectiveVerticalBarState);
        writer.WriteByte((byte)view.EffectiveHorizontalBarState);
        writer.WriteByte(view.EffectivePreferSingleView ? (byte)1 : (byte)0);
        writer.WriteByte(view.EffectiveSnapVerticalSplitter ? (byte)2 : (byte)0);
        writer.EndAtom();
        writer.EndContainer();
    }

    // PowerPoint writes the numerator with a minus.
    private static void WriteRatio(RecordWriter writer, Ratio value)
    {
        writer.WriteInt32((int)(-(long)value.Units * (RatioDenominator / 100_000)));
        writer.WriteInt32(RatioDenominator);
    }

    private static void WriteSlideView(RecordWriter writer, ushort instance, CommonSlideViewProperties? view)
    {
        if (view is null)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.SlideViewInfo, instance);
        writer.BeginAtom((ushort)RecordType.SlideViewInfoAtom);
        writer.WriteByte(0);
        writer.WriteByte(view.EffectiveSnapToGrid ? (byte)1 : (byte)0);
        writer.WriteByte(view.EffectiveSnapToObjects ? (byte)1 : (byte)0);
        writer.EndAtom();
        WriteViewInfo(writer, view, isDraft: false);
        foreach (DrawingGuide guide in view.Guides)
        {
            writer.BeginAtom((ushort)RecordType.GuideAtom, instance: GuideInstance);
            writer.WriteUInt32(guide.Orientation == DrawingGuideOrientation.Horizontal ? 0u : 1u);
            writer.WriteInt32(ToInt32(MasterUnits.FromLength(guide.Position)));
            writer.EndAtom();
        }

        writer.EndContainer();
    }

    private static void WriteView(RecordWriter writer, RecordType type, CommonViewProperties? view, bool isDraft)
    {
        if (view is not null)
        {
            writer.BeginContainer((ushort)type, ViewInstance);
            WriteViewInfo(writer, view, isDraft);
            writer.EndContainer();
        }
    }

    private static void WriteViewInfo(RecordWriter writer, CommonViewProperties view, bool isDraft)
    {
        Span<byte> body = stackalloc byte[ViewInfoLength];
        body.Clear();
        ReadOnlySpan<long> scale =
            [view.EffectiveScaleX.Numerator, view.EffectiveScaleX.Denominator, view.EffectiveScaleY.Numerator, view.EffectiveScaleY.Denominator];
        for (int i = 0; i < scale.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(body[(i * sizeof(int))..], ToInt32(scale[i]));
        }

        BinaryPrimitives.WriteInt32LittleEndian(body[40..], ToInt32(view.EffectiveOrigin.X.Emu));
        BinaryPrimitives.WriteInt32LittleEndian(body[44..], ToInt32(view.EffectiveOrigin.Y.Emu));
        body[48] = view.EffectiveVariableScale ? (byte)1 : (byte)0;
        body[49] = isDraft ? (byte)1 : (byte)0;
        writer.WriteAtom((ushort)RecordType.ViewInfoAtom, body);
    }

    private static int ToGrid(Length value)
    {
        return ToInt32((long)Math.Round((double)value.Emu * (576 * 1024) / Length.EmuPerInch, MidpointRounding.AwayFromZero));
    }

    private static int ToInt32(long value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    private static short ToInt16(int value)
    {
        return (short)Math.Clamp(value, 0, short.MaxValue);
    }

    private static string Cut(string text, int length)
    {
        return text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }
}
