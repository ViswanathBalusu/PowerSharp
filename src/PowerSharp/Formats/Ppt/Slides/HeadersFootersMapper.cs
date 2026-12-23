// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>The content of a <c>HeadersFootersContainer</c> ([MS-PPT] section 2.4.15), T22.05.04.</summary>
internal sealed record HeadersFooters
{
    private const int DateFlag = 1 << 0;
    private const int TodayFlag = 1 << 1;
    private const int UserDateFlag = 1 << 2;
    private const int SlideNumberFlag = 1 << 3;
    private const int HeaderFlag = 1 << 4;
    private const int FooterFlag = 1 << 5;

    /// <summary>The instance of the container with the settings of the slides.</summary>
    internal const int SlidesInstance = 3;

    /// <summary>The instance of the container with the settings of notes pages and handouts.</summary>
    internal const int NotesInstance = 4;

    /// <summary>Gets the settings of a page that no container describes: nothing is shown.</summary>
    internal static HeadersFooters None { get; } = new();

    /// <summary>Gets the format of the automatic date, 0 to 12.</summary>
    internal int DateFormat { get; init; }

    /// <summary>Gets a value indicating whether the date is shown.</summary>
    internal bool HasDate { get; init; }

    /// <summary>Gets a value indicating whether the date is that of today.</summary>
    internal bool HasTodayDate { get; init; }

    /// <summary>Gets a value indicating whether the date is the text <see cref="UserDate"/>.</summary>
    internal bool HasUserDate { get; init; }

    /// <summary>Gets a value indicating whether the slide number is shown.</summary>
    internal bool HasSlideNumber { get; init; }

    /// <summary>Gets a value indicating whether the header is shown.</summary>
    internal bool HasHeader { get; init; }

    /// <summary>Gets a value indicating whether the footer is shown.</summary>
    internal bool HasFooter { get; init; }

    /// <summary>Gets the fixed date, or <see langword="null"/>.</summary>
    internal string? UserDate { get; init; }

    /// <summary>Gets the header text, or <see langword="null"/>.</summary>
    internal string? Header { get; init; }

    /// <summary>Gets the footer text, or <see langword="null"/>.</summary>
    internal string? Footer { get; init; }

    /// <summary>Reads a container.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The container.</param>
    /// <returns>The settings; values of strings that the container does not hold are <see langword="null"/>.</returns>
    internal static HeadersFooters Read(RecordReader reader, in RecordEntry container)
    {
        HeadersFooters result = None;
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.HeadersFootersAtom && reader.TryGetBody(child, 4, out ReadOnlySequence<byte> body))
            {
                uint value = DocumentReports.ReadUInt32(body, 0);
                int flags = (int)(value >> 16);
                result = result with
                {
                    DateFormat = (int)(value & 0xFFFF),
                    HasDate = (flags & DateFlag) != 0,
                    HasTodayDate = (flags & TodayFlag) != 0,
                    HasUserDate = (flags & UserDateFlag) != 0,
                    HasSlideNumber = (flags & SlideNumberFlag) != 0,
                    HasHeader = (flags & HeaderFlag) != 0,
                    HasFooter = (flags & FooterFlag) != 0,
                };
            }
            else if (child.Header.Type == (ushort)RecordType.CString)
            {
                string text = CStringAtom.Read(reader, child, out _);
                result = child.Header.Instance switch
                {
                    0 => result with { UserDate = text },
                    1 => result with { Header = text },
                    2 => result with { Footer = text },
                    _ => result,
                };
            }
        }

        return result;
    }

    /// <summary>Finds the container of an instance among the children of a container and reads it.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="parent">The document, slide or notes container.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>The settings, or <see langword="null"/> when there is no such container.</returns>
    internal static HeadersFooters? Find(RecordReader reader, in RecordEntry parent, int instance)
    {
        foreach (RecordEntry child in reader.Children(parent))
        {
            if (child.Header.Type == (ushort)RecordType.HeadersFooters && child.Header.Instance == instance)
            {
                return Read(reader, child);
            }
        }

        return null;
    }
}

/// <summary>
/// Applies header and footer settings to a page (T22.05.04, FR-PPT-250). In files of PowerPoint 97 to 2003 the items lie on the master only and the
/// settings show them; the model has a placeholder on every page that shows one, so the items that the page does not have yet are made from its layout or
/// master.
/// </summary>
internal static class HeadersFootersMapper
{
    /// <summary>Shows the items that the settings ask for.</summary>
    /// <param name="settings">The settings that govern the page.</param>
    /// <param name="target">The items of the page.</param>
    /// <param name="page">The page: a slide or a notes page.</param>
    internal static void Apply(HeadersFooters settings, SlideHeaderFooter target, SlideBase page)
    {
        if (settings.HasSlideNumber && CanShow(page, PlaceholderType.SlideNumber))
        {
            target.SetSlideNumberVisible(true);
        }

        if (settings.HasFooter && CanShow(page, PlaceholderType.Footer))
        {
            target.FooterText = TextBodyFiller.ToRunText(settings.Footer ?? string.Empty);
        }

        if (settings.HasHeader && page is NotesSlide && CanShow(page, PlaceholderType.Header))
        {
            target.HeaderText = TextBodyFiller.ToRunText(settings.Header ?? string.Empty);
        }

        if (settings.HasDate && CanShow(page, PlaceholderType.DateTime))
        {
            target.DateTime = settings.HasUserDate && !settings.HasTodayDate
                ? DateTimeItem.Fixed(TextBodyFiller.ToRunText(settings.UserDate ?? string.Empty))
                : DateTimeItem.Auto(MetaCharacterMapper.ToFieldType(settings.DateFormat));
        }
    }

    private static bool CanShow(SlideBase page, PlaceholderType type)
    {
        return HeaderFooterItems.Find(page, type).Count == 0 && HeaderFooterItems.FindSource(page, type, HeaderFooterSeams.Default) is AutoShape;
    }
}
