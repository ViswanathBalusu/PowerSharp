// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Diffing;

/// <summary>
/// Compares two presentations (spec 40 FR-ENH-001, FR-ENH-008): it pairs masters, layouts, slides and shapes, runs the detectors over the pairs and puts the changes in one
/// order. Nothing in either deck is changed.
/// </summary>
/// <remarks>
/// <b>Order.</b> First stand the changes that have an after ref, in the document order of the after deck: properties, sections and themes, then the masters with their layouts,
/// then the slides; a page comes before its shapes, a shape before its text, and notes and comments come after the shapes. Then stand the removed elements in the document
/// order of the before deck. What an added or removed slide has on it is not listed on its own.
/// </remarks>
internal sealed class DiffEngine
{
    private static readonly DeckLevelDetector s_deck = new();
    private static readonly PageDetector s_page = new();
    private static readonly ShapeDetector s_shape = new();
    private static readonly TextDetector s_text = new();
    private static readonly TableDetector s_table = new();
    private static readonly ChartDetector s_chart = new();
    private static readonly MediaDetector s_media = new();
    private static readonly NotesCommentsDetector s_notes = new();

    private readonly DiffOptions _options;
    private readonly DiffLimits _limits;
    private readonly List<DiffChange> _changes = [];
    private readonly List<Removal> _removed = [];
    private readonly List<DiffChange> _found = [];
    private readonly List<DiffSlide> _slides = [];

    private DiffEngine(DiffOptions options, DiagnosticsReporter? reporter)
    {
        _options = options;
        _limits = new DiffLimits(options.Limits, reporter);
    }

    /// <summary>Compares two decks.</summary>
    internal static DeckDiff Compare(Presentation before, Presentation after, DiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(options);
        DiagnosticsReporter? reporter = options.Diagnostics is { } sink ? new DiagnosticsReporter(sink) : after.EditDiagnostics;
        var engine = new DiffEngine(options, reporter);
        engine.CompareDecks(before, after);
        return new DeckDiff(engine._changes.Concat(engine._removed.OrderBy(static r => r.Page).ThenBy(static r => r.Element).Select(static r => r.Change)), engine._slides);
    }

    private bool Has(DiffScopes scope)
    {
        return (_options.Scopes & scope) != 0;
    }

    private void CompareDecks(Presentation before, Presentation after)
    {
        s_deck.Detect(before, after, _options, _found);
        Take(-1, 0);
        if (Has(DiffScopes.MastersAndLayouts))
        {
            CompareMasters(before, after);
        }

        if (Has(DiffScopes.Slides | DiffScopes.Notes | DiffScopes.Comments | DiffScopes.Media))
        {
            CompareSlides(before, after);
        }
    }

    private void CompareSlides(Presentation before, Presentation after)
    {
        SlideMatchResult slides = _limits.Match(before, after, _options);
        int first = PagesBeforeSlides(before);
        int[] beforeOf = Inverse(slides.After.Count, slides.Matches.Select(static match => (match.BeforeIndex, match.AfterIndex)));
        using IEnumerator<DiffChange> structure = slides.Changes.GetEnumerator();
        for (int j = 0; j < slides.After.Count; j++)
        {
            int i = beforeOf[j];
            int count = _changes.Count + _removed.Count;
            if (i < 0 || slides.MovedAfter[j])
            {
                _ = structure.MoveNext();
                if (Has(DiffScopes.Slides))
                {
                    _changes.Add(structure.Current);
                }
            }

            if (i >= 0)
            {
                ComparePages(slides.Before[i], slides.After[j], first + i, Has(DiffScopes.Slides));
                s_notes.Detect(slides.Before[i], slides.After[j], _options, _found);
                Take(first + i, int.MaxValue);
            }

            if (_changes.Count + _removed.Count > count)
            {
                _slides.Add(new DiffSlide(i < 0 ? null : ElementRef.Of(slides.Before[i]), ElementRef.Of(slides.After[j]), j + 1, slides.After[j].GetTitle()));
            }
        }

        bool[] matched = new bool[slides.Before.Count];
        foreach (SlideMatch match in slides.Matches)
        {
            matched[match.BeforeIndex] = true;
        }

        for (int i = 0; i < matched.Length; i++)
        {
            if (!matched[i])
            {
                _ = structure.MoveNext();
                if (Has(DiffScopes.Slides))
                {
                    _removed.Add(new Removal(first + i, -1, structure.Current));
                    _slides.Add(new DiffSlide(ElementRef.Of(slides.Before[i]), null, i + 1, slides.Before[i].GetTitle()));
                }
            }
        }
    }

    private void CompareMasters(Presentation before, Presentation after)
    {
        SlideMaster[] was = [.. before.Masters];
        SlideMaster[] now = [.. after.Masters];
        int[] pages = new int[was.Length];
        for (int i = 1; i < was.Length; i++)
        {
            pages[i] = pages[i - 1] + 1 + was[i - 1].Layouts.Count;
        }

        int[] pairs = PairPages(was, now, static master => master.Id);
        for (int j = 0; j < now.Length; j++)
        {
            int i = pairs[j];
            if (i < 0)
            {
                _changes.Add(DiffChange.Added(DiffElementKind.Master, ElementRef.Of(now[j]), ChangeSink.Quote(now[j].Name)));
                continue;
            }

            ComparePages(was[i], now[j], pages[i], true);
            CompareLayouts([.. was[i].Layouts], [.. now[j].Layouts], pages[i] + 1);
        }

        foreach (int i in Unpaired(was.Length, pairs))
        {
            _removed.Add(new Removal(pages[i], -1, DiffChange.Removed(DiffElementKind.Master, ElementRef.Of(was[i]), ChangeSink.Quote(was[i].Name))));
        }
    }

