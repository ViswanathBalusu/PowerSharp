// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Text.Unicode;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Svg;

/// <summary>The font that a piece of SVG text asks for: the families in order, the size in user units, bold and italic.</summary>
/// <param name="Families">The <c>font-family</c> list, generic families (<c>serif</c>, <c>sans-serif</c>, <c>monospace</c>, <c>cursive</c>, <c>fantasy</c>) included, in order of preference.</param>
/// <param name="Size">The <c>font-size</c> in user units.</param>
/// <param name="Bold">Whether <c>font-weight</c> asks for bold (a weight of 600 or more).</param>
/// <param name="Italic">Whether <c>font-style</c> asks for italic or oblique.</param>
internal readonly record struct SvgTextFont(IReadOnlyList<string> Families, float Size, bool Bold, bool Italic)
{
    /// <summary>Tells whether two requests ask for the same font: the same families in order, size, weight and style.</summary>
    /// <param name="other">The other request.</param>
    /// <returns><see langword="true"/> when shaping with either gives the same glyphs.</returns>
    internal bool IsSameFont(in SvgTextFont other)
    {
        if (Size != other.Size || Bold != other.Bold || Italic != other.Italic || Families.Count != other.Families.Count)
        {
            return false;
        }

        for (int i = 0; i < Families.Count; i++)
        {
            if (!string.Equals(Families[i], other.Families[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// The shaped glyphs of one stretch of text that one face covers (chapter 12): the glyphs in visual order, their advances and offsets in
/// user units with y down, the range of the shaped string that they cover and the metrics of the face that decorations use.
/// </summary>
internal sealed class SvgShapedItem
{
    /// <summary>Initializes an item.</summary>
    /// <param name="start">The first UTF-16 unit of the shaped string that the item covers.</param>
    /// <param name="length">The number of units that the item covers.</param>
    /// <param name="face">The face.</param>
    /// <param name="emSize">The font size in user units.</param>
    /// <param name="synthetic">The synthetic bold and oblique of a face that lacks the style.</param>
    /// <param name="glyphIds">The glyph ids in visual order.</param>
    /// <param name="advances">The advance of each glyph along the baseline, in user units.</param>
    /// <param name="offsets">The offset of each glyph from the pen position, x to the right and y down, in user units.</param>
    /// <param name="clusters">The range of the shaped string that each glyph stands for.</param>
    /// <param name="metrics">The metrics of the face at this size.</param>
    internal SvgShapedItem(
        int start,
        int length,
        IFontFaceRef face,
        float emSize,
        SyntheticStyle synthetic,
        uint[] glyphIds,
        float[] advances,
        PointF[] offsets,
        GlyphCluster[] clusters,
        SvgTextMetrics metrics)
    {
        Start = start;
        Length = length;
        Face = face;
        EmSize = emSize;
        Synthetic = synthetic;
        GlyphIds = glyphIds;
        Advances = advances;
        Offsets = offsets;
        Clusters = clusters;
        Metrics = metrics;
    }

    /// <summary>Gets the first UTF-16 unit of the shaped string that the item covers.</summary>
    internal int Start { get; }

    /// <summary>Gets the number of units that the item covers.</summary>
    internal int Length { get; }

    /// <summary>Gets the face.</summary>
    internal IFontFaceRef Face { get; }

    /// <summary>Gets the font size in user units.</summary>
    internal float EmSize { get; }

    /// <summary>Gets the synthetic style.</summary>
    internal SyntheticStyle Synthetic { get; }

    /// <summary>Gets the glyph ids in visual order.</summary>
    internal uint[] GlyphIds { get; }

    /// <summary>Gets the advance of each glyph.</summary>
    internal float[] Advances { get; }

    /// <summary>Gets the offset of each glyph.</summary>
    internal PointF[] Offsets { get; }

    /// <summary>Gets the cluster of each glyph, in units of the shaped string.</summary>
    internal GlyphCluster[] Clusters { get; }

    /// <summary>Gets the metrics of the face at this size.</summary>
    internal SvgTextMetrics Metrics { get; }
}

/// <summary>The vertical metrics of a face at one size, in user units, positive above the baseline.</summary>
/// <param name="Ascent">The height of the line above the baseline.</param>
/// <param name="Descent">The depth of the line below the baseline, positive.</param>
/// <param name="UnderlinePosition">The centre of the underline above the baseline; negative below it.</param>
/// <param name="UnderlineThickness">The thickness of the underline.</param>
/// <param name="StrikeoutPosition">The centre of the line-through above the baseline.</param>
/// <param name="StrikeoutThickness">The thickness of the line-through.</param>
internal readonly record struct SvgTextMetrics(float Ascent, float Descent, float UnderlinePosition, float UnderlineThickness, float StrikeoutPosition, float StrikeoutThickness);

/// <summary>Shapes text with the font system (chapter 12); the layout of SVG text is independent of where the glyphs come from.</summary>
internal interface ISvgTextShaper
{
    /// <summary>Shapes a string of one font and one direction.</summary>
    /// <param name="text">The string, in logical order.</param>
    /// <param name="font">The font that is asked for.</param>
    /// <param name="rightToLeft">Whether the string is one right-to-left run.</param>
    /// <param name="items">Receives one item for each stretch of the string that one face covers, in logical order; their ranges tile the string.</param>
    /// <returns><see langword="false"/> when no face is available for the font, so that nothing is shaped.</returns>
    bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items);
}

/// <summary>One thing that a laid-out text draws: a glyph run or a rectangle of a text decoration, with the element whose paint it takes.</summary>
internal sealed class SvgTextDraw
{
    /// <summary>Initializes a draw of glyphs.</summary>
    /// <param name="owner">The element whose paint the glyphs take.</param>
    /// <param name="style">The style of <paramref name="owner"/>.</param>
    /// <param name="run">The glyph run in the user space of the text element.</param>
    /// <param name="transform">The rotation of a glyph about its origin, or the identity.</param>
    internal SvgTextDraw(SvgElement owner, SvgStyle style, GlyphRun run, Matrix3x2 transform)
    {
        Owner = owner;
        Style = style;
        Run = run;
        Transform = transform;
    }

    /// <summary>Initializes a draw of a decoration rectangle.</summary>
    /// <param name="owner">The element whose paint the rectangle takes.</param>
    /// <param name="style">The style of <paramref name="owner"/>.</param>
    /// <param name="rectangle">The rectangle as a path in the user space of the text element.</param>
    internal SvgTextDraw(SvgElement owner, SvgStyle style, Path rectangle)
    {
        Owner = owner;
        Style = style;
        Rectangle = rectangle;
        Transform = Matrix3x2.Identity;
    }

    /// <summary>Gets the element whose paint the draw takes.</summary>
    internal SvgElement Owner { get; }

    /// <summary>Gets the style of <see cref="Owner"/>.</summary>
    internal SvgStyle Style { get; }

    /// <summary>Gets the glyph run, or <see langword="null"/> for a decoration.</summary>
    internal GlyphRun? Run { get; }

    /// <summary>Gets the decoration rectangle, or <see langword="null"/> for glyphs.</summary>
    internal Path? Rectangle { get; }

    /// <summary>Gets the transform that places the glyph run: the identity, or the rotation of one glyph about its origin.</summary>
    internal Matrix3x2 Transform { get; }
}

/// <summary>The laid-out text of one <c>text</c> element: what it draws and the box of its glyph cells.</summary>
internal sealed class SvgTextLayoutResult
{
    /// <summary>Initializes a result.</summary>
    /// <param name="draws">The draws in paint order.</param>
    /// <param name="bounds">The union of the glyph cells.</param>
    internal SvgTextLayoutResult(IReadOnlyList<SvgTextDraw> draws, RectangleF bounds)
    {
        Draws = draws;
        Bounds = bounds;
    }

    /// <summary>Gets the draws in paint order.</summary>
    internal IReadOnlyList<SvgTextDraw> Draws { get; }

    /// <summary>Gets the union of the glyph cells (the advance of each glyph by the height of its line), in the user space of the text element.</summary>
    internal RectangleF Bounds { get; }
}

/// <summary>
/// Lays out the <c>text</c> element of SVG (spec 14 section 6.9.9, FR-IMG-516; SVG 1.1 section 10, SVG 2 section 11): the addressable
/// characters with their <c>x</c>, <c>y</c>, <c>dx</c>, <c>dy</c> and <c>rotate</c> lists, text chunks and <c>text-anchor</c>, bidirectional
/// reordering, letter and word spacing, and decorations.
/// </summary>
/// <remarks>
/// <para>
/// <b>Characters.</b> The white space rules (<see cref="SvgWhitespace"/>) run over the character data of the element and its
/// <c>tspan</c> and <c>a</c> children, in document order; what remains are the addressable characters, each a Unicode scalar value. A
/// <c>tspan</c> with <c>display: none</c> is not part of the text. <c>textPath</c> and vertical writing modes belong to a later task
/// (T14.19.05): a <c>textPath</c> contributes nothing and a vertical <c>writing-mode</c> is laid out horizontally; both report PS1410.
/// </para>
/// <para>
/// <b>Position lists.</b> The lists of an element apply, in order, to the characters of that element, the characters of its descendants
/// included; a <c>tspan</c> that carries a list overrides the entries of its ancestors at its own characters. <c>rotate</c> repeats its last
/// value for the rest of the element. A character with an absolute <c>x</c> or <c>y</c> starts a text chunk; <c>dx</c> and <c>dy</c> move
/// the current text position before the character. The current text position of a chunk that has no <c>x</c> (or no <c>y</c>) is the end
/// of the previous chunk, before its anchoring. A position given for a character in the middle of a cluster (a ligature or a base with
/// marks) moves the whole cluster, and a rotation of the cluster is the one of its first character.
/// </para>
/// <para>
/// <b>Chunks.</b> Each chunk is reordered by the bidirectional algorithm (UAX #9, chapter 12) with the <c>direction</c> of its first
/// character as base, shaped in runs of one font and one level (letter forms join across <c>tspan</c> boundaries that keep the font), laid
/// out left to right from the chunk start, and shifted by its <c>text-anchor</c>: <c>start</c> keeps the start, <c>middle</c> centres
/// the advance of the chunk on it and <c>end</c> puts its end on it; the start edge of a right-to-left chunk is its right edge. The
/// <c>text-anchor</c> is that of the first character of the chunk. An absolute position inside a right-to-left run is not honoured for the
/// characters inside the chunk (a chunk starts at its first character), and <c>dx</c> of such a character is applied in visual order.
/// </para>
/// <para>
/// <b>Spacing and decorations.</b> <c>letter-spacing</c> is added after every cluster and <c>word-spacing</c> after every space (U+0020)
/// and no-break space (U+00A0). The <c>text-decoration</c> of an element (<c>underline</c>, <c>overline</c>, <c>line-through</c>) applies to the
/// text of all of its descendants and is painted with the nearest ancestor-or-self that declares one; the lines are rectangles at the
/// positions and thicknesses of the face. Limits: every character counts against <c>MaxSvgElements</c> (PS1416), and the elements of the
/// text nest at most <c>MaxSvgDepth</c> deep.
/// </para>
/// </remarks>
internal static class SvgTextLayout
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private static readonly char[] s_decorationSeparators = [' ', '\t', '\n', '\r'];

    /// <summary>Lays out a <c>text</c> element.</summary>
    /// <param name="text">The <c>text</c> element.</param>
    /// <param name="textStyle">Its style.</param>
    /// <param name="context">Its length context.</param>
    /// <param name="cascade">The cascade, which gives the styles of the <c>tspan</c> children.</param>
    /// <param name="shaper">The shaper of glyphs.</param>
    /// <param name="reporter">The reporter that receives PS1410.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The layout, or <see langword="null"/> when the text has no glyphs to draw.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static SvgTextLayoutResult? Layout(
        SvgElement text,
        SvgStyle textStyle,
        in SvgLengthContext context,
        Cascade cascade,
        ISvgTextShaper shaper,
        DiagnosticsReporter reporter,
        SvgLimits limits)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(textStyle);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(limits);

        var content = new TextContent();
        if (!Collect(text, textStyle, context, cascade, reporter, limits, content))
        {
            return null;
        }

        if (content.Characters.Count == 0)
        {
            return null;
        }

        ResolveLists(content);
        var draws = new List<SvgTextDraw>();
        var cells = new List<RectangleF>();
        var state = new LayoutState(content, shaper, reporter, draws, cells);
        double currentX = 0.0;
        double currentY = 0.0;
        int count = content.Characters.Count;
        int chunkStart = 0;
        for (int i = 1; i <= count; i++)
        {
            if (i < count && double.IsNaN(content.X[i]) && double.IsNaN(content.Y[i]))
            {
                continue;
            }

            LayoutChunk(state, chunkStart, i, ref currentX, ref currentY);
            chunkStart = i;
        }

        if (cells.Count == 0)
        {
            return null;
        }

        RectangleF bounds = cells[0];
        for (int i = 1; i < cells.Count; i++)
        {
            bounds = RectangleF.Union(bounds, cells[i]);
        }

        return new SvgTextLayoutResult(draws, bounds);
    }

    // ---- collecting the characters ----

    private sealed class TextNode
    {
        internal TextNode(SvgElement element, SvgStyle style, SvgLengthContext context, TextNode? parent)
        {
            Element = element;
            Style = style;
            Context = context;
            Parent = parent;
        }

        internal SvgElement Element { get; }

        internal SvgStyle Style { get; }

        internal SvgLengthContext Context { get; }

        internal TextNode? Parent { get; }

        internal int Start { get; set; }

        internal int Count { get; set; }
    }

    private readonly record struct TextCharacter(int Unit, int Units, TextNode Owner);

    private sealed class TextContent
    {
        internal List<TextNode> Nodes { get; } = [];

        internal List<TextCharacter> Characters { get; } = [];

        internal StringBuilder Units { get; } = new();

        internal double[] X { get; set; } = [];

        internal double[] Y { get; set; } = [];

        internal double[] Dx { get; set; } = [];

        internal double[] Dy { get; set; } = [];

        internal double[] Rotate { get; set; } = [];
    }

    private enum EntryKind : byte
    {
        Begin,
        Piece,
        End,
    }

    private readonly record struct Entry(EntryKind Kind, TextNode Node, string Data, bool Preserve);

    private static bool Collect(SvgElement text, SvgStyle textStyle, in SvgLengthContext context, Cascade cascade, DiagnosticsReporter reporter, SvgLimits limits, TextContent content)
    {
        var entries = new List<Entry>();
        var root = new TextNode(text, textStyle, context, null);
        content.Nodes.Add(root);
        entries.Add(new Entry(EntryKind.Begin, root, string.Empty, false));
        var stack = new Stack<(TextNode Node, int Next)>();
        stack.Push((root, 0));
        long visited = 0;
        while (stack.Count > 0)
        {
            (TextNode node, int next) = stack.Pop();
            IReadOnlyList<SvgNode> children = node.Element.Nodes;
            if (next >= children.Count)
            {
                entries.Add(new Entry(EntryKind.End, node, string.Empty, false));
                continue;
            }

            stack.Push((node, next + 1));
            SvgNode child = children[next];
            if (child is SvgText data)
            {
                entries.Add(new Entry(EntryKind.Piece, node, data.Data, SvgWhitespace.IsPreserve(node.Element)));
                continue;
            }

            if (child is not SvgElement element)
            {
                continue;
            }

            if (element.Name == "textPath")
            {
                Ignore(reporter, "textPath");
                continue;
            }

            if (element.Name is not ("tspan" or "a"))
            {
                continue;
            }

            if (++visited > limits.MaxElements)
            {
                limits.Exceeded(LimitIds.MaxSvgElements, limits.MaxElements, visited, s_location);
                return false;
            }

            if (stack.Count >= limits.MaxDepth)
            {
                limits.Exceeded(SvgLimits.DepthId, limits.MaxDepth, stack.Count + 1L, s_location);
                return false;
            }

            SvgStyle style = cascade.GetStyle(element);
            if (SvgPainter.IsDisplayNone(style))
            {
                continue;
            }

            var childNode = new TextNode(element, style, SvgLengthContext.ForElement(style, node.Context.ViewportWidth, node.Context.ViewportHeight), node);
            content.Nodes.Add(childNode);
            entries.Add(new Entry(EntryKind.Begin, childNode, string.Empty, false));
            stack.Push((childNode, 0));
        }

        if (!string.Equals(textStyle.GetValue(CssProperty.WritingMode), "lr-tb", StringComparison.Ordinal)
            && !string.Equals(textStyle.GetValue(CssProperty.WritingMode), "horizontal-tb", StringComparison.Ordinal)
            && !string.Equals(textStyle.GetValue(CssProperty.WritingMode), "lr", StringComparison.Ordinal))
        {
            Ignore(reporter, "writing-mode");
        }

        var pieces = new List<string>();
        var modes = new List<bool>();
        foreach (Entry entry in entries)
        {
            if (entry.Kind == EntryKind.Piece)
            {
                pieces.Add(entry.Data);
                modes.Add(entry.Preserve);
            }
        }

        string[] processed = SvgWhitespace.Process(pieces, modes);
        int piece = 0;
        foreach (Entry entry in entries)
        {
            switch (entry.Kind)
            {
                case EntryKind.Begin:
                    entry.Node.Start = content.Characters.Count;
                    break;
                case EntryKind.End:
                    entry.Node.Count = content.Characters.Count - entry.Node.Start;
                    break;
                default:
                    if (!AppendCharacters(processed[piece++], entry.Node, content, limits))
                    {
                        return false;
                    }

                    break;
            }
        }

        return true;
    }

    private static bool AppendCharacters(string data, TextNode owner, TextContent content, SvgLimits limits)
    {
        for (int i = 0; i < data.Length; i++)
        {
            int units = char.IsHighSurrogate(data[i]) && i + 1 < data.Length && char.IsLowSurrogate(data[i + 1]) ? 2 : 1;
            if (content.Characters.Count >= limits.MaxElements)
            {
                limits.Exceeded(LimitIds.MaxSvgElements, limits.MaxElements, content.Characters.Count + 1L, s_location);
                return false;
            }

            content.Characters.Add(new TextCharacter(content.Units.Length, units, owner));
            content.Units.Append(data, i, units);
            i += units - 1;
        }

        return true;
    }

    private static void Ignore(DiagnosticsReporter reporter, string key)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: "text " + key);
        }
    }

    // ---- the position lists ----

    private static void ResolveLists(TextContent content)
    {
        int count = content.Characters.Count;
        content.X = NewArray(count, double.NaN);
        content.Y = NewArray(count, double.NaN);
        content.Dx = NewArray(count, 0.0);
        content.Dy = NewArray(count, 0.0);
        content.Rotate = NewArray(count, 0.0);

        // The nodes are in document order, so that a descendant overrides what its ancestors set at its characters.
        foreach (TextNode node in content.Nodes)
        {
            if (node.Count == 0)
            {
                continue;
            }

            Apply(ReadLengths(node.Element.GetAttribute("x"), node.Context, SvgLengthAxis.X), content.X, node);
            Apply(ReadLengths(node.Element.GetAttribute("y"), node.Context, SvgLengthAxis.Y), content.Y, node);
            Apply(ReadLengths(node.Element.GetAttribute("dx"), node.Context, SvgLengthAxis.X), content.Dx, node);
            Apply(ReadLengths(node.Element.GetAttribute("dy"), node.Context, SvgLengthAxis.Y), content.Dy, node);
            List<double> rotate = ReadNumbers(node.Element.GetAttribute("rotate"));
            for (int i = 0; i < node.Count && rotate.Count > 0; i++)
            {
                content.Rotate[node.Start + i] = rotate[Math.Min(i, rotate.Count - 1)];
            }
        }
    }

    private static double[] NewArray(int count, double value)
    {
        double[] array = new double[count];
        Array.Fill(array, value);
        return array;
    }

    private static void Apply(List<double> values, double[] target, TextNode node)
    {
        for (int i = 0; i < values.Count && i < node.Count; i++)
        {
            target[node.Start + i] = values[i];
        }
    }

    private static List<double> ReadLengths(string? text, SvgLengthContext context, SvgLengthAxis axis)
    {
        var values = new List<double>();
        if (text is null)
        {
            return values;
        }

        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        while (position < text.Length)
        {
            if (!SvgLength.TryRead(text, ref position, out SvgLength length))
            {
                break;
            }

            double value = context.Resolve(length, axis);
            if (!double.IsFinite(value))
            {
                break;
            }

            values.Add(value);
            SvgNumber.SkipSeparator(text, ref position);
        }

        return values;
    }

    private static List<double> ReadNumbers(string? text)
    {
        var values = new List<double>();
        if (text is null)
        {
            return values;
        }

        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        while (position < text.Length)
        {
            if (!SvgNumber.TryRead(text, ref position, out double value) || !double.IsFinite(value))
            {
                break;
            }

            values.Add(value);
            SvgNumber.SkipSeparator(text, ref position);
        }

        return values;
    }

    // ---- laying out one chunk ----

    private sealed class LayoutState
    {
        internal LayoutState(TextContent content, ISvgTextShaper shaper, DiagnosticsReporter reporter, List<SvgTextDraw> draws, List<RectangleF> cells)
        {
            Content = content;
            Shaper = shaper;
            Reporter = reporter;
            Draws = draws;
            Cells = cells;
        }

        internal TextContent Content { get; }

        internal ISvgTextShaper Shaper { get; }

        internal DiagnosticsReporter Reporter { get; }

        internal List<SvgTextDraw> Draws { get; }

        internal List<RectangleF> Cells { get; }
    }

    // A glyph after layout, before the anchor shift.
    private readonly record struct Placed(SvgShapedItem Item, int Glyph, double X, double Y, double Rotation, int Character, int Level, string PieceText, int PieceStart);

    private readonly record struct Piece(int FirstCharacter, int EndCharacter, int Level, SvgTextFont Font, int Rank);

    private static void LayoutChunk(LayoutState state, int first, int end, ref double currentX, ref double currentY)
    {
        TextContent content = state.Content;
        TextNode firstOwner = content.Characters[first].Owner;
        double startX = double.IsNaN(content.X[first]) ? currentX : content.X[first];
        double startY = double.IsNaN(content.Y[first]) ? currentY : content.Y[first];
        int unitStart = content.Characters[first].Unit;
        int unitEnd = end < content.Characters.Count ? content.Characters[end].Unit : content.Units.Length;
        string chunkText = content.Units.ToString(unitStart, unitEnd - unitStart);
        bool rtlBase = string.Equals(firstOwner.Style.GetValue(CssProperty.Direction), "rtl", StringComparison.Ordinal);
        var bidi = BidiParagraph.Create(chunkText, rtlBase ? BidiDirection.RightToLeft : BidiDirection.LeftToRight);

        // The characters of the chunk by unit, to map the clusters of the shaper back to them.
        int[] unitToCharacter = new int[chunkText.Length];
        for (int c = first; c < end; c++)
        {
            int from = content.Characters[c].Unit - unitStart;
            for (int u = 0; u < content.Characters[c].Units; u++)
            {
                unitToCharacter[from + u] = c;
            }
        }

        // The visual position of every unit, from which the runs are put in visual order.
        int[] visualToLogical = new int[chunkText.Length];
        bidi.ReorderLine(0, chunkText.Length, visualToLogical);
        int[] logicalToVisual = new int[chunkText.Length];
        for (int v = 0; v < visualToLogical.Length; v++)
        {
            logicalToVisual[visualToLogical[v]] = v;
        }

        ReadOnlySpan<byte> levels = bidi.Levels;
        var pieces = new List<Piece>();
        int pieceStart = first;
        SvgTextFont pieceFont = GetFont(content.Characters[first].Owner);
        int pieceLevel = levels[0];
        for (int c = first + 1; c <= end; c++)
        {
            bool split = c == end;
            if (!split)
            {
                SvgTextFont font = GetFont(content.Characters[c].Owner);
                int level = levels[content.Characters[c].Unit - unitStart];
                split = level != pieceLevel || !font.IsSameFont(pieceFont);
                if (split)
                {
                    pieces.Add(NewPiece(content, pieceStart, c, pieceLevel, pieceFont, unitStart, logicalToVisual));
                    pieceStart = c;
                    pieceFont = font;
                    pieceLevel = level;
                }
            }
            else
            {
                pieces.Add(NewPiece(content, pieceStart, c, pieceLevel, pieceFont, unitStart, logicalToVisual));
            }
        }

        pieces.Sort(static (a, b) => a.Rank.CompareTo(b.Rank));

        var placed = new List<Placed>();
        double penX = startX;
        double penY = startY;
        var items = new List<SvgShapedItem>();
        bool reportedFont = false;
        foreach (Piece piece in pieces)
        {
            int from = content.Characters[piece.FirstCharacter].Unit - unitStart;
            int to = (piece.EndCharacter < content.Characters.Count ? content.Characters[piece.EndCharacter].Unit : content.Units.Length) - unitStart;
            string pieceText = chunkText[from..to];
            bool rtl = (piece.Level & 1) != 0;
            items.Clear();
            if (!state.Shaper.TryShape(pieceText, piece.Font, rtl, items))
            {
                if (!reportedFont)
                {
                    reportedFont = true;
                    Ignore(state.Reporter, "font");
                }

                continue;
            }

            if (rtl)
            {
                items.Reverse();
            }

            foreach (SvgShapedItem item in items)
            {
                for (int g = 0; g < item.GlyphIds.Length; g++)
                {
                    GlyphCluster cluster = item.Clusters[g];
                    int clusterFirst = unitToCharacter[from + cluster.Start];
                    int clusterLast = cluster.Length > 0 ? unitToCharacter[from + cluster.Start + cluster.Length - 1] : clusterFirst;
                    double dx = 0.0;
                    double dy = 0.0;
                    for (int c = clusterFirst; c <= clusterLast; c++)
                    {
                        dx += content.Dx[c];
                        dy += content.Dy[c];
                    }

                    penX += dx;
                    penY += dy;
                    placed.Add(new Placed(item, g, penX + item.Offsets[g].X, penY + item.Offsets[g].Y, content.Rotate[clusterFirst], clusterFirst, piece.Level, pieceText, from));
                    TextNode owner = content.Characters[clusterFirst].Owner;
                    penX += item.Advances[g] + GetSpacing(owner, CssProperty.LetterSpacing);
                    if (IsWordSeparator(content, clusterFirst))
                    {
                        penX += GetSpacing(owner, CssProperty.WordSpacing);
                    }
                }
            }
        }

        currentX = penX;
        currentY = penY;
        if (placed.Count == 0)
        {
            return;
        }

        // text-anchor of the first character of the chunk; the start edge of right-to-left text is its right edge.
        double extent = penX - startX;
        string anchor = firstOwner.Style.GetValue(CssProperty.TextAnchor);
        double shift = anchor switch
        {
            "middle" => -extent / 2.0,
            "end" => rtlBase ? 0.0 : -extent,
            _ => rtlBase ? -extent : 0.0,
        };
        Emit(state, placed, shift);
    }

    private static Piece NewPiece(TextContent content, int first, int end, int level, in SvgTextFont font, int unitStart, int[] logicalToVisual)
    {
        int rank = int.MaxValue;
        for (int c = first; c < end; c++)
        {
            rank = Math.Min(rank, logicalToVisual[content.Characters[c].Unit - unitStart]);
        }

        return new Piece(first, end, level, font, rank);
    }

    private static bool IsWordSeparator(TextContent content, int character)
    {
        char c = content.Units[content.Characters[character].Unit];
        return c is ' ' or '\u00A0';
    }

    private static double GetSpacing(TextNode owner, CssProperty property)
    {
        string value = owner.Style.GetValue(property);
        if (string.Equals(value, "normal", StringComparison.Ordinal) || !SvgLength.TryParse(value, out SvgLength length))
        {
            return 0.0;
        }

        double resolved = owner.Context.Resolve(length, SvgLengthAxis.X);
        return double.IsFinite(resolved) ? resolved : 0.0;
    }

    // ---- fonts ----

    private static SvgTextFont GetFont(TextNode owner)
    {
        SvgStyle style = owner.Style;
        string weight = style.GetValue(CssProperty.FontWeight).Trim();
        bool bold = weight is "bold" or "bolder" || (int.TryParse(weight, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 600);
        string fontStyle = style.GetValue(CssProperty.FontStyle);
        bool italic = fontStyle is "italic" or "oblique";
        return new SvgTextFont(ParseFamilies(style.GetValue(CssProperty.FontFamily)), (float)owner.Context.FontSize, bold, italic);
    }

    /// <summary>Splits a <c>font-family</c> value into its families: commas separate them, quotes are removed and white space around is dropped.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The families in order; empty names are left out.</returns>
    internal static IReadOnlyList<string> ParseFamilies(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var families = new List<string>();
        var current = new StringBuilder();
        char quote = '\0';
        void Flush()
        {
            string family = current.ToString().Trim();
            current.Clear();
            if (family.Length > 0)
            {
                families.Add(family);
            }
        }

        foreach (char c in value)
        {
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c is '\'' or '"')
            {
                quote = c;
            }
            else if (c == ',')
            {
                Flush();
            }
            else
            {
                current.Append(c);
            }
        }

        Flush();
        return families;
    }

    // ---- emitting glyph runs and decorations ----

    private static void Emit(LayoutState state, List<Placed> placed, double shift)
    {
        TextContent content = state.Content;
        int index = 0;
        while (index < placed.Count)
        {
            Placed head = placed[index];
            TextNode owner = content.Characters[head.Character].Owner;
            bool rotated = head.Rotation != 0.0;
            int groupEnd = index + 1;
            while (!rotated && groupEnd < placed.Count)
            {
                Placed next = placed[groupEnd];
                if (!ReferenceEquals(next.Item, head.Item) || next.Rotation != 0.0 || !ReferenceEquals(content.Characters[next.Character].Owner, owner))
                {
                    break;
                }

                groupEnd++;
            }

            AddGroup(state, placed, index, groupEnd, owner, shift);
            index = groupEnd;
        }
    }

    private static void AddGroup(LayoutState state, List<Placed> placed, int from, int to, TextNode owner, double shift)
    {
        Placed head = placed[from];
        SvgShapedItem item = head.Item;
        int count = to - from;
        uint[] ids = new uint[count];
        float[] advances = new float[count];
        var offsets = new PointF[count];
        var clusters = new GlyphCluster[count];
        double originX = head.X + shift;
        double originY = head.Y;
        double natural = originX;
        double minX = double.MaxValue;
        double maxX = double.MinValue;
        for (int i = 0; i < count; i++)
        {
            Placed glyph = placed[from + i];
            double x = glyph.X + shift;
            ids[i] = item.GlyphIds[glyph.Glyph];
            advances[i] = item.Advances[glyph.Glyph];
            offsets[i] = new PointF((float)(x - natural), (float)(glyph.Y - originY));
            clusters[i] = item.Clusters[glyph.Glyph];
            natural += advances[i];
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x + advances[i]);
            double top = glyph.Y - item.Metrics.Ascent;
            state.Cells.Add(new RectangleF((float)x, (float)top, advances[i], item.Metrics.Ascent + item.Metrics.Descent));
        }

        // The cluster ranges of the shaper are in units of the piece; the run's source text is that piece.
        GlyphRun run;
        try
        {
            run = GlyphRun.Create(
                item.Face,
                item.EmSize,
                ids,
                GlyphPositions.Create(advances, offsets),
                new PointF((float)originX, (float)originY),
                GlyphOrientation.Horizontal,
                Math.Min(head.Level, 125),
                null,
                head.PieceText,
                clusters,
                new VerticalGlyphForm[count],
                item.Synthetic);
        }
        catch (ArgumentException)
        {
            return;
        }

        Matrix3x2 transform = head.Rotation == 0.0
            ? Matrix3x2.Identity
            : Matrix3x2.CreateRotation((float)(head.Rotation * Math.PI / 180.0), new Vector2((float)originX, (float)originY));
        state.Draws.Add(new SvgTextDraw(owner.Element, owner.Style, run, transform));
        if (head.Rotation == 0.0)
        {
            AddDecorations(state, owner, item.Metrics, minX, maxX, originY);
        }
    }

    private static void AddDecorations(LayoutState state, TextNode owner, SvgTextMetrics metrics, double left, double right, double baseline)
    {
        SvgTextDecorations flags = SvgTextDecorations.None;
        TextNode? painter = null;
        for (TextNode? node = owner; node is not null; node = node.Parent)
        {
            SvgTextDecorations declared = ParseDecorations(node.Style.GetValue(CssProperty.TextDecoration));
            if (declared != SvgTextDecorations.None)
            {
                painter ??= node;
                flags |= declared;
            }
        }

        if (painter is null || !(right > left))
        {
            return;
        }

        if ((flags & SvgTextDecorations.Underline) != 0)
        {
            AddLine(state, painter, left, right, baseline - metrics.UnderlinePosition, metrics.UnderlineThickness);
        }

        if ((flags & SvgTextDecorations.Overline) != 0)
        {
            float thickness = metrics.UnderlineThickness;
            AddLine(state, painter, left, right, baseline - metrics.Ascent + (thickness / 2f), thickness);
        }

        if ((flags & SvgTextDecorations.LineThrough) != 0)
        {
            AddLine(state, painter, left, right, baseline - metrics.StrikeoutPosition, metrics.StrikeoutThickness);
        }
    }

    private static void AddLine(LayoutState state, TextNode painter, double left, double right, double center, float thickness)
    {
        if (!(thickness > 0f) || !double.IsFinite(center))
        {
            return;
        }

        float top = (float)(center - (thickness / 2.0));
        var rectangle = new PathBuilder()
            .MoveTo(new Vector2((float)left, top))
            .LineTo(new Vector2((float)right, top))
            .LineTo(new Vector2((float)right, top + thickness))
            .LineTo(new Vector2((float)left, top + thickness))
            .Close()
            .ToPath();
        state.Draws.Add(new SvgTextDraw(painter.Element, painter.Style, rectangle));
    }

    /// <summary>The lines of a <c>text-decoration</c>.</summary>
    [Flags]
    internal enum SvgTextDecorations : byte
    {
        /// <summary>No line.</summary>
        None = 0,

        /// <summary>A line under the text.</summary>
        Underline = 1,

        /// <summary>A line over the text.</summary>
        Overline = 2,

        /// <summary>A line through the text.</summary>
        LineThrough = 4,
    }

    /// <summary>Reads the lines of a <c>text-decoration</c> value (<c>none</c> or a list of <c>underline</c>, <c>overline</c> and <c>line-through</c>; other words such as style and colour are ignored).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The lines.</returns>
    internal static SvgTextDecorations ParseDecorations(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        SvgTextDecorations flags = SvgTextDecorations.None;
        foreach (string word in value.Split(s_decorationSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Equals("underline", StringComparison.OrdinalIgnoreCase))
            {
                flags |= SvgTextDecorations.Underline;
            }
            else if (word.Equals("overline", StringComparison.OrdinalIgnoreCase))
            {
                flags |= SvgTextDecorations.Overline;
            }
            else if (word.Equals("line-through", StringComparison.OrdinalIgnoreCase))
            {
                flags |= SvgTextDecorations.LineThrough;
            }
        }

        return flags;
    }
}

