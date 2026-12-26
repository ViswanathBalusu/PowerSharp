// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Where a line starts and ends, in points from the start edge of the text area: the left edge, or the right edge of a right-to-left paragraph.</summary>
/// <param name="StartPt">The start of the line.</param>
/// <param name="EndPt">The end of the line.</param>
internal readonly record struct LineArea(float StartPt, float EndPt)
{
    /// <summary>Gets the available width; it can be negative.</summary>
    internal float WidthPt => EndPt - StartPt;
}

/// <summary>The areas of the lines of a paragraph (FR-LYT-194, section 6.11.6).</summary>
/// <param name="First">The area of the first line. The bullet layout moves its start behind a wide bullet.</param>
/// <param name="Following">The area of the other lines.</param>
internal readonly record struct LineAreas(LineArea First, LineArea Following)
{
    /// <summary>Computes the areas from the margins and the indent; a start before the edge is the edge.</summary>
    /// <param name="style">The paragraph style.</param>
    /// <param name="columnWidth">The width of the column in points.</param>
    internal static LineAreas Create(LayoutParagraphStyle style, float columnWidth)
    {
        float end = columnWidth - style.MarginRightPt;
        return new LineAreas(new LineArea(Math.Max(0, style.MarginLeftPt + style.IndentPt), end), new LineArea(Math.Max(0, style.MarginLeftPt), end));
    }
}

/// <summary>The tab stop that a tab goes to.</summary>
/// <param name="StopPt">The position in points from the start edge of the text area.</param>
/// <param name="Alignment">How the text after the tab stands at the stop.</param>
/// <param name="DecimalSeparator">The character that a decimal stop aligns.</param>
internal readonly record struct LineTabStop(float StopPt, LayoutTabAlignment Alignment, char DecimalSeparator = '.')
{
    /// <summary>Gets the position that the text of a centered or decimal stop does not pass as long as it can move back towards the tab.</summary>
    internal float LimitPt { get; init; } = float.PositiveInfinity;
}

/// <summary>Finds the tab stops while lines break (FR-LYT-197). The tab layout implements it.</summary>
internal interface ILineTabs
{
    /// <summary>Finds the stop of a tab.</summary>
    /// <param name="penPt">The position of the tab in points from the start edge of the text area.</param>
    /// <param name="textIndex">The index of the tab in the text of the paragraph.</param>
    /// <returns>The stop, which lies after <paramref name="penPt"/>.</returns>
    LineTabStop FindNext(float penPt, int textIndex);
}

/// <summary>How the lines of a paragraph break.</summary>
/// <param name="Areas">The areas of the lines.</param>
/// <param name="Wrap">Whether lines break by themselves; without it only line breaks end a line.</param>
/// <param name="HangingPunctuation">Whether punctuation may hang behind the end of a line (<c>hangingPunct</c>).</param>
/// <param name="Behavior">Whether punctuation hangs like in PowerPoint, after East Asian characters and in East Asian languages, or always.</param>
/// <param name="Tabs">The tab stops, or <see langword="null"/> for the default stops only.</param>
internal readonly record struct LineBreakSettings(LineAreas Areas, bool Wrap, bool HangingPunctuation, LineBreakBehavior Behavior = LineBreakBehavior.PowerPoint, ILineTabs? Tabs = null)
{
    /// <summary>Gets a value indicating whether a word that is wider than its line is divided.</summary>
    internal bool BreakWords { get; init; } = true;

    /// <summary>Gets a value indicating whether the lines of a paragraph are chosen together (<see cref="OptimalLineBreaker"/>) instead of one after the other.</summary>
    internal bool IsOptimal { get; init; }

    /// <summary>Creates the settings of a paragraph.</summary>
    internal static LineBreakSettings Create(LayoutParagraphStyle style, float columnWidth, bool wrap, TextLayoutOptions? options = null, ILineTabs? tabs = null)
    {
        options ??= TextLayoutOptions.Default;
        return new LineBreakSettings(LineAreas.Create(style, columnWidth), wrap, style.HangingPunctuation, options.Compatibility.LineBreakBehavior, tabs) { IsOptimal = options.IsOptimalLineBreaking };
    }
}

