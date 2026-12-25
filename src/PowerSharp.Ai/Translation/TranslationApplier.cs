// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.Localization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Translation;

/// <summary>
/// Finds the text of a presentation and puts its translation back (FR-AIS-040, FR-AIS-181, T39.11.03). The way back is the operation <c>importXliff</c>: it takes the formatting of each
/// run from the presentation, sets the language and the direction, and refuses what does not belong to the text.
/// </summary>
internal sealed class TranslationApplier
{
    // The segments of an alternative text and of a shape differ only in what the operation does with them.
    private sealed record Source(TranslationSegment Segment, XliffUnit Unit);

    private readonly Presentation _presentation;
    private readonly string _language;
    private readonly XliffSegmentation _units;
    private readonly Dictionary<XliffUnit, InlineCodedText> _content = [];
    private readonly Dictionary<int, Source> _sources = [];
    private readonly List<XliffUnit> _withoutLetters = [];
    private readonly Dictionary<XliffUnit, IReadOnlyList<InlineNode>> _targets = [];
    private readonly List<XliffUnit> _unchanged = [];

    /// <summary>Finds the text.</summary>
    /// <param name="presentation">The presentation that gets the translation.</param>
    /// <param name="language">The language, a well-formed BCP 47 tag.</param>
    /// <param name="options">The options.</param>
    internal TranslationApplier(Presentation presentation, string language, TranslateOptions options)
    {
        _presentation = presentation;
        _language = language;
        Version = presentation.Version;
        var export = new XliffOptions { IncludeNotes = options.IncludeNotes, IncludeAltText = options.IncludeAltText, IncludeComments = false };
        _units = XliffSegmenter.Segment(presentation, export);
        var segmenter = new RunSegmenter();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var left = new List<ElementRef>();
        foreach (Shape shape in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()))
        {
            if (shape is ChartFrame chart && XliffSegmenter.HasTextOutOfReach(chart.Chart) && ElementRef.TryOf(shape, out ElementRef? reference))
            {
                left.Add(reference);
            }
        }

        foreach (XliffUnit unit in _units.EnumerateUnits())
        {
            // An ID that is there twice names two shapes of a damaged file, and nobody could tell which one a translation is for.
            if (!ids.Add(unit.Id))
            {
                if (ElementRef.TryOf(unit.Node, out ElementRef? owner))
                {
                    left.Add(owner);
                }

                continue;
            }

            _content.Add(unit, InlineCodeMapper.Map(unit, export));
            if (segmenter.Add(ParagraphOf(unit)) is { } segment)
            {
                _sources.Add(segment.Id, new Source(segment, unit));
            }
            else
            {
                _withoutLetters.Add(unit);
            }
        }