/// <summary>
/// The source of laid-out text for the render tree (spec 14 section 6.9.9, FR-IMG-516): it lays out <c>text</c> elements with an
/// <see cref="ISvgTextShaper"/>, and so also serves clip paths and bounding boxes (<see cref="ISvgTextClipSource"/>).
/// </summary>
/// <remarks>
/// A text element is laid out once per size of the viewport and font, and the result is kept. For a clip path the whole text must be one
/// glyph run: all the glyphs share a face, size, synthetic style and direction and no glyph is rotated; otherwise
/// <see cref="TryCreateGlyphRun"/> reports PS1410 and the text contributes nothing to the clip. An instance belongs to one interpretation
/// and is not safe for concurrent use.
/// </remarks>
internal sealed class SvgTextSource : ISvgTextClipSource
{
    private readonly ISvgTextShaper _shaper;
    private readonly Dictionary<(SvgElement Element, double Width, double Height, double FontSize), SvgTextLayoutResult?> _cache = [];
    private ISvgPaintServerHost? _host;

    /// <summary>Initializes a source.</summary>
    /// <param name="shaper">The shaper of glyphs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shaper"/> is <see langword="null"/>.</exception>
    internal SvgTextSource(ISvgTextShaper shaper)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        _shaper = shaper;
    }

    /// <summary>Gives the source the document, cascade, reporter and limits of the interpretation that uses it; the render tree calls this before it asks for a layout.</summary>
    /// <param name="host">The interpretation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    internal void Attach(ISvgPaintServerHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    /// <summary>Lays out a <c>text</c> element.</summary>
    /// <param name="text">The element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="context">Its length context.</param>
    /// <param name="layout">The layout.</param>
    /// <returns><see langword="true"/> when the text has glyphs.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No interpretation is attached.</exception>
    internal bool TryLayout(SvgElement text, SvgStyle style, in SvgLengthContext context, [NotNullWhen(true)] out SvgTextLayoutResult? layout)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        ISvgPaintServerHost host = _host ?? throw new InvalidOperationException("The text source is not attached to an interpretation.");
        (SvgElement Element, double Width, double Height, double FontSize) key = (text, context.ViewportWidth, context.ViewportHeight, context.FontSize);
        if (!_cache.TryGetValue(key, out layout))
        {
            layout = SvgTextLayout.Layout(text, style, context, host.Cascade, _shaper, host.Reporter, host.Limits);
            _cache[key] = layout;
        }

        return layout is not null;
    }

    /// <inheritdoc/>
    public bool TryCreateGlyphRun(SvgElement text, SvgStyle style, in SvgLengthContext context, [NotNullWhen(true)] out GlyphRun? run)
    {
        run = null;
        if (!TryLayout(text, style, context, out SvgTextLayoutResult? layout))
        {
            return false;
        }

        GlyphRun? merged = null;
        var ids = new List<uint>();
        var advances = new List<float>();
        var offsets = new List<PointF>();
        var clusters = new List<GlyphCluster>();
        var source = new StringBuilder();
        PointF origin = default;
        float naturalX = 0f;
        foreach (SvgTextDraw draw in layout.Draws)
        {
            if (draw.Run is not { } part)
            {
                continue;
            }

            if (!draw.Transform.IsIdentity || (merged is not null && !CanMerge(merged, part)))
            {
                Report("text clip");
                return false;
            }

            merged ??= part;
            if (ids.Count == 0)
            {
                origin = part.Origin;
                naturalX = origin.X;
            }

            ReadOnlySpan<float> partAdvances = part.Positions.Advances;
            ReadOnlySpan<PointF> partOffsets = part.Positions.Offsets;
            float penX = part.Origin.X;
            for (int i = 0; i < part.GlyphCount; i++)
            {
                float x = penX + partOffsets[i].X;
                ids.Add(part.GlyphIds[i]);
                advances.Add(partAdvances[i]);
                offsets.Add(new PointF(x - naturalX, part.Origin.Y + partOffsets[i].Y - origin.Y));
                GlyphCluster cluster = part.Clusters[i];
                clusters.Add(new GlyphCluster(source.Length + cluster.Start, cluster.Length));
                penX += partAdvances[i];
                naturalX += partAdvances[i];
            }

            source.Append(part.SourceText);
        }

        if (merged is null || ids.Count == 0)
        {
            return false;
        }

        try
        {
            run = GlyphRun.Create(
                merged.Face,
                merged.EmSize,
                [.. ids],
                GlyphPositions.Create([.. advances], [.. offsets]),
                origin,
                GlyphOrientation.Horizontal,
                merged.BidiLevel,
                null,
                source.ToString(),
                [.. clusters],
                new VerticalGlyphForm[ids.Count],
                merged.SyntheticStyle);
        }
        catch (ArgumentException)
        {
            return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public bool TryGetBounds(SvgElement text, SvgStyle style, in SvgLengthContext context, out RectangleF bounds)
    {
        if (TryLayout(text, style, context, out SvgTextLayoutResult? layout))
        {
            bounds = layout.Bounds;
            return true;
        }

        bounds = default;
        return false;
    }

    private static bool CanMerge(GlyphRun first, GlyphRun next)
    {
        return ReferenceEquals(first.Face, next.Face)
            && first.EmSize == next.EmSize
            && first.BidiLevel == next.BidiLevel
            && first.SyntheticStyle == next.SyntheticStyle;
    }

    private void Report(string key)
    {
        if (_host is { } host && host.Reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            host.Reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, new DiagnosticLocation(PartName: nameof(ImageFormat.Svg)), deduplicationKey: key);
        }
    }
}