/// <summary>What stands behind the text of a line: the hyphen that shows where it breaks at a soft hyphen, or the ellipsis of text that is cut.</summary>
/// <param name="Glyphs">The glyphs.</param>
/// <param name="AdvancePt">Their advance in points.</param>
internal sealed record LineHyphen(ShapedText Glyphs, float AdvancePt)
{
    /// <summary>Gets the characters.</summary>
    public string Text { get; init; } = "-";

    /// <summary>Gets the item with the face and style of an ellipsis; a hyphen looks like the text before it and has none.</summary>
    public LayoutItem? Item { get; init; }

    /// <summary>Gets the variations and synthesized styles of the glyphs of an ellipsis.</summary>
    public SyntheticSelection Synthetic { get; init; }
}

/// <summary>The width that a tab has on its line.</summary>
/// <param name="ClusterIndex">The index of the cluster of the tab.</param>
/// <param name="AdvancePt">The width in points.</param>
internal readonly record struct LineTab(int ClusterIndex, float AdvancePt);

/// <summary>A line of a paragraph, in text order.</summary>
internal sealed record BrokenLine
{
    /// <summary>Gets the index of the first code unit.</summary>
    public required int Start { get; init; }

    /// <summary>Gets the index after the last code unit, with the white space and the line break at the end.</summary>
    public required int End { get; init; }

    /// <summary>Gets the index after the last code unit that is not white space at the end of the line.</summary>
    public required int ContentEnd { get; init; }

    /// <summary>Gets the index of the first cluster.</summary>
    public required int FirstCluster { get; init; }

    /// <summary>Gets the index after the last cluster of the content.</summary>
    public required int ContentEndCluster { get; init; }

    /// <summary>Gets the index after the last cluster.</summary>
    public required int EndCluster { get; init; }

    /// <summary>Gets the area of the line.</summary>
    public required LineArea Area { get; init; }

    /// <summary>Gets the width of the content in points, with the hyphen and hanging punctuation, without the white space at the end.</summary>
    public required float WidthPt { get; init; }

    /// <summary>Gets how far punctuation hangs behind the end of the area, in points.</summary>
    public float OverhangPt { get; init; }

    /// <summary>Gets why the line ends.</summary>
    public required LineEndReason Reason { get; init; }

    /// <summary>Gets the hyphen or ellipsis after the content, or <see langword="null"/>.</summary>
    public LineHyphen? Hyphen { get; init; }

    /// <summary>Gets the widths of the tabs of the line, in text order.</summary>
    public IReadOnlyList<LineTab> Tabs { get; init; } = [];
}

/// <summary>Glyphs of one shaped piece that stand on one line.</summary>
/// <param name="Piece">The piece.</param>
/// <param name="FirstCluster">The index of the first cluster.</param>
/// <param name="ClusterCount">The number of clusters.</param>
/// <param name="GlyphStart">The first glyph in the piece.</param>
/// <param name="GlyphCount">The number of glyphs, in the visual order of the piece.</param>
internal readonly record struct LineGlyphRange(ShapedPiece Piece, int FirstCluster, int ClusterCount, int GlyphStart, int GlyphCount);

