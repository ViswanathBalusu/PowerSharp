// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// What the text of one shape is written against (spec 23 section 6.8): the layers of the model that its paragraphs inherit from, the layers that the
/// ODF target already applies to them, and the lookups that links and fields need.
/// </summary>
/// <remarks>
/// <para>
/// The model resolves a value through the paragraph, the list style of the text body, then the list styles of the layout, the master and the defaults
/// (spec 11 section 6.1). <see cref="Inherited"/> holds the layers after the text body's own list style, strongest first. The ODF file gives a placeholder
/// the presentation style of its master (<c>&lt;master&gt;-outline1</c> and so on) and a plain shape the default style: those are the layers
/// <see cref="Provided"/> holds. The writer writes an automatic style only for what the effective value of the model has over what the target provides.
/// </para>
/// <para>
/// Every member is optional: the empty context writes everything that the paragraphs and the list style of the text body say, for a shape whose target
/// provides nothing.
/// </para>
/// </remarks>
internal sealed record OdfTextContext
{
    /// <summary>Gets the context that provides nothing and knows no slide names.</summary>
    public static OdfTextContext Empty { get; } = new();

    /// <summary>Gets the list styles that the paragraphs inherit from after the list style of their text body, strongest first (layout, master text style, defaults).</summary>
    public IReadOnlyList<ListStyle> Inherited { get; init; } = [];

    /// <summary>Gets the list styles whose values the target already applies to the text, strongest first; it is what the outline style of the master or the default style says.</summary>
    public IReadOnlyList<ListStyle> Provided { get; init; } = [];

    /// <summary>Gets the list levels that the target already applies, from level 1: the list style of the outline style of the master, or <see langword="null"/> for a target without lists.</summary>
    public IReadOnlyList<OutlineListLevel?>? ProvidedListLevels { get; init; }

    /// <summary>Gets the lookup of the name that a slide has as an ODF page (<c>#&lt;page name&gt;</c>), or <see langword="null"/> when slides have no names; a link to a slide without a name is dropped (PS2361).</summary>
    public Func<Slide, string?>? SlideName { get; init; }

    /// <summary>Gets the lookup that adds the sound of a click action to the package and returns its path, or <see langword="null"/> when sounds are not written (the sound is dropped, PS2361).</summary>
    public Func<HyperlinkSound, string?>? SoundPath { get; init; }

    /// <summary>Gets the lookup of the <c>xml:id</c> of a paragraph that an animation refers to (<see cref="SmilTimingWriter.FindId"/>), or <see langword="null"/> when there are none.</summary>
    public Func<Paragraph, string?>? ParagraphId { get; init; }

    /// <summary>Gets the lookup of the name of the data style of a date and time format (1 to 13), or <see langword="null"/> when no data style is written (the format is approximated, PS2325).</summary>
    public Func<int, string?>? DateTimeStyleName { get; init; }

    /// <summary>Gets a value indicating whether the text belongs to a placeholder: a date and time field then is the presentation date-time field of the page and not a date field of the text.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>Gets the text that a master page has in place of its footer or header field, for the round-trip marker <c>ps:text</c>, or <see langword="null"/>.</summary>
    public string? FieldText { get; init; }
}

