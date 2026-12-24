// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Writes the sections of a presentation as markers of the round trip (T23.19.01, FR-ODP-410): ODF has no sections, so a page holds a <c>ps:section</c> element for
/// each section that begins with it.
/// </summary>
/// <remarks>
/// A section without slides is written before the one that follows it, on the same page, and after the slides of the last page (<c>ps:after</c>) when none follows.
/// </remarks>
internal sealed class SectionMarkerWriter
{
    /// <summary>The name of the marker element.</summary>
    internal const string ElementName = "section";

    private readonly Dictionary<Slide, List<(Section Section, bool IsAfter)>> _markers = new(ReferenceEqualityComparer.Instance);

    private SectionMarkerWriter()
    {
    }

    /// <summary>Plans the markers.</summary>
    /// <param name="sections">The sections, or <see langword="null"/> when there are none.</param>
    /// <param name="slides">The slides that are written, in their order.</param>
    /// <returns>The writer, or <see langword="null"/> when there is nothing to mark.</returns>
    public static SectionMarkerWriter? Create(SectionCollection? sections, IReadOnlyList<Slide> slides)
    {
        ArgumentNullException.ThrowIfNull(slides);
        if (sections is not { Count: > 0 } || slides.Count == 0)
        {
            return null;
        }

        var written = new HashSet<Slide>(slides, ReferenceEqualityComparer.Instance);
        var writer = new SectionMarkerWriter();
        var waiting = new List<(Section Section, bool IsAfter)>();
        foreach (Section section in sections)
        {
            Slide? first = null;
            foreach (Slide slide in section.Slides)
            {
                if (written.Contains(slide))
                {
                    first = slide;
                    break;
                }
            }

            waiting.Add((section, false));
            if (first is not null)
            {
                writer._markers.Add(first, waiting);
                waiting = [];
            }
        }

        if (waiting.Count > 0)
        {
            Slide last = slides[^1];
            if (!writer._markers.TryGetValue(last, out List<(Section Section, bool IsAfter)>? list))
            {
                list = [];
                writer._markers.Add(last, list);
            }

            foreach ((Section section, _) in waiting)
            {
                list.Add((section, true));
            }
        }

        return writer;
    }

    /// <summary>Writes the markers of a page as its children.</summary>
    /// <param name="xml">The writer, in the page.</param>
    /// <param name="slide">The slide of the page.</param>
    public void Write(XmlWriter xml, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(slide);
        if (!_markers.TryGetValue(slide, out List<(Section Section, bool IsAfter)>? list))
        {
            return;
        }

        foreach ((Section section, bool isAfter) in list)
        {
            MasterPageWriter.Start(xml, OdfNamespace.PowerSharp, ElementName);
            MasterPageWriter.Attribute(xml, OdfNamespace.PowerSharp, "name", OdfMetaWriter.XmlSafe(section.Name));
            MasterPageWriter.Attribute(xml, OdfNamespace.PowerSharp, "id", section.Id.ToString("B", CultureInfo.InvariantCulture));
            if (isAfter)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.PowerSharp, "after", "true");
            }

            xml.WriteEndElement();
        }
    }
}
