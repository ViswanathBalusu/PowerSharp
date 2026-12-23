// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;

namespace PowerSharp.Formats.Ppt.Actions;

/// <summary>
/// Resolves the external hyperlinks of the document (T22.12.02, FR-PPT-191, FR-PPT-192, FR-PPT-196): an <c>ExHyperlinkContainer</c> with the
/// screen tip and the flags of its <c>ExHyperlink9Container</c>.
/// </summary>
internal sealed class ExHyperlinkMapper
{
    private const int TargetInstance = 1;
    private const int LocationInstance = 3;
    private const uint NamedShowReturnFlag = 4;

    private readonly RecordReader _reader;
    private readonly ExternalObjectIndex _objects;
    private readonly Dictionary<uint, (string? ScreenTip, uint Flags)> _extensions = [];
    private readonly Func<uint, Slide?> _slideById;
    private readonly IReadOnlyList<Slide> _slides;
    private readonly SpecialActionMapper _special;

    /// <summary>Initializes the mapper.</summary>
    /// <param name="reader">The reader of the document container, to which the external objects belong.</param>
    /// <param name="objects">The external objects.</param>
    /// <param name="extension">The data of the PP9 tag of the document, or <see langword="null"/>.</param>
    /// <param name="slideById">Gives the slide of a slide identifier, or <see langword="null"/>.</param>
    /// <param name="slides">The slides in their order, for a location whose identifier is not found.</param>
    /// <param name="special">Finds custom shows.</param>
    internal ExHyperlinkMapper(
        RecordReader reader,
        ExternalObjectIndex objects,
        RecordEntry? extension,
        Func<uint, Slide?> slideById,
        IReadOnlyList<Slide> slides,
        SpecialActionMapper special)
    {
        _reader = reader;
        _objects = objects;
        _slideById = slideById;
        _slides = slides;
        _special = special;
        if (extension is not { } data)
        {
            return;
        }

        foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
        {
            if (record.Header.Type == (ushort)RecordType.ExternalHyperlink9 && record.Header.IsContainer)
            {
                ReadExtension(record);
            }
        }
    }

    /// <summary>Maps an external hyperlink.</summary>
    /// <param name="id">The <c>exHyperlinkIdRef</c>.</param>
    /// <param name="kind">How its strings are to be understood.</param>
    /// <returns>The link, or <see langword="null"/> when it cannot be resolved.</returns>
    internal Hyperlink? Map(uint id, PptLinkKind kind)
    {
        if (ActionMap.GetRelativeSlide(kind) is { } relative)
        {
            return relative;
        }

        if (!_objects.TryGet(id, ExternalObjectKind.Hyperlink, out ExternalObjectEntry? entry))
        {
            return null;
        }

        string? target = null;
        string? location = null;
        foreach (RecordEntry child in _reader.Children(entry.Record))
        {
            if (child.Header.Type != (ushort)RecordType.CString)
            {
                continue;
            }

            if (child.Header.Instance == TargetInstance)
            {
                target ??= CStringAtom.Read(_reader, child, out _);
            }
            else if (child.Header.Instance == LocationInstance)
            {
                location ??= CStringAtom.Read(_reader, child, out _);
            }
        }

        (string? screenTip, uint flags) = _extensions.GetValueOrDefault(id);
        Hyperlink? link = kind == PptLinkKind.CustomShow
            ? _special.MapShow(string.IsNullOrEmpty(location) ? target : location, (flags & NamedShowReturnFlag) != 0)
            : Resolve(kind, target, location);
        return link is null || string.IsNullOrEmpty(screenTip) ? link : link with { Tooltip = screenTip };
    }

    /// <summary>Gives the target that PowerPoint writes for a path: an absolute path becomes a <c>file</c> address, everything else stays.</summary>
    /// <param name="path">The path or address.</param>
    /// <returns>The target.</returns>
    internal static string ToTarget(string path)
    {
        bool isDrive = path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
        return isDrive || path.StartsWith(@"\\", StringComparison.Ordinal) ? "file:///" + path : path;
    }

    private Hyperlink? Resolve(PptLinkKind kind, string? target, string? location)
    {
        if (string.IsNullOrEmpty(target))
        {
            return kind == PptLinkKind.Url && !string.IsNullOrEmpty(location) ? Hyperlink.ToUrl("#" + location, allowUnsafeScheme: true) : FindSlide(location);
        }

        string address = ToTarget(target);
        if (!string.IsNullOrEmpty(location))
        {
            address += "#" + location;
        }

        return kind switch
        {
            PptLinkKind.Slide => FindSlide(location) ?? FindSlide(target),
            PptLinkKind.Presentation => Hyperlink.OpenPresentation(address, SlideLocation.TryRead(location, out SlideLocation place) && place.Number > 0 ? place.Number : 1),
            PptLinkKind.File => Hyperlink.OpenFile(address),
            _ => Hyperlink.ToUrl(address, allowUnsafeScheme: true),
        };
    }

    private Slide? SlideAt(int number)
    {
        return number >= 1 && number <= _slides.Count ? _slides[number - 1] : null;
    }

    private Hyperlink? FindSlide(string? location)
    {
        return SlideLocation.TryRead(location, out SlideLocation place) && (_slideById(place.Id) ?? SlideAt(place.Number)) is { } slide ? Hyperlink.ToSlide(slide) : null;
    }

    private void ReadExtension(in RecordEntry container)
    {
        uint? id = null;
        string? screenTip = null;
        uint flags = 0;
        foreach (RecordEntry child in _reader.Children(container))
        {
            switch ((RecordType)child.Header.Type)
            {
                case RecordType.ExternalHyperlinkAtom:
                    id ??= ReadUInt32(child);
                    break;
                case RecordType.CString:
                    screenTip ??= CStringAtom.Read(_reader, child, out _);
                    break;
                case RecordType.ExternalHyperlinkFlagsAtom:
                    flags = ReadUInt32(child) ?? 0;
                    break;
                default:
                    break;
            }
        }

        if (id is { } key)
        {
            _ = _extensions.TryAdd(key, (screenTip, flags));
        }
    }

    private uint? ReadUInt32(in RecordEntry record)
    {
        return _reader.TryGetBody(record, sizeof(uint), out ReadOnlySequence<byte> body) ? DocumentReports.ReadUInt32(body, 0) : null;
    }

    // "identifier,number,title": the number counts from 1 and helps when the identifier is gone.
    private readonly record struct SlideLocation(uint Id, int Number)
    {
        internal static bool TryRead(string? location, out SlideLocation place)
        {
            ReadOnlySpan<char> text = location;
            int comma = text.IndexOf(',');
            bool hasId = uint.TryParse(comma < 0 ? text : text[..comma], NumberStyles.None, CultureInfo.InvariantCulture, out uint id);
            int number = 0;
            if (comma >= 0)
            {
                ReadOnlySpan<char> rest = text[(comma + 1)..];
                int second = rest.IndexOf(',');
                _ = int.TryParse(second < 0 ? rest : rest[..second], NumberStyles.None, CultureInfo.InvariantCulture, out number);
            }

            place = new SlideLocation(id, number);
            return hasId || number > 0;
        }
    }
}
