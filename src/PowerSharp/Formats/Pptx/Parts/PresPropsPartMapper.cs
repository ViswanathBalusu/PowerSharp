// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// Maps the presentation properties part (<c>/ppt/presProps.xml</c>, <c>p:presentationPr</c>, ECMA-376 Part 1 section 19.2.1) to the slide show and print settings of a
/// presentation and back (spec 07 section 5.10, SR-DOM-100 to SR-DOM-103; spec 21 section 5.2, FR-PPTX-137).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>p:showPr</c> becomes <see cref="Presentation.SlideShow"/>: <c>loop</c>, <c>showNarration</c>, <c>showAnimation</c> and <c>useTimings</c> as declared flags;
/// one of <c>p:present</c>, <c>p:browse@showScrollbar</c> and <c>p:kiosk@restart</c> (milliseconds) as the <see cref="SlideShowSettings.Mode"/>; one of <c>p:sldAll</c>,
/// <c>p:sldRg@st@end</c> and <c>p:custShow@id</c> as the <see cref="SlideShowSettings.Range"/>; <c>p:penClr</c> as the pen color. The extensions of the element that the model
/// holds are <c>p14:laserClr</c> ({EC167BDD-8182-4AB7-AECC-EB403E3ABB37}) and <c>p14:showMediaCtrls</c> ({2FDB2607-1784-4EEB-B798-7EB5836EED8A}) ([MS-PPTX] 2.2.4, 2.2.6).
/// <c>p:prnPr</c> becomes <see cref="Presentation.Print"/> with <c>prnWhat</c>, <c>clrMode</c>, <c>hiddenSlides</c>, <c>scaleToFitPaper</c> and <c>frameSlides</c> (SR-DOM-102).
/// </para>
/// <para>
/// <b>Preserved content (SR-DOM-103).</b> <c>p:htmlPubPr</c>, <c>p:webPr</c> and <c>p:clrMru</c> are kept as raw XML at their own place of the child order of the part, with
/// every element, attribute and extension that the model does not hold, on the node that the recorder of the part was created for (the part node of the caller): the
/// extensions of <c>p:presentationPr</c> through the extension list handler, with the order of the file kept. What belongs to <c>p:showPr</c> and <c>p:prnPr</c> (attributes,
/// unknown children, extensions such as <c>p14:browseMode</c> that the model has no home for) is kept on <see cref="Presentation.SlideShow"/> and <see cref="Presentation.Print"/>.
/// Their anchors count the slots of the schema order of their element: <c>p:presentationPr</c> has <c>htmlPubPr</c> 0, <c>webPr</c> 1, <c>prnPr</c> 2, <c>showPr</c> 3, <c>clrMru</c> 4 and
/// <c>extLst</c> 5; <c>p:showPr</c> has the mode 0, the range 1, <c>penClr</c> 2 and <c>extLst</c> 3; <c>p:prnPr</c> has <c>extLst</c> 0 (see <see cref="SettingsGapCursor"/>).
/// </para>
/// <para>
/// <b>Repairs.</b> A token that the schema does not have, a missing required attribute and a range or custom show that cannot be resolved read as the default and are reported
/// (PS0410, PS0411, PS0706): a <c>p:sldRg</c> is clamped to 1 &#8804; <c>st</c> &#8804; <c>end</c>, and a <c>p:custShow</c> whose <c>id</c> names no custom show of the
/// presentation runs all slides. Only the first element of a choice is read; a further one is preserved.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes <c>p:prnPr</c> and <c>p:showPr</c> when the settings declare something, hold preserved content, or were in the file, so a part
/// that carried an empty <c>p:showPr</c> gets one back and a new presentation gets neither. Declared values are written as declared, also when they equal the schema default.
/// A <c>p:showPr</c> always names its mode and its range (<c>p:present</c> and <c>p:sldAll</c> for the defaults), as PowerPoint writes it. The settings of the other mode (the scroll
/// bar of a presenter show, say) are kept in the model but not written.
/// </para>
/// <para>
/// <b>Extension table.</b> The shipped table of <see cref="PptxExtensions"/> lists the two <c>p:showPr</c> extensions as placeholders until the loader wires the mappers in; this
/// mapper owns their delegates (<see cref="ReadLaserColor"/>, <see cref="WriteLaserColor"/>, <see cref="HasLaserColor"/> and the ones of the media controls) and keeps a table of its own
/// with the two rows so that it is complete and testable on its own. <c>p14:browseMode</c> has no home in the model (its status-bar flag is not a setting of
/// <see cref="SlideShowSettings"/>): it is preserved with the other unknown extensions of <c>p:showPr</c>.
/// </para>
/// </remarks>
internal static class PresPropsPartMapper
{
    /// <summary>The URI of the extension that holds the laser pointer color ([MS-PPTX] 2.2.6), upper case with braces.</summary>
    internal const string LaserColorUri = "{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}";

