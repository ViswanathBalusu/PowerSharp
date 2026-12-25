// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// Maps the view properties part (<c>/ppt/viewProps.xml</c>, <c>p:viewPr</c>, ECMA-376 Part 1 section 19.2.1.28) to <see cref="Presentation.ViewProperties"/> and back
/// (spec 07 section 5.9, SR-DOM-090 to SR-DOM-095; spec 21 section 5.2, FR-PPTX-137).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>p:viewPr@lastView</c> and <c>@showComments</c> become <see cref="ViewProperties.LastView"/> and <see cref="ViewProperties.ShowComments"/>;
/// <c>p:normalViewPr</c> (<c>showOutlineIcons</c>, <c>snapVertSplitter</c>, <c>vertBarState</c>, <c>horzBarState</c>, <c>preferSingleView</c> and <c>restoredLeft</c>, <c>restoredTop</c> with
/// <c>sz</c> and <c>autoAdjust</c>) becomes <see cref="ViewProperties.Normal"/>; <c>p:slideViewPr</c> and <c>p:notesViewPr</c> become <see cref="ViewProperties.Slide"/> and
/// <see cref="ViewProperties.Notes"/> through their <c>p:cSldViewPr</c> (<c>snapToGrid</c>, <c>snapToObjects</c>, <c>showGuides</c>, <c>p:cViewPr</c>, <c>p:guideLst</c>); <c>p:outlineViewPr</c> becomes
/// <see cref="ViewProperties.Outline"/> with the collapse state of the slides of <c>p:sldLst</c>; <c>p:notesTextViewPr</c> and <c>p:sorterViewPr</c> (<c>showFormatting</c>) become
/// <see cref="ViewProperties.NotesText"/> and <see cref="ViewProperties.Sorter"/>; <c>p:gridSpacing</c> becomes <see cref="ViewProperties.GridSpacing"/>. <c>p:cViewPr</c> (<c>varScale</c>,
/// <c>p:scale/a:sx/a:sy</c> with <c>n</c> and <c>d</c> kept as written, <c>p:origin@x@y</c>) maps to the members of <see cref="CommonViewProperties"/>.
/// </para>
/// <para>
/// <b>Guides (SR-DOM-092, SR-DOM-093).</b> <c>p:guide@orient@pos</c> (<c>vert</c> by default; the position in master units of 1/576 inch) becomes a
/// <see cref="DrawingGuide"/>. The presentation-level lists <c>p15:sldGuideLst</c> and <c>p15:notesGuideLst</c> of <c>p:presentation</c> (extensions {EFAFB233-…} and {2D200454-…} of [MS-PPTX]
/// 2.2.11) carry the same guides with an ID, a name, a color and the user-drawn flag. When a presentation has such a list it takes precedence over <c>p:guideLst</c>, whatever the order in which the parts
/// are read: <see cref="Mapping.GuideListMapper"/> replaces the guides and marks the view (<see cref="MarkGuidesFromList"/>), and a later read of <c>p:guideLst</c> leaves them alone. The writer
/// writes both forms, <c>p:guideLst</c> here and the <c>p15</c> lists through that mapper.
/// </para>
/// <para>
/// <b>Preserved content.</b> Elements, attributes and extension lists of the schema that the model has no member for are kept on the node of the element: unknown children of every container
/// that has a node of its own (<c>p:viewPr</c>, <c>p:normalViewPr</c>, <c>p:slideViewPr</c>, <c>p:cSldViewPr</c>, <c>p:cViewPr</c>, <c>p:outlineViewPr</c>, <c>p:sldLst</c>, <c>p:notesTextViewPr</c>,
/// <c>p:sorterViewPr</c>, <c>p:notesViewPr</c>) in front of the known child they stood in front of (see <see cref="SettingsGapCursor"/>, whose slots are listed in the code), the extension list
/// of <c>p:viewPr</c> through the extension list handler (the table has no <c>p:viewPr</c> row, so every extension is kept), and the unknown attributes of the one element that carries the
/// attributes of the node. What is unknown in the elements that
/// have no node (<c>p:scale</c>, <c>p:origin</c>, <c>p:restoredLeft</c>, <c>p:guide</c>, <c>p:sld</c>, the wrappers of a node and their like) is kept on the node with the path of its element
/// (<see cref="ValueElementContent"/>): a guide is known by its orientation and position, an outline entry by its slide.
/// </para>
/// <para>
/// <b>Repairs.</b> A token that the schema does not have is reported (PS0410) and reads as the default. A <c>p:sld</c> whose relationship cannot be resolved to a slide is dropped and reported
/// (PS0410). A <c>CT_Ratio</c> with a zero denominator is kept as written and reported once per part (PS0430). A second element where the schema allows one is preserved.
/// </para>
/// <para>
/// <b>Writing.</b> The schema requires <c>p:cViewPr</c> with <c>p:scale</c> and <c>p:origin</c>, and <c>p:normalViewPr</c> with <c>p:restoredLeft</c> and <c>p:restoredTop</c>, so the writer
/// writes them with the values of PowerPoint for a new presentation (scale 1/1, origin 0/0, 15.62% and 94.66%) when the model declares none. Declared values are written as declared.
/// A <c>p:sld</c> is written only for a slide that the caller can name a relationship ID for.
/// </para>
/// </remarks>
internal static class ViewPropsPartMapper
{
    private const string P = PptxNames.PresentationMl;
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string PrefixP = "p";
    private const string PrefixA = "a";
    private const string PrefixR = "r";
    private const string PrefixP15 = "p15";
    private const string ViewPr = "viewPr";

