// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>What a translation unit holds.</summary>
internal enum XliffUnitKind
{
    /// <summary>Text of a shape's text body.</summary>
    ShapeText,

    /// <summary>Text of a table cell.</summary>
    TableCellText,

    /// <summary>Text of a shape on a notes page.</summary>
    NotesText,

    /// <summary>The text of a comment or of a reply.</summary>
    CommentText,

    /// <summary>The alternative text of a shape.</summary>
    AltText,

    /// <summary>The title of the alternative text of a shape.</summary>
    AltTextTitle,

    /// <summary>A text of a chart.</summary>
    ChartText,
}

/// <summary>What a group of translation units holds.</summary>
internal enum XliffGroupKind
{
    /// <summary>The units of one slide: its shapes and the optional groups below.</summary>
    Slide,

    /// <summary>The text of the notes page of a slide.</summary>
    Notes,

    /// <summary>The comments of a slide and their replies.</summary>
    Comments,

    /// <summary>The alternative texts and titles of the shapes of a slide.</summary>
    AltText,

    /// <summary>The texts of the charts of a slide.</summary>
    ChartText,
}

/// <summary>
/// One translation unit: the text of one paragraph (or of one shape, cell, comment or alternative text) under a stable ID (FR-ENH-145).
/// </summary>
internal sealed class XliffUnit
{
    internal XliffUnit(string id, XliffUnitKind kind, string text, ModelNode node, TextBody? body, int[] paragraphIndexes)
    {
        Id = id;
        Kind = kind;
        Text = text;
        Node = node;
        Body = body;
        ParagraphIndexes = new ReadOnlyCollection<int>(paragraphIndexes);
    }

    /// <summary>Gets the unit ID: letters, digits and hyphens only, so it is a valid XLIFF <c>id</c>.</summary>
    internal string Id { get; }

    /// <summary>Gets what the unit holds.</summary>
    internal XliffUnitKind Kind { get; }

    /// <summary>Gets the agent text of the unit; the paragraphs of a shape unit are joined by <c>\n</c>.</summary>
    internal string Text { get; }

    /// <summary>Gets what writes a plain text that is not a comment or an alternative text, such as that of a chart series; <see langword="null"/> otherwise.</summary>
    internal Action<string>? Write { get; init; }

    /// <summary>Gets the node that owns the text: the shape, the table, the comment.</summary>
    internal ModelNode Node { get; }

    /// <summary>Gets the text body that holds the paragraphs, or <see langword="null"/> for a comment or an alternative text.</summary>
    internal TextBody? Body { get; }

    /// <summary>Gets the indexes in <see cref="Body"/> of the paragraphs that the unit holds, ascending; empty when there is no body.</summary>
    internal IReadOnlyList<int> ParagraphIndexes { get; }
}

/// <summary>A group of translation units (a slide, or one of its optional groups) with its subgroups.</summary>
internal sealed class XliffGroup
{
    internal XliffGroup(string id, XliffGroupKind kind, XliffUnit[] units, XliffGroup[] groups)
    {
        Id = id;
        Kind = kind;
        Units = new ReadOnlyCollection<XliffUnit>(units);
        Groups = new ReadOnlyCollection<XliffGroup>(groups);
    }

    /// <summary>Gets the group ID.</summary>
    internal string Id { get; }

    /// <summary>Gets what the group holds.</summary>
    internal XliffGroupKind Kind { get; }

    /// <summary>Gets the units of the group in document order.</summary>
    internal IReadOnlyList<XliffUnit> Units { get; }

    /// <summary>Gets the subgroups in a fixed order: notes, comments, alternative text, chart text. Only groups with units are present.</summary>
    internal IReadOnlyList<XliffGroup> Groups { get; }
}

/// <summary>The segmentation of a deck: one group per slide that has text.</summary>
internal sealed class XliffSegmentation
{
    internal XliffSegmentation(XliffGroup[] slides, int unitCount)
    {
        Slides = new ReadOnlyCollection<XliffGroup>(slides);
        UnitCount = unitCount;
    }

