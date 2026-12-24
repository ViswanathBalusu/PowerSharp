// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf;

/// <summary>Reads the section markers that <see cref="SectionMarkerWriter"/> writes and makes the sections of them (T23.19.01, FR-ODP-410).</summary>
/// <remarks>
/// The pages may have been moved, copied or removed by another program since. Each section holds the slides from its marker to the next one, so every slide is in
/// one section whatever happened; slides before the first marker are in a default section.
/// </remarks>
internal sealed class SectionMarkerReader
{
    // A name is shown in a list; a longer one is no name that a save wrote.
    private const int MaxNameLength = 4096;

    private readonly Presentation _presentation;
    private readonly OperationScope _scope;
    private readonly List<Marker> _markers = [];

    /// <summary>Initializes a reader.</summary>
    /// <param name="presentation">The presentation that is loaded.</param>
    /// <param name="scope">The operation.</param>
    public SectionMarkerReader(Presentation presentation, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(scope);
        _presentation = presentation;
        _scope = scope;
    }

    /// <summary>Reads a child of a page when it is a marker.</summary>
    /// <param name="reader">The reader on the element; it is after the element when the result is <see langword="true"/>.</param>
    /// <param name="slide">The slide of the page.</param>
    /// <returns><see langword="true"/> when the element was a marker.</returns>
    public bool TryRead(XmlReader reader, Slide slide)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slide);
        if (!OdfNamespaces.IsElement(reader, OdfNamespace.PowerSharp, SectionMarkerWriter.ElementName))
        {
            return false;
        }

        string name = OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "name") ?? string.Empty;
        _ = Guid.TryParseExact(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "id"), "B", out Guid id);
        bool isAfter = OdfBoolean.TryParse(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "after"), out bool after) && after;
        _markers.Add(new Marker(slide, name.Length > MaxNameLength ? name[..MaxNameLength] : name, id, isAfter));
        reader.Skip();
        return true;
    }

    /// <summary>Makes the sections, once every slide is attached.</summary>
    /// <returns>The number of sections.</returns>
    public int Complete()
    {
        if (_markers.Count == 0)
        {
            return 0;
        }

        SectionCollection sections = _presentation.Sections;
        sections.Limits = _scope.Limits;
        int end = _presentation.Slides.Count;
        int[] starts = new int[_markers.Count];
        for (int i = 0; i < starts.Length; i++)
        {
            starts[i] = _presentation.Slides.IndexOf(_markers[i].Slide) + (_markers[i].IsAfter ? 1 : 0);
        }

        if (starts[0] > 0)
        {
            Section first = sections.CreateSection(SectionCollection.DefaultSectionName);
            first.SetRun(0, starts[0]);
            sections.AttachLastForRead(first);
        }

        for (int i = 0; i < starts.Length; i++)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            Section section = sections.CreateSection(_markers[i].Id, _markers[i].Name, out _);
            section.SetRun(starts[i], (i + 1 < starts.Length ? starts[i + 1] : end) - starts[i]);
            sections.AttachLastForRead(section);
        }

        return sections.Count;
    }

    private sealed record Marker(Slide Slide, string Name, Guid Id, bool IsAfter);
}
