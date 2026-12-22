// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>What the read of the <c>p:clrMapOvr</c> or <c>p:clrMap</c> of a page kept for the save.</summary>
/// <param name="ElementAttributes">The attributes of <c>p:clrMapOvr</c>, which the schema does not have; they are payloads of the page.</param>
/// <param name="ChoiceAttributes">The attributes of <c>a:masterClrMapping</c>, which the schema does not have; they are payloads of the page.</param>
internal sealed record PageColorMapLayout(ImmutableArray<PreservedPayload> ElementAttributes, ImmutableArray<PreservedPayload> ChoiceAttributes)
{
    /// <summary>Gets the layout of an element without unknown attributes.</summary>
    public static PageColorMapLayout Plain { get; } = new([], []);

    /// <summary>Tells whether a payload of the page is an attribute of the color map element and not of the root.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsAttribute(PreservedPayload payload)
    {
        return Contains(ElementAttributes, payload) || Contains(ChoiceAttributes, payload);
    }

    internal static bool Contains(IReadOnlyList<PreservedPayload> payloads, PreservedPayload payload)
    {
        foreach (PreservedPayload candidate in payloads)
        {
            if (candidate.IsSameEntryAs(payload))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Connects <see cref="ColorMapMapper"/> to the page parts (SR-THM-030 to SR-THM-032): <c>p:clrMap</c> of a slide master, notes master or handout master is its <c>ColorMap</c>, and
/// <c>p:clrMapOvr</c> of a slide, layout or notes slide its <c>ColorMapOverride</c>.
/// </summary>
/// <remarks>
/// What the schema does not have is kept where it was: the unknown attributes and the children (<c>a:extLst</c>) of a mapping on its <see cref="ColorMap"/>, those of <c>p:clrMapOvr</c> and
/// <c>a:masterClrMapping</c>, which have no node, on the page, at two gaps of their own. A master is always written with its map, which the schema requires, and a page without an override
/// with <c>a:masterClrMapping</c>, as PowerPoint does (SR-THM-032), unless it was read from a part without <c>p:clrMapOvr</c>, so that an edit elsewhere changes nothing here.
/// </remarks>
internal static class PageColorMapMapper
{
    private const string A = PptxNames.DrawingMl;
    private const string MasterMapping = "masterClrMapping";
    private const string OverrideMapping = "overrideClrMapping";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly Func<string, string, bool> s_isMapAttribute = static (namespaceUri, localName) => namespaceUri.Length == 0 && ColorMapMapper.IsAttribute(localName);

    /// <summary>Reads the element that the reader is on, <c>p:clrMap</c> or <c>p:clrMapOvr</c>, into the page.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag.</param>
    /// <param name="page">The page.</param>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="recorder">The recorder of the part.</param>
    /// <param name="unknownChild">What keeps an unknown child in the frame that is open.</param>
    /// <param name="overrideGap">The gap of the page for the unknown children of <c>p:clrMapOvr</c>; the next gap is the one of <c>a:masterClrMapping</c>.</param>
    /// <returns>What the save needs.</returns>
    internal static PageColorMapLayout Read(
        PptxReadContext context,
        PptxPartReader reader,
        SlideBase page,
        PartKind kind,
        PreservedXmlRecorder recorder,
        PptxUnhandledChildHandler unknownChild,
        int overrideGap)
    {
        if (MapOf(page) is { } map)
        {
            ReadMap(context, reader, map, kind, recorder, unknownChild);
            return PageColorMapLayout.Plain;
        }

        ImmutableArray<PreservedPayload> before = AttributesOf(page);
        ImmutableArray<PreservedPayload> elementAttributes;
        ImmutableArray<PreservedPayload> choiceAttributes = [];
        bool chosen = false;
        using (recorder.Enter(page, _ => overrideGap))
        {
            _ = recorder.RecordUnknownAttributes(static (_, _) => false);
            elementAttributes = [.. AttributesOf(page).RemoveAll(payload => PageColorMapLayout.Contains(before, payload))];
            _ = s_noRows.ReadChildren(context, reader, kind, page, OnChoice);
        }

        if (!chosen)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.ColorMapRepaired, reader.CurrentLocation());
        }

        return new PageColorMapLayout(elementAttributes, choiceAttributes);

        void OnChoice(in PptxUnhandledChild child, PptxPartReader childReader)
        {
            if (!chosen && string.Equals(child.Namespace, A, StringComparison.Ordinal))
            {
                if (string.Equals(child.LocalName, OverrideMapping, StringComparison.Ordinal))
                {
                    chosen = true;
                    var map = new ColorMap();
                    SetOverride(page, map);
                    ReadMap(context, childReader, map, kind, recorder, unknownChild);
                    return;
                }

                if (string.Equals(child.LocalName, MasterMapping, StringComparison.Ordinal))
                {
                    chosen = true;
                    ImmutableArray<PreservedPayload> known = AttributesOf(page);
                    using (recorder.Enter(page, _ => overrideGap + 1))
                    {
                        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
                        choiceAttributes = [.. AttributesOf(page).RemoveAll(payload => PageColorMapLayout.Contains(known, payload))];
                        _ = s_noRows.ReadChildren(context, childReader, kind, page, unknownChild);
                    }

                    return;
                }
            }

            unknownChild(in child, childReader);
        }
    }

    /// <summary>Plans what the maps of a page keep, before the root of the part is written.</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="page">The page.</param>
    internal static void Plan(PageWriteSession session, SlideBase page)
    {
        if (Of(page) is { HasPreserved: true } map)
        {
            _ = session.Save.Plan(session.Emitter, map);
        }
    }

    /// <summary>Writes the <c>p:clrMap</c> of a master or the <c>p:clrMapOvr</c> of another page.</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="page">The page.</param>
    /// <param name="layout">What the read of the page kept, or <see langword="null"/>.</param>
    /// <param name="isLoaded">Whether the page was read from a part: then one that had no <c>p:clrMapOvr</c> gets none while it has no override.</param>
    /// <param name="overrideGap">The gap that the read was given.</param>
    internal static void Write(PageWriteSession session, SlideBase page, PageColorMapLayout? layout, bool isLoaded, int overrideGap)
    {
        PptxXmlWriter writer = session.Writer;
        if (MapOf(page) is { } map)
        {
            WriteMap(session, "p", PptxNames.ClrMap, map);
            return;
        }

        if (isLoaded && layout is null && OverrideOf(page) is null)
        {
            return;
        }

        layout ??= PageColorMapLayout.Plain;
        writer.StartElement("p", PptxNames.ClrMapOvr);
        _ = session.Emitter.WriteAttributes(writer.Writer, page, payload => PageColorMapLayout.Contains(layout.ElementAttributes, payload));
        if (OverrideOf(page) is { } own)
        {
            WriteMap(session, "a", OverrideMapping, own);
        }
        else
        {
            writer.StartElement("a", MasterMapping);
            _ = session.Emitter.WriteAttributes(writer.Writer, page, payload => PageColorMapLayout.Contains(layout.ChoiceAttributes, payload));
            _ = session.WriteGap(page, overrideGap + 1);
            writer.EndElement();
        }

        _ = session.WriteGap(page, overrideGap);
        writer.EndElement();
    }

    /// <summary>Gets the map of a master, or the override of another page, or <see langword="null"/>.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The map.</returns>
    internal static ColorMap? Of(SlideBase page)
    {
        return MapOf(page) ?? OverrideOf(page);
    }

    private static void ReadMap(PptxReadContext context, PptxPartReader reader, ColorMap map, PartKind kind, PreservedXmlRecorder recorder, PptxUnhandledChildHandler unknownChild)
    {
        ColorMapMapper.ReadAttributes(reader, map, context.Scope.Diagnostics, reader.CurrentLocation());
        using (recorder.Enter(map, static _ => 0))
        {
            _ = recorder.RecordUnknownAttributes(s_isMapAttribute);
            _ = s_noRows.ReadChildren(context, reader, kind, map, unknownChild);
        }
    }

    private static void WriteMap(PageWriteSession session, string prefix, string localName, ColorMap map)
    {
        PptxXmlWriter writer = session.Writer;
        writer.StartElement(prefix, localName);
        ColorMapMapper.WriteAttributes(writer, map);
        _ = session.Emitter.WriteAttributes(writer.Writer, map);
        _ = session.WriteGap(map, 0);
        writer.EndElement();
    }

    private static ImmutableArray<PreservedPayload> AttributesOf(SlideBase page)
    {
        return [.. page.Preserved.GetOfKind(PreservedAnchorKind.Attributes)];
    }

    private static ColorMap? MapOf(SlideBase page)
    {
        return page switch
        {
            SlideMaster master => master.ColorMap,
            NotesMaster notes => notes.ColorMap,
            HandoutMaster handout => handout.ColorMap,
            _ => null,
        };
    }

    private static ColorMap? OverrideOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.ColorMapOverride,
            SlideLayout layout => layout.ColorMapOverride,
            NotesSlide notes => notes.ColorMapOverride,
            _ => null,
        };
    }

    private static void SetOverride(SlideBase page, ColorMap map)
    {
        switch (page)
        {
            case Slide slide:
                slide.ColorMapOverride = map;
                break;
            case SlideLayout layout:
                layout.ColorMapOverride = map;
                break;
            case NotesSlide notes:
                notes.ColorMapOverride = map;
                break;
        }
    }
}