/// <summary>The lines of a paragraph and the glyphs on them.</summary>
/// <param name="Paragraph">The itemized paragraph.</param>
/// <param name="FontScale">The font scale.</param>
/// <param name="Pieces">The shaped pieces, with those that were shaped again at line ends.</param>
/// <param name="Clusters">The clusters in text order.</param>
/// <param name="Lines">The lines; at least one.</param>
internal sealed record BrokenParagraph(ItemizedParagraph Paragraph, float FontScale, IReadOnlyList<ShapedPiece> Pieces, List<LayoutCluster> Clusters, List<BrokenLine> Lines)
{
    /// <summary>Gets the glyphs of a line in text order, without the white space at its end.</summary>
    /// <param name="line">The line.</param>
    /// <returns>One range for each piece; the visual order is up to the caller.</returns>
    internal IEnumerable<LineGlyphRange> GetGlyphRanges(BrokenLine line)
    {
        int first = line.FirstCluster;
        while (first < line.ContentEndCluster)
        {
            LayoutCluster cluster = Clusters[first];
            int glyphStart = cluster.GlyphStart;
            int glyphs = cluster.GlyphCount;
            int next = first + 1;
            while (next < line.ContentEndCluster && Clusters[next].PieceIndex == cluster.PieceIndex)
            {
                glyphStart = Math.Min(glyphStart, Clusters[next].GlyphStart);
                glyphs += Clusters[next].GlyphCount;
                next++;
            }

            yield return new LineGlyphRange(Pieces[cluster.PieceIndex], first, next - first, glyphStart, glyphs);
            first = next;
        }
    }
}

/// <summary>
/// Breaks paragraphs into lines (chapter 12 sections 6.9 and 6.11, FR-LYT-150, FR-LYT-194, FR-LYT-195): every line takes as many clusters as fit
/// up to an opportunity, white space at its end hangs, and a word that is wider than a line is divided between clusters.
/// </summary>
/// <remarks>Use one object for each text body: it reports PS1213 once.</remarks>
internal sealed class LineBreaker
{
    /// <summary>How far a line may be too wide, in points, before it breaks: the rounding of the sums of advances.</summary>
    internal const float WidthTolerance = 0.01f;

    /// <summary>
    /// How many clusters the search for the best lines measures in one paragraph. Text of tiny letters in a very wide box has so many ways to break that
    /// the search would take seconds; it breaks greedily.
    /// </summary>
    internal const int MaxOptimalSteps = 4_000_000;

    // Ragged lines may be this many em shorter than their area (the value of plain TeX), and a word space may grow by this part of itself.
    private const double RaggedStretchEm = 2;
    private const double SpaceStretch = 0.5;

    private const char SoftHyphen = '\u00AD';

    private readonly ParagraphShaper _shaper;
    private readonly DiagnosticsReporter? _reporter;
    private bool _emergencyReported;

    /// <summary>Initializes a line breaker.</summary>
    /// <param name="shaper">The shaper, which shapes text again where a line breaks between dependent glyphs.</param>
    /// <param name="reporter">The reporter that receives PS1213, or <see langword="null"/>.</param>
    internal LineBreaker(ParagraphShaper shaper, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(shaper);
        _shaper = shaper;
        _reporter = reporter;
    }

    /// <summary>Breaks a paragraph into lines.</summary>
    /// <param name="shaped">The shaped paragraph; it does not change.</param>
    /// <param name="opportunities">The opportunities of the paragraph.</param>
    /// <param name="settings">The areas, the wrapping and the tabs.</param>
    /// <returns>The lines. An empty paragraph has one, and a line break at the end of the text is followed by an empty one.</returns>
    internal BrokenParagraph Break(ShapedParagraph shaped, LineBreakOpportunities opportunities, in LineBreakSettings settings)
    {
        ArgumentNullException.ThrowIfNull(shaped);
        ArgumentNullException.ThrowIfNull(opportunities);
        var run = new Run(this, shaped, opportunities, settings);
        return run.Execute();
    }

    private void ReportEmergency()
    {
        if (_emergencyReported)
        {
            return;
        }

        _emergencyReported = true;
        _reporter?.Report(DiagnosticDescriptors.EmergencyLineBreakInsideWord);
    }

    /// <summary>The position in a line while it fills, with the text after the last tab.</summary>
    private struct Pen(float start)
    {
        private bool _afterTab;
        private bool _afterSeparator;
        private float _tabPosition;
        private LineTabStop _stop;
        private float _text;
        private float _beforeSeparator;

        /// <summary>Gets the position after the text so far, from the start edge of the text area.</summary>
        internal float Position { get; private set; } = start;