    /// <summary>The URI of the extension that holds the media controls flag ([MS-PPTX] 2.2.4), upper case with braces.</summary>
    internal const string ShowMediaControlsUri = "{2FDB2607-1784-4EEB-B798-7EB5836EED8A}";

    /// <summary>The URI of the browse mode extension ([MS-PPTX] 2.2.6), which the model has no home for and which is preserved.</summary>
    internal const string BrowseModeUri = "{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}";

    private const string P = PptxNames.PresentationMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string PrefixP = "p";
    private const string PrefixA = "a";
    private const string PrefixP14 = "p14";
    private const string PresentationPr = "presentationPr";
    private const string PrnPr = "prnPr";
    private const string ShowPr = "showPr";

    // The slots of the children of p:presentationPr, of p:showPr and of p:prnPr (see SettingsGapCursor).
    private const int SlotHtmlPublish = 0;
    private const int SlotWeb = 1;
    private const int SlotPrint = 2;
    private const int SlotShow = 3;
    private const int SlotRecentColors = 4;
    private const int SlotExtensions = 5;
    private const int ShowSlotMode = 0;
    private const int ShowSlotRange = 1;
    private const int ShowSlotPen = 2;
    private const int ShowSlotExtensions = 3;
    private const int PrintSlotExtensions = 0;

    private static readonly PptxAttributeOrder s_printOrder = new("prnWhat", "clrMode", "hiddenSlides", "scaleToFitPaper", "frameSlides");
    private static readonly PptxAttributeOrder s_showOrder = new("loop", "showNarration", "showAnimation", "useTimings");
    private static readonly PptxAttributeOrder s_browseOrder = new("showScrollbar");
    private static readonly PptxAttributeOrder s_kioskOrder = new("restart");
    private static readonly PptxAttributeOrder s_rangeOrder = new("st", "end");
    private static readonly PptxAttributeOrder s_idOrder = new("id");
    private static readonly PptxAttributeOrder s_valOrder = new("val");

    // The extension table of p:showPr: the two rows that this mapper owns, with their delegates.
    private static readonly PptxExtensionTable s_showExtensions = new(
    [
        new PptxExtensionRow(
            [new PptxExtensionParent(P, ShowPr)],
            LaserColorUri,
            "p14:laserClr",
            P14,
            PptxExtensionStatus.Confirmed,
            "[MS-PPTX] 2.2.6",
            [7],
            ReadLaserColor,
            WriteLaserColor,
            HasLaserColor),
        new PptxExtensionRow(
            [new PptxExtensionParent(P, ShowPr)],
            ShowMediaControlsUri,
            "p14:showMediaCtrls",
            P14,
            PptxExtensionStatus.Confirmed,
            "[MS-PPTX] 2.2.4",
            [7],
            ReadShowMediaControls,
            WriteShowMediaControls,
            HasShowMediaControls),
    ]);

    private static readonly ExtensionListHandler s_showExtensionList = new(s_showExtensions);

    // The element hand-off table without rows: the children are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The order of the extensions of each node as read, for the write (FR-PPTX-104): by the node that holds the preserved extensions.
    private static readonly ConditionalWeakTable<ModelNode, ExtensionListLayout> s_layouts = new();

