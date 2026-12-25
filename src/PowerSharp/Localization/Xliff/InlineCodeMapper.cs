// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using PowerSharp.Enhancements;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;

namespace PowerSharp.Localization;

/// <summary>What an inline code of a translation unit stands for.</summary>
internal enum InlineCodeKind
{
    /// <summary>A span of text whose run formatting differs from that of the first run of its paragraph (<c>pc</c>).</summary>
    Format,

    /// <summary>A span of text that follows a hyperlink (<c>pc</c>).</summary>
    Link,

    /// <summary>A field such as the slide number or the date (<c>ph</c>).</summary>
    Field,

    /// <summary>A line break inside a paragraph (<c>ph</c>).</summary>
    LineBreak,

    /// <summary>The break between two paragraphs of a unit of shape granularity (<c>ph</c>).</summary>
    ParagraphBreak,

    /// <summary>An equation (<c>ph</c>).</summary>
    Math,

    /// <summary>Inline content that the model does not understand (<c>ph</c>).</summary>
    Preserved,
}

/// <summary>One node of the inline content of a translation unit: a <see cref="InlineText"/> or an <see cref="InlineCode"/>.</summary>
internal abstract class InlineNode
{
    private protected InlineNode()
    {
    }
}

/// <summary>A piece of plain text.</summary>
internal sealed class InlineText : InlineNode
{
    internal InlineText(string text)
    {
        Text = text;
    }

    /// <summary>Gets the text, never empty. It is kept exactly as the runs hold it; the writer escapes it.</summary>
    internal string Text { get; }
}

/// <summary>
/// An inline code of XLIFF 2.1 (section 4.3.4): a paired code <c>pc</c> that holds <see cref="Children"/>, or a placeholder
/// <c>ph</c> that holds nothing.
/// </summary>
internal sealed class InlineCode : InlineNode
{
    private static readonly InlineNode[] s_noChildren = [];

    internal InlineCode(
        string id,
        InlineCodeKind kind,
        bool isPlaceholder,
        string type,
        string? subType,
        string? dataRef,
        bool canDelete,
        bool canCopy,
        bool canReorder,
        string? equivalentText,
        string? display,
        InlineNode[]? children,
        InlineItem? item = null)
    {
        Id = id;
        Kind = kind;
        IsPlaceholder = isPlaceholder;
        Type = type;
        SubType = subType;
        DataRef = dataRef;
        CanDelete = canDelete;
        CanCopy = canCopy;
        CanReorder = canReorder;
        EquivalentText = equivalentText;
        Display = display;
        Children = new ReadOnlyCollection<InlineNode>(children ?? s_noChildren);
        Item = item;
    }

    /// <summary>Gets the code ID: a decimal number, unique among the codes of the unit (<c>id</c>).</summary>
    internal string Id { get; }

    /// <summary>Gets what the code stands for.</summary>
    internal InlineCodeKind Kind { get; }

    /// <summary>Gets a value indicating whether the code is a placeholder (<c>ph</c>) rather than a paired code (<c>pc</c>).</summary>
    internal bool IsPlaceholder { get; }

    /// <summary>Gets the <c>type</c> attribute: <c>fmt</c>, <c>link</c> or <c>other</c>.</summary>
    internal string Type { get; }

    /// <summary>Gets the <c>subType</c> attribute (<c>xlf:b</c>, <c>xlf:lb</c>, <c>ps:slide-number</c>), or <see langword="null"/> for none.</summary>
    internal string? SubType { get; }

    /// <summary>
    /// Gets the ID of the entry of <see cref="InlineCodedText.Data"/> that holds what the code stands for: <c>dataRefStart</c> of a
    /// <c>pc</c>, <c>dataRef</c> of a <c>ph</c>; <see langword="null"/> when the code needs none (a line break that declares nothing).
    /// </summary>
    internal string? DataRef { get; }

    /// <summary>Gets <c>canDelete</c>: whether a translator may remove the code. <see langword="false"/> keeps fields and breaks in the target.</summary>
    internal bool CanDelete { get; }

    /// <summary>Gets <c>canCopy</c>: whether a translator may repeat the code.</summary>
    internal bool CanCopy { get; }

    /// <summary>Gets <c>canReorder</c>: whether a translator may move the code relative to the other codes.</summary>
    internal bool CanReorder { get; }