    /// <summary>Gets the groups of the slides in show order. A slide without any unit has no group.</summary>
    internal IReadOnlyList<XliffGroup> Slides { get; }

    /// <summary>Gets the number of units in all groups.</summary>
    internal int UnitCount { get; }

    /// <summary>Enumerates every unit: for each slide its own units, then those of its groups in order.</summary>
    /// <returns>The units.</returns>
    internal IEnumerable<XliffUnit> EnumerateUnits()
    {
        foreach (XliffGroup slide in Slides)
        {
            foreach (XliffUnit unit in Enumerate(slide))
            {
                yield return unit;
            }
        }
    }

    private static IEnumerable<XliffUnit> Enumerate(XliffGroup group)
    {
        foreach (XliffUnit unit in group.Units)
        {
            yield return unit;
        }

        foreach (XliffGroup child in group.Groups)
        {
            foreach (XliffUnit unit in Enumerate(child))
            {
                yield return unit;
            }
        }
    }
}

/// <summary>
/// The unit and group IDs of XLIFF export (spec 40 FR-ENH-145): they are built from the slide ID, the shape ID and the paragraph index
/// only, so an unchanged element keeps its ID across exports and whatever happens on other slides.
/// </summary>
internal static class XliffUnitIds
{
    /// <summary>Returns the ID of the group of a slide: <c>s257</c>.</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <returns>The ID.</returns>
    internal static string Slide(uint slideId)
    {
        return "s" + slideId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Returns the ID prefix of a shape: <c>s257-sh4</c>.</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <param name="shapeId">The shape ID.</param>
    /// <returns>The prefix.</returns>
    internal static string Shape(uint slideId, uint shapeId)
    {
        return Slide(slideId) + "-sh" + shapeId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Returns the ID prefix of a shape on the notes page of a slide: <c>s257-notes-sh2</c>.</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <param name="shapeId">The shape ID on the notes page.</param>
    /// <returns>The prefix.</returns>
    internal static string NotesShape(uint slideId, uint shapeId)
    {
        return Slide(slideId) + "-notes-sh" + shapeId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Returns the ID prefix of a table cell: <c>s257-sh9-r0c2</c> (zero-based row and column).</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <param name="shapeId">The ID of the table shape.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The prefix.</returns>
    internal static string TableCell(uint slideId, uint shapeId, int row, int column)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Shape(slideId, shapeId)}-r{row}c{column}");
    }

    /// <summary>Returns the ID of a paragraph under a prefix: <c>s257-sh4-p1</c>.</summary>
    /// <param name="prefix">The prefix of the shape or cell.</param>
    /// <param name="paragraphIndex">The zero-based index of the paragraph in its text body, counting skipped paragraphs.</param>
    /// <returns>The ID.</returns>
    internal static string Paragraph(string prefix, int paragraphIndex)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{prefix}-p{paragraphIndex}");
    }

    /// <summary>Returns the ID of a top-level comment: <c>s257-cm0</c>, or of its reply: <c>s257-cm0-r1</c>.</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <param name="commentIndex">The zero-based index of the comment among the top-level comments of the slide.</param>
    /// <param name="replyIndex">The zero-based index of the reply, or <see langword="null"/> for the comment itself.</param>
    /// <returns>The ID.</returns>
    internal static string Comment(uint slideId, int commentIndex, int? replyIndex)
    {
        string id = string.Create(CultureInfo.InvariantCulture, $"{Slide(slideId)}-cm{commentIndex}");
        return replyIndex is { } reply ? string.Create(CultureInfo.InvariantCulture, $"{id}-r{reply}") : id;
    }

