// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A link of a range of the text; the ranges of one list do not overlap and are in order.</summary>
/// <param name="Begin">The first character.</param>
/// <param name="End">The position behind the last character.</param>
/// <param name="Link">The link.</param>
internal readonly record struct TextLink(int Begin, int End, Hyperlink Link);

/// <summary>
/// Maps the interactive ranges of a text to run hyperlinks (T22.06.06, FR-PPT-107). It reads the actions that text can have: jumps, macros,
/// programs, and hyperlinks to addresses and to slides of the presentation.
/// </summary>
internal sealed class TextInteractiveMapper
{
    private const byte MacroAction = 1;
    private const byte ProgramAction = 2;
    private const byte JumpAction = 3;
    private const byte HyperlinkAction = 4;
    private const byte OleAction = 5;
    private const byte MediaAction = 6;
    private const byte SlideNumberLink = 7;
    private const byte UrlLink = 8;
    private const byte PresentationLink = 9;
    private const byte FileLink = 10;
    private const int TargetInstance = 1;
    private const int LocationInstance = 3;

    private readonly RecordReader _documentReader;
    private readonly ExternalObjectIndex _objects;
    private readonly Func<uint, Slide?> _slideById;
    private readonly IReadOnlyList<Slide> _slides;
    private readonly DiagnosticsReporter _reporter;

    /// <summary>Initializes the mapper.</summary>
    /// <param name="documentReader">The reader of the document container, to which the external objects belong.</param>
    /// <param name="objects">The external objects.</param>
    /// <param name="slideById">Gives the slide of a slide identifier, or <see langword="null"/>.</param>
    /// <param name="slides">The slides in their order, for a location whose identifier is not found.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal TextInteractiveMapper(
        RecordReader documentReader, ExternalObjectIndex objects, Func<uint, Slide?> slideById, IReadOnlyList<Slide> slides, DiagnosticsReporter reporter)
    {
        _documentReader = documentReader;
        _objects = objects;
        _slideById = slideById;
        _slides = slides;
        _reporter = reporter;
    }

    /// <summary>Reads the links of a text.</summary>
    /// <param name="source">The text.</param>
    /// <param name="textLength">The number of characters.</param>
    /// <param name="mouseOver">Whether the links of the pointer are read rather than those of a click.</param>
    /// <returns>The links in order; where two ranges overlap, the one that begins first keeps its characters.</returns>
    internal List<TextLink> Read(TextSource source, int textLength, bool mouseOver)
    {
        var links = new List<TextLink>();
        foreach (InteractiveRange range in source.Links)
        {
            if (range.IsMouseOver == mouseOver && range.Begin < textLength && Map(source.Reader, range.Info) is { } link)
            {
                links.Add(new TextLink(range.Begin, Math.Min(range.End, textLength), link));
            }
        }

        links.Sort(static (a, b) => a.Begin.CompareTo(b.Begin));
        var result = new List<TextLink>(links.Count);
        int end = 0;
        foreach (TextLink link in links)
        {
            int begin = Math.Max(link.Begin, end);
            if (link.End > begin)
            {
                result.Add(link with { Begin = begin });
                end = link.End;
            }
        }

        return result;
    }

    /// <summary>Maps an <c>InteractiveInfo</c> container.</summary>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    /// <returns>The link, or <see langword="null"/> when it does nothing or cannot be resolved (PS2223).</returns>
    internal Hyperlink? Map(RecordReader reader, in RecordEntry container)
    {
        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.InteractiveInfoAtom, 16, out _, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        var cursor = new TextAtomCursor(TextAtomCursor.ToSpan(body));
        _ = cursor.ReadUInt32();
        uint hyperlinkId = cursor.ReadUInt32();
        byte action = cursor.ReadByte();
        byte verb = cursor.ReadByte();
        byte jump = cursor.ReadByte();
        _ = cursor.ReadByte();
        byte kind = cursor.ReadByte();
        switch (action)
        {
            case MacroAction:
                return ReadName(reader, container) is { Length: > 0 } macro ? Hyperlink.RunMacro(macro) : null;
            case ProgramAction:
                return ReadName(reader, container) is { Length: > 0 } program ? Hyperlink.RunProgram(program) : null;
            case JumpAction:
                return MapJump(jump);
            case HyperlinkAction:
                Hyperlink? link = MapExternal(hyperlinkId, kind);
                if (link is null)
                {
                    DocumentReports.Report(_reporter, DiagnosticDescriptors.OutlineTextReferenceOrHyperlinkLocation, container.Offset, "hyperlink");
                }

                return link;
            case OleAction:
                return Hyperlink.InvokeOleVerb(verb);
            case MediaAction:
                return Hyperlink.StartStopMedia;
            default:
                return null;
        }
    }

    private static string? ReadName(RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.CString)
            {
                return CStringAtom.Read(reader, child, out _);
            }
        }

        return null;
    }

    private static Hyperlink? MapJump(byte jump)
    {
        return jump switch
        {
            1 => Hyperlink.NextSlide,
            2 => Hyperlink.PreviousSlide,
            3 => Hyperlink.FirstSlide,
            4 => Hyperlink.LastSlide,
            5 => Hyperlink.LastViewedSlide,
            6 => Hyperlink.EndShow,
            _ => null,
        };
    }

    private Hyperlink? MapExternal(uint id, byte kind)
    {
        if (!_objects.TryGet(id, ExternalObjectKind.Hyperlink, out ExternalObjectEntry? entry))
        {
            return null;
        }

        string? target = null;
        string? location = null;
        foreach (RecordEntry child in _documentReader.Children(entry.Record))
        {
            if (child.Header.Type != (ushort)RecordType.CString)
            {
                continue;
            }

            if (child.Header.Instance == TargetInstance)
            {
                target ??= CStringAtom.Read(_documentReader, child, out _);
            }
            else if (child.Header.Instance == LocationInstance)
            {
                location ??= CStringAtom.Read(_documentReader, child, out _);
            }
        }

        if (string.IsNullOrEmpty(target))
        {
            return kind == UrlLink && !string.IsNullOrEmpty(location) ? Hyperlink.ToUrl("#" + location, allowUnsafeScheme: true) : FindSlide(location);
        }

        return kind switch
        {
            SlideNumberLink => FindSlide(location) ?? FindSlide(target),
            PresentationLink => Hyperlink.OpenPresentation(target),
            FileLink => Hyperlink.OpenFile(target),
            _ => Hyperlink.ToUrl(string.IsNullOrEmpty(location) ? target : target + "#" + location, allowUnsafeScheme: true),
        };
    }

    // A location of a slide is "identifier,number,title"; the number, from 1, helps when the identifier is gone.
    private Hyperlink? FindSlide(string? location)
    {
        if (string.IsNullOrEmpty(location))
        {
            return null;
        }

        ReadOnlySpan<char> text = location;
        int comma = text.IndexOf(',');
        ReadOnlySpan<char> first = comma < 0 ? text : text[..comma];
        if (uint.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) && _slideById(id) is { } slide)
        {
            return Hyperlink.ToSlide(slide);
        }

        if (comma < 0)
        {
            return null;
        }

        ReadOnlySpan<char> rest = text[(comma + 1)..];
        int second = rest.IndexOf(',');
        ReadOnlySpan<char> number = second < 0 ? rest : rest[..second];
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index >= 1 && index <= _slides.Count
            ? Hyperlink.ToSlide(_slides[index - 1])
            : null;
    }
}
