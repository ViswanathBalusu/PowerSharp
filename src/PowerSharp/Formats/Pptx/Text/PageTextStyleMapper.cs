// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Connects the mappers of the text styles to the page parts: <c>p:txStyles</c> of a slide master (<see cref="MasterTextStylesMapper"/>) and <c>p:notesStyle</c> of a notes master
/// (<see cref="NotesStyleMapper"/>). <see cref="CommonSlideDataMapper"/> calls it at the schema position of the element.
/// </summary>
internal static class PageTextStyleMapper
{
    /// <summary>Reads the text style element of a page, when the page has a place for it.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of a child of the root.</param>
    /// <param name="page">The page.</param>
    /// <param name="recorder">The recorder of the part.</param>
    /// <param name="options">The options of the read, for the hosts of the part.</param>
    /// <returns><see langword="true"/> when the element was read; <see langword="false"/>, before anything was read, for another element or page.</returns>
    internal static bool TryRead(PptxReadContext context, PptxPartReader reader, SlideBase page, PreservedXmlRecorder recorder, PageReadOptions options)
    {
        switch (page)
        {
            case SlideMaster master when string.Equals(reader.LocalName, PptxNames.TxStyles, StringComparison.Ordinal):
                MasterTextStylesMapper.Read(context, reader, master.TextStyles, recorder, options.HyperlinkHost, options.BlipHost);
                return true;
            case NotesMaster notes when string.Equals(reader.LocalName, PptxNames.NotesStyle, StringComparison.Ordinal):
                NotesStyleMapper.Read(context, reader, notes, recorder, options.HyperlinkHost, options.BlipHost);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Tells whether an element is the text style element of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="localName">The local name of the element, in the PresentationML namespace.</param>
    /// <returns><see langword="true"/> when <see cref="Write"/> writes it.</returns>
    internal static bool IsMapped(SlideBase page, string localName)
    {
        return page switch
        {
            SlideMaster => string.Equals(localName, PptxNames.TxStyles, StringComparison.Ordinal),
            NotesMaster => string.Equals(localName, PptxNames.NotesStyle, StringComparison.Ordinal),
            _ => false,
        };
    }

    /// <summary>Lists the nodes of the text styles of a page that can hold preserved content.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The nodes.</returns>
    internal static IEnumerable<ModelNode> NodesOf(SlideBase page)
    {
        if (page is SlideMaster master)
        {
            yield return master.TextStyles;
        }

        foreach (ListStyle style in StylesOf(page))
        {
            foreach (ModelNode node in ListStyleMapper.NodesOf(style))
            {
                yield return node;
            }
        }
    }

    /// <summary>Plans what the text styles of a page keep, before the root of the part is written.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="page">The page.</param>
    internal static void Plan(PreservedXmlEmitter emitter, SlideBase page)
    {
        foreach (ModelNode node in NodesOf(page))
        {
            _ = emitter.Plan(node);
        }
    }

    /// <summary>Registers the namespaces that the links and picture bullets of the text styles use on the root of the part.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="page">The page.</param>
    internal static void RegisterNamespaces(NamespaceOrder namespaces, SlideBase page)
    {
        foreach (ListStyle style in StylesOf(page))
        {
            TextBodyWriter.RegisterListStyle(namespaces, style);
        }
    }

    /// <summary>Writes the text style element of a page, which writes nothing when the page has none.</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="page">The page.</param>
    /// <param name="options">The options of the write, for the hosts of the part.</param>
    internal static void Write(PageWriteSession session, SlideBase page, PageWriteOptions options)
    {
        switch (page)
        {
            case SlideMaster master:
                MasterTextStylesMapper.Write(session.Writer, master.TextStyles, session.Emitter, options.HyperlinkHost, options.BlipHost);
                break;
            case NotesMaster notes:
                NotesStyleMapper.Write(session.Writer, notes, session.Emitter, options.HyperlinkHost, options.BlipHost);
                break;
            default:
                break;
        }
    }

    private static ListStyle[] StylesOf(SlideBase page)
    {
        return page switch
        {
            SlideMaster master => [master.TitleStyle, master.BodyStyle, master.OtherStyle],
            NotesMaster notes => [notes.NotesStyle],
            _ => [],
        };
    }
}