    private void CompareLayouts(SlideLayout[] before, SlideLayout[] after, int firstPage)
    {
        int[] pairs = PairPages(before, after, static layout => layout.Id);
        for (int j = 0; j < after.Length; j++)
        {
            int i = pairs[j];
            if (i < 0)
            {
                _changes.Add(DiffChange.Added(DiffElementKind.Layout, ElementRef.Of(after[j]), ChangeSink.Quote(after[j].Name)));
            }
            else
            {
                ComparePages(before[i], after[j], firstPage + i, true);
            }
        }

        foreach (int i in Unpaired(before.Length, pairs))
        {
            _removed.Add(new Removal(firstPage + i, -1, DiffChange.Removed(DiffElementKind.Layout, ElementRef.Of(before[i]), ChangeSink.Quote(before[i].Name))));
        }
    }

    // The page itself and its shapes. Without "content" only what the media scope wants of the shapes is compared.
    private void ComparePages(SlideBase before, SlideBase after, int page, bool content)
    {
        if (content)
        {
            s_page.Detect(before, after, _options, _found);
            Take(page, 0);
        }
        else if (!Has(DiffScopes.Media))
        {
            return;
        }

        ShapeMatchResult shapes = _limits.Match(before, after, _options);
        int[] beforeOf = Inverse(shapes.After.Count, shapes.Matches.Select(static match => (match.BeforeIndex, match.AfterIndex)));
        using IEnumerator<DiffChange> structure = shapes.Changes.GetEnumerator();
        for (int j = 0; j < shapes.After.Count; j++)
        {
            int i = beforeOf[j];
            if (i < 0 || shapes.MovedAfter[j])
            {
                _ = structure.MoveNext();
                if (content)
                {
                    _changes.Add(structure.Current);
                }
            }

            if (i >= 0)
            {
                CompareShapes(shapes.Before[i], shapes.After[j], content);
                Take(page, i);
            }
        }

        bool[] matched = new bool[shapes.Before.Count];
        foreach (ShapeMatch match in shapes.Matches)
        {
            matched[match.BeforeIndex] = true;
        }

        for (int i = 0; i < matched.Length; i++)
        {
            if (!matched[i])
            {
                _ = structure.MoveNext();
                if (content)
                {
                    _removed.Add(new Removal(page, i, structure.Current));
                }
            }
        }
    }

    private void CompareShapes(Shape before, Shape after, bool content)
    {
        s_shape.Detect(before, after, _options, _found);
        if (!content)
        {
            _ = _found.RemoveAll(static change => !string.Equals(change.PropertyPath, "image", StringComparison.Ordinal));
        }

        if (before is MediaFrame oldMedia && after is MediaFrame newMedia)
        {
            s_media.Detect(oldMedia, newMedia, _options, _found);
        }

        if (!content)
        {
            return;
        }

        if (before is ITextBodyOwner oldText && after is ITextBodyOwner newText)
        {
            s_text.Detect(oldText, newText, _options, _found);
        }
        else if (before is Table oldTable && after is Table newTable)
        {
            s_table.Detect(oldTable, newTable, _options, _found);
        }
        else if (before is ChartFrame oldChart && after is ChartFrame newChart)
        {
            s_chart.Detect(oldChart, newChart, _options, _found);
        }
    }

    // Puts what the detectors found in its place: the removed elements wait for the end.
    private void Take(int page, int element)
    {
        foreach (DiffChange change in _found)
        {
            if (change.Kind == DiffChangeKind.Removed)
            {
                _removed.Add(new Removal(page, element, change));
            }
            else
            {
                _changes.Add(change);
            }
        }

        _found.Clear();
    }

    private static int PagesBeforeSlides(Presentation presentation)
    {
        return presentation.Masters.Sum(static master => 1 + master.Layouts.Count);
    }

    // Masters and layouts have IDs that are unique in a deck. What the IDs leave is paired by its name when that is unique among what is left.
    internal static int[] PairPages<T>(T[] before, T[] after, Func<T, uint> idOf)
        where T : SlideBase
    {
        int[] pairs = new int[after.Length];
        bool[] used = new bool[before.Length];
        for (int j = 0; j < after.Length; j++)
        {
            uint id = idOf(after[j]);
            pairs[j] = id == 0 ? -1 : Array.FindIndex(before, page => idOf(page) == id);
            if (pairs[j] >= 0 && used[pairs[j]])
            {
                pairs[j] = -1;
            }
            else if (pairs[j] >= 0)
            {
                used[pairs[j]] = true;
            }
        }

        for (int j = 0; j < after.Length; j++)
        {
            string? name = after[j].Name;
            if (pairs[j] >= 0 || string.IsNullOrEmpty(name))
            {
                continue;
            }

            int[] same = [.. Enumerable.Range(0, before.Length).Where(i => !used[i] && string.Equals(before[i].Name, name, StringComparison.Ordinal))];
            if (same.Length == 1)
            {
                pairs[j] = same[0];
                used[same[0]] = true;
            }
        }

        return pairs;
    }

    private static IEnumerable<int> Unpaired(int count, int[] pairs)
    {
        return Enumerable.Range(0, count).Except(pairs);
    }

    private static int[] Inverse(int count, IEnumerable<(int Before, int After)> matches)
    {
        int[] beforeOf = new int[count];
        Array.Fill(beforeOf, -1);
        foreach ((int before, int after) in matches)
        {
            beforeOf[after] = before;
        }

        return beforeOf;
    }

    /// <summary>A removed element and its place in the before deck.</summary>
    private readonly record struct Removal(int Page, int Element, DiffChange Change);
}