    /// <summary>Returns the ID of the group of a kind under a slide: <c>s257-notes</c>, <c>s257-comments</c>, <c>s257-alt</c> or <c>s257-charts</c>.</summary>
    /// <param name="slideId">The slide ID.</param>
    /// <param name="kind">The kind of the group; not <see cref="XliffGroupKind.Slide"/>.</param>
    /// <returns>The ID.</returns>
    internal static string Group(uint slideId, XliffGroupKind kind)
    {
        return Slide(slideId) + kind switch
        {
            XliffGroupKind.Notes => "-notes",
            XliffGroupKind.Comments => "-comments",
            XliffGroupKind.AltText => "-alt",
            XliffGroupKind.ChartText => "-charts",
            _ => string.Empty,
        };
    }
}

/// <summary>
/// Divides the text of a deck into translation units under stable IDs (spec 40 FR-ENH-140, FR-ENH-145). The result is a model of
/// units and groups; writing it as XLIFF is the work of the writer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Units.</b> The text body of every shape of a slide, groups included, gives one unit per paragraph (<c>s257-sh4-p1</c>, the
/// index counting the skipped paragraphs, so that deleting an empty paragraph elsewhere does not rename the others), or, with
/// <see cref="XliffGranularity.Shape"/>, one unit per body (<c>s257-sh4</c>) that holds its paragraphs with text joined by
/// <c>\n</c>. A paragraph without text is skipped: one without a run that has a character other than white space (an empty
/// paragraph, a white-space-only one, one with only a field, a line break or math).
/// </para>
/// <para>
/// <b>Groups.</b> A slide is a group (<c>s257</c>) that holds the shape units and up to four subgroups, each present only when it
/// has units and its option is on: the notes page (<c>s257-notes</c>), the comments and their replies (<c>s257-comments</c>), the
/// alternative texts and titles (<c>s257-alt</c>) and the chart text (<c>s257-charts</c>). A slide without any unit has no group.
/// </para>
/// <para>
/// <b>IDs.</b> They use the slide ID (<c>p:sldId@id</c>), never the slide position, and the shape ID, so they do not change when
/// another slide is edited, added, removed or moved. The comment IDs use the position among the comments of the slide, because a
/// comment has no ID that a file keeps.
/// </para>
/// <para>
/// <b>Tables.</b> The cells of a table that show text give units under <see cref="XliffUnitIds.TableCell"/> (<c>s257-sh9-r0c2-p0</c>),
/// row by row; the continuation cells of merged areas give none (T13.19.01).
/// </para>
/// <para>
/// <b>Charts and SmartArt.</b> The nodes of a SmartArt diagram give units of the slide (<c>s257-sh4-n0-p0</c>). The titles of a chart and of its axes, the names of its series and the
/// texts of its categories give units of the chart group (<c>s257-sh4-title</c>, <c>-axis0</c>, <c>-ser0</c>, <c>-cat0</c>, each distinct category text once). Writing them changes the
/// embedded workbook too. Left out: data labels, trendline names, shapes drawn on a chart, and the texts of a chart whose data is in another workbook, which the next refresh would undo.
/// </para>
/// </remarks>
internal static partial class XliffSegmenter
{
    private const string UnitLimitName = nameof(EnhancementLimits.MaxXliffUnits);

    /// <summary>Segments the text of a deck.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="notesOf">
    /// Returns the notes page of a slide, or <see langword="null"/> for a slide without one; <see langword="null"/> for <see cref="Slide.Notes"/>.
    /// </param>
    /// <returns>The segmentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The deck has more units than <see cref="EnhancementLimits.MaxXliffUnits"/> (PS0511).</exception>
    internal static XliffSegmentation Segment(Presentation presentation, XliffOptions options, Func<Slide, NotesSlide?>? notesOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var counter = new UnitCounter(presentation, options.Limits.MaxXliffUnits);
        var slides = new List<XliffGroup>();
        foreach (Slide slide in presentation.Slides)
        {
            if (SegmentSlide(slide, options, notesOf is null ? slide.Notes : notesOf(slide), counter) is { } group)
            {
                slides.Add(group);
            }
        }

        return new XliffSegmentation([.. slides], counter.Count);
    }

