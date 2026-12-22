// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>What <c>p14:media</c> says.</summary>
/// <param name="Target">The media.</param>
/// <param name="Trim">The trim.</param>
/// <param name="Fade">The fade.</param>
/// <param name="Bookmarks">The bookmarks, sorted by time.</param>
internal sealed record OfficeMedia(MediaTarget Target, MediaTrim Trim, MediaFade Fade, ReadOnlyCollection<MediaBookmark> Bookmarks)
{
    /// <summary>Gets what a frame without the element has.</summary>
    public static OfficeMedia None { get; } = new(default, default, default, ReadOnlyCollection<MediaBookmark>.Empty);
}

/// <summary>Reads <c>p14:media</c> of the extension list of <c>p:nvPr</c> ([MS-PPTX] <c>CT_Media</c>, SR-MED-006 to SR-MED-009, T15.02.02).</summary>
internal static class Office2010MediaReader
{
    /// <summary>The namespace of the PowerPoint 2010 extensions.</summary>
    internal const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    /// <summary>The largest time in milliseconds that a <see cref="TimeSpan"/> holds.</summary>
    private const double MaxMilliseconds = long.MaxValue / TimeSpan.TicksPerMillisecond;

    /// <summary>Gets whether a payload of <c>p:nvPr</c> is the extension with <c>p14:media</c>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for an extension with its URI.</returns>
    public static bool IsMediaExtension(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Kind == PreservedKind.Extension
            && payload.ExtensionUri is { } uri
            && string.Equals(uri.Trim('{', '}'), PicReader.MediaExtensionUri.Trim('{', '}'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the extension.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="payload">The extension.</param>
    /// <param name="partName">The part, for diagnostics.</param>
    /// <param name="location">The place of the frame, for diagnostics.</param>
    /// <param name="resolve">Gives what a relationship leads to.</param>
    /// <returns>What the element says; the times that cannot be read are left out and reported.</returns>
    public static OfficeMedia Read(PptxReadContext context, PreservedPayload payload, string? partName, DiagnosticLocation location, Func<string?, MediaTarget> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        using PptxPartReader reader = GraphicDataXml.Open(context, payload, partName, location);
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == P14 && reader.LocalName == "media")
            {
                return ReadMedia(context, reader, resolve);
            }

            _ = reader.ReadRawElement(out _);
        }

        return OfficeMedia.None;
    }

    /// <summary>Decodes a time of the PowerPoint 2010 schema: a number of milliseconds that may have decimals.</summary>
    /// <param name="milliseconds">The number.</param>
    /// <param name="time">The time, in the 100 ns units that hold the four decimals that PowerPoint writes.</param>
    /// <returns><see langword="true"/> when the number is a time.</returns>
    internal static bool TryConvert(double milliseconds, out TimeSpan time)
    {
        bool isTime = milliseconds is >= 0 and < MaxMilliseconds;
        time = isTime ? TimeSpan.FromTicks((long)Math.Round(milliseconds * TimeSpan.TicksPerMillisecond)) : default;
        return isTime;
    }

    private static OfficeMedia ReadMedia(PptxReadContext context, PptxPartReader reader, Func<string?, MediaTarget> resolve)
    {
        MediaTarget target = resolve(reader.GetAttribute("embed", PptxNames.Relationships));
        if (!target.IsMedia && resolve(reader.GetAttribute("link", PptxNames.Relationships)) is { State: not MediaTargetState.None } link)
        {
            target = link;
        }

        var values = new PptxValueReader(context, reader);
        var trim = default(MediaTrim);
        var fade = default(MediaFade);
        var bookmarks = new List<MediaBookmark>();
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == P14)
            {
                switch (reader.LocalName)
                {
                    case "trim":
                        trim = new MediaTrim(ReadTime(values, reader, "st") ?? default, ReadTime(values, reader, "end") ?? default);
                        break;
                    case "fade":
                        fade = new MediaFade(ReadTime(values, reader, "in") ?? default, ReadTime(values, reader, "out") ?? default);
                        break;
                    case "bmkLst":
                        ReadBookmarks(values, reader, bookmarks);
                        continue;
                    default:
                        break;
                }
            }

            _ = reader.ReadRawElement(out _);
        }

        // A stable sort: bookmarks of one time stay in the order of the file.
        ReadOnlyCollection<MediaBookmark> sorted = bookmarks.Count == 0 ? OfficeMedia.None.Bookmarks : new([.. System.Linq.Enumerable.OrderBy(bookmarks, static bookmark => bookmark.Time)]);
        return new OfficeMedia(target, trim, fade, sorted);
    }

    private static void ReadBookmarks(PptxValueReader values, PptxPartReader reader, List<MediaBookmark> bookmarks)
    {
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == P14 && reader.LocalName == "bmk"
                && reader.GetAttribute("name") is { Length: > 0 } name
                && ReadTime(values, reader, "time") is { } time)
            {
                bookmarks.Add(new MediaBookmark(name, time));
            }

            _ = reader.ReadRawElement(out _);
        }
    }

    // A number outside the range is reported as one, and gives no time.
    private static TimeSpan? ReadTime(PptxValueReader values, PptxPartReader reader, string attribute)
    {
        if (!values.TryReadDouble(attribute, out double milliseconds))
        {
            return null;
        }

        if (TryConvert(milliseconds, out TimeSpan time))
        {
            return time;
        }

        reader.Report(
            DiagnosticDescriptors.ValueOutOfRangeClamped,
            default,
            string.Create(CultureInfo.InvariantCulture, $"media:{attribute}:{milliseconds}"));
        return null;
    }
}