        /// <summary>Gets the width that the last tab has with the text so far.</summary>
        internal readonly float TabAdvance => Math.Max(0, Position - _tabPosition - _text);

        internal void AddTab(LineTabStop stop)
        {
            _afterTab = true;
            _afterSeparator = false;
            _tabPosition = Position;
            _stop = stop;
            _text = 0;
            _beforeSeparator = 0;
            Position = Math.Max(Position, stop.StopPt);
        }

        internal void Add(float advance, ReadOnlySpan<char> text)
        {
            if (!_afterTab)
            {
                Position += advance;
                return;
            }

            _afterSeparator |= text.Length == 1 && text[0] == _stop.DecimalSeparator;
            _text += advance;
            if (!_afterSeparator)
            {
                _beforeSeparator += advance;
            }

            float before = _stop.Alignment switch
            {
                LayoutTabAlignment.Right => _text,
                LayoutTabAlignment.Center => _text / 2,
                LayoutTabAlignment.Decimal => _beforeSeparator,
                _ => 0,
            };
            float start = _stop.StopPt - before;
            if (_stop.Alignment is LayoutTabAlignment.Center or LayoutTabAlignment.Decimal)
            {
                start = Math.Min(start, _stop.LimitPt - _text);
            }

            Position = Math.Max(_tabPosition, start) + _text;
        }
    }

    private readonly record struct LineEnd(int Cluster, LineEndReason Reason, bool Hangs = false);

    /// <summary>The work on one paragraph.</summary>
    private sealed class Run
    {
        private readonly LineBreaker _owner;
        private readonly ShapedParagraph _shaped;
        private readonly ItemizedParagraph _paragraph;
        private readonly LineBreakOpportunities _opportunities;
        private readonly LineBreakSettings _settings;

        // Those of the shaped paragraph until a line breaks between glyphs that depend on each other; then lists of their own.
        private List<LayoutCluster> _clusters;
        private readonly ShapedPiece[] _pieces;
        private List<ShapedPiece>? _ownPieces;
        private readonly List<BrokenLine> _lines = new(1);
        private int _hyphenItem = -1;
        private LineHyphen? _hyphen;

        internal Run(LineBreaker owner, ShapedParagraph shaped, LineBreakOpportunities opportunities, in LineBreakSettings settings)
        {
            _owner = owner;
            _shaped = shaped;
            _paragraph = shaped.Paragraph;
            _opportunities = opportunities;
            _settings = settings;
            _clusters = shaped.Clusters;
            _pieces = shaped.Pieces;
        }

        internal BrokenParagraph Execute()
        {
            OptimalLineBreaker? plan = _settings is { IsOptimal: true, Wrap: true } ? Plan() : null;
            int first = 0;
            while (first < _clusters.Count)
            {
                LineArea area = _lines.Count == 0 ? _settings.Areas.First : _settings.Areas.Following;
                LineEnd end = FindEnd(first, area);
                if (plan is not null)
                {
                    end = Follow(plan, first, end);
                }

                end = KeepShaped(first, end, area);
                AddLine(first, end, area);
                first = end.Cluster;
            }

            if (_lines.Count == 0 || _lines[^1].Reason == LineEndReason.LineBreak)
            {
                AddLine(first, new LineEnd(first, LineEndReason.ParagraphEnd), _lines.Count == 0 ? _settings.Areas.First : _settings.Areas.Following);
            }

            return new BrokenParagraph(_paragraph, _shaped.FontScale, _ownPieces is null ? _pieces : _ownPieces, _clusters, _lines);
        }

        /// <summary>Searches the best lines of the paragraph; <see langword="null"/> when that takes too long.</summary>
        private OptimalLineBreaker? Plan()
        {
            var plan = new OptimalLineBreaker(_paragraph.Text.Length);
            int steps = 0;
            for (int first = 0; first < _clusters.Count; first++)
            {
                int start = _clusters[first].Start;
                if (!plan.IsStart(start))
                {
                    continue;
                }

                plan.BeginLine(start);
                steps += AddEnds(plan, first, first == 0 ? _settings.Areas.First : _settings.Areas.Following);
                if (steps > MaxOptimalSteps)
                {
                    return null;
                }
            }

            plan.Solve();
            return plan;
        }