    /// <summary>Gets the <c>equiv</c> attribute: the text the code stands for in a rendering (the cached text of a field), or <see langword="null"/>.</summary>
    internal string? EquivalentText { get; }

    /// <summary>Gets the <c>disp</c> attribute: a short name for display in a translation tool, or <see langword="null"/>.</summary>
    internal string? Display { get; }

    /// <summary>Gets the content of a paired code; empty for a placeholder.</summary>
    internal IReadOnlyList<InlineNode> Children { get; }

    /// <summary>
    /// Gets the item of the paragraph that the code stands for, from which the import restores the content: the field, break, equation or
    /// preserved item of a placeholder, the first run of a formatted span, the first item of a hyperlink; <see langword="null"/> for the
    /// break between two paragraphs.
    /// </summary>
    internal InlineItem? Item { get; }

    /// <summary>Gets the ID of the code that this one repeats (<c>copyOf</c>), or <see langword="null"/>. Only a target has such codes.</summary>
    internal string? CopyOf { get; private init; }

    /// <summary>Makes the code of a target that stands for the same as this one.</summary>
    /// <param name="id">The ID: the one of this code where it is used first, a new one where it is repeated.</param>
    /// <param name="children">The content.</param>
    /// <returns>The code.</returns>
    internal InlineCode InTarget(string id, InlineNode[] children)
    {
        return new InlineCode(id, Kind, IsPlaceholder, Type, SubType, DataRef, CanDelete, CanCopy, CanReorder, EquivalentText, Display, children, Item)
        {
            CopyOf = id == Id ? null : Id,
        };
    }
}

/// <summary>One entry of the <c>originalData</c> of a unit: what the codes that point at it stand for (<c>data</c>).</summary>
internal sealed class InlineData
{
    internal InlineData(string id, string value)
    {
        Id = id;
        Value = value;
    }

    /// <summary>Gets the ID of the entry: <c>d1</c>, <c>d2</c> in the order of first use.</summary>
    internal string Id { get; }

    /// <summary>
    /// Gets the content, written by <see cref="InlineCodeMapper"/> as the kind of the entry followed by <c>;key=value</c> pairs
    /// with the characters <c>%</c>, <c>;</c> and <c>=</c> written as <c>%XXXX</c> (the UTF-16 unit in four hexadecimal digits).
    /// </summary>
    internal string Value { get; }
}

/// <summary>The content of one translation unit as text and inline codes, with the data the codes point at (FR-ENH-140).</summary>
internal sealed class InlineCodedText
{
    internal InlineCodedText(InlineNode[] nodes, InlineData[] data, int codeCount, int maxDepth)
    {
        Nodes = new ReadOnlyCollection<InlineNode>(nodes);
        Data = new ReadOnlyCollection<InlineData>(data);
        CodeCount = codeCount;
        MaxDepth = maxDepth;
    }

    /// <summary>Gets the top-level nodes in order.</summary>
    internal IReadOnlyList<InlineNode> Nodes { get; }

    /// <summary>Gets the entries of the <c>originalData</c> of the unit in the order of first use; empty when no code needs data.</summary>
    internal IReadOnlyList<InlineData> Data { get; }

    /// <summary>Gets the number of codes, <c>pc</c> and <c>ph</c> together.</summary>
    internal int CodeCount { get; }

    /// <summary>Gets the deepest nesting of paired codes: 0 without any, 1 for flat spans, 2 for a formatted span inside a link.</summary>
    internal int MaxDepth { get; }

    /// <summary>Returns the text without the codes: the text nodes of the unit joined, the codes dropped.</summary>
    /// <returns>The text.</returns>
    internal string ToPlainText()
    {
        var builder = new StringBuilder();
        AppendPlainText(builder, Nodes);
        return builder.ToString();
    }

    private static void AppendPlainText(StringBuilder builder, IReadOnlyList<InlineNode> nodes)
    {
        foreach (InlineNode node in nodes)
        {
            if (node is InlineText text)
            {
                _ = builder.Append(text.Text);
            }
            else if (node is InlineCode code)
            {
                AppendPlainText(builder, code.Children);
            }
        }
    }
}