    // A p:showPr that was read without its choice of mode or of range keeps it that way while the value is the default (TR-PPTX-002).
    private static readonly ConditionalWeakTable<SlideShowSettings, AbsentChoices> s_absent = new();

    private sealed record AbsentChoices(bool Mode, bool Range);

    /// <summary>Gets the extension table of <c>p:showPr</c> with the two rows that this mapper owns.</summary>
    internal static PptxExtensionTable ShowExtensions => s_showExtensions;

    /// <summary>Reads the presentation properties part into the slide show and print settings of <paramref name="presentation"/> (SR-DOM-100 to SR-DOM-103).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.SlideShow"/> and <see cref="Presentation.Print"/> are filled.</param>
    /// <param name="recorder">The recorder of the part, created for the part node of the caller, which receives what belongs to <c>p:presentationPr</c> itself.</param>
    /// <remarks>A root element that is not <c>p:presentationPr</c> is reported with PS2108 and nothing is read; the caller keeps the part as an unknown part.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(recorder);

        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return;
            }
        }

        if (!string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, PresentationPr, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return;
        }

        ModelNode partNode = recorder.Target;
        var state = new ReadState(context, reader, presentation, recorder, partNode);
        using (recorder.Enter(partNode, state.Cursor.Map))
        {
            // The element has no attribute in the schema: whatever is there is kept.
            _ = recorder.RecordUnknownAttributes(static (_, _) => false);
            _ = s_noRows.ReadChildren(context, reader, PartKind.PresentationProperties, presentation, state.OnChild);
        }
    }

    /// <summary>Writes the presentation properties part (SR-DOM-100 to SR-DOM-103): the root element, <c>p:prnPr</c> and <c>p:showPr</c> when they have content, and what was preserved.</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.SlideShow"/> and <see cref="Presentation.Print"/> are written.</param>
    /// <param name="partNode">The node that holds what was preserved on <c>p:presentationPr</c> itself (the target of the recorder of the read), or <see langword="null"/> for none.</param>
    /// <param name="showRange">The range of the show for a save of a part of the slides, or <see langword="null"/> for the one of the presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Presentation presentation, ModelNode? partNode = null, SlideShowRange? showRange = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(presentation);

        PrintSettings print = presentation.Print;
        SlideShowSettings show = presentation.SlideShow;
        bool writePrint = NeedsPrint(print);
        bool writeShow = NeedsShow(show);
        if (partNode is not null)
        {
            _ = emitter.Plan(partNode);
        }

        if (writePrint)
        {
            _ = emitter.Plan(print);
        }

        if (writeShow)
        {
            _ = emitter.Plan(show);
        }

        var namespaces = new NamespaceOrder(PrefixP, P);
        if (writeShow)
        {
            if (show.PenColor is not null || show.LaserColor is not null)
            {
                _ = namespaces.UseKnown(PrefixA);
            }

            if (show.LaserColor is not null || show.ShowMediaControls is not null)
            {
                _ = namespaces.UseKnown(PrefixP14);
            }
        }

        DeclareExtensionNamespaces(namespaces, PptxExtensions.Default, presentation);
        emitter.StartRoot(writer, PresentationPr, namespaces);
        if (partNode is not null)
        {
            _ = emitter.WriteAttributes(writer.Writer, partNode);
        }

        // The children of the part in schema order; the gap in front of a slot holds what was preserved in front of the child with that slot.
        WriteGap(emitter, writer, partNode, SlotHtmlPublish);
        WriteGap(emitter, writer, partNode, SlotWeb);
        WriteGap(emitter, writer, partNode, SlotPrint);
        if (writePrint)
        {
            WritePrint(writer, emitter, print);
        }

        WriteGap(emitter, writer, partNode, SlotShow);
        if (writeShow)
        {
            WriteShow(writer, emitter, show, showRange);
        }

        WriteGap(emitter, writer, partNode, SlotRecentColors);
        WriteGap(emitter, writer, partNode, SlotExtensions);
        ExtensionListLayout? layout = null;
        if (partNode is not null)
        {
            _ = s_layouts.TryGetValue(partNode, out layout);
        }

        _ = ExtensionListHandler.Default.Write(
            writer,
            PrefixP,
            P,
            PresentationPr,
            presentation,
            partNode is null ? [] : partNode.Preserved,
            layout,
            emitter.WritePreserved);
        WriteGap(emitter, writer, partNode, SlotExtensions + 1);
        writer.EndElement();
        writer.Complete();
    }

    // ---- extensions of p:showPr -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads <c>p14:laserClr</c> ({EC167BDD-…}) into <see cref="SlideShowSettings.LaserColor"/>; the first <c>p14:laserClr</c> of the extension is used.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="SlideShowSettings"/> that own the extension list.</param>
    internal static void ReadLaserColor(PptxReadContext context, PptxPartReader reader, object owner)
    {
        var show = (SlideShowSettings)owner;
        var values = new PptxValueReader(context, reader);
        bool taken = false;
        _ = s_noRows.ReadChildren(
            context,
            reader,
            PartKind.PresentationProperties,
            owner,
            (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                if (!taken && string.Equals(child.Namespace, P14, StringComparison.Ordinal) && string.Equals(child.LocalName, "laserClr", StringComparison.Ordinal))
                {
                    taken = true;
                    show.LaserColor = DrawingColorReader.ReadChoice(r, values);
                }
            });
    }

    /// <summary>Writes the content of the extension {EC167BDD-…}: <c>p14:laserClr</c> with the color.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="SlideShowSettings"/>.</param>
    internal static void WriteLaserColor(PptxXmlWriter writer, object owner)
    {
        var show = (SlideShowSettings)owner;
        writer.StartElement(PrefixP14, "laserClr");
        if (show.LaserColor is { } color)
        {
            DrawingColorWriter.WriteChoice(writer, color);
        }

        writer.EndElement();
    }

    /// <summary>Tells whether the settings declare a laser color.</summary>
    /// <param name="owner">The <see cref="SlideShowSettings"/>.</param>
    /// <returns><see langword="true"/> when <see cref="SlideShowSettings.LaserColor"/> is set.</returns>
    internal static bool HasLaserColor(object owner)
    {
        return ((SlideShowSettings)owner).LaserColor is not null;
    }

    /// <summary>Reads <c>p14:showMediaCtrls</c> ({2FDB2607-…}) into <see cref="SlideShowSettings.ShowMediaControls"/>; a missing <c>val</c> reads as <see langword="true"/>.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="SlideShowSettings"/> that own the extension list.</param>
    internal static void ReadShowMediaControls(PptxReadContext context, PptxPartReader reader, object owner)
    {
        var show = (SlideShowSettings)owner;
        var values = new PptxValueReader(context, reader);
        bool taken = false;
        _ = s_noRows.ReadChildren(
            context,
            reader,
            PartKind.PresentationProperties,
            owner,
            (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                if (!taken && string.Equals(child.Namespace, P14, StringComparison.Ordinal) && string.Equals(child.LocalName, "showMediaCtrls", StringComparison.Ordinal))
                {
                    taken = true;
                    show.ShowMediaControls = values.TryReadBoolean("val", out bool value) ? value : true;
                }
            });
    }

    /// <summary>Writes the content of the extension {2FDB2607-…}: <c>p14:showMediaCtrls</c> with its <c>val</c>.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="SlideShowSettings"/>.</param>
    internal static void WriteShowMediaControls(PptxXmlWriter writer, object owner)
    {
        var show = (SlideShowSettings)owner;
        writer.StartElement(PrefixP14, "showMediaCtrls", s_valOrder);
        writer.WriteBoolean("val", show.ShowMediaControls ?? true);
        writer.EndElement();
    }

    /// <summary>Tells whether the settings declare the media controls flag.</summary>
    /// <param name="owner">The <see cref="SlideShowSettings"/>.</param>
    /// <returns><see langword="true"/> when <see cref="SlideShowSettings.ShowMediaControls"/> is set.</returns>
    internal static bool HasShowMediaControls(object owner)
    {
        return ((SlideShowSettings)owner).ShowMediaControls is not null;
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------------------------

    private static bool NeedsPrint(PrintSettings print)
    {
        return print.What is not null || print.ColorMode is not null || print.PrintHiddenSlides is not null || print.ScaleToFitPaper is not null
            || print.FrameSlides is not null || print.HasPreserved || SettingsPartSupport.WasInFile(print);
    }

    private static bool NeedsShow(SlideShowSettings show)
    {
        return show.Mode != SlideShowMode.Presenter || show.Range.Kind != SlideShowRangeKind.All || show.Loop is not null || show.ShowNarration is not null
            || show.ShowAnimation is not null || show.UseTimings is not null || show.PenColor is not null || show.LaserColor is not null
            || show.ShowMediaControls is not null || show.HasPreserved || SettingsPartSupport.WasInFile(show);
    }

    private static void WriteGap(PreservedXmlEmitter emitter, PptxXmlWriter writer, ModelNode? node, int gap)
    {
        if (node is not null)
        {
            _ = emitter.WriteGap(writer.Writer, node, gap);
        }
    }

    // A registered extension of p:presentationPr writes elements of its own namespace: the root has to declare it (FR-PPTX-061).
    private static void DeclareExtensionNamespaces(NamespaceOrder namespaces, PptxExtensionTable table, object owner)
    {
        foreach (PptxExtensionRow row in table.GetRows(P, PresentationPr))
        {
            if (row.Write is not null && (row.IsPresent is null || row.IsPresent(owner)) && row.ElementNamespace is { } elementNamespace
                && PptxNameTable.GetCanonicalPrefix(elementNamespace) is { } prefix)
            {
                _ = namespaces.Use(prefix, elementNamespace);
            }
        }
    }

    private static void WritePrint(PptxXmlWriter writer, PreservedXmlEmitter emitter, PrintSettings print)
    {
        writer.StartElement(PrefixP, PrnPr, s_printOrder);
        if (print.What is { } what)
        {
            writer.WriteAttribute("prnWhat", PrintAlbumTokens.ToToken(what));
        }

        if (print.ColorMode is { } mode)
        {
            writer.WriteAttribute("clrMode", PrintAlbumTokens.ToToken(mode));
        }

        if (print.PrintHiddenSlides is { } hidden)
        {
            writer.WriteBoolean("hiddenSlides", hidden);
        }

        if (print.ScaleToFitPaper is { } scale)
        {
            writer.WriteBoolean("scaleToFitPaper", scale);
        }

        if (print.FrameSlides is { } frame)
        {
            writer.WriteBoolean("frameSlides", frame);
        }

        _ = emitter.WriteAttributes(writer.Writer, print);
        _ = emitter.WriteGap(writer.Writer, print, PrintSlotExtensions);
        _ = s_layouts.TryGetValue(print, out ExtensionListLayout? layout);
        _ = ExtensionListHandler.Default.Write(writer, PrefixP, P, PrnPr, print, print.Preserved, layout, emitter.WritePreserved);
        _ = emitter.WriteGap(writer.Writer, print, PrintSlotExtensions + 1);
        writer.EndElement();
    }

    private static void WriteShow(PptxXmlWriter writer, PreservedXmlEmitter emitter, SlideShowSettings show, SlideShowRange? showRange)
    {
        writer.StartElement(PrefixP, ShowPr, s_showOrder);
        if (show.Loop is { } loop)
        {
            writer.WriteBoolean("loop", loop);
        }

        if (show.ShowNarration is { } narration)
        {
            writer.WriteBoolean("showNarration", narration);
        }

        if (show.ShowAnimation is { } animation)
        {
            writer.WriteBoolean("showAnimation", animation);
        }

        if (show.UseTimings is { } timings)
        {
            writer.WriteBoolean("useTimings", timings);
        }

        _ = emitter.WriteAttributes(writer.Writer, show);
        _ = emitter.WriteGap(writer.Writer, show, ShowSlotMode);
        _ = s_absent.TryGetValue(show, out AbsentChoices? absent);
        if (absent is not { Mode: true } || show.Mode != SlideShowMode.Presenter)
        {
            WriteMode(writer, show);
        }

        _ = emitter.WriteGap(writer.Writer, show, ShowSlotRange);
        if (absent is not { Range: true } || (showRange ?? show.Range).Kind != SlideShowRangeKind.All)
        {
            WriteRange(writer, show, showRange);
        }
        _ = emitter.WriteGap(writer.Writer, show, ShowSlotPen);
        if (show.PenColor is { } pen)
        {
            writer.StartElement(PrefixP, "penClr");
            DrawingColorWriter.WriteChoice(writer, pen);
            writer.EndElement();
        }

        _ = emitter.WriteGap(writer.Writer, show, ShowSlotExtensions);
        _ = s_layouts.TryGetValue(show, out ExtensionListLayout? layout);
        _ = s_showExtensionList.Write(writer, PrefixP, P, ShowPr, show, show.Preserved, layout, emitter.WritePreserved);
        _ = emitter.WriteGap(writer.Writer, show, ShowSlotExtensions + 1);
        writer.EndElement();
    }

    private static void WriteMode(PptxXmlWriter writer, SlideShowSettings show)
    {
        switch (show.Mode)
        {
            case SlideShowMode.Browsed:
                writer.StartElement(PrefixP, "browse", s_browseOrder);
                if (show.ShowScrollbar is { } scrollbar)
                {
                    writer.WriteBoolean("showScrollbar", scrollbar);
                }

                break;
            case SlideShowMode.Kiosk:
                writer.StartElement(PrefixP, "kiosk", s_kioskOrder);
                if (show.KioskRestart is { } restart)
                {
                    // A file stores whole milliseconds (SlideShowSettings.KioskRestart).
                    writer.WriteInt64("restart", restart.Ticks / TimeSpan.TicksPerMillisecond);
                }

                break;
            default:
                writer.StartElement(PrefixP, "present");
                break;
        }

        writer.EndElement();
    }

    private static void WriteRange(PptxXmlWriter writer, SlideShowSettings show, SlideShowRange? showRange)
    {
        SlideShowRange range = showRange ?? show.Range;
        switch (range.Kind)
        {
            case SlideShowRangeKind.Slides:
                writer.StartElement(PrefixP, "sldRg", s_rangeOrder);
                writer.WriteInt32("st", range.Start);
                writer.WriteInt32("end", range.End);
                break;
            case SlideShowRangeKind.CustomShow:
                writer.StartElement(PrefixP, "custShow", s_idOrder);
                writer.WriteInt64("id", range.Show!.Id);
                break;
            default:
                writer.StartElement(PrefixP, "sldAll");
                break;
        }

        writer.EndElement();
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly ModelNode _partNode;
        private readonly PptxValueReader _values;
        private bool _printSeen;
        private bool _showSeen;
        private bool _extensionsSeen;
        private bool _modeSeen;
        private bool _rangeSeen;
        private bool _penSeen;
        private bool _showExtensionsSeen;
        private bool _printExtensionsSeen;

        public ReadState(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder, ModelNode partNode)
        {
            _context = context;
            _reader = reader;
            _presentation = presentation;
            _recorder = recorder;
            _partNode = partNode;
            _values = new PptxValueReader(context, reader);
        }

        public SettingsGapCursor Cursor { get; } = new();

        // A child of p:presentationPr: the settings elements are read, the others are kept where they stand.
        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                switch (child.LocalName)
                {
                    case "htmlPubPr":
                        Cursor.Preserve(_recorder, in child, reader, SlotHtmlPublish);
                        return;
                    case "webPr":
                        Cursor.Preserve(_recorder, in child, reader, SlotWeb);
                        return;
                    case "clrMru":
                        Cursor.Preserve(_recorder, in child, reader, SlotRecentColors);
                        return;
                    case PrnPr when !_printSeen:
                        _printSeen = true;
                        ReadPrint();
                        Cursor.Known(SlotPrint);
                        return;
                    case PrnPr:
                        Cursor.Preserve(_recorder, in child, reader, -1);
                        return;
                    case ShowPr when !_showSeen:
                        _showSeen = true;
                        ReadShow();
                        Cursor.Known(SlotShow);
                        return;
                    case ShowPr:
                        Cursor.Preserve(_recorder, in child, reader, -1);
                        return;
                    case PptxNames.ExtLst when !_extensionsSeen:
                        _extensionsSeen = true;
                        s_layouts.AddOrUpdate(_partNode, ExtensionListHandler.Default.Read(_context, reader, _recorder, P, PresentationPr, _presentation));
                        Cursor.Known(SlotExtensions);
                        return;
                    case PptxNames.ExtLst:
                        Cursor.Preserve(_recorder, in child, reader, -1);
                        return;
                    default:
                        break;
                }
            }

            Cursor.Preserve(_recorder, in child, reader, -1);
        }

        // ---- p:prnPr -------------------------------------------------------------------------------------------------------------------------------------

        private void ReadPrint()
        {
            PrintSettings print = _presentation.Print;
            if (_reader.GetAttribute("prnWhat") is { } whatText)
            {
                if (PrintAlbumTokens.TryParse(whatText, out PrintWhat what))
                {
                    print.What = what;
                }
                else
                {
                    SettingsPartSupport.ReportInvalid(_context, _reader, "prnWhat");
                }
            }

            if (_reader.GetAttribute("clrMode") is { } modeText)
            {
                if (PrintAlbumTokens.TryParse(modeText, out PrintColorMode mode))
                {
                    print.ColorMode = mode;
                }
                else
                {
                    SettingsPartSupport.ReportInvalid(_context, _reader, "clrMode");
                }
            }

            if (_values.TryReadBoolean("hiddenSlides", out bool flag))
            {
                print.PrintHiddenSlides = flag;
            }

            if (_values.TryReadBoolean("scaleToFitPaper", out flag))
            {
                print.ScaleToFitPaper = flag;
            }

            if (_values.TryReadBoolean("frameSlides", out flag))
            {
                print.FrameSlides = flag;
            }

            SettingsPartSupport.NoteElement(print);
            _printExtensionsSeen = false;
            using (_recorder.Enter(print, Cursor.Map))
            using (Cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "prnWhat" or "clrMode" or "hiddenSlides" or "scaleToFitPaper" or "frameSlides");
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.PresentationProperties, print, OnPrintChild);
            }

            if (print.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(print);
            }
        }

        private void OnPrintChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (!_printExtensionsSeen && string.Equals(child.Namespace, P, StringComparison.Ordinal) && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
            {
                _printExtensionsSeen = true;
                PrintSettings print = _presentation.Print;
                s_layouts.AddOrUpdate(print, ExtensionListHandler.Default.Read(_context, reader, _recorder, P, PrnPr, print));
                Cursor.Known(PrintSlotExtensions);
                return;
            }

            Cursor.Preserve(_recorder, in child, reader, -1);
        }

        // ---- p:showPr ------------------------------------------------------------------------------------------------------------------------------------

        private void ReadShow()
        {
            SlideShowSettings show = _presentation.SlideShow;
            if (_values.TryReadBoolean("loop", out bool flag))
            {
                show.Loop = flag;
            }

            if (_values.TryReadBoolean("showNarration", out flag))
            {
                show.ShowNarration = flag;
            }

            if (_values.TryReadBoolean("showAnimation", out flag))
            {
                show.ShowAnimation = flag;
            }

            if (_values.TryReadBoolean("useTimings", out flag))
            {
                show.UseTimings = flag;
            }

            SettingsPartSupport.NoteElement(show);
            _modeSeen = false;
            _rangeSeen = false;
            _penSeen = false;
            _showExtensionsSeen = false;
            using (_recorder.Enter(show, Cursor.Map))
            using (Cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "loop" or "showNarration" or "showAnimation" or "useTimings");
                _ = s_noRows.ReadChildren(_context, _reader, PartKind.PresentationProperties, show, OnShowChild);
            }

            s_absent.AddOrUpdate(show, new AbsentChoices(!_modeSeen, !_rangeSeen));

            if (show.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(show);
            }
        }

        private void OnShowChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            SlideShowSettings show = _presentation.SlideShow;
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                switch (child.LocalName)
                {
                    case "present" or "browse" or "kiosk":
                        if (_modeSeen)
                        {
                            Cursor.Preserve(_recorder, in child, reader, -1);
                            return;
                        }

                        _modeSeen = true;
                        ReadMode(show, child.LocalName);
                        Cursor.Known(ShowSlotMode);
                        return;
                    case "sldAll" or "sldRg" or "custShow":
                        if (_rangeSeen)
                        {
                            Cursor.Preserve(_recorder, in child, reader, -1);
                            return;
                        }

                        _rangeSeen = true;
                        ReadRange(show, child.LocalName);
                        Cursor.Known(ShowSlotRange);
                        return;
                    case "penClr":
                        if (_penSeen)
                        {
                            Cursor.Preserve(_recorder, in child, reader, -1);
                            return;
                        }

                        _penSeen = true;
                        show.PenColor = DrawingColorReader.ReadChoice(reader, _values);
                        Cursor.Known(ShowSlotPen);
                        return;
                    case PptxNames.ExtLst:
                        if (_showExtensionsSeen)
                        {
                            Cursor.Preserve(_recorder, in child, reader, -1);
                            return;
                        }

                        _showExtensionsSeen = true;
                        s_layouts.AddOrUpdate(show, s_showExtensionList.Read(_context, reader, _recorder, P, ShowPr, show));
                        Cursor.Known(ShowSlotExtensions);
                        return;
                    default:
                        break;
                }
            }

            Cursor.Preserve(_recorder, in child, reader, -1);
        }

        private void ReadMode(SlideShowSettings show, string element)
        {
            switch (element)
            {
                case "browse":
                    show.Mode = SlideShowMode.Browsed;
                    if (_values.TryReadBoolean("showScrollbar", out bool scrollbar))
                    {
                        show.ShowScrollbar = scrollbar;
                    }

                    break;
                case "kiosk":
                    show.Mode = SlideShowMode.Kiosk;
                    if (_values.TryReadInteger("restart", 0, uint.MaxValue, out long restart))
                    {
                        // Whole milliseconds, exact in ticks.
                        show.KioskRestart = TimeSpan.FromTicks(restart * TimeSpan.TicksPerMillisecond);
                    }

                    break;
                default:
                    show.Mode = SlideShowMode.Presenter;
                    break;
            }
        }

        // SR-DOM-100: a range is 1 <= st <= end; a custom show is the one of the presentation with the ID. Anything else reads as all slides (PS0410, PS0706).
        private void ReadRange(SlideShowSettings show, string element)
        {
            switch (element)
            {
                case "sldRg":
                    bool hasStart = _values.TryReadInteger("st", 1, int.MaxValue, out long start, required: true);
                    bool hasEnd = _values.TryReadInteger("end", 1, int.MaxValue, out long end, required: true);
                    if (!hasStart && !hasEnd)
                    {
                        show.Range = SlideShowRange.All;
                        return;
                    }

                    long first = hasStart ? start : 1;
                    long last = hasEnd ? end : first;
                    if (last < first)
                    {
                        SettingsPartSupport.ReportInvalid(_context, _reader, "end");
                        last = first;
                    }

                    show.Range = SlideShowRange.FromSlides((int)first, (int)last);
                    break;
                case "custShow":
                    if (_values.TryReadInteger("id", 0, uint.MaxValue, out long id, required: true)
                        && _presentation.CustomShows.FindById((uint)id) is { } customShow)
                    {
                        show.Range = SlideShowRange.FromCustomShow(customShow);
                    }
                    else
                    {
                        _reader.Report(DiagnosticDescriptors.CustomShowRepaired);
                        show.Range = SlideShowRange.All;
                    }

                    break;
                default:
                    show.Range = SlideShowRange.All;
                    break;
            }
        }
    }
}