        /// <summary>
        /// Adds the ends of a line to the search: every opportunity up to the one that <see cref="FindEnd"/> takes, or its end inside a word. A line
        /// before a line break and the last one have no demerits, whatever their length.
        /// </summary>
        /// <returns>The number of clusters that were measured.</returns>
        private int AddEnds(OptimalLineBreaker plan, int first, LineArea area)
        {
            bool isJustified = _paragraph.Source.Style.Alignment is not (LayoutAlignment.Left or LayoutAlignment.Center or LayoutAlignment.Right);
            double ragged = RaggedStretchEm * Math.Max(1, _paragraph.Items[_clusters[first].ItemIndex].Style.SizePt * _shaped.FontScale);
            var pen = new Pen(area.StartPt);
            float content = area.StartPt;
            double spaces = 0;
            double spacesAtEnd = 0;
            bool hasEnd = false;
            for (int i = first; i < _clusters.Count; i++)
            {
                LayoutCluster cluster = _clusters[i];
                if (i > first)
                {
                    LineBreakOpportunity before = _opportunities[cluster.Start];
                    if (before == LineBreakOpportunity.Mandatory)
                    {
                        plan.AddEnd(cluster.Start, 0);
                        return i - first;
                    }

                    if (before == LineBreakOpportunity.Allowed && HyphenFits(i, pen, area))
                    {
                        float hyphen = EndsWithSoftHyphen(i) && GetHyphen(i) is { } glyphs ? glyphs.AdvancePt : 0;
                        plan.AddEnd(cluster.Start, OptimalLineBreaker.GetDemerits(
                            area.EndPt - content - hyphen,
                            isJustified && spaces > 0 ? spaces * SpaceStretch : ragged,
                            hyphen > 0 ? OptimalLineBreaker.HyphenPenalty : 0));
                        hasEnd = true;
                    }
                }

                Pen next = pen;
                Advance(ref next, cluster);
                if (cluster.Kind is LayoutClusterKind.Space or LayoutClusterKind.Break)
                {
                    pen = next;
                    spacesAtEnd += cluster.AdvancePt;
                    continue;
                }

                if (!Fits(next.Position, area))
                {
                    if (CanHang(first, i))
                    {
                        plan.AddEnd(GetOffset(SkipSpaces(i + 1, LineEndReason.Opportunity, hangs: true).Cluster), OptimalLineBreaker.GetDemerits(0, ragged));
                        return i - first;
                    }

                    if (hasEnd)
                    {
                        return i - first;
                    }

                    if (_settings.BreakWords)
                    {
                        plan.AddEnd(GetOffset(i > first ? i : SkipSpaces(i + 1, LineEndReason.Emergency, hangs: false).Cluster), OptimalLineBreaker.GetDemerits(0, ragged));
                        return i - first + 1;
                    }
                }

                pen = next;
                content = pen.Position;
                spaces += spacesAtEnd;
                spacesAtEnd = 0;
            }

            plan.AddEnd(_paragraph.Text.Length, 0);
            return _clusters.Count - first;
        }

        private int GetOffset(int cluster)
        {
            return cluster < _clusters.Count ? _clusters[cluster].Start : _paragraph.Text.Length;
        }

        /// <summary>
        /// Gets the planned end of a line. The greedy end is the last possible one; it stays when the line did not start where the plan expected one, or
        /// when the text was shaped again since and no longer fits up to the planned end.
        /// </summary>
        private LineEnd Follow(OptimalLineBreaker plan, int first, LineEnd greedy)
        {
            int offset = plan.GetEnd(_clusters[first].Start);
            for (int i = first + 1; i < greedy.Cluster && _clusters[i].Start <= offset; i++)
            {
                if (_clusters[i].Start == offset)
                {
                    return new LineEnd(i, LineEndReason.Opportunity);
                }
            }

            return greedy;
        }