        Segments = segmenter.Segments;
        NotTranslated = [.. left.Distinct()];
    }

    /// <summary>Gets the version of the presentation whose text this is.</summary>
    internal long Version { get; }

    /// <summary>Gets the segments to translate, in the order of the slides.</summary>
    internal IReadOnlyList<TranslationSegment> Segments { get; }

    /// <summary>Gets the elements with text that is out of reach.</summary>
    internal IReadOnlyList<ElementRef> NotTranslated { get; }

    /// <summary>Gets how many segments have a translation.</summary>
    internal int Count => _targets.Count + _unchanged.Count;

    /// <summary>Takes a translation. The presentation is not changed yet.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="marks">What <see cref="RunIdValidator"/> read.</param>
    internal void Add(TranslationSegment segment, IReadOnlyList<TranslatedMark> marks)
    {
        (TranslationSegment own, XliffUnit unit) = _sources[segment.Id];

        // The segment can be the same one of a copy.
        marks = [.. marks.Select(mark => mark with { Mark = own.Marks.Single(item => item.Id == mark.Mark.Id) })];
        segment = own;
        if (marks.Select(static mark => mark.Mark).SequenceEqual(segment.Marks) && marks.All(static mark => mark.Mark.Kind != SegmentMarkKind.Run || mark.Text == mark.Mark.Text))
        {
            _unchanged.Add(unit);
        }
        else
        {
            _targets[unit] = unit.Body is null ? [new InlineText(string.Concat(marks.Select(static mark => mark.Text)))] : new TargetBuilder(_content[unit], segment.Paragraph).Build(marks);
        }
    }

    /// <summary>Makes the operations that write the translations. All of them belong into one batch.</summary>
    /// <returns>The operations; none when there is nothing to write.</returns>
    internal IReadOnlyList<DeckOperation> CreateOperations()
    {
        var operations = new List<DeckOperation>();
        if (_targets.Count > 0)
        {
            using var document = new MemoryStream();
            XliffWriter.WriteTranslations(_units, _content, _targets, _language, document);
            operations.Add(new ImportXliffOperation { Xliff = Encoding.UTF8.GetString(document.GetBuffer(), 0, (int)document.Length) });
        }

        // A text that is the same in both languages is a text of the new one as well.
        List<string> same = [.. _unchanged.SelectMany(ParagraphRefs)];
        if (same.Count > 0)
        {
            operations.Add(new SetLanguageOperation { Targets = same, Language = _language, OverrideLocks = true });
        }

        List<string> turned = RightToLeftLanguages.Contains(_language) && Count > 0 ? [.. same, .. _withoutLetters.SelectMany(ParagraphRefs)] : [];
        if (turned.Count > 0)
        {
            operations.Add(new SetParagraphFormatOperation { Targets = turned, Format = new ParagraphFormatJson { Rtl = true }, OverrideLocks = true });
        }

        return operations;
    }

    /// <summary>Checks that the operation took every translation: it leaves a text that it cannot match as it is, with a warning only.</summary>
    /// <param name="results">The results of the operations.</param>
    /// <exception cref="InvalidOperationException">A translation was not taken.</exception>
    internal void RequireAll(IReadOnlyList<OperationResult> results)
    {
        if (_targets.Count > 0)
        {
            System.Text.Json.JsonElement data = results[0].Data!.Value;
            if (data.GetProperty("updated").GetInt32() + data.GetProperty("unchanged").GetInt32() != _targets.Count)
            {
                throw new InvalidOperationException("Some translations could not be put back into the text.");
            }
        }
    }

    private static Paragraph ParagraphOf(XliffUnit unit)
    {
        if (unit.Body is { } body)
        {
            return body.Paragraphs[unit.ParagraphIndexes[0]];
        }

        // An alternative text is one line for the model, and what no run can hold is a space.
        var text = new StringBuilder(unit.Text.Length);
        foreach (Rune rune in unit.Text.EnumerateRunes())
        {
            _ = text.Append(Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029 or 0xFFFE or 0xFFFF ? " " : rune.ToString());
        }

        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(text.ToString());
        return paragraph;
    }

    private static IEnumerable<string> ParagraphRefs(XliffUnit unit)
    {
        return unit.Body is { } body && ElementRef.TryOf(body.Paragraphs[unit.ParagraphIndexes[0]], out ElementRef? reference) ? [reference.ToString()] : [];
    }

    // Writes the marks of a translation with the inline codes of the unit: each text into the codes that its first run has in the source.
    private sealed class TargetBuilder
    {
        private readonly record struct Place(InlineCode? Link, InlineCode? Code);

        private readonly Dictionary<InlineItem, Place> _places = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _used = [];
        private int _nextId;

        internal TargetBuilder(InlineCodedText source, Paragraph paragraph)
        {
            _nextId = source.CodeCount;

            // The codes hold the items in the order of the paragraph, without the runs that have no text.
            var items = new Queue<InlineItem>(paragraph.Items.Where(static item => item is not Run { Text.Length: 0 }));
            Walk(source.Nodes, default);

            void Walk(IReadOnlyList<InlineNode> nodes, Place place)
            {
                foreach (InlineNode node in nodes)
                {
                    switch (node)
                    {
                        case InlineText text:
                            for (int length = text.Text.Length; length > 0;)
                            {
                                var run = (Run)items.Dequeue();
                                _places.Add(run, place);
                                length -= run.Text.Length;
                            }

                            break;
                        case InlineCode { IsPlaceholder: true } code:
                            _places.Add(items.Dequeue(), place with { Code = code });
                            break;
                        case InlineCode { Kind: InlineCodeKind.Link } link:
                            Walk(link.Children, new Place(link, null));
                            break;
                        case InlineCode format:
                            Walk(format.Children, place with { Code = format });
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        internal List<InlineNode> Build(IReadOnlyList<TranslatedMark> marks)
        {
            var nodes = new List<InlineNode>();
            var inLink = new List<InlineNode>();
            InlineCode? open = null;
            foreach (TranslatedMark mark in marks)
            {
                InlineItem? item = mark.Mark.Items.FirstOrDefault(static item => item is not Run { Text.Length: 0 });
                Place place = item is null ? default : _places[item];
                InlineNode node;
                if (place.Code is { IsPlaceholder: true } placeholder)
                {
                    node = placeholder;
                }
                else if (mark.Text.Length == 0)
                {
                    continue;
                }
                else
                {
                    var text = new InlineText(mark.Text);
                    node = place.Code is { } format ? Use(format, [text]) : text;
                }

                if (!ReferenceEquals(open, place.Link))
                {
                    Close();
                    open = place.Link;
                }

                (open is null ? nodes : inLink).Add(node);
            }

            Close();
            return nodes;

            void Close()
            {
                if (open is not null && inLink.Count > 0)
                {
                    nodes.Add(Use(open, [.. inLink]));
                    inLink.Clear();
                }
            }
        }

        private InlineCode Use(InlineCode code, InlineNode[] children)
        {
            return code.InTarget(_used.Add(code.Id) ? code.Id : (++_nextId).ToString(CultureInfo.InvariantCulture), children);
        }
    }
}
