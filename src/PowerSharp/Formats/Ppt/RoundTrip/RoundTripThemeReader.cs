// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>Reads the themes and color maps that PowerPoint 2007 and later keep in PPT files (FR-PPT-281, FR-PPT-282).</summary>
internal static class RoundTripThemeReader
{
    /// <summary>Gives a master the theme that its records hold.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the master.</param>
    /// <param name="master">The slide master, notes master or handout master.</param>
    /// <returns>Whether the master has the theme; otherwise it has the default theme or the one it had.</returns>
    internal static bool ReadTheme(RoundTripPayloads payloads, RoundTripRecordSet records, SlideBase master)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(master);
        if (records.Find(RecordType.RoundTripTheme12Atom) is not { } record)
        {
            return false;
        }

        bool isRead = payloads.Read(record.Offset, "theme", () =>
        {
            RoundTripPackage package = payloads.Open(records.GetContent(record));
            if (FindPart(package, "theme") is not { } part)
            {
                return null;
            }

            var sources = new ThemePartSources();
            ThemePartWiring.Read(
                payloads.Context,
                [new MasterThemeBinding(master, part.Name, part)],
                sources,
                images: new ThemeImages(package.Images, master.HomePresentation));
            return sources.TryGet(master, out LoadedThemePart? loaded) ? loaded : null;
        }) is not null;
        payloads.Use.Themes += isRead ? 1 : 0;
        return isRead;
    }

    /// <summary>Reads the theme override of a slide, layout or notes page. The record is there without one too, as a package without a theme part.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the page.</param>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The override, or <see langword="null"/>.</returns>
    internal static ThemeOverride? ReadOverride(RoundTripPayloads payloads, RoundTripRecordSet records, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(records);
        if (records.Find(RecordType.RoundTripTheme12Atom) is not { } record
            || payloads.Read(record.Offset, "theme override", () => payloads.Open(records.GetContent(record))) is not { } package
            || FindPart(package, "themeOverride") is not { } part)
        {
            return null;
        }

        return payloads.Read(
            record.Offset,
            "theme override",
            () => ThemeOverridePartMapper.Read(payloads.Context, part, new ThemePartSources(), images: new ThemeImages(package.Images, presentation)));
    }

    /// <summary>Reads the color map of a master.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the master.</param>
    /// <returns>The map, or <see langword="null"/>.</returns>
    internal static ColorMap? ReadColorMap(RoundTripPayloads payloads, RoundTripRecordSet records)
    {
        return ReadMap(payloads, records, "clrMap", reader =>
        {
            var map = new ColorMap();
            ColorMapMapper.ReadAttributes(reader, map, payloads.Context.Scope.Diagnostics);
            return map;
        });
    }

    /// <summary>Reads the color map with which a slide or notes page replaces the one of its master.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the page.</param>
    /// <returns>The map, or <see langword="null"/> for the one of the master.</returns>
    internal static ColorMap? ReadColorMapOverride(RoundTripPayloads payloads, RoundTripRecordSet records)
    {
        return ReadMap(payloads, records, "clrMapOvr", reader => ColorMapMapper.ReadOverride(reader, payloads.Context.Scope.Diagnostics));
    }

    private static ColorMap? ReadMap(RoundTripPayloads payloads, RoundTripRecordSet records, string root, Func<XmlReader, ColorMap?> read)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(records);
        if (records.Find(RecordType.RoundTripColorMapping12Atom) is not { } record)
        {
            return null;
        }

        // A map of the master is a result too, so it comes in a box.
        return payloads.Read(
            record.Offset,
            "color map",
            () => payloads.ReadXml(
                records.GetContent(record),
                reader => string.Equals(reader.LocalName, root, StringComparison.Ordinal) ? Tuple.Create(read(reader)) : null))?.Item1;
    }

    // The root part is a theme manager, which has no content; its relationships lead to the theme.
    private static PartGraphNode? FindPart(RoundTripPackage package, string type)
    {
        return package.Find("officeDocument") is { } manager ? RoundTripPackage.Find(manager, type) : package.Find(type);
    }
}