        private LineEnd FindEnd(int first, LineArea area)
        {
            var pen = new Pen(area.StartPt);
            int opportunity = -1;
            for (int i = first; i < _clusters.Count; i++)
            {
                LayoutCluster cluster = _clusters[i];
                if (i > first)
                {
                    LineBreakOpportunity before = _opportunities[cluster.Start];
                    if (before == LineBreakOpportunity.Mandatory)
                    {
                        return new LineEnd(i, LineEndReason.LineBreak);
                    }

                    if (before == LineBreakOpportunity.Allowed && HyphenFits(i, pen, area))
                    {
                        opportunity = i;
                    }
                }

                Pen next = pen;
                Advance(ref next, cluster);
                if (!_settings.Wrap || cluster.Kind is LayoutClusterKind.Space or LayoutClusterKind.Break || Fits(next.Position, area))
                {
                    pen = next;
                    continue;
                }

                if (CanHang(first, i))
                {
                    return SkipSpaces(i + 1, LineEndReason.Opportunity, hangs: true);
                }

                if (opportunity > 0)
                {
                    return new LineEnd(opportunity, LineEndReason.Opportunity);
                }

                if (!_settings.BreakWords)
                {
                    pen = next;
                    continue;
                }

                return i > first ? new LineEnd(i, LineEndReason.Emergency) : SkipSpaces(i + 1, LineEndReason.Emergency, hangs: false);
            }

            return new LineEnd(_clusters.Count, GetEndReason());
        }

        /// <summary>Takes the white space after a line that ends at a cluster, and a line break after it.</summary>
        private LineEnd SkipSpaces(int end, LineEndReason reason, bool hangs)
        {
            while (end < _clusters.Count && _opportunities[_clusters[end].Start] != LineBreakOpportunity.Mandatory)
            {
                LayoutClusterKind kind = _clusters[end].Kind;
                if (kind == LayoutClusterKind.Break)
                {
                    return new LineEnd(end + 1, LineEndReason.LineBreak, hangs);
                }

                if (kind != LayoutClusterKind.Space)
                {
                    bool allowed = _opportunities[_clusters[end].Start] == LineBreakOpportunity.Allowed;
                    return new LineEnd(end, allowed ? LineEndReason.Opportunity : reason, hangs);
                }

                end++;
            }

            return new LineEnd(end, end < _clusters.Count ? LineEndReason.LineBreak : GetEndReason(), hangs);
        }

        private LineEndReason GetEndReason()
        {
            return _opportunities[_paragraph.Text.Length] == LineBreakOpportunity.Mandatory ? LineEndReason.LineBreak : LineEndReason.ParagraphEnd;
        }

        /// <summary>
        /// Shapes the text on both sides of the end of a line again when its glyphs depend on each other (FR-LYT-150). When the line
        /// gets too wide by that, it ends at an earlier place.
        /// </summary>
        private LineEnd KeepShaped(int first, LineEnd end, LineArea area)
        {
            while (end.Cluster < _clusters.Count && _clusters[end.Cluster].IsUnsafeToBreak)
            {
                int position = end.Cluster;
                LayoutCluster cluster = _clusters[position];
                int from = position - 1;
                while (from > first && _clusters[from].PieceIndex == cluster.PieceIndex && _clusters[from].IsUnsafeToBreak)
                {
                    from--;
                }

                var head = new List<LayoutCluster>();
                ShapedPiece headPiece = _owner._shaper.ShapePiece(_paragraph, cluster.ItemIndex, _ownPieces?.Count ?? _pieces.Length, _clusters[from].Start, cluster.Start, _shaped.FontScale, head);
                if (_settings.Wrap && !end.Hangs && !HeadFits(first, from, head, area) && FindEarlier(first, position) is { } earlier)
                {
                    end = earlier;
                    continue;
                }

                int to = position + 1;
                while (to < _clusters.Count && _clusters[to].PieceIndex == cluster.PieceIndex && _clusters[to].IsUnsafeToBreak)
                {
                    to++;
                }

                var tail = new List<LayoutCluster>();
                ShapedPiece tailPiece = _owner._shaper.ShapePiece(_paragraph, cluster.ItemIndex, (_ownPieces?.Count ?? _pieces.Length) + 1, cluster.Start, _clusters[to - 1].End, _shaped.FontScale, tail);
                if (_ownPieces is null)
                {
                    _clusters = [.. _clusters];
                    _ownPieces = [.. _pieces];
                }

                _ownPieces.Add(headPiece);
                _ownPieces.Add(tailPiece);
                Replace(position, to, tail);
                Replace(from, position, head);
                return end with { Cluster = from + head.Count };
            }

            return end;
        }