    // The slots of the children of each container (see SettingsGapCursor): the container bases of one node are 0, 100, 200 and 300.
    private const int SlotNormal = 0;
    private const int SlotSlide = 1;
    private const int SlotOutline = 2;
    private const int SlotNotesText = 3;
    private const int SlotSorter = 4;
    private const int SlotNotes = 5;
    private const int SlotGridSpacing = 6;
    private const int SlotExtensions = 7;
    private const int BaseCommonSlide = 100;
    private const int BaseCommonView = 200;
    private const int BaseSlideList = 300;
    private const int SlotCommonView = BaseCommonSlide;
    private const int SlotGuideList = BaseCommonSlide + 1;
    private const int SlotScale = BaseCommonView;
    private const int SlotOrigin = BaseCommonView + 1;

    // The anchors of a slide or notes view follow its guides, which are its known children (PreservedContent): they are numbered from this base plus the current number of guides, so that
    // a guide that is added or removed moves every slot the same way and the writer finds each slot again by adding the count of that time.
    private const int GuideBias = 1_000_000;

    // The values that PowerPoint writes for a new presentation when the sizes of the restored panes are not declared (ST_PositiveFixedPercentage in 1000ths of a percent).
    private const int DefaultRestoredLeft = 15_620;
    private const int DefaultRestoredTop = 94_660;

    private static readonly PptxAttributeOrder s_rootOrder = new("lastView", "showComments");
    private static readonly PptxAttributeOrder s_normalOrder = new("showOutlineIcons", "snapVertSplitter", "vertBarState", "horzBarState", "preferSingleView");
    private static readonly PptxAttributeOrder s_restoredOrder = new("sz", "autoAdjust");
    private static readonly PptxAttributeOrder s_commonSlideOrder = new("snapToGrid", "snapToObjects", "showGuides");
    private static readonly PptxAttributeOrder s_commonViewOrder = new("varScale");
    private static readonly PptxAttributeOrder s_ratioOrder = new("n", "d");
    private static readonly PptxAttributeOrder s_originOrder = new("x", "y");
    private static readonly PptxAttributeOrder s_guideOrder = new("orient", "pos");
    private static readonly PptxAttributeOrder s_slideEntryOrder = new("r:id", "collapse");
    private sealed record FiledGuides(List<(DrawingGuideOrientation, Length)> Filed, List<(DrawingGuideOrientation, Length)> Loaded);

    private static readonly PptxAttributeOrder s_sorterOrder = new("showFormatting");
    private static readonly PptxAttributeOrder s_gridOrder = new("cx", "cy");

    // The element hand-off table without rows: the children are dispatched by the callbacks of the read state.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The order of the extensions of p:viewPr as read, for the write (FR-PPTX-104).
    private static readonly ConditionalWeakTable<ModelNode, ExtensionListLayout> s_layouts = new();

    // The views whose guides came from a p15 list of the presentation: they take precedence over p:guideLst (SR-DOM-093).
    private static readonly ConditionalWeakTable<CommonSlideViewProperties, object> s_guidesFromList = new();

    // The p:guideLst of the view properties part where a p15 list took precedence over it: PowerPoint lets the two differ, so it is written back while the guides are those of the load.
    private static readonly ConditionalWeakTable<CommonSlideViewProperties, FiledGuides> s_filedGuides = new();

    // Views whose part has a p:guideLst without guides, which is written back.
    private static readonly ConditionalWeakTable<CommonSlideViewProperties, object> s_emptyGuideLists = [];

    private static readonly object s_marker = new();

    /// <summary>Resolves the <c>r:id</c> of a <c>p:sld</c> of the outline view to a slide: the relationship ID is one of the presentation part.</summary>
    /// <param name="relationshipId">The relationship ID.</param>
    /// <returns>The slide, or <see langword="null"/> when the ID names no slide.</returns>
    internal delegate Slide? SlideResolver(string relationshipId);