/// <summary>
/// Turns the runs, fields and breaks of the paragraphs of a translation unit into text and inline codes (spec 40 FR-ENH-140): the
/// model that the XLIFF writer serializes as <c>pc</c> and <c>ph</c> elements and <c>originalData</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Formatting spans.</b> The formatting of the first run of a paragraph that has text (the <i>baseline</i>) is not coded: the text
/// of every run that declares the same formatting is plain text. A run that declares other formatting becomes a <c>pc</c> of type
/// <c>fmt</c>; adjacent runs of the same formatting form one span. The <c>originalData</c> entry that the span points at starts with
/// <c>rPr</c> and lists every declared value of the run properties that the model can hold: size, bold, italic, underline, strike,
/// capitalization, spacing, kerning, baseline shift, language tags, flags, bookmark, fonts, highlight, color, hover hyperlink and the
/// preserved XML of the properties. A run that differs in something the entry cannot say, such as a gradient or an outline, is a span too. The proofing state (<c>dirty</c>, <c>err</c>, <c>smtClean</c>, <c>smtId</c>) is not formatting
/// and is left out. The span has <c>subType</c> <c>xlf:b</c>, <c>xlf:i</c> or <c>xlf:u</c> when the run declares only that value. The
/// import task takes the baseline from the first run of the paragraph in the deck.
/// </para>
/// <para>
/// <b>Hyperlinks.</b> A series of adjacent items with the same click hyperlink forms one <c>pc</c> of type <c>link</c> whose entry
/// starts with <c>hlink</c> and holds the action, its target (<c>url</c>, <c>slide</c>, <c>path</c>, <c>macro</c>, ...) and the
/// tooltip. Formatted spans inside it nest in it (depth 2).
/// </para>
/// <para>
/// <b>Placeholders.</b> A field is a <c>ph</c> of type <c>other</c> with <c>subType</c> <c>ps:slide-number</c>,
/// <c>ps:date-time</c>, <c>ps:header</c>, <c>ps:footer</c> or <c>ps:field</c>, the cached text as <c>equiv</c> and
/// <c>canDelete="no"</c>; its entry starts with <c>fld</c> and holds the type token, the GUID when the field has one, the cached text and
/// the formatting. A line break is a <c>ph</c> of type <c>fmt</c>, <c>subType</c> <c>xlf:lb</c>, <c>canDelete="no"</c>; it has an entry
/// (<c>br</c>) only when its properties declare something. An equation and preserved inline content are <c>ph</c> codes
/// <c>ps:math</c> and <c>ps:preserved</c> that point at an entry (<c>math</c>, <c>preserved</c>) with the paragraph and item index
/// that the import uses to put the original item back. The break between two paragraphs of a unit of shape granularity is a
/// <c>ph</c> <c>ps:paragraph</c> that can be neither deleted, copied nor reordered.
/// </para>
/// <para>
/// IDs are decimal numbers from 1 in document order, an outer code before the codes inside it. Entries get <c>d1</c>, <c>d2</c> in the
/// order of first use, and equal values share one entry. Runs without text produce nothing. A unit without a text body (a comment, an
/// alternative text) is one text node.
/// </para>
/// </remarks>
internal static class InlineCodeMapper
{
    private const string FormatData = "rPr";
    private const string LinkData = "hlink";
    private const string FieldData = "fld";
    private const string BreakData = "br";
    private const string MathData = "math";
    private const string PreservedData = "preserved";
    private const string NestingLimitName = nameof(EnhancementLimits.MaxXliffInlineNestingDepth);
    private const string FormatType = "fmt";
    private const string LinkType = "link";
    private const string OtherType = "other";

    // The link has a code of its own.
    private static readonly RunPropertiesComparer s_sameFormat = RunPropertiesComparer.Ignoring([.. RunPropertiesComparer.Default.Ignored, nameof(RunProperties.ClickHyperlink)]);

    /// <summary>Maps the content of a translation unit.</summary>
    /// <param name="unit">The unit.</param>
    /// <param name="options">The options; the nesting depth limit is read from <see cref="XliffOptions.Limits"/>.</param>
    /// <returns>The text and codes of the unit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The codes nest deeper than <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/> (PS0511).</exception>
    internal static InlineCodedText Map(XliffUnit unit, XliffOptions options)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(options);
        if (unit.Body is not { } body)
        {
            return unit.Text.Length == 0
                ? new InlineCodedText([], [], 0, 0)
                : new InlineCodedText([new InlineText(unit.Text)], [], 0, 0);
        }