        private void Replace(int from, int to, List<LayoutCluster> replacement)
        {
            if (replacement.Count == to - from)
            {
                for (int i = 0; i < replacement.Count; i++)
                {
                    _clusters[from + i] = replacement[i];
                }

                return;
            }

            _clusters.RemoveRange(from, to - from);
            _clusters.InsertRange(from, replacement);
        }

        private bool HeadFits(int first, int from, List<LayoutCluster> head, LineArea area)
        {
            var pen = new Pen(area.StartPt);
            float content = area.StartPt;
            for (int i = first; i < from + head.Count; i++)
            {
                LayoutCluster cluster = i < from ? _clusters[i] : head[i - from];
                Advance(ref pen, cluster);
                content = cluster.Kind == LayoutClusterKind.Space ? content : pen.Position;
            }

            return Fits(content, area);
        }

        /// <summary>Finds the last place before a cluster where the line can end instead: an opportunity, else any cluster.</summary>
        private LineEnd? FindEarlier(int first, int position)
        {
            for (int i = position - 1; i > first; i--)
            {
                if (_opportunities[_clusters[i].Start] == LineBreakOpportunity.Allowed)
                {
                    return new LineEnd(i, LineEndReason.Opportunity);
                }
            }

            // White space stays at the end of the line, so the place is before the last cluster that is not white space.
            int last = position - 1;
            while (last > first && _clusters[last].Kind == LayoutClusterKind.Space)
            {
                last--;
            }

            return _settings.BreakWords && last > first ? new LineEnd(last, LineEndReason.Emergency) : null;
        }

        private void AddLine(int first, LineEnd end, LineArea area)
        {
            int contentEnd = end.Cluster;
            while (contentEnd > first && _clusters[contentEnd - 1].Kind is LayoutClusterKind.Space or LayoutClusterKind.Break)
            {
                contentEnd--;
            }

            List<LineTab>? tabs = null;
            var pen = new Pen(area.StartPt);
            int tab = -1;
            for (int i = first; i < contentEnd; i++)
            {
                if (_clusters[i].Kind == LayoutClusterKind.Tab)
                {
                    AddTab(ref tabs, tab, pen);
                    tab = i;
                }

                Advance(ref pen, _clusters[i]);
            }

            AddTab(ref tabs, tab, pen);
            LineHyphen? hyphen = end.Reason == LineEndReason.Opportunity && EndsWithSoftHyphen(end.Cluster) ? GetHyphen(end.Cluster) : null;
            if (end.Reason == LineEndReason.Emergency && end.Cluster < _clusters.Count && _clusters[end.Cluster - 1].Kind == LayoutClusterKind.Text)
            {
                _owner.ReportEmergency();
            }

            int start = first < _clusters.Count ? _clusters[first].Start : _paragraph.Text.Length;
            _lines.Add(new BrokenLine
            {
                Start = start,
                End = end.Cluster > first ? _clusters[end.Cluster - 1].End : start,
                ContentEnd = contentEnd > first ? _clusters[contentEnd - 1].End : start,
                FirstCluster = first,
                ContentEndCluster = contentEnd,
                EndCluster = end.Cluster,
                Area = area,
                WidthPt = pen.Position - area.StartPt + (hyphen?.AdvancePt ?? 0),
                OverhangPt = end.Hangs ? Math.Max(0, pen.Position - area.EndPt) : 0,
                Reason = end.Reason,
                Hyphen = hyphen,
                Tabs = tabs is null ? [] : tabs,
            });
        }