    /// <summary>
    /// Segments one text body under an ID prefix: the paragraph units of <c>prefix-pN</c>, or with shape granularity the one unit
    /// <c>prefix</c>. The table walk calls it for each cell with <see cref="XliffUnitIds.TableCell"/>.
    /// </summary>
    /// <param name="body">The text body.</param>
    /// <param name="idPrefix">The ID prefix of the shape or cell.</param>
    /// <param name="owner">The node that owns the body.</param>
    /// <param name="kind">The kind of the units.</param>
    /// <param name="options">The options.</param>
    /// <returns>The units, empty when the body has no text.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The units are more than <see cref="EnhancementLimits.MaxXliffUnits"/> (PS0511).</exception>
    internal static IReadOnlyList<XliffUnit> SegmentBody(TextBody body, string idPrefix, ModelNode owner, XliffUnitKind kind, XliffOptions options)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(idPrefix);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(options);
        var units = new List<XliffUnit>();
        AddBodyUnits(units, body, idPrefix, owner, kind, options.Granularity, new UnitCounter(owner.Presentation, options.Limits.MaxXliffUnits));
        return units;
    }

    /// <summary>Tells whether a paragraph has text to translate: a run with a character other than white space.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns><see langword="true"/> when the paragraph yields a unit.</returns>
    internal static bool HasTranslatableText(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        foreach (Run run in paragraph.Runs)
        {
            if (!string.IsNullOrWhiteSpace(run.Text))
            {
                return true;
            }
        }

        return false;
    }

    private static XliffGroup? SegmentSlide(Slide slide, XliffOptions options, NotesSlide? notes, UnitCounter counter)
    {
        uint slideId = slide.Id;
        var units = new List<XliffUnit>();
        var altUnits = new List<XliffUnit>();
        var chartUnits = new List<XliffUnit>();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            string prefix = XliffUnitIds.Shape(slideId, shape.Id);
            if (shape is ITextBodyOwner { TextBody: { } body })
            {
                AddBodyUnits(units, body, prefix, shape, XliffUnitKind.ShapeText, options.Granularity, counter);
            }
            else if (shape is Table table)
            {
                // The cells that show text, row by row; a continuation cell of a merged area is not translated, as the area does not show it.
                foreach (TableCell cell in TableText.CellsWithText(table, includeContinuations: false))
                {
                    string cellPrefix = XliffUnitIds.TableCell(slideId, shape.Id, cell.RowIndex, cell.ColumnIndex);
                    AddBodyUnits(units, cell.TextBody!, cellPrefix, table, XliffUnitKind.TableCellText, options.Granularity, counter);
                }
            }

            if (options.IncludeAltText && !shape.IsDecorative)
            {
                AddAltText(altUnits, shape, prefix, counter);
            }

            if (shape is SmartArtFrame diagram)
            {
                AddSmartArt(units, diagram, prefix, options, counter);
            }
            else if (shape is ChartFrame frame && options.IncludeChartText)
            {
                AddChartText(chartUnits, frame, prefix, options, counter);
            }
        }

        var groups = new List<XliffGroup>();
        if (options.IncludeNotes && notes is not null)
        {
            AddGroup(groups, slideId, XliffGroupKind.Notes, SegmentNotes(slideId, notes, options, counter));
        }

        if (options.IncludeComments)
        {
            AddGroup(groups, slideId, XliffGroupKind.Comments, SegmentComments(slide, counter));
        }

        AddGroup(groups, slideId, XliffGroupKind.AltText, altUnits);
        AddGroup(groups, slideId, XliffGroupKind.ChartText, chartUnits);

        if (units.Count == 0 && groups.Count == 0)
        {
            return null;
        }

        return new XliffGroup(XliffUnitIds.Slide(slideId), XliffGroupKind.Slide, [.. units], [.. groups]);
    }

    private static void AddGroup(List<XliffGroup> groups, uint slideId, XliffGroupKind kind, List<XliffUnit> units)
    {
        if (units.Count > 0)
        {
            groups.Add(new XliffGroup(XliffUnitIds.Group(slideId, kind), kind, [.. units], []));
        }
    }

    private static List<XliffUnit> SegmentNotes(uint slideId, NotesSlide notes, XliffOptions options, UnitCounter counter)
    {
        var units = new List<XliffUnit>();
        foreach (Shape shape in notes.Shapes.Descendants())
        {
            if (shape is ITextBodyOwner { TextBody: { } body })
            {
                AddBodyUnits(units, body, XliffUnitIds.NotesShape(slideId, shape.Id), shape, XliffUnitKind.NotesText, options.Granularity, counter);
            }
        }

        return units;
    }

    private static List<XliffUnit> SegmentComments(Slide slide, UnitCounter counter)
    {
        var units = new List<XliffUnit>();
        SlideCommentCollection? comments = slide.CommentsOrNull;
        if (comments is null)
        {
            return units;
        }

        uint slideId = slide.Id;
        for (int c = 0; c < comments.Count; c++)
        {
            Comment comment = comments[c];
            AddCommentUnit(units, comment, XliffUnitIds.Comment(slideId, c, null), counter);
            for (int r = 0; r < comment.Replies.Count; r++)
            {
                AddCommentUnit(units, comment.Replies[r], XliffUnitIds.Comment(slideId, c, r), counter);
            }
        }

        return units;
    }

    private static void AddCommentUnit(List<XliffUnit> units, Comment comment, string id, UnitCounter counter)
    {
        if (!string.IsNullOrWhiteSpace(comment.Text))
        {
            counter.Add();
            units.Add(new XliffUnit(id, XliffUnitKind.CommentText, comment.Text, comment, null, []));
        }
    }

    private static void AddAltText(List<XliffUnit> units, Shape shape, string prefix, UnitCounter counter)
    {
        if (!string.IsNullOrWhiteSpace(shape.AltTextTitle))
        {
            counter.Add();
            units.Add(new XliffUnit(prefix + "-alttitle", XliffUnitKind.AltTextTitle, shape.AltTextTitle, shape, null, []));
        }

        if (!string.IsNullOrWhiteSpace(shape.AltText))
        {
            counter.Add();
            units.Add(new XliffUnit(prefix + "-alt", XliffUnitKind.AltText, shape.AltText, shape, null, []));
        }
    }

    private static void AddBodyUnits(
        List<XliffUnit> units,
        TextBody body,
        string prefix,
        ModelNode owner,
        XliffUnitKind kind,
        XliffGranularity granularity,
        UnitCounter counter)
    {
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        if (granularity == XliffGranularity.Paragraph)
        {
            for (int i = 0; i < paragraphs.Count; i++)
            {
                if (HasTranslatableText(paragraphs[i]))
                {
                    counter.Add();
                    units.Add(new XliffUnit(XliffUnitIds.Paragraph(prefix, i), kind, AgentText.GetText(paragraphs[i]), owner, body, [i]));
                }
            }

            return;
        }

        var indexes = new List<int>();
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < paragraphs.Count; i++)
        {
            if (HasTranslatableText(paragraphs[i]))
            {
                if (indexes.Count > 0)
                {
                    _ = text.Append('\n');
                }

                indexes.Add(i);
                _ = text.Append(AgentText.GetText(paragraphs[i]));
            }
        }

        if (indexes.Count > 0)
        {
            counter.Add();
            units.Add(new XliffUnit(prefix, kind, text.ToString(), owner, body, [.. indexes]));
        }
    }

    // Counts the units of one segmentation and fails before the count passes the limit, so a hostile deck never builds an unbounded list.
    private sealed class UnitCounter
    {
        private readonly Presentation? _presentation;
        private readonly int _max;

        internal UnitCounter(Presentation? presentation, int max)
        {
            _presentation = presentation;
            _max = max;
        }

        internal int Count { get; private set; }

        internal void Add()
        {
            if (Count >= _max)
            {
                DiagnosticsReporter reporter = _presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
                reporter.ThrowLimitExceeded(new LimitId(UnitLimitName), _max, (long)Count + 1);
            }

            Count++;
        }
    }
}