/// <summary>
/// Writes the text of a text body as ODF paragraphs (spec 23 FR-ODP-380, FR-ODP-381, FR-ODP-443, section 6.8): the <c>text:p</c> and <c>text:list</c>
/// children of a text box, a placeholder or a shape, with automatic paragraph, text and list styles, and the click action of a shape.
/// </summary>
/// <remarks>
/// <para>
/// <b>Styles.</b> The effective value of every paragraph property is what the first layer of the model that declares it says
/// (<see cref="OdfTextContext"/>), taken as a whole for the properties that belong together (the underline style with its type, width and mode; the
/// strike-through; capitals; the language with country and script; the alignment). A paragraph writes an automatic <c>P</c> style with the properties
/// whose effective value differs from what the target provides, and a run writes an automatic <c>T</c> style, as a <c>text:span</c>, with its text
/// properties that differ. A value that the model leaves undeclared and the target provides is taken back with the schema default of the model
/// (<see cref="OutlineStyleWriter"/> does the same for outline levels). A paragraph without runs takes the text properties of its end-of-paragraph
/// properties in its own style, so that the empty line has the height of the text.
/// </para>
/// <para>
/// <b>Content.</b> Runs with equal style and link are written as one span. A space between two non-space characters is written as it is; every other
/// space (at the start or end of the paragraph, next to another space, a tab, a break, a field or an element that is not text) is written as
/// <c>text:s</c>, with <c>text:c</c> when it is a run of more than one. A tab is <c>text:tab</c>, a line break <c>text:line-break</c>. The slide number is
/// <c>text:page-number</c>, a date and time <c>text:date</c> or <c>text:time</c> (the date and time field of the page, <c>presentation:date-time</c>, in a
/// placeholder), the header and the footer <c>presentation:header</c> and <c>presentation:footer</c>; a field of a type that ODF has no field for is
/// written as its cached text (PS2325). A character that XML 1.0 forbids is left out.
/// </para>
/// <para>
/// <b>Lists.</b> A paragraph is in a list when it has a bullet (or number) that the target does not provide, or when it takes the bullet of the target back.
/// The paragraphs of consecutive list paragraphs whose levels do not need two different bullet configurations at one level are one list; the list nests
/// <c>text:list</c> and <c>text:list-item</c> level by level (level 0 of the model is the outermost list). The list takes the automatic list style that
/// has the configurations of its levels (<see cref="OdfListStyleWriter"/>), or none when every level is the one that the target provides (the outline
/// style of the master). The margin and the indent of a bulleted or numbered paragraph are those of its list level, so its paragraph style does not
/// repeat them. A paragraph without a bullet ends the list.
/// </para>
/// <para>
/// <b>Tab stops (FR-ODP-443).</b> The model measures a tab stop from the left edge of the text box; ODF measures it from <c>fo:margin-left</c> of the
/// paragraph, so the written position is the position of the model minus the effective left margin, and may be negative. The list of tab stops is
/// taken as a whole from the first layer that declares one.
/// </para>
/// <para>
/// <b>Links.</b> The click hyperlink of a run is <c>text:a</c> (URL, a file, or <c>#&lt;page name&gt;</c> for a slide); the other actions have no form
/// as a link in text and are dropped (PS2361). <see cref="WriteClickAction"/> writes the click action of a shape as the event listener of table 5.6
/// reversed.
/// </para>
/// <para>
/// Not written here: the hyperlink color and the properties of the text body (insets, anchor,
/// autofit), which belong to the shape. The writer is for one save and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class OdfTextWriter
{
    // Stands for the default run properties of a layer that has none, so that writing creates none in the model; it declares nothing and is only read.
    private static readonly RunProperties s_noRunProperties = new();

    private const string PageNumberPlaceholder = "\u2039number\u203A";
    private const int SlotCount = (int)OutlineStyleWriter.Slot.Count;

    private static readonly int[][] s_groups = BuildGroups();

    private readonly OutlineStyleWriter _declarer;
    private readonly AutomaticStyleTable _styles;
    private readonly OdfListStyleWriter _lists;
    private readonly OperationScope _scope;
    private readonly OdpLimits _limits;

    /// <summary>Initializes a writer for one part.</summary>
    /// <param name="declarer">The writer of the master text styles, which maps the properties of the model to ODF properties and collects the typefaces for the font face declarations.</param>
    /// <param name="styles">The automatic styles of the part that the text is written in.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfTextWriter(OutlineStyleWriter declarer, AutomaticStyleTable styles, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(declarer);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(scope);
        _declarer = declarer;
        _styles = styles;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
        _limits = OdpLimits.From(scope.Limits);
        _lists = new OdfListStyleWriter(styles);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Writes the paragraphs of a text body.</summary>
    /// <param name="writer">The writer; the paragraphs and lists are written at its current position, as children of the element of the shape.</param>
    /// <param name="body">The text body.</param>
    /// <param name="context">What the text is written against, or <see langword="null"/> for <see cref="OdfTextContext.Empty"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="body"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer, TextBody body, OdfTextContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(body);
        OdfTextContext ctx = context ?? OdfTextContext.Empty;
        var plans = new List<ParagraphPlan>(body.Paragraphs.Count);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            plans.Add(Plan(paragraph, body, ctx));
        }

        int at = 0;
        while (at < plans.Count)
        {
            if (plans[at].List is null)
            {
                WriteParagraph(writer, plans[at], ctx);
                at++;
                continue;
            }

            at = WriteList(writer, plans, at, ctx);
        }
    }

    /// <summary>Writes the click action of a shape as <c>office:event-listeners</c> with one <c>presentation:event-listener</c> (table 5.6 reversed, FR-ODP-381).</summary>
    /// <param name="writer">The writer, inside the element of the shape.</param>
    /// <param name="link">The click hyperlink of the shape, or <see langword="null"/>.</param>
    /// <param name="context">The lookups of slide names and sounds, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when an event listener was written; <see langword="false"/> for no link, for a link that does nothing and for an action that has no ODF form (PS2361).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public bool WriteClickAction(XmlWriter writer, Hyperlink? link, OdfTextContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (link is null)
        {
            return false;
        }

        OdfTextContext ctx = context ?? OdfTextContext.Empty;
        string? sound = link.Sound is { } wav ? ctx.SoundPath?.Invoke(wav) : null;
        string action;
        string? href = null;
        int? verb = null;
        string show = "embed";
        switch (link.ActionType)
        {
            case HyperlinkActionType.NoAction:
                if (link.Sound is not null && sound is null)
                {
                    DropAction("odf.action.sound");
                    return false;
                }

                if (sound is null)
                {
                    return false;
                }

                action = "sound";
                break;
            case HyperlinkActionType.NextSlide:
                action = "next-page";
                break;
            case HyperlinkActionType.PreviousSlide:
                action = "previous-page";
                break;
            case HyperlinkActionType.FirstSlide:
                action = "first-page";
                break;
            case HyperlinkActionType.LastSlide:
                action = "last-page";
                break;
            case HyperlinkActionType.LastViewedSlide:
                action = "last-visited-page";
                break;
            case HyperlinkActionType.EndShow:
                action = "stop";
                break;
            case HyperlinkActionType.Slide:
                string? name = link.TargetSlide is { } slide ? ctx.SlideName?.Invoke(slide) : null;
                if (string.IsNullOrEmpty(name))
                {
                    DropAction("odf.action.slideWithoutName");
                    return false;
                }

                action = "show";
                href = "#" + Sanitize(name);
                break;
            case HyperlinkActionType.Url:
                action = "show";
                href = Sanitize(link.Url ?? string.Empty);
                show = string.Equals(link.TargetFrame, "_blank", StringComparison.Ordinal) ? "new" : "embed";
                break;
            case HyperlinkActionType.OpenFile:
            case HyperlinkActionType.OpenPresentation:
                action = "show";
                href = Sanitize(link.Path ?? string.Empty);
                Losses.Report(DiagnosticDescriptors.ClickActionDropped, ConversionLossKind.Approximated, LossSeverity.Info, "action.openFile", "written as a link to the file");
                break;
            case HyperlinkActionType.Program:
                action = "execute";
                href = Sanitize(link.Path ?? string.Empty);
                break;
            case HyperlinkActionType.OleVerb:
                action = "verb";
                verb = link.OleVerb;
                break;
            default:
                DropAction("odf.action." + link.ActionType.ToString());
                return false;
        }

        if (href is { Length: 0 })
        {
            DropAction("odf.action.withoutTarget");
            return false;
        }

        MasterPageWriter.Start(writer, OdfNamespace.Office, "event-listeners");
        MasterPageWriter.Start(writer, OdfNamespace.Presentation, "event-listener");
        MasterPageWriter.Attribute(writer, OdfNamespace.Script, "event-name", "dom:click");
        MasterPageWriter.Attribute(writer, OdfNamespace.Presentation, "action", action);
        if (verb is { } number)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Presentation, "verb", number.ToString(CultureInfo.InvariantCulture));
        }

        if (href is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "href", href);
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "type", "simple");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "show", show);
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "actuate", "onRequest");
        }

        if (sound is not null)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Presentation, "sound");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "href", sound);
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "type", "simple");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "show", "new");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "actuate", "onRequest");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        return true;
    }

    // ---- Planning: the effective values of a paragraph and its list level ----

    private static int[][] BuildGroups()
    {
        OutlineStyleWriter.Slot[][] joined =
        [
            [OutlineStyleWriter.Slot.TextAlign, OutlineStyleWriter.Slot.TextAlignLast],
            [OutlineStyleWriter.Slot.UnderlineStyle, OutlineStyleWriter.Slot.UnderlineType, OutlineStyleWriter.Slot.UnderlineWidth, OutlineStyleWriter.Slot.UnderlineMode],
            [OutlineStyleWriter.Slot.LineThroughStyle, OutlineStyleWriter.Slot.LineThroughType],
            [OutlineStyleWriter.Slot.FontVariant, OutlineStyleWriter.Slot.TextTransform],
            [OutlineStyleWriter.Slot.Language, OutlineStyleWriter.Slot.Country, OutlineStyleWriter.Slot.Script],
        ];
        bool[] taken = new bool[SlotCount];
        var groups = new List<int[]>();
        foreach (OutlineStyleWriter.Slot[] group in joined)
        {
            int[] members = new int[group.Length];
            for (int i = 0; i < group.Length; i++)
            {
                members[i] = (int)group[i];
                taken[members[i]] = true;
            }

            groups.Add(members);
        }

        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (!taken[slot])
            {
                groups.Add([slot]);
            }
        }

        return [.. groups];
    }

    private ParagraphPlan Plan(Paragraph paragraph, TextBody body, OdfTextContext context)
    {
        int level = Math.Clamp(paragraph.Level, 0, OdfListStyleWriter.Levels - 1);
        var layers = new List<ParagraphProperties> { paragraph.Properties };
        AddLevelLayers(layers, body.ListStyle, level);
        foreach (ListStyle inherited in context.Inherited)
        {
            AddLevelLayers(layers, inherited, level);
        }

        var providedLayers = new List<ParagraphProperties>();
        foreach (ListStyle provided in context.Provided)
        {
            AddLevelLayers(providedLayers, provided, level);
        }

        var runLayers = new List<RunProperties>(layers.Count);
        foreach (ParagraphProperties layer in layers)
        {
            runLayers.Add(layer.DefaultRunPropertiesOrNull ?? s_noRunProperties);
        }

        var providedRunLayers = new List<RunProperties>(providedLayers.Count);
        foreach (ParagraphProperties layer in providedLayers)
        {
            providedRunLayers.Add(layer.DefaultRunPropertiesOrNull ?? s_noRunProperties);
        }

        Length? fontSize = FirstRun(paragraph)?.Properties.Size;
        for (int i = 0; fontSize is null && i < runLayers.Count; i++)
        {
            fontSize = runLayers[i].Size;
        }

        string?[] effective = EffectiveParagraph(layers, fontSize);
        string?[] providedValues = EffectiveParagraph(providedLayers, fontSize);
        OutlineListLevel? list = ChooseList(_declarer.DescribeListLevel(level + 1, layers), level, context);
        bool inList = list is { Kind: not OutlineListKind.None };
        bool providedBox = context.ProvidedListLevels is { } targetLevels && level < targetLevels.Count && targetLevels[level]?.LabelBox is not null;
        var properties = new List<AutomaticStyleProperty>();
        for (int i = 0; i < SlotCount; i++)
        {
            var slot = (OutlineStyleWriter.Slot)i;
            OutlineStyleWriter.SlotInfo info = OutlineStyleWriter.SlotOf(slot);
            if (info.Group != OdfPropertyGroup.Paragraph)
            {
                continue;
            }

            if (slot is OutlineStyleWriter.Slot.MarginLeft or OutlineStyleWriter.Slot.TextIndent)
            {
                // A list has the margin and the indent of its paragraphs, and what the style of the target gives comes on top of them.
                string? given = providedBox ? "0cm" : providedValues[i];
                if (!inList)
                {
                    AddDifference(properties, info, effective[i], given);
                }
                else if (list!.LabelBox is not null && given is not null)
                {
                    AddDifference(properties, info, "0cm", given);
                }

                continue;
            }

            AddDifference(properties, info, effective[i], providedValues[i]);
        }

        AddTabStops(properties, layers, providedLayers, effective[(int)OutlineStyleWriter.Slot.MarginLeft], providedValues[(int)OutlineStyleWriter.Slot.MarginLeft]);
        if (paragraph.Items.Count == 0)
        {
            // An empty paragraph has no run to carry its text size; its end properties give the paragraph the height of an empty line.
            AddTextDifference(properties, paragraph.EndProperties, runLayers, providedRunLayers);
        }

        return new ParagraphPlan(paragraph, level, list, new AutomaticStyleSpec(properties: properties), runLayers, providedRunLayers);
    }

    private static void AddLevelLayers(List<ParagraphProperties> layers, ListStyle style, int level)
    {
        if (style.GetLevel(level) is { } own)
        {
            layers.Add(own);
        }

        if (style.DefaultLevel is { } fallback)
        {
            layers.Add(fallback);
        }
    }

    private static Run? FirstRun(Paragraph paragraph)
    {
        foreach (InlineItem item in paragraph.Items)
        {
            if (item is Run run)
            {
                return run;
            }
        }

        return null;
    }

    // The list level of a paragraph, or null for a paragraph outside lists (spec 23 section 6.8: a bullet that the target does not give is a list).
    private static OutlineListLevel? ChooseList(OutlineListLevel? described, int level, OdfTextContext context)
    {
        OutlineListLevel? provided = context.ProvidedListLevels is { } levels && level < levels.Count ? levels[level] : null;
        bool targetHasBullet = provided is { Kind: not OutlineListKind.None };
        if (described is null)
        {
            // Nothing in the model gives a bullet while the target does: the paragraph takes the bullet back.
            return targetHasBullet ? NoBullet(level) : null;
        }

        if (described.Kind == OutlineListKind.None)
        {
            return targetHasBullet ? described : null;
        }

        return described;
    }

    private static OutlineListLevel NoBullet(int level)
    {
        return new OutlineListLevel(level + 1, OutlineListKind.None, null, null, null, null, 1, null, "0cm", "0cm", null, null, null);
    }

    private string?[] EffectiveParagraph(List<ParagraphProperties> layers, Length? fontSize)
    {
        var arrays = new List<string?[]>(layers.Count);
        foreach (ParagraphProperties layer in layers)
        {
            string?[] values = new string?[SlotCount];
            _declarer.DeclareParagraph(values, layer, null, fontSize);
            arrays.Add(values);
        }

        return Merge(arrays);
    }

    private string?[] EffectiveText(RunProperties? own, List<RunProperties> defaults)
    {
        var arrays = new List<string?[]>(defaults.Count + 1);
        string?[] declared = new string?[SlotCount];
        if (own is not null)
        {
            AddLayer(arrays, declared, own);
        }

        foreach (RunProperties layer in defaults)
        {
            AddLayer(arrays, declared, layer);
        }

        return Merge(arrays);
    }

    private void AddLayer(List<string?[]> arrays, string?[] declared, RunProperties layer)
    {
        string?[] values = new string?[SlotCount];
        _declarer.DeclareText(values, layer, null, declared);
        arrays.Add(values);
        for (int i = 0; i < SlotCount; i++)
        {
            declared[i] ??= values[i];
        }
    }

    // Takes each group of slots as a whole from the first layer that declares any slot of the group.
    private static string?[] Merge(List<string?[]> layers)
    {
        string?[] result = new string?[SlotCount];
        foreach (int[] group in s_groups)
        {
            foreach (string?[] layer in layers)
            {
                bool declares = false;
                foreach (int slot in group)
                {
                    declares |= layer[slot] is not null;
                }

                if (!declares)
                {
                    continue;
                }

                foreach (int slot in group)
                {
                    result[slot] = layer[slot];
                }

                break;
            }
        }

        return result;
    }

    // Adds the property when the model's value differs from what the target provides; a value that the model leaves undeclared and the target provides is taken back.
    private static void AddDifference(List<AutomaticStyleProperty> properties, OutlineStyleWriter.SlotInfo info, string? effective, string? provided)
    {
        string? value = effective;
        if (value is null && provided is not null)
        {
            value = info.Reset;
        }

        if (value is not null && !string.Equals(value, provided, StringComparison.Ordinal))
        {
            properties.Add(new AutomaticStyleProperty(info.Group, info.Namespace, info.LocalName, value));
        }
    }

    private void AddTextDifference(List<AutomaticStyleProperty> properties, RunProperties? own, List<RunProperties> defaults, List<RunProperties> providedDefaults)
    {
        string?[] effective = EffectiveText(own, defaults);
        string?[] provided = EffectiveText(null, providedDefaults);
        _declarer.CollectTypefaces(effective);
        for (int i = 0; i < SlotCount; i++)
        {
            OutlineStyleWriter.SlotInfo info = OutlineStyleWriter.SlotOf((OutlineStyleWriter.Slot)i);
            if (info.Group == OdfPropertyGroup.Text)
            {
                AddDifference(properties, info, effective[i], provided[i]);
            }
        }
    }

    // FR-ODP-443: the positions of the model are measured from the text box, those of ODF from fo:margin-left of the paragraph.
    private static void AddTabStops(List<AutomaticStyleProperty> properties, List<ParagraphProperties> layers, List<ParagraphProperties> providedLayers, string? margin, string? providedMargin)
    {
        IReadOnlyList<TabStop>? stops = FirstTabStops(layers);
        if (stops is null)
        {
            return;
        }

        OdfStyleElement element = TabStopsElement(stops, Margin(margin));
        IReadOnlyList<TabStop>? providedStops = FirstTabStops(providedLayers);
        if (providedStops is not null && string.Equals(OdfStyleLayers.Canonical(element), OdfStyleLayers.Canonical(TabStopsElement(providedStops, Margin(providedMargin))), StringComparison.Ordinal))
        {
            return;
        }

        properties.Add(AutomaticStyleProperty.FromElement(OdfPropertyGroup.Paragraph, element));
    }

    private static IReadOnlyList<TabStop>? FirstTabStops(List<ParagraphProperties> layers)
    {
        foreach (ParagraphProperties layer in layers)
        {
            if (layer.TabStops is { } stops)
            {
                return stops;
            }
        }

        return null;
    }

    private static Length Margin(string? text)
    {
        return text is not null && OdfLength.TryParse(text, out Length margin) ? margin : Length.Zero;
    }

    private static OdfStyleElement TabStopsElement(IReadOnlyList<TabStop> stops, Length margin)
    {
        var children = new List<OdfStyleElement>(stops.Count);
        foreach (TabStop stop in stops)
        {
            var attributes = new List<OdfStyleAttribute> { StyleAttribute(OdfNamespace.Style, "position", OdfLength.Format(stop.Position - margin)) };
            switch (stop.Alignment)
            {
                case TabAlignment.Center:
                    attributes.Add(StyleAttribute(OdfNamespace.Style, "type", "center"));
                    break;
                case TabAlignment.Right:
                    attributes.Add(StyleAttribute(OdfNamespace.Style, "type", "right"));
                    break;
                case TabAlignment.Decimal:
                    attributes.Add(StyleAttribute(OdfNamespace.Style, "type", "char"));
                    attributes.Add(StyleAttribute(OdfNamespace.Style, "char", "."));
                    break;
                default:
                    break;
            }

            children.Add(new OdfStyleElement(OdfNamespaces.StyleUri, "tab-stop", "style", attributes, [], string.Empty));
        }

        return new OdfStyleElement(OdfNamespaces.StyleUri, "tab-stops", "style", [], children, string.Empty);
    }

    private static OdfStyleAttribute StyleAttribute(OdfNamespace ns, string localName, string value)
    {
        return new OdfStyleAttribute(ns, OdfNamespaces.UriOf(ns)!, localName, OdfNamespaces.PrefixOf(ns)!, value);
    }

    // ---- Writing lists ----

    private int WriteList(XmlWriter writer, List<ParagraphPlan> plans, int start, OdfTextContext context)
    {
        // The paragraphs of one list: consecutive list paragraphs that never need two bullet configurations at one level.
        var levels = new OutlineListLevel?[OdfListStyleWriter.Levels];
        int end = start;
        while (end < plans.Count && plans[end].List is { } config)
        {
            int index = plans[end].Level;
            if (levels[index] is { } known && !known.Equals(config))
            {
                break;
            }

            levels[index] = config;
            end++;
        }

        bool provided = true;
        for (int i = 0; i < levels.Length && provided; i++)
        {
            provided = levels[i] is null || (context.ProvidedListLevels is { } target && i < target.Count && levels[i]!.Equals(target[i]));
        }

        string? listStyle = provided ? null : _lists.GetName(levels);
        int open = 0;
        for (int i = start; i < end; i++)
        {
            ParagraphPlan plan = plans[i];
            int depth = plan.Level + 1;
            while (open > depth)
            {
                writer.WriteEndElement();
                writer.WriteEndElement();
                open--;
            }

            if (open == depth)
            {
                writer.WriteEndElement();
                MasterPageWriter.Start(writer, OdfNamespace.Text, "list-item");
            }

            while (open < depth)
            {
                _limits.RequireListDepth(_scope.Diagnostics, open + 1);
                MasterPageWriter.Start(writer, OdfNamespace.Text, "list");
                if (open == 0 && listStyle is not null)
                {
                    MasterPageWriter.Attribute(writer, OdfNamespace.Text, "style-name", listStyle);
                }

                MasterPageWriter.Start(writer, OdfNamespace.Text, "list-item");
                open++;
            }

            WriteParagraph(writer, plan, context);
        }

        while (open > 0)
        {
            writer.WriteEndElement();
            writer.WriteEndElement();
            open--;
        }

        return end;
    }

    // ---- Writing a paragraph ----

    private void WriteParagraph(XmlWriter writer, ParagraphPlan plan, OdfTextContext context)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Text, "p");
        if (context.ParagraphId?.Invoke(plan.Paragraph) is { } id)
        {
            writer.WriteAttributeString("xml", "id", null, id);
        }

        string? styleName = _styles.GetName(AutomaticStyleFamily.Paragraph, plan.Spec);
        if (styleName is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Text, "style-name", styleName);
        }

        List<Atom> atoms = Atoms(plan, context);
        int at = 0;
        while (at < atoms.Count)
        {
            int end = at + 1;
            while (end < atoms.Count && string.Equals(atoms[end].StyleName, atoms[at].StyleName, StringComparison.Ordinal) && Equals(atoms[end].Link, atoms[at].Link))
            {
                end++;
            }

            WriteGroup(writer, atoms, at, end, context);
            at = end;
        }

        writer.WriteEndElement();
    }

    private List<Atom> Atoms(ParagraphPlan plan, OdfTextContext context)
    {
        var atoms = new List<Atom>(plan.Paragraph.Items.Count);
        Hyperlink? paragraphLink = plan.RunLayers.Count > 0 ? plan.RunLayers[0].ClickHyperlink : null;
        foreach (InlineItem item in plan.Paragraph.Items)
        {
            if (item is MathItem math)
            {
                // A paragraph of ODF has no formula in the flow of its text (a formula that stands alone is an object, OdfShapeWriter).
                Losses.Report(DiagnosticDescriptors.MathConvertedOrWrittenAsPicture, ConversionLossKind.Approximated, LossSeverity.Major, "math.inline", "written as the text of its LaTeX");
                atoms.Add(new Atom(AtomKind.Text, Sanitize(MathAgentText.Of(math)), null, null, paragraphLink));
                continue;
            }

            RunProperties? properties = item switch
            {
                Run run => run.Properties,
                LineBreak lineBreak => lineBreak.Properties,
                TextField field => field.Properties,
                _ => null,
            };
            if (properties is null)
            {
                Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, ConversionLossKind.Dropped, LossSeverity.DataLoss, "text.inlineItem", "omitted: only its own format knows it");
                continue;
            }

            string? styleName = StyleOf(properties, plan);
            Hyperlink? link = properties.ClickHyperlink ?? paragraphLink;
            if (properties.ClickHyperlink is null && properties.HoverHyperlink is { ActionType: not HyperlinkActionType.NoAction })
            {
                DropAction("odf.hover");
            }

            switch (item)
            {
                case Run run:
                    atoms.Add(new Atom(AtomKind.Text, Sanitize(run.Text), null, styleName, link));
                    break;
                case LineBreak:
                    atoms.Add(new Atom(AtomKind.Break, string.Empty, null, styleName, link));
                    break;
                default:
                    AddField(atoms, (TextField)item, styleName, link, context);
                    break;
            }
        }

        return atoms;
    }

    private string? StyleOf(RunProperties properties, ParagraphPlan plan)
    {
        var text = new List<AutomaticStyleProperty>();
        AddTextDifference(text, properties, plan.RunLayers, plan.ProvidedRunLayers);
        return _styles.GetName(AutomaticStyleFamily.Text, new AutomaticStyleSpec(properties: text));
    }

    private void AddField(List<Atom> atoms, TextField field, string? styleName, Hyperlink? link, OdfTextContext context)
    {
        string cached = Sanitize(field.CachedText);
        switch (field.Type.Kind)
        {
            case FieldKind.SlideNumber:
                atoms.Add(new Atom(AtomKind.Field, cached.Length > 0 ? cached : PageNumberPlaceholder, FieldForm.PageNumber, styleName, link));
                break;
            case FieldKind.Header:
                atoms.Add(new Atom(AtomKind.Field, string.Empty, FieldForm.Header, styleName, link) { Marked = context.FieldText });
                break;
            case FieldKind.Footer:
                atoms.Add(new Atom(AtomKind.Field, string.Empty, FieldForm.Footer, styleName, link) { Marked = context.FieldText });
                break;
            case FieldKind.DateTime:
                if (context.IsPlaceholder)
                {
                    atoms.Add(new Atom(AtomKind.Field, string.Empty, FieldForm.PageDateTime, styleName, link));
                    break;
                }

                int? format = field.Type.DateTimeFormatNumber;
                string? dataStyle = format is { } number && number > 0 ? context.DateTimeStyleName?.Invoke(number) : null;
                if (format is > 1 && dataStyle is null)
                {
                    Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.field.dateTimeFormat");
                }

                bool time = format is >= 10 and <= 13;
                atoms.Add(new Atom(AtomKind.Field, cached, time ? FieldForm.Time : FieldForm.Date, styleName, link) { DataStyle = dataStyle });
                break;
            default:
                Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.field.unknown");
                atoms.Add(new Atom(AtomKind.Text, cached, null, styleName, link));
                break;
        }
    }

    private void WriteGroup(XmlWriter writer, List<Atom> atoms, int start, int end, OdfTextContext context)
    {
        Atom first = atoms[start];
        LinkTarget? target = first.Link is { } link ? ResolveLink(link, context) : null;
        if (target is { } resolved)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Text, "a");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "type", "simple");
            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "href", resolved.Href);
            if (resolved.Frame is not null)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Office, "target-frame-name", resolved.Frame);
            }

            MasterPageWriter.Attribute(writer, OdfNamespace.Xlink, "show", resolved.Show);
            if (resolved.Title is not null)
            {
                MasterPageWriter.Attribute(writer, OdfNamespace.Office, "title", resolved.Title);
            }
        }

        if (first.StyleName is not null)
        {
            MasterPageWriter.Start(writer, OdfNamespace.Text, "span");
            MasterPageWriter.Attribute(writer, OdfNamespace.Text, "style-name", first.StyleName);
        }

        for (int i = start; i < end; i++)
        {
            WriteAtom(writer, atoms, i);
        }

        if (first.StyleName is not null)
        {
            writer.WriteEndElement();
        }

        if (target is not null)
        {
            writer.WriteEndElement();
        }
    }

    private static void WriteAtom(XmlWriter writer, List<Atom> atoms, int index)
    {
        Atom atom = atoms[index];
        switch (atom.Kind)
        {
            case AtomKind.Break:
                MasterPageWriter.Start(writer, OdfNamespace.Text, "line-break");
                writer.WriteEndElement();
                break;
            case AtomKind.Field:
                WriteField(writer, atom);
                break;
            default:
                WriteText(writer, atoms, index);
                break;
        }
    }

    private static void WriteField(XmlWriter writer, Atom atom)
    {
        switch (atom.Form)
        {
            case FieldForm.PageNumber:
                MasterPageWriter.Start(writer, OdfNamespace.Text, "page-number");
                MasterPageWriter.Attribute(writer, OdfNamespace.Text, "select-page", "current");
                writer.WriteString(atom.Text);
                break;
            case FieldForm.Date:
            case FieldForm.Time:
                MasterPageWriter.Start(writer, OdfNamespace.Text, atom.Form == FieldForm.Date ? "date" : "time");
                if (atom.DataStyle is not null)
                {
                    MasterPageWriter.Attribute(writer, OdfNamespace.Style, "data-style-name", atom.DataStyle);
                }

                MasterPageWriter.Attribute(writer, OdfNamespace.Text, "fixed", "false");
                writer.WriteString(atom.Text);
                break;
            case FieldForm.PageDateTime:
                MasterPageWriter.Start(writer, OdfNamespace.Presentation, "date-time");
                break;
            case FieldForm.Header:
                MasterPageWriter.Start(writer, OdfNamespace.Presentation, "header");
                break;
            default:
                MasterPageWriter.Start(writer, OdfNamespace.Presentation, "footer");
                break;
        }

        if (atom.Marked is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.PowerSharp, "text", atom.Marked);
        }

        writer.WriteEndElement();
    }

    // Spaces, tabs and breaks of the text of one run. A space is plain only between two characters that are neither white space nor something that is not text.
    private static void WriteText(XmlWriter writer, List<Atom> atoms, int index)
    {
        string text = atoms[index].Text;
        var plain = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            switch (c)
            {
                case '\t':
                    Flush(writer, plain);
                    MasterPageWriter.Start(writer, OdfNamespace.Text, "tab");
                    writer.WriteEndElement();
                    i++;
                    break;
                case '\n':
                case '\r':
                    Flush(writer, plain);
                    MasterPageWriter.Start(writer, OdfNamespace.Text, "line-break");
                    writer.WriteEndElement();
                    i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                    break;
                case ' ':
                    int count = 1;
                    while (i + count < text.Length && text[i + count] == ' ')
                    {
                        count++;
                    }

                    if (count == 1 && IsOrdinary(CharBefore(atoms, index, i)) && IsOrdinary(CharAfter(atoms, index, i + count - 1)))
                    {
                        _ = plain.Append(' ');
                    }
                    else
                    {
                        Flush(writer, plain);
                        MasterPageWriter.Start(writer, OdfNamespace.Text, "s");
                        if (count > 1)
                        {
                            MasterPageWriter.Attribute(writer, OdfNamespace.Text, "c", count.ToString(CultureInfo.InvariantCulture));
                        }

                        writer.WriteEndElement();
                    }

                    i += count;
                    break;
                default:
                    _ = plain.Append(c);
                    i++;
                    break;
            }
        }

        Flush(writer, plain);
    }

    private static void Flush(XmlWriter writer, StringBuilder plain)
    {
        if (plain.Length > 0)
        {
            writer.WriteString(plain.ToString());
            _ = plain.Clear();
        }
    }

    // The character before a position of an atom, looking into the atom before when the position is the start; -1 when what is before is not text.
    private static int CharBefore(List<Atom> atoms, int index, int position)
    {
        if (position > 0)
        {
            return atoms[index].Text[position - 1];
        }

        if (index > 0 && atoms[index - 1].Kind == AtomKind.Text && atoms[index - 1].Text.Length > 0)
        {
            return atoms[index - 1].Text[^1];
        }

        return -1;
    }

    private static int CharAfter(List<Atom> atoms, int index, int position)
    {
        string text = atoms[index].Text;
        if (position + 1 < text.Length)
        {
            return text[position + 1];
        }

        if (index + 1 < atoms.Count && atoms[index + 1].Kind == AtomKind.Text && atoms[index + 1].Text.Length > 0)
        {
            return atoms[index + 1].Text[0];
        }

        return -1;
    }

    private static bool IsOrdinary(int c)
    {
        return c >= 0 && c is not (' ' or '\t' or '\n' or '\r');
    }

    // ---- Links ----

    private LinkTarget? ResolveLink(Hyperlink link, OdfTextContext context)
    {
        string? href;
        switch (link.ActionType)
        {
            case HyperlinkActionType.NoAction:
                return null;
            case HyperlinkActionType.Url:
                href = Sanitize(link.Url ?? string.Empty);
                break;
            case HyperlinkActionType.Slide:
                string? name = link.TargetSlide is { } slide ? context.SlideName?.Invoke(slide) : null;
                href = string.IsNullOrEmpty(name) ? null : "#" + Sanitize(name);
                break;
            case HyperlinkActionType.OpenFile:
                href = Sanitize(link.Path ?? string.Empty);
                break;
            case HyperlinkActionType.OpenPresentation:
                href = Sanitize(link.Path ?? string.Empty);
                if (link.SlideIndexInTarget is not null)
                {
                    Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.link.slideIndex");
                }

                break;
            default:
                DropAction("odf.link." + link.ActionType.ToString());
                return null;
        }

        if (string.IsNullOrEmpty(href))
        {
            DropAction("odf.link.withoutTarget");
            return null;
        }

        string? frame = string.IsNullOrEmpty(link.TargetFrame) ? null : Sanitize(link.TargetFrame);
        string? title = string.IsNullOrEmpty(link.Tooltip) ? null : Sanitize(link.Tooltip);
        return new LinkTarget(href, frame, string.Equals(frame, "_blank", StringComparison.Ordinal) ? "new" : "replace", title);
    }

    private void DropAction(string feature)
    {
        Losses.Report(DiagnosticDescriptors.ClickActionDropped, feature);
    }

    // Drops what XML 1.0 forbids: a lone surrogate or a control character would make the writer fail.
    private static string Sanitize(string text)
    {
        bool clean = true;
        for (int i = 0; i < text.Length && clean; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else
            {
                clean = XmlConvert.IsXmlChar(c);
            }
        }

        if (clean)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    // ---- Records ----

    private sealed class ParagraphPlan
    {
        public ParagraphPlan(Paragraph paragraph, int level, OutlineListLevel? list, AutomaticStyleSpec spec, List<RunProperties> runLayers, List<RunProperties> providedRunLayers)
        {
            Paragraph = paragraph;
            Level = level;
            List = list;
            Spec = spec;
            RunLayers = runLayers;
            ProvidedRunLayers = providedRunLayers;
        }

        public Paragraph Paragraph { get; }

        public int Level { get; }

        public OutlineListLevel? List { get; }

        public AutomaticStyleSpec Spec { get; }

        public List<RunProperties> RunLayers { get; }

        public List<RunProperties> ProvidedRunLayers { get; }
    }

    private enum AtomKind
    {
        Text,
        Break,
        Field,
    }

    private enum FieldForm
    {
        None,
        PageNumber,
        Date,
        Time,
        PageDateTime,
        Header,
        Footer,
    }

    private sealed record Atom(AtomKind Kind, string Text, FieldForm? FormOrNull, string? StyleName, Hyperlink? Link)
    {
        public FieldForm Form => FormOrNull ?? FieldForm.None;

        public string? DataStyle { get; init; }

        public string? Marked { get; init; }
    }

    private readonly record struct LinkTarget(string Href, string? Frame, string Show, string? Title);
}