    /// <summary>Reads the view properties part into <see cref="Presentation.ViewProperties"/> (SR-DOM-090 to SR-DOM-095).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element.</param>
    /// <param name="presentation">The presentation whose view properties are filled.</param>
    /// <param name="recorder">The recorder of the part; the view properties node and the nodes below it are entered as targets of it.</param>
    /// <param name="resolveSlide">Resolves the <c>r:id</c> of an outline entry to a slide of <paramref name="presentation"/>.</param>
    /// <remarks>A root element that is not <c>p:viewPr</c> is reported with PS2108 and nothing is read.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Read(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder, SlideResolver resolveSlide)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(resolveSlide);

        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return;
            }
        }

        if (!string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, ViewPr, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return;
        }

        new ReadState(context, reader, presentation, recorder, resolveSlide).ReadRoot();
    }

    /// <summary>Writes the view properties part (SR-DOM-090 to SR-DOM-095) and completes the writer.</summary>
    /// <param name="writer">The writer of the part, whose root has not been started.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="presentation">The presentation whose <see cref="Presentation.ViewProperties"/> are written.</param>
    /// <param name="relationshipIdOf">Gives the ID of the relationship of the presentation part to a slide, or <see langword="null"/> for a slide that has none (its outline entry is not written).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Presentation presentation, Func<Slide, string?> relationshipIdOf)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(relationshipIdOf);

        ViewProperties view = presentation.ViewProperties;
        PlanAll(emitter, view);

        var namespaces = new NamespaceOrder(PrefixP, P);
        if (view.Slide is not null || view.Notes is not null || view.Outline is not null || view.NotesText is not null || view.Sorter is not null)
        {
            _ = namespaces.UseKnown(PrefixA);
        }

        if (view.Outline is { } outline && HasEntryToWrite(outline, relationshipIdOf))
        {
            _ = namespaces.UseKnown(PrefixR);
        }

        emitter.StartRoot(writer, ViewPr, namespaces, s_rootOrder);
        if (ViewTokens.ToToken(view.LastView) is { } lastView)
        {
            writer.WriteAttribute("lastView", lastView);
        }

        if (view.ShowComments is { } showComments)
        {
            writer.WriteBoolean("showComments", showComments);
        }

        ValueElementContent.WriteOwnAttributes(writer, emitter, view);

        Gap(emitter, writer, view, SlotNormal);
        if (view.Normal is { } normal)
        {
            WriteNormal(writer, emitter, normal);
        }

        Gap(emitter, writer, view, SlotSlide);
        if (view.Slide is { } slide)
        {
            WriteSlideContainer(writer, emitter, slide, "slideViewPr");
        }

        Gap(emitter, writer, view, SlotOutline);
        if (view.Outline is { } outlineView)
        {
            WriteOutline(writer, emitter, outlineView, relationshipIdOf);
        }

        Gap(emitter, writer, view, SlotNotesText);
        if (view.NotesText is { } notesText)
        {
            writer.StartElement(PrefixP, "notesTextViewPr");
            ValueElementContent.WriteAttributes(writer, emitter, notesText, "notesTextViewPr");
            Gap(emitter, writer, notesText, 0);
            WriteCommonView(writer, emitter, notesText);
            Gap(emitter, writer, notesText, 1);
            writer.EndElement();
        }

        Gap(emitter, writer, view, SlotSorter);
        if (view.Sorter is { } sorter)
        {
            WriteSorter(writer, emitter, sorter);
        }

        Gap(emitter, writer, view, SlotNotes);
        if (view.Notes is { } notes)
        {
            WriteSlideContainer(writer, emitter, notes, "notesViewPr");
        }

        Gap(emitter, writer, view, SlotGridSpacing);
        if (view.GridSpacing is { } spacing)
        {
            writer.StartElement(PrefixP, "gridSpacing", s_gridOrder);
            writer.WriteCoordinate("cx", spacing.Width, CoordinateType.PositiveCoordinate);
            writer.WriteCoordinate("cy", spacing.Height, CoordinateType.PositiveCoordinate);
            ValueElementContent.WriteLeaf(writer, emitter, view, "gridSpacing");
            writer.EndElement();
        }

        Gap(emitter, writer, view, SlotExtensions);
        _ = s_layouts.TryGetValue(view, out ExtensionListLayout? layout);
        _ = ExtensionListHandler.Default.Write(writer, PrefixP, P, ViewPr, view, view.Preserved, layout, emitter.WritePreserved);
        Gap(emitter, writer, view, SlotExtensions + 1);
        writer.EndElement();
        writer.Complete();
    }

    private static List<(DrawingGuideOrientation Orientation, Length Position)> GuidesOf(CommonSlideViewProperties view)
    {
        return [.. view.Guides.Select(static guide => (guide.Orientation, guide.Position))];
    }

    // The guides of the model, or, while they are still those that the load took from a p15 list, the ones that the part itself had (SR-DOM-093).
    private static List<(DrawingGuideOrientation Orientation, Length Position)> GuidesToWrite(CommonSlideViewProperties view)
    {
        List<(DrawingGuideOrientation, Length)> model = GuidesOf(view);
        return s_filedGuides.TryGetValue(view, out FiledGuides? filed) && filed.Loaded.SequenceEqual(model) ? filed.Filed : model;
    }

    /// <summary>
    /// Notes that the guides of a view came from a <c>p15</c> list of the presentation, so that a <c>p:guideLst</c> that is read later leaves them alone (SR-DOM-093).
    /// <see cref="Mapping.GuideListMapper"/> calls it.
    /// </summary>
    /// <param name="view">The view.</param>
    internal static void MarkGuidesFromList(CommonSlideViewProperties view)
    {
        _ = s_guidesFromList.GetValue(view, static _ => s_marker);
    }

    /// <summary>Reads the <c>orient</c> of a guide: vertical when it is not declared, and with PS0410 when it is no orientation.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the guide.</param>
    /// <returns>The orientation.</returns>
    internal static DrawingGuideOrientation ReadOrientation(PptxReadContext context, PptxPartReader reader)
    {
        string? text = reader.GetAttribute("orient");
        switch (text)
        {
            case null:
            case "vert":
                return DrawingGuideOrientation.Vertical;
            case "horz":
                return DrawingGuideOrientation.Horizontal;
            default:
                SettingsPartSupport.ReportInvalid(context, reader, "orient");
                return DrawingGuideOrientation.Vertical;
        }
    }

    /// <summary>Gets the token of an orientation.</summary>
    /// <param name="orientation">The orientation.</param>
    /// <returns><c>horz</c> or <c>vert</c>.</returns>
    internal static string OrientationToken(DrawingGuideOrientation orientation)
    {
        return orientation == DrawingGuideOrientation.Horizontal ? "horz" : "vert";
    }

    // The paths of the repeated elements without a node: a guide is known by its orientation and position, an outline entry by its slide.
    private static string GuidePath(DrawingGuideOrientation orientation, Length position, Dictionary<string, int> seen)
    {
        return ValueElementContent.Key("guideLst/guide", string.Create(CultureInfo.InvariantCulture, $"{OrientationToken(orientation)} {MasterUnits.FromLength(position)}"), seen);
    }

    private static string SlideEntryPath(Slide slide)
    {
        return string.Create(CultureInfo.InvariantCulture, $"sldLst/sld[{slide.Id}]");
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------------------------

    private static void PlanAll(PreservedXmlEmitter emitter, ViewProperties view)
    {
        _ = emitter.Plan(view);
        PlanNode(emitter, view.Normal);
        PlanNode(emitter, view.Slide);
        PlanNode(emitter, view.Outline);
        PlanNode(emitter, view.NotesText);
        PlanNode(emitter, view.Sorter);
        PlanNode(emitter, view.Notes);
    }

    private static void PlanNode(PreservedXmlEmitter emitter, ModelNode? node)
    {
        if (node is not null)
        {
            _ = emitter.Plan(node);
        }
    }

    private static void Gap(PreservedXmlEmitter emitter, PptxXmlWriter writer, ModelNode node, int gap)
    {
        int anchor = node is CommonSlideViewProperties slide ? GuideBias + slide.Guides.Count + gap : gap;
        _ = emitter.WriteGap(writer.Writer, node, anchor);
    }

    private static bool HasEntryToWrite(OutlineViewProperties outline, Func<Slide, string?> relationshipIdOf)
    {
        foreach (OutlineSlideEntry entry in outline.Entries)
        {
            if (relationshipIdOf(entry.Slide) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static void WriteNormal(PptxXmlWriter writer, PreservedXmlEmitter emitter, NormalViewProperties normal)
    {
        writer.StartElement(PrefixP, "normalViewPr", s_normalOrder);
        if (normal.ShowOutlineIcons is { } icons)
        {
            writer.WriteBoolean("showOutlineIcons", icons);
        }

        if (normal.SnapVerticalSplitter is { } snap)
        {
            writer.WriteBoolean("snapVertSplitter", snap);
        }

        if (normal.VerticalBarState is { } vertical)
        {
            writer.WriteAttribute("vertBarState", ViewTokens.ToToken(vertical));
        }

        if (normal.HorizontalBarState is { } horizontal)
        {
            writer.WriteAttribute("horzBarState", ViewTokens.ToToken(horizontal));
        }

        if (normal.PreferSingleView is { } single)
        {
            writer.WriteBoolean("preferSingleView", single);
        }

        ValueElementContent.WriteOwnAttributes(writer, emitter, normal);
        Gap(emitter, writer, normal, 0);
        WriteRestored(writer, emitter, normal, "restoredLeft", normal.RestoredLeft ?? new RestoredRegion(new Ratio(DefaultRestoredLeft)));
        Gap(emitter, writer, normal, 1);
        WriteRestored(writer, emitter, normal, "restoredTop", normal.RestoredTop ?? new RestoredRegion(new Ratio(DefaultRestoredTop)));
        Gap(emitter, writer, normal, 2);
        writer.EndElement();
    }

    private static void WriteRestored(PptxXmlWriter writer, PreservedXmlEmitter emitter, NormalViewProperties normal, string name, RestoredRegion region)
    {
        writer.StartElement(PrefixP, name, s_restoredOrder);
        writer.WritePercentage("sz", region.Size, PercentageType.PositiveFixedPercentage);
        if (region.AutoAdjust is { } autoAdjust)
        {
            writer.WriteBoolean("autoAdjust", autoAdjust);
        }

        ValueElementContent.WriteLeaf(writer, emitter, normal, name);
        writer.EndElement();
    }

    // p:slideViewPr and p:notesViewPr: the same content, CT_SlideViewProperties and CT_NotesViewProperties.
    private static void WriteSlideContainer(PptxXmlWriter writer, PreservedXmlEmitter emitter, CommonSlideViewProperties view, string wrapper)
    {
        writer.StartElement(PrefixP, wrapper);
        ValueElementContent.WriteAttributes(writer, emitter, view, wrapper);
        Gap(emitter, writer, view, 0);
        writer.StartElement(PrefixP, "cSldViewPr", s_commonSlideOrder);
        if (view.SnapToGrid is { } snapToGrid)
        {
            writer.WriteBoolean("snapToGrid", snapToGrid);
        }

        if (view.SnapToObjects is { } snapToObjects)
        {
            writer.WriteBoolean("snapToObjects", snapToObjects);
        }

        if (view.ShowGuides is { } showGuides)
        {
            writer.WriteBoolean("showGuides", showGuides);
        }

        ValueElementContent.WriteOwnAttributes(writer, emitter, view);
        Gap(emitter, writer, view, SlotCommonView);
        WriteCommonView(writer, emitter, view);
        Gap(emitter, writer, view, SlotGuideList);
        List<(DrawingGuideOrientation Orientation, Length Position)> guides = GuidesToWrite(view);
        if (guides.Count > 0 || s_emptyGuideLists.TryGetValue(view, out _))
        {
            writer.StartElement(PrefixP, "guideLst");
            ValueElementContent.WriteAttributes(writer, emitter, view, "guideLst");
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            int count = 0;
            foreach ((DrawingGuideOrientation orientation, Length position) in guides)
            {
                ValueElementContent.WriteChildren(writer, emitter, view, "guideLst", count++);
                writer.StartElement(PrefixP, "guide", s_guideOrder);
                writer.WriteAttribute("orient", OrientationToken(orientation), omitWhen: "vert");
                writer.WriteInt64("pos", MasterUnits.FromLength(position));
                ValueElementContent.WriteLeaf(writer, emitter, view, GuidePath(orientation, position, seen));
                writer.EndElement();
            }

            ValueElementContent.WriteChildren(writer, emitter, view, "guideLst", count, isLast: true);
            writer.EndElement();
        }

        Gap(emitter, writer, view, SlotGuideList + 1);
        writer.EndElement();
        Gap(emitter, writer, view, 1);
        writer.EndElement();
    }

    // p:cViewPr: the schema requires the scale and the origin, so the defaults are written when nothing is declared.
    private static void WriteCommonView(PptxXmlWriter writer, PreservedXmlEmitter emitter, CommonViewProperties view)
    {
        writer.StartElement(PrefixP, "cViewPr", s_commonViewOrder);
        if (view.VariableScale is { } variable)
        {
            writer.WriteBoolean("varScale", variable);
        }

        if (view is OutlineViewProperties or NotesTextViewProperties)
        {
            // The unknown attributes of these views were read from p:cViewPr (see the read state).
            ValueElementContent.WriteOwnAttributes(writer, emitter, view);
        }
        else
        {
            ValueElementContent.WriteAttributes(writer, emitter, view, "cViewPr");
        }

        Gap(emitter, writer, view, SlotScale);
        writer.StartElement(PrefixP, "scale");
        ValueElementContent.WriteAttributes(writer, emitter, view, "scale");
        ValueElementContent.WriteChildren(writer, emitter, view, "scale", 0);
        WriteRatio(writer, emitter, view, "sx", view.EffectiveScaleX);
        ValueElementContent.WriteChildren(writer, emitter, view, "scale", 1);
        WriteRatio(writer, emitter, view, "sy", view.EffectiveScaleY);
        ValueElementContent.WriteChildren(writer, emitter, view, "scale", 2, isLast: true);
        writer.EndElement();
        Gap(emitter, writer, view, SlotOrigin);
        Point2D origin = view.EffectiveOrigin;
        writer.StartElement(PrefixP, "origin", s_originOrder);
        writer.WriteCoordinate("x", origin.X, CoordinateType.Coordinate);
        writer.WriteCoordinate("y", origin.Y, CoordinateType.Coordinate);
        ValueElementContent.WriteLeaf(writer, emitter, view, "origin");
        writer.EndElement();
        Gap(emitter, writer, view, SlotOrigin + 1);
        writer.EndElement();
    }

    private static void WriteRatio(PptxXmlWriter writer, PreservedXmlEmitter emitter, CommonViewProperties view, string name, Rational ratio)
    {
        writer.StartElement(PrefixA, name, s_ratioOrder);
        writer.WriteInt64("n", ratio.Numerator);
        writer.WriteInt64("d", ratio.Denominator);
        ValueElementContent.WriteLeaf(writer, emitter, view, "scale/" + name);
        writer.EndElement();
    }

    private static void WriteOutline(PptxXmlWriter writer, PreservedXmlEmitter emitter, OutlineViewProperties outline, Func<Slide, string?> relationshipIdOf)
    {
        writer.StartElement(PrefixP, "outlineViewPr");
        ValueElementContent.WriteAttributes(writer, emitter, outline, "outlineViewPr");
        Gap(emitter, writer, outline, 0);
        WriteCommonView(writer, emitter, outline);
        Gap(emitter, writer, outline, 1);
        if (outline.HasPreserved || HasEntryToWrite(outline, relationshipIdOf))
        {
            writer.StartElement(PrefixP, "sldLst");
            ValueElementContent.WriteAttributes(writer, emitter, outline, "sldLst");
            Gap(emitter, writer, outline, BaseSlideList);
            foreach (OutlineSlideEntry entry in outline.Entries)
            {
                if (relationshipIdOf(entry.Slide) is not { } id)
                {
                    continue;
                }

                writer.StartElement(PrefixP, "sld", s_slideEntryOrder);
                writer.WriteAttribute("r:id", id);
                writer.WriteBoolean("collapse", entry.Collapsed, omitWhen: false);
                ValueElementContent.WriteLeaf(writer, emitter, outline, SlideEntryPath(entry.Slide));
                writer.EndElement();
            }

            Gap(emitter, writer, outline, BaseSlideList + 1);
            writer.EndElement();
        }

        Gap(emitter, writer, outline, 2);
        writer.EndElement();
    }

    private static void WriteSorter(PptxXmlWriter writer, PreservedXmlEmitter emitter, SorterViewProperties sorter)
    {
        writer.StartElement(PrefixP, "sorterViewPr", s_sorterOrder);
        if (sorter.ShowFormatting is { } formatting)
        {
            writer.WriteBoolean("showFormatting", formatting);
        }

        ValueElementContent.WriteOwnAttributes(writer, emitter, sorter);
        Gap(emitter, writer, sorter, 0);
        WriteCommonView(writer, emitter, sorter);
        Gap(emitter, writer, sorter, 1);
        writer.EndElement();
    }

    // The state of one read of the part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly Presentation _presentation;
        private readonly PreservedXmlRecorder _recorder;
        private readonly SlideResolver _resolveSlide;
        private readonly PptxValueReader _values;
        private readonly SettingsGapCursor _cursor = new();
        private readonly ViewProperties _view;

        public ReadState(PptxReadContext context, PptxPartReader reader, Presentation presentation, PreservedXmlRecorder recorder, SlideResolver resolveSlide)
        {
            _context = context;
            _reader = reader;
            _presentation = presentation;
            _recorder = recorder;
            _resolveSlide = resolveSlide;
            _values = new PptxValueReader(context, reader);
            _view = presentation.ViewProperties;
        }

        public void ReadRoot()
        {
            if (_reader.GetAttribute("lastView") is { } lastViewText)
            {
                if (ViewTokens.TryParse(lastViewText, out ViewType lastView))
                {
                    _view.LastView = lastView;
                }
                else
                {
                    SettingsPartSupport.ReportInvalid(_context, _reader, "lastView");
                }
            }

            if (_values.TryReadBoolean("showComments", out bool showComments))
            {
                _view.ShowComments = showComments;
            }

            bool normalSeen = false;
            bool slideSeen = false;
            bool outlineSeen = false;
            bool notesTextSeen = false;
            bool sorterSeen = false;
            bool notesSeen = false;
            bool gridSeen = false;
            bool extensionsSeen = false;
            using (_recorder.Enter(_view, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName is "lastView" or "showComments");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    _presentation,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "normalViewPr" when !normalSeen:
                                    normalSeen = true;
                                    ReadNormal();
                                    _cursor.Known(SlotNormal);
                                    return;
                                case "slideViewPr" when !slideSeen:
                                    slideSeen = true;
                                    ReadSlideContainer(isNotes: false);
                                    _cursor.Known(SlotSlide);
                                    return;
                                case "outlineViewPr" when !outlineSeen:
                                    outlineSeen = true;
                                    ReadOutline();
                                    _cursor.Known(SlotOutline);
                                    return;
                                case "notesTextViewPr" when !notesTextSeen:
                                    notesTextSeen = true;
                                    ReadNotesText();
                                    _cursor.Known(SlotNotesText);
                                    return;
                                case "sorterViewPr" when !sorterSeen:
                                    sorterSeen = true;
                                    ReadSorter();
                                    _cursor.Known(SlotSorter);
                                    return;
                                case "notesViewPr" when !notesSeen:
                                    notesSeen = true;
                                    ReadSlideContainer(isNotes: true);
                                    _cursor.Known(SlotNotes);
                                    return;
                                case "gridSpacing" when !gridSeen:
                                    gridSeen = true;
                                    if (_values.TryReadPositiveSize2D("cx", "cy", out Size2D spacing, required: true))
                                    {
                                        _view.GridSpacing = spacing;
                                    }

                                    ValueElementContent.ReadLeaf(_recorder, reader, "gridSpacing", "cx", "cy");
                                    _cursor.Known(SlotGridSpacing);
                                    return;
                                case PptxNames.ExtLst when !extensionsSeen:
                                    extensionsSeen = true;
                                    s_layouts.AddOrUpdate(_view, ExtensionListHandler.Default.Read(_context, reader, _recorder, P, ViewPr, _view));
                                    _cursor.Known(SlotExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            RegisterHolders();
        }

        private void RegisterHolders()
        {
            RegisterIfPreserved(_view);
            RegisterIfPreserved(_view.Normal);
            RegisterIfPreserved(_view.Slide);
            RegisterIfPreserved(_view.Notes);
            RegisterIfPreserved(_view.Outline);
            RegisterIfPreserved(_view.NotesText);
            RegisterIfPreserved(_view.Sorter);
        }

        private void RegisterIfPreserved(ModelNode? node)
        {
            if (node is not null && node.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(node);
            }
        }

        // ---- p:normalViewPr -----------------------------------------------------------------------------------------------------------------------------

        private void ReadNormal()
        {
            NormalViewProperties normal = _view.Normal ?? new NormalViewProperties();
            _view.Normal = normal;
            if (_values.TryReadBoolean("showOutlineIcons", out bool flag))
            {
                normal.ShowOutlineIcons = flag;
            }

            if (_values.TryReadBoolean("snapVertSplitter", out flag))
            {
                normal.SnapVerticalSplitter = flag;
            }

            if (ReadBarState("vertBarState") is { } vertical)
            {
                normal.VerticalBarState = vertical;
            }

            if (ReadBarState("horzBarState") is { } horizontal)
            {
                normal.HorizontalBarState = horizontal;
            }

            if (_values.TryReadBoolean("preferSingleView", out flag))
            {
                normal.PreferSingleView = flag;
            }

            bool leftSeen = false;
            bool topSeen = false;
            using (_recorder.Enter(normal, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "showOutlineIcons" or "snapVertSplitter" or "vertBarState" or "horzBarState" or "preferSingleView");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    normal,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            if (child.LocalName == "restoredLeft" && !leftSeen)
                            {
                                leftSeen = true;
                                normal.RestoredLeft = ReadRestored(child.LocalName) ?? normal.RestoredLeft;
                                _cursor.Known(0);
                                return;
                            }

                            if (child.LocalName == "restoredTop" && !topSeen)
                            {
                                topSeen = true;
                                normal.RestoredTop = ReadRestored(child.LocalName) ?? normal.RestoredTop;
                                _cursor.Known(1);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private SplitterBarState? ReadBarState(string attribute)
        {
            if (_reader.GetAttribute(attribute) is not { } text)
            {
                return null;
            }

            if (ViewTokens.TryParse(text, out SplitterBarState state))
            {
                return state;
            }

            SettingsPartSupport.ReportInvalid(_context, _reader, attribute);
            return null;
        }

        // p:restoredLeft and p:restoredTop: the size is required; without it the region is not declared.
        private RestoredRegion? ReadRestored(string name)
        {
            RestoredRegion? region = null;
            if (_values.TryReadPercentage("sz", PercentageType.PositiveFixedPercentage, out Ratio size, required: true))
            {
                region = new RestoredRegion(size, _values.TryReadBoolean("autoAdjust", out bool flag) ? flag : null);
            }

            ValueElementContent.ReadLeaf(_recorder, _reader, name, "sz", "autoAdjust");
            return region;
        }

        // ---- p:slideViewPr, p:notesViewPr ---------------------------------------------------------------------------------------------------------------

        private void ReadSlideContainer(bool isNotes)
        {
            CommonSlideViewProperties view = (isNotes ? _view.Notes : _view.Slide) ?? new CommonSlideViewProperties();
            if (isNotes)
            {
                _view.Notes = view;
            }
            else
            {
                _view.Slide = view;
            }

            bool seen = false;
            _cursor.Bias = () => GuideBias + view.Guides.Count;
            using (_recorder.Enter(view, _cursor.Map))
            using (_cursor.Enter(0))
            {
                ValueElementContent.ReadAttributes(_recorder, isNotes ? "notesViewPr" : "slideViewPr");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    view,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (!seen && string.Equals(child.Namespace, P, StringComparison.Ordinal) && child.LocalName == "cSldViewPr")
                        {
                            seen = true;
                            ReadCommonSlide(view);
                            _cursor.Known(0);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
            _cursor.Bias = null;
        }

        private void ReadCommonSlide(CommonSlideViewProperties view)
        {
            if (_values.TryReadBoolean("snapToGrid", out bool flag))
            {
                view.SnapToGrid = flag;
            }

            if (_values.TryReadBoolean("snapToObjects", out flag))
            {
                view.SnapToObjects = flag;
            }

            if (_values.TryReadBoolean("showGuides", out flag))
            {
                view.ShowGuides = flag;
            }

            bool viewSeen = false;
            bool guidesSeen = false;
            using (_recorder.Enter(view, _cursor.Map))
            using (_cursor.Enter(BaseCommonSlide))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0
                    && localName is "snapToGrid" or "snapToObjects" or "showGuides");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    view,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            if (child.LocalName == "cViewPr" && !viewSeen)
                            {
                                viewSeen = true;
                                ReadCommonView(view, recordAttributes: false);
                                _cursor.Known(SlotCommonView);
                                return;
                            }

                            if (child.LocalName == "guideLst" && !guidesSeen)
                            {
                                guidesSeen = true;
                                ReadGuideListElement(view);
                                _cursor.Known(SlotGuideList);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // p:guideLst: a view whose guides came from a p15 list of the presentation keeps them (SR-DOM-093).
        private void ReadGuideListElement(CommonSlideViewProperties view)
        {
            bool fromList = s_guidesFromList.TryGetValue(view, out _);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var filed = new List<(DrawingGuideOrientation, Length)>();
            int count = 0;
            ValueElementContent.ReadAttributes(_recorder, "guideLst");
            _ = s_noRows.ReadChildren(
                _context,
                _reader,
                PartKind.ViewProperties,
                view,
                (in PptxUnhandledChild child, PptxPartReader reader) =>
                {
                    if (!string.Equals(child.Namespace, P, StringComparison.Ordinal) || child.LocalName != "guide")
                    {
                        ValueElementContent.ReadChild(_recorder, "guideLst", count);
                        return;
                    }

                    DrawingGuideOrientation orientation = ReadOrientation(_context, reader);
                    long position = _values.TryReadInteger("pos", int.MinValue, int.MaxValue, out long value) ? value : 0;
                    if (!fromList)
                    {
                        _ = view.Guides.AddLoaded(orientation, MasterUnits.ToLength(position), null, null, null, false);
                    }

                    count++;
                    filed.Add((orientation, MasterUnits.ToLength(position)));
                    ValueElementContent.ReadLeaf(_recorder, reader, GuidePath(orientation, MasterUnits.ToLength(position), seen), "orient", "pos");
                });
            if (count == 0)
            {
                _ = s_emptyGuideLists.GetValue(view, static _ => s_marker);
            }

            // PowerPoint writes there what the list has and the guides that only the part has; another kind of disagreement is resolved by the list, in both places.
            if (fromList && view.Guides.All(guide => filed.Contains((guide.Orientation, guide.Position))))
            {
                s_filedGuides.AddOrUpdate(view, new FiledGuides(filed, GuidesOf(view)));
            }
        }

        // ---- p:cViewPr ----------------------------------------------------------------------------------------------------------------------------------

        // recordAttributes: the unknown attributes of this element go to the node (the views whose node has no other element with attributes).
        private void ReadCommonView(CommonViewProperties view, bool recordAttributes)
        {
            if (_values.TryReadBoolean("varScale", out bool variable))
            {
                view.VariableScale = variable;
            }

            bool scaleSeen = false;
            bool originSeen = false;
            using (_recorder.Enter(view, _cursor.Map))
            using (_cursor.Enter(BaseCommonView))
            {
                if (recordAttributes)
                {
                    _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName == "varScale");
                }
                else
                {
                    ValueElementContent.ReadAttributes(_recorder, "cViewPr", "varScale");
                }

                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    view,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            if (child.LocalName == "scale" && !scaleSeen)
                            {
                                scaleSeen = true;
                                ReadScale(view);
                                _cursor.Known(SlotScale);
                                return;
                            }

                            if (child.LocalName == "origin" && !originSeen)
                            {
                                originSeen = true;
                                if (_values.TryReadPoint2D("x", "y", out Point2D origin, required: true))
                                {
                                    view.Origin = origin;
                                }

                                ValueElementContent.ReadLeaf(_recorder, reader, "origin", "x", "y");
                                _cursor.Known(SlotOrigin);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private void ReadScale(CommonViewProperties view)
        {
            bool sxSeen = false;
            bool sySeen = false;
            ValueElementContent.ReadAttributes(_recorder, "scale");
            _ = s_noRows.ReadChildren(
                _context,
                _reader,
                PartKind.ViewProperties,
                view,
                (in PptxUnhandledChild child, PptxPartReader reader) =>
                {
                    bool isDrawingMl = string.Equals(child.Namespace, PptxNames.DrawingMl, StringComparison.Ordinal);
                    if (isDrawingMl && child.LocalName == "sx" && !sxSeen)
                    {
                        sxSeen = true;
                        view.ScaleX = ReadRatio(reader) ?? view.ScaleX;
                        ValueElementContent.ReadLeaf(_recorder, reader, "scale/sx", "n", "d");
                    }
                    else if (isDrawingMl && child.LocalName == "sy" && !sySeen)
                    {
                        sySeen = true;
                        view.ScaleY = ReadRatio(reader) ?? view.ScaleY;
                        ValueElementContent.ReadLeaf(_recorder, reader, "scale/sy", "n", "d");
                    }
                    else
                    {
                        ValueElementContent.ReadChild(_recorder, "scale", sySeen ? 2 : sxSeen ? 1 : 0);
                    }
                });
        }

        // a:sx and a:sy (CT_Ratio): the numerator and the denominator are required and kept as written, also a zero denominator (PS0430).
        private Rational? ReadRatio(PptxPartReader reader)
        {
            bool hasNumerator = _values.TryReadInteger("n", long.MinValue, long.MaxValue, out long numerator, required: true);
            bool hasDenominator = _values.TryReadInteger("d", long.MinValue, long.MaxValue, out long denominator, required: true);
            if (!hasNumerator || !hasDenominator)
            {
                return null;
            }

            if (denominator == 0)
            {
                SettingsPartSupport.ReportZeroDenominator(reader);
            }

            return new Rational(numerator, denominator);
        }

        // ---- p:outlineViewPr, p:notesTextViewPr, p:sorterViewPr -----------------------------------------------------------------------------------------

        private void ReadOutline()
        {
            OutlineViewProperties outline = _view.Outline ?? new OutlineViewProperties();
            _view.Outline = outline;
            bool viewSeen = false;
            bool listSeen = false;
            using (_recorder.Enter(outline, _cursor.Map))
            using (_cursor.Enter(0))
            {
                ValueElementContent.ReadAttributes(_recorder, "outlineViewPr");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    outline,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
                        {
                            if (child.LocalName == "cViewPr" && !viewSeen)
                            {
                                viewSeen = true;
                                ReadCommonView(outline, recordAttributes: true);
                                _cursor.Known(0);
                                return;
                            }

                            if (child.LocalName == "sldLst" && !listSeen)
                            {
                                listSeen = true;
                                ReadSlideList(outline);
                                _cursor.Known(1);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private void ReadSlideList(OutlineViewProperties outline)
        {
            ValueElementContent.ReadAttributes(_recorder, "sldLst");
            using (_cursor.Enter(BaseSlideList))
            {
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    outline,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, P, StringComparison.Ordinal) && child.LocalName == "sld")
                        {
                            ReadSlideEntry(outline, reader);
                            _cursor.Known(BaseSlideList);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // p:sld: the relationship ID is required and names a slide of the presentation part; collapse is false by default.
        private void ReadSlideEntry(OutlineViewProperties outline, PptxPartReader reader)
        {
            if (!_values.TryReadString("r:id", out string? id, required: true))
            {
                return;
            }

            if (_resolveSlide(id) is not { } slide)
            {
                SettingsPartSupport.ReportInvalid(_context, reader, "r:id");
                return;
            }

            bool collapsed = _values.TryReadBoolean("collapse", out bool flag) && flag;
            outline.SetCollapsed(slide, collapsed);
            ValueElementContent.ReadLeaf(_recorder, reader, SlideEntryPath(slide), "r:id", "collapse");
        }

        private void ReadNotesText()
        {
            NotesTextViewProperties notesText = _view.NotesText ?? new NotesTextViewProperties();
            _view.NotesText = notesText;
            bool viewSeen = false;
            using (_recorder.Enter(notesText, _cursor.Map))
            using (_cursor.Enter(0))
            {
                ValueElementContent.ReadAttributes(_recorder, "notesTextViewPr");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    notesText,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (!viewSeen && string.Equals(child.Namespace, P, StringComparison.Ordinal) && child.LocalName == "cViewPr")
                        {
                            viewSeen = true;
                            ReadCommonView(notesText, recordAttributes: true);
                            _cursor.Known(0);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private void ReadSorter()
        {
            SorterViewProperties sorter = _view.Sorter ?? new SorterViewProperties();
            _view.Sorter = sorter;
            if (_values.TryReadBoolean("showFormatting", out bool flag))
            {
                sorter.ShowFormatting = flag;
            }

            bool viewSeen = false;
            using (_recorder.Enter(sorter, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName == "showFormatting");
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    PartKind.ViewProperties,
                    sorter,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (!viewSeen && string.Equals(child.Namespace, P, StringComparison.Ordinal) && child.LocalName == "cViewPr")
                        {
                            viewSeen = true;
                            ReadCommonView(sorter, recordAttributes: false);
                            _cursor.Known(0);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }
    }
}