        private static void AddTab(ref List<LineTab>? tabs, int cluster, Pen pen)
        {
            if (cluster >= 0)
            {
                tabs ??= [];
                tabs.Add(new LineTab(cluster, pen.TabAdvance));
            }
        }

        private void Advance(ref Pen pen, LayoutCluster cluster)
        {
            if (cluster.Kind == LayoutClusterKind.Tab)
            {
                pen.AddTab(_settings.Tabs?.FindNext(pen.Position, cluster.Start) ?? FindDefaultStop(pen.Position));
            }
            else
            {
                pen.Add(cluster.AdvancePt, _paragraph.Text.AsSpan(cluster.Start, cluster.Length));
            }
        }

        private LineTabStop FindDefaultStop(float position)
        {
            float size = _paragraph.Source.Style.DefaultTabSizePt;
            return size > 0
                ? new LineTabStop(((float)Math.Floor((position + WidthTolerance) / size) + 1) * size, LayoutTabAlignment.Left)
                : new LineTabStop(position, LayoutTabAlignment.Left);
        }

        private static bool Fits(float position, LineArea area)
        {
            return position <= area.EndPt + WidthTolerance;
        }

        /// <summary>
        /// Tells whether a character that does not fit may hang (FR-LYT-212): the text before it fits, and a line may end after it. One
        /// character hangs, because the next one is not at an opportunity.
        /// </summary>
        private bool CanHang(int first, int index)
        {
            LayoutCluster cluster = _clusters[index];
            if (!_settings.HangingPunctuation || index == first || cluster.Length != 1 || !LineBreakTailoring.IsHangingPunctuation(_paragraph.Text[cluster.Start]))
            {
                return false;
            }

            if (index + 1 < _clusters.Count
                && _clusters[index + 1].Kind is not (LayoutClusterKind.Space or LayoutClusterKind.Break)
                && _opportunities[_clusters[index + 1].Start] == LineBreakOpportunity.None)
            {
                return false;
            }

            return _settings.Behavior == LineBreakBehavior.Unicode
                || EndsWithEastAsian(_clusters[index - 1])
                || IsEastAsianLanguage(_paragraph.Items[cluster.ItemIndex].Style.Language);
        }

        private bool EndsWithEastAsian(LayoutCluster cluster)
        {
            return cluster.Length > 0 && LineBreakOpportunities.IsEastAsian(GraphemeEnumerator.Decode(_paragraph.Text, cluster.Start, out _));
        }

        private static bool IsEastAsianLanguage(string language)
        {
            return language.Length >= 2
                && (language.Length == 2 || language[2] is '-' or '_')
                && (language.StartsWith("ja", StringComparison.OrdinalIgnoreCase) || language.StartsWith("zh", StringComparison.OrdinalIgnoreCase) || language.StartsWith("ko", StringComparison.OrdinalIgnoreCase));
        }

        private bool HyphenFits(int index, Pen pen, LineArea area)
        {
            return !_settings.Wrap || !EndsWithSoftHyphen(index) || GetHyphen(index) is not { } hyphen || Fits(pen.Position + hyphen.AdvancePt, area);
        }

        private bool EndsWithSoftHyphen(int end)
        {
            return end > 0 && _clusters[end - 1] is { Length: 1, Kind: LayoutClusterKind.Text } last && _paragraph.Text[last.Start] == SoftHyphen;
        }

        private LineHyphen? GetHyphen(int end)
        {
            int item = _clusters[end - 1].ItemIndex;
            if (item != _hyphenItem)
            {
                _hyphen = _owner._shaper.ShapeHyphen(_paragraph.Items[item], _shaped.FontScale);
                _hyphenItem = item;
            }

            return _hyphen;
        }
    }
}

#pragma warning restore PSR003