        var builder = new Builder();
        var nodes = new List<InlineNode>();
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        for (int p = 0; p < unit.ParagraphIndexes.Count; p++)
        {
            int index = unit.ParagraphIndexes[p];
            if (p > 0)
            {
                nodes.Add(builder.NewCode(InlineCodeKind.ParagraphBreak, true, OtherType, "ps:paragraph", null, false, false, false, null, "paragraph break", null));
            }

            builder.AddParagraph(nodes, paragraphs[index], index);
        }

        int limit = options.Limits.MaxXliffInlineNestingDepth;
        int depth = Depth(nodes);
        if (depth > limit)
        {
            DiagnosticsReporter reporter = unit.Node.Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
            reporter.ThrowLimitExceeded(new LimitId(NestingLimitName), limit, depth);
        }

        return new InlineCodedText([.. nodes], [.. builder.Data], builder.CodeCount, depth);
    }

    private static int Depth(IReadOnlyList<InlineNode> nodes)
    {
        int depth = 0;
        foreach (InlineNode node in nodes)
        {
            if (node is InlineCode { IsPlaceholder: false } code)
            {
                depth = Math.Max(depth, 1 + Depth(code.Children));
            }
        }

        return depth;
    }

    // The properties that a span or a placeholder stores: the formatting without the click hyperlink (the link span holds it) and
    // without the proofing state. Two runs have the same formatting when these strings are equal.
    private static string FormatKey(RunProperties properties)
    {
        var writer = new PairWriter();
        WriteFormatting(writer, properties);
        return writer.ToString();
    }

    private static void WriteFormatting(PairWriter writer, RunProperties p)
    {
        if (p.Size is { } size)
        {
            writer.Add("sz", size.ToCentipoints());
        }

        writer.Add("b", p.Bold);
        writer.Add("i", p.Italic);
        if (p.Underline is { } underline)
        {
            writer.Add("u", underline == TextUnderline.Unknown ? p.UnderlineRawToken ?? string.Empty : underline.ToString());
        }

        if (p.Strike is { } strike)
        {
            writer.Add("strike", strike == TextStrike.Unknown ? p.StrikeRawToken ?? string.Empty : strike.ToString());
        }

        if (p.Caps is { } caps)
        {
            writer.Add("cap", caps == TextCaps.Unknown ? p.CapsRawToken ?? string.Empty : caps.ToString());
        }

        if (p.Spacing is { } spacing)
        {
            writer.Add("spc", spacing.ToCentipoints());
        }

        if (p.KerningMinSize is { } kerning)
        {
            writer.Add("kern", kerning.ToCentipoints());
        }

        if (p.Baseline is { } baseline)
        {
            writer.Add("baseline", baseline.Units);
        }

        writer.Add("lang", p.Language);
        writer.Add("altLang", p.AlternateLanguage);
        writer.Add("kumimoji", p.Kumimoji);
        writer.Add("normH", p.NormalizeHeight);
        writer.Add("noProof", p.NoProof);
        writer.Add("bmk", p.Bookmark);
        WriteFont(writer, "latin", p.Latin);
        WriteFont(writer, "ea", p.EastAsian);
        WriteFont(writer, "cs", p.ComplexScript);
        WriteFont(writer, "sym", p.Symbol);
        if (p.Highlight is { } highlight)
        {
            writer.Add("highlight", DescribeColor(highlight));
        }

        if (p.Fill is SolidFill { Color: { } color })
        {
            writer.Add("color", DescribeColor(color));
        }

        writer.Add("rtl", p.RightToLeft);
        if (p.HoverHyperlink is { } hover)
        {
            writer.Add("hover", SerializeHyperlink(hover));
        }

        if (p.PreservedOrNull is { } preserved)
        {
            foreach (PreservedPayload payload in preserved)
            {
                writer.Add("x", payload.Text ?? "#binary:" + payload.ByteSize.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    private static void WriteFont(PairWriter writer, string key, TextFont? font)
    {
        if (font is null)
        {
            return;
        }

        writer.Add(key, font.Typeface);
        writer.Add(key + ".panose", font.Panose);
        if (font.PitchFamily is { } pitch)
        {
            writer.Add(key + ".pitch", (long)pitch);
        }

        if (font.Charset is { } charset)
        {
            writer.Add(key + ".charset", (long)charset);
        }
    }

    private static string DescribeColor(ColorSpec color)
    {
        var text = new StringBuilder(color.ToString());
        foreach (ColorTransform transform in color.Transforms)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {transform.Kind}:{transform.Value}");
        }

        return text.ToString();
    }

    private static string SerializeHyperlink(Hyperlink link)
    {
        var writer = new PairWriter();
        writer.Add("action", link.ActionType.ToString());
        writer.Add("url", link.Url);
        if (link.TargetSlide is { } slide)
        {
            writer.Add("slide", (long)slide.Id);
        }

        if (link.TargetCustomShow is { } show)
        {
            writer.Add("show", show.Name);
            writer.Add("return", link.ReturnAfterCustomShow);
        }

        writer.Add("path", link.Path);
        if (link.SlideIndexInTarget is { } slideIndex)
        {
            writer.Add("slideindex", (long)slideIndex);
        }

        writer.Add("macro", link.MacroName);
        if (link.OleVerb is { } verb)
        {
            writer.Add("verb", (long)verb);
        }

        writer.Add("rawAction", link.RawAction);
        writer.Add("rawTarget", link.RawTarget);
        writer.Add("tooltip", link.Tooltip);
        writer.Add("frame", link.TargetFrame);
        if (!link.History)
        {
            writer.Add("history", false);
        }

        if (link.HighlightClick)
        {
            writer.Add("highlightClick", true);
        }

        if (link.EndSounds)
        {
            writer.Add("endSounds", true);
        }

        if (link.Sound is { } sound)
        {
            writer.Add("sound", sound.Name);
        }

        if (link.ColorSource != HyperlinkColorSource.Theme)
        {
            writer.Add("color", link.ColorSource.ToString());
        }

        return writer.ToString();
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    // The click hyperlink of an item as the string that decides which items share a link span; null for an item without one.
    private static string? LinkKey(InlineItem item)
    {
        return PropertiesOf(item)?.ClickHyperlink is { } link ? SerializeHyperlink(link) : null;
    }

    private static string? SubTypeOfFormat(string key)
    {
        if (string.Equals(key, "b=1", StringComparison.Ordinal))
        {
            return "xlf:b";
        }

        if (string.Equals(key, "i=1", StringComparison.Ordinal))
        {
            return "xlf:i";
        }

        return key.StartsWith("u=", StringComparison.Ordinal)
            && !key.Contains(';', StringComparison.Ordinal)
            && !string.Equals(key, "u=None", StringComparison.Ordinal)
            ? "xlf:u"
            : null;
    }

    private static string FieldSubType(FieldKind kind)
    {
        return kind switch
        {
            FieldKind.SlideNumber => "ps:slide-number",
            FieldKind.DateTime => "ps:date-time",
            FieldKind.Header => "ps:header",
            FieldKind.Footer => "ps:footer",
            _ => "ps:field",
        };
    }

    private static string FieldDisplay(FieldKind kind)
    {
        return kind switch
        {
            FieldKind.SlideNumber => "slide number",
            FieldKind.DateTime => "date and time",
            FieldKind.Header => "header",
            FieldKind.Footer => "footer",
            _ => "field",
        };
    }

    // Writes ;key=value pairs of a data entry; a null value writes nothing.
    private sealed class PairWriter
    {
        private readonly StringBuilder _text = new();

        internal void Add(string key, string? value)
        {
            if (value is null)
            {
                return;
            }

            if (_text.Length > 0)
            {
                _ = _text.Append(';');
            }

            _ = _text.Append(key).Append('=');
            AppendEscaped(_text, value);
        }

        internal void Add(string key, long value)
        {
            Add(key, value.ToString(CultureInfo.InvariantCulture));
        }

        internal void Add(string key, bool? value)
        {
            if (value is { } flag)
            {
                Add(key, flag ? "1" : "0");
            }
        }

        public override string ToString()
        {
            return _text.ToString();
        }

        // The value is escaped so that it holds no separator, no control character and no unpaired surrogate, whatever a file wrote.
        private static void AppendEscaped(StringBuilder builder, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    _ = builder.Append(c).Append(value[i + 1]);
                    i++;
                    continue;
                }

                bool edgeSpace = c == ' ' && (i == 0 || i == value.Length - 1);
                if (c < ' ' || c is '%' or ';' or '=' or '\uFFFE' or '\uFFFF' || char.IsSurrogate(c) || edgeSpace)
                {
                    _ = builder.Append('%').Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                }
                else
                {
                    _ = builder.Append(c);
                }
            }
        }
    }

    // Holds the counters of one unit: code IDs, data entries and the entries already written.
    private sealed class Builder
    {
        private readonly Dictionary<string, string> _dataIds = new(StringComparer.Ordinal);

        internal List<InlineData> Data { get; } = [];

        internal int CodeCount { get; private set; }

        internal InlineCode NewCode(
            InlineCodeKind kind,
            bool isPlaceholder,
            string type,
            string? subType,
            string? dataRef,
            bool canDelete,
            bool canCopy,
            bool canReorder,
            string? equivalentText,
            string? display,
            InlineNode[]? children,
            InlineItem? item = null)
        {
            CodeCount++;
            return new InlineCode(
                CodeCount.ToString(CultureInfo.InvariantCulture),
                kind,
                isPlaceholder,
                type,
                subType,
                dataRef,
                canDelete,
                canCopy,
                canReorder,
                equivalentText,
                display,
                children,
                item);
        }

        internal void AddParagraph(List<InlineNode> output, Paragraph paragraph, int paragraphIndex)
        {
            Run? baseline = BaselineOf(paragraph);
            IReadOnlyList<InlineItem> items = paragraph.Items;
            int start = 0;
            while (start < items.Count)
            {
                string? link = LinkKey(items[start]);
                int end = start + 1;
                if (link is null)
                {
                    // The items up to the next one that follows a link.
                    while (end < items.Count && LinkKey(items[end]) is null)
                    {
                        end++;
                    }

                    AddItems(output, items, start, end, baseline, paragraphIndex);
                    start = end;
                    continue;
                }

                while (end < items.Count && string.Equals(LinkKey(items[end]), link, StringComparison.Ordinal))
                {
                    end++;
                }

                if (HasContent(items, start, end))
                {
                    AddLink(output, items, start, end, link, baseline, paragraphIndex);
                }

                start = end;
            }
        }

        private void AddLink(List<InlineNode> output, IReadOnlyList<InlineItem> items, int start, int end, string link, Run? baseline, int paragraphIndex)
        {
            // The ID of the link comes before the IDs of the codes inside it, so the code is made once its content is known.
            int reservedNumber = ++CodeCount;
            string dataRef = DataRef(LinkData + ";" + link);
            var children = new List<InlineNode>();
            AddItems(children, items, start, end, baseline, paragraphIndex);
            output.Add(new InlineCode(
                reservedNumber.ToString(CultureInfo.InvariantCulture),
                InlineCodeKind.Link,
                false,
                LinkType,
                null,
                dataRef,
                true,
                true,
                true,
                null,
                null,
                [.. children],
                items[start]));
        }

        private void AddItems(List<InlineNode> output, IReadOnlyList<InlineItem> items, int start, int end, Run? baseline, int paragraphIndex)
        {
            int k = start;
            while (k < end)
            {
                InlineItem item = items[k];
                switch (item)
                {
                    case Run:
                        k = AddRuns(output, items, k, end, baseline);
                        break;
                    case TextField field:
                        output.Add(MakeField(field, paragraphIndex, k));
                        k++;
                        break;
                    case LineBreak lineBreak:
                        output.Add(MakeLineBreak(lineBreak));
                        k++;
                        break;
                    case MathItem:
                        output.Add(MakeOpaque(InlineCodeKind.Math, MathData, "ps:math", "equation", item, paragraphIndex, k));
                        k++;
                        break;
                    default:
                        output.Add(MakeOpaque(InlineCodeKind.Preserved, PreservedData, "ps:preserved", "preserved content", item, paragraphIndex, k));
                        k++;
                        break;
                }
            }
        }

        // Adds the text of the run at k, and of the runs after it that continue the same text or span; returns the index after them.
        private int AddRuns(List<InlineNode> output, IReadOnlyList<InlineItem> items, int k, int end, Run? baseline)
        {
            // Runs without text give nothing and do not decide the formatting of the series.
            int next = k;
            while (next < end && items[next] is Run { Text.Length: 0 })
            {
                next++;
            }

            if (next >= end || items[next] is not Run first)
            {
                return next;
            }

            string key = FormatKey(first.Properties);
            bool plain = baseline is not null && HasFormatOf(baseline, first, key);
            var text = new StringBuilder();
            while (next < end && items[next] is Run run)
            {
                if (run.Text.Length > 0)
                {
                    if (!HasFormatOf(run, first, key))
                    {
                        break;
                    }

                    _ = text.Append(run.Text);
                }

                next++;
            }

            if (plain)
            {
                AppendText(output, text.ToString());
            }
            else
            {
                output.Add(MakeSpan(key, text.ToString(), first));
            }

            return next;
        }

        private InlineCode MakeSpan(string key, string text, Run first)
        {
            string dataRef = DataRef(FormatData + (key.Length > 0 ? ";" + key : string.Empty));
            return NewCode(InlineCodeKind.Format, false, FormatType, SubTypeOfFormat(key), dataRef, true, true, true, null, null, [new InlineText(text)], first);
        }

        private InlineCode MakeField(TextField field, int paragraphIndex, int itemIndex)
        {
            var writer = new PairWriter();
            writer.Add("type", field.Type.Token);
            if (field.HasId)
            {
                writer.Add("guid", field.Id.ToString("D", CultureInfo.InvariantCulture));
            }

            writer.Add("text", field.CachedText);
            writer.Add("para", paragraphIndex);
            writer.Add("item", itemIndex);
            string formatting = FormatKey(field.Properties);
            string value = FieldData + ";" + writer + (formatting.Length > 0 ? ";" + formatting : string.Empty);
            FieldKind kind = field.Type.Kind;
            return NewCode(
                InlineCodeKind.Field,
                true,
                OtherType,
                FieldSubType(kind),
                DataRef(value),
                false,
                false,
                true,
                field.CachedText.Length > 0 ? field.CachedText : null,
                FieldDisplay(kind),
                null,
                field);
        }

        private InlineCode MakeLineBreak(LineBreak lineBreak)
        {
            string formatting = FormatKey(lineBreak.Properties);
            string? dataRef = formatting.Length > 0 ? DataRef(BreakData + ";" + formatting) : null;
            return NewCode(InlineCodeKind.LineBreak, true, FormatType, "xlf:lb", dataRef, false, true, true, null, "line break", null, lineBreak);
        }

        private InlineCode MakeOpaque(InlineCodeKind kind, string dataKind, string subType, string display, InlineItem item, int paragraphIndex, int itemIndex)
        {
            var writer = new PairWriter();
            writer.Add("para", paragraphIndex);
            writer.Add("item", itemIndex);
            return NewCode(kind, true, OtherType, subType, DataRef(dataKind + ";" + writer), false, false, true, null, display, null, item);
        }

        private string DataRef(string value)
        {
            if (_dataIds.TryGetValue(value, out string? existing))
            {
                return existing;
            }

            string id = "d" + (Data.Count + 1).ToString(CultureInfo.InvariantCulture);
            _dataIds.Add(value, id);
            Data.Add(new InlineData(id, value));
            return id;
        }

        // The key leaves out what a text cannot say exactly, such as a gradient, so the properties count as well.
        private static bool HasFormatOf(Run run, Run other, string keyOfOther)
        {
            return ReferenceEquals(run, other)
                || (string.Equals(FormatKey(run.Properties), keyOfOther, StringComparison.Ordinal) && s_sameFormat.Equals(run.Properties, other.Properties));
        }

        private static Run? BaselineOf(Paragraph paragraph)
        {
            foreach (Run run in paragraph.Runs)
            {
                if (run.Text.Length > 0)
                {
                    return run;
                }
            }

            return null;
        }

        private static bool HasContent(IReadOnlyList<InlineItem> items, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                if (items[i] is not Run run || run.Text.Length > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static void AppendText(List<InlineNode> output, string text)
        {
            if (output.Count > 0 && output[^1] is InlineText previous)
            {
                output[^1] = new InlineText(previous.Text + text);
            }
            else
            {
                output.Add(new InlineText(text));
            }
        }
    }
}
