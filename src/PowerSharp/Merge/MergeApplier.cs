// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

/// <summary>
/// Brings the changes of theirs into a copy of ours (spec 40 FR-ENH-006, FR-ENH-011, T40.04.03). The copy starts with every change of ours, so only those of theirs have to be carried over, and each of them
/// ends in the merged deck or in the conflicts.
/// </summary>
/// <remarks>
/// <b>How nothing is lost.</b> <see cref="SavedDeck"/> tells for each page and shape whether a side changed it, whatever the change is. What only theirs changed is copied whole. What both sides changed is
/// decided property by property; <see cref="Trial"/> does the same with the base in the place of ours first, and what then differs from theirs has a change that no property covers, which is a conflict. After
/// the merge the result is saved, and what was taken is compared with theirs again (<see cref="Verify"/>).
/// </remarks>
internal sealed partial class MergeApplier
{
    private const string Suffix = " (theirs)";

    private static readonly RefResolver s_refs = RefResolver.Default;

    private readonly Presentation _merged;
    private readonly ConnectorUpdate _connectorUpdate;
    private readonly Presentation _theirsDeck;
    private readonly ChangeSet _ours;
    private readonly ChangeSet _theirs;
    private readonly SavedDeck _savedBase;
    private readonly SavedDeck _savedOurs;
    private readonly SavedDeck _savedTheirs;
    private readonly ConflictResolver _conflicts;
    private readonly IdRemapper _ids;
    private readonly ReferenceRemapper _references;
    private readonly ShapeImporter _importer;
    private readonly HashSet<Shape> _residues;
    private readonly HashSet<Shape> _bothChanged = new(ReferenceEqualityComparer.Instance);
    private readonly List<Check> _checks = [];
    private readonly Dictionary<Slide, Slide> _copies = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideMaster> _themeResidues;
    private readonly HashSet<SlideMaster> _bothThemes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideLayout, SlideLayout> _layouts = new(ReferenceEqualityComparer.Instance);

    internal MergeApplier(MergeInput input, Presentation merged, ChangeSet ours, SavedDeck savedOurs, ConflictResolver conflicts, MergeResidues residues)
    {
        _merged = merged;
        _theirsDeck = input.Theirs;
        _ours = ours;
        _theirs = input.TheirChanges;
        _savedBase = input.SavedBase;
        _savedOurs = savedOurs;
        _savedTheirs = input.SavedTheirs;
        _conflicts = conflicts;
        _residues = residues.Shapes;
        _themeResidues = residues.Themes;
        _ids = new IdRemapper(merged);
        _references = new ReferenceRemapper(merged);
        _importer = new ShapeImporter(input.Theirs, merged, MapTarget);
        BaseDeck = input.Base;

        // Each side has routed its connectors already; to route them again would undo what a side did by hand.
        _connectorUpdate = merged.ConnectorUpdate;
        merged.ConnectorUpdate = ConnectorUpdate.None;
    }

    /// <summary>Gets the refs of theirs that the merged deck has under another ref.</summary>
    internal IReadOnlyList<RemappedRef> Remapped => _ids.Remapped;

    /// <summary>Gets the shapes of the base that both sides changed.</summary>
    internal IReadOnlyCollection<Shape> BothChanged => _bothChanged;

    /// <summary>Gets the masters of the base whose theme both sides changed.</summary>
    internal IReadOnlyCollection<SlideMaster> BothThemes => _bothThemes;

    private Presentation BaseDeck { get; }

    /// <summary>Merges.</summary>
    internal void Run()
    {
        MergeMasters();
        MergeSlides();
        MergeDeck();
        Complete();
    }

    /// <summary>
    /// Applies the changes of theirs to the shapes that both sides changed, with the base in the place of ours, so that <see cref="Verify"/> finds the changes that no property covers.
    /// </summary>
    internal void Trial(IReadOnlyCollection<Shape> shapes, IReadOnlyCollection<SlideMaster> themes)
    {
        foreach (SlideMaster master in themes)
        {
            if (_ours.Find(master) is { } own && _theirs.Find(master) is { } theirs)
            {
                MergeTheme(PlaceOf(DiffElementKind.Theme, master, own, theirs), master, own, theirs);
                _checks.Add(new Check(null, null, null, "theme", own, theirs) { BasePage = master });
            }
        }

        foreach (IGrouping<SlideBase, Shape> page in shapes.GroupBy(static shape => (SlideBase)shape.Tree!.Parent!))
        {
            if (_ours.Find(page.Key) is not { } own || _theirs.Find(page.Key) is not { } theirs)
            {
                continue;
            }

            var pair = new PagePair(this, page.Key, own, theirs);
            foreach (Shape shape in page)
            {
                if (pair.Ours.SideOf(shape) is { } to && pair.Theirs.SideOf(shape) is { } from)
                {
                    MergeProperties(pair, shape, to, from);
                    _checks.Add(new Check(shape, to, from, null, own, theirs));
                }
            }

            ConnectEnds(pair);
        }

        Complete();
    }

    private void Complete()
    {
        _importer.AddStyles();
        _importer.Complete();
        _merged.ConnectorUpdate = _connectorUpdate;
    }

    /// <summary>Compares what was taken with theirs once the merged deck is saved, and calls back for what differs.</summary>
    internal void Verify(SavedDeck saved, Action<Check> differs)
    {
        foreach (Check check in _checks)
        {
            SavedPage? now = saved.Find(check.Page);
            SavedPage? theirs = _savedTheirs.Find(check.TheirPage);
            bool isSame = check.Shape is { } shape
                ? shape.Tree is null || IsSame(shape, Text(now, shape), Text(theirs, check.TheirShape!))
                : string.Equals(now?.Properties.GetValueOrDefault(check.Property!), theirs?.Properties.GetValueOrDefault(check.Property!), StringComparison.Ordinal);
            if (!isSame)
            {
                differs(check);
            }
        }
    }

    // The ends of a connector name shapes by IDs, which can be others in the merged deck; ConnectEnds looks after them.
    private static bool IsSame(Shape shape, string? own, string? theirs)
    {
        return shape is Connector && own is not null && theirs is not null ? ConnectorEnds().Replace(own, string.Empty) == ConnectorEnds().Replace(theirs, string.Empty) : own == theirs;
    }

    [GeneratedRegex("<(?:[a-z]+:)?(?:stCxn|endCxn)\\b[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectorEnds();

    /// <summary>Reports a change of theirs that did not come through whole.</summary>
    internal void Refuse(Check check)
    {
        if (check.Shape is { } shape)
        {
            _conflicts.Refuse(
                PlaceOf(DiffElementKind.Shape, check.BaseShape, shape, check.TheirShape), MergeConflict.Content, Describe(check.BaseShape), Describe(shape), Describe(check.TheirShape));
        }
        else
        {
            SlideBase? page = check.BasePage;
            _conflicts.Refuse(
                PlaceOf(KindOf(check.Page), page, check.Page, check.TheirPage),
                check.Property!,
                Shorten(_savedBase.Find(page)?.Properties.GetValueOrDefault(check.Property!)),
                Shorten(_savedOurs.Find(check.Page)?.Properties.GetValueOrDefault(check.Property!)),
                Shorten(_savedTheirs.Find(check.TheirPage)?.Properties.GetValueOrDefault(check.Property!)));
        }
    }

    private static string? Text(SavedPage? page, Shape? shape)
    {
        return shape is null ? null : page?.Shapes.GetValueOrDefault(shape.Id);
    }

    private static MergePlace PlaceOf(DiffElementKind kind, object? ancestor, object? ours, object? theirs)
    {
        return new MergePlace(kind, RefOf(ancestor), RefOf(ours), RefOf(theirs));
    }

    private static ElementRef? RefOf(object? node)
    {
        return node switch
        {
            null => null,
            NotesSlide { Slide: { } slide } => ElementRef.Of(slide),
            _ => ElementRef.TryOf(node, out ElementRef? reference) ? reference : null,
        };
    }

    private static DiffElementKind KindOf(SlideBase page)
    {
        return page switch
        {
            SlideMaster => DiffElementKind.Master,
            SlideLayout => DiffElementKind.Layout,
            NotesSlide => DiffElementKind.Notes,
            _ => DiffElementKind.Slide,
        };
    }

    private static JsonElement Describe(object? node)
    {
        return node is null || !ElementRef.TryOf(node, out ElementRef? reference)
            ? ChangeSink.Quote(null)
            : JsonElement.Parse(DeckViewContributors.Default.Describe(node, reference, DetailLevel.Full, s_refs).ToString());
    }

    // Content without a model is shown as its markup, of which the start says what it is.
    private static JsonElement Shorten(string? markup)
    {
        const int Most = 1000;
        return ChangeSink.Quote(markup is { Length: > Most } ? string.Concat(markup.AsSpan(0, Most), "...") : markup);
    }

    private ModelNode? MapTarget(ModelNode target)
    {
        return target switch
        {
            CustomShow show => _merged.CustomShows.FirstOrDefault(own => own.Id == show.Id && own.Name == show.Name),
            _ => _references.Map(target),
        };
    }

    // What only theirs changed, by the deck that is saved afterwards.
    private void MergeMasters()
    {
        foreach (SlideMaster master in BaseDeck.Masters.ToArray())
        {
            SlideMaster? own = _ours.Find(master);
            SlideMaster? theirs = _theirs.Find(master);
            if (own is not null && theirs is not null)
            {
                MergePage(master, own, theirs);
                MergeLayouts(master, own, theirs);
            }
            else if (own is not null)
            {
                RemovePage(master, own, () => own.Layouts.All(static layout => !layout.HomePresentation.Slides.Any(slide => slide.Layout == layout)) && _merged.Masters.Count > 1, () => _merged.Masters.Remove(own));
            }
            else if (theirs is not null && !SavedPage.AreEqual(_savedBase.Find(master), _savedTheirs.Find(theirs))
                && _conflicts.AddDeletion(PlaceOf(DiffElementKind.Master, master, null, theirs), ChangeSink.Quote(master.Name), ChangeSink.Quote(theirs.Name)) == MergeResolution.Theirs)
            {
                AddMaster(theirs);
            }
        }

        foreach (SlideMaster added in _theirsDeck.Masters.Where(master => !_theirs.IsPaired(master)).ToArray())
        {
            AddMaster(added);
        }
    }

    private void AddMaster(SlideMaster source)
    {
        SlideMaster copy = _merged.Importer.ImportMaster(source, _merged.Masters.Count);
        _ids.Record(ElementRef.Of(source), ElementRef.Of(copy));
        for (int i = 0; i < source.Layouts.Count; i++)
        {
            _layouts[source.Layouts[i]] = copy.Layouts[i];
            _ids.Record(ElementRef.Of(source.Layouts[i]), ElementRef.Of(copy.Layouts[i]));
        }
    }

    private void MergeLayouts(SlideMaster ancestor, SlideMaster own, SlideMaster theirs)
    {
        foreach (SlideLayout layout in ancestor.Layouts.ToArray())
        {
            SlideLayout? mine = _ours.Find(layout);
            SlideLayout? other = _theirs.Find(layout);
            if (mine is not null && other is not null)
            {
                _layouts[other] = mine;
                MergePage(layout, mine, other);
            }
            else if (mine is not null)
            {
                RemovePage(layout, mine, () => !_merged.Slides.Any(slide => slide.Layout == mine) && !_theirsDeck.Slides.Any(slide => slide.Layout is { } used && _layouts.GetValueOrDefault(used) == mine), () => own.Layouts.Remove(mine));
            }
            else if (other is not null && (_theirsDeck.Slides.Any(slide => slide.Layout == other) || !SavedPage.AreEqual(_savedBase.Find(layout), _savedTheirs.Find(other))))
            {
                // A slide of theirs needs it, or it was edited.
                if (_conflicts.AddDeletion(PlaceOf(DiffElementKind.Layout, layout, null, other), ChangeSink.Quote(layout.Name), ChangeSink.Quote(other.Name)) == MergeResolution.Theirs)
                {
                    AddLayout(own, other);
                }
            }
        }

        foreach (SlideLayout added in theirs.Layouts.Where(layout => !_theirs.IsPaired(layout)).ToArray())
        {
            AddLayout(own, added);
        }
    }

    private void AddLayout(SlideMaster master, SlideLayout source)
    {
        SlideLayout copy = _merged.Importer.ImportLayout(source, master, master.Layouts.Count);
        _layouts[source] = copy;
        _ids.Record(ElementRef.Of(source), ElementRef.Of(copy));
    }

    // Theirs removed a master or layout.
    private void RemovePage(SlideBase ancestor, SlideBase own, Func<bool> isUnused, Action remove)
    {
        bool isEdited = !SavedPage.AreEqual(_savedBase.Find(ancestor), _savedOurs.Find(own));
        if (!isEdited && isUnused())
        {
            remove();
            return;
        }

        if (!isEdited)
        {
            // Ours still uses it, so it stays.
            _conflicts.Refuse(PlaceOf(KindOf(own), ancestor, own, null), MergeConflict.Existence, ChangeSink.Quote(ancestor.Name), ChangeSink.Quote(own.Name), ChangeSink.Quote(null));
        }
        else if (_conflicts.AddDeletion(PlaceOf(KindOf(own), ancestor, own, null), ChangeSink.Quote(ancestor.Name), ChangeSink.Quote(own.Name)) == MergeResolution.Theirs && isUnused())
        {
            remove();
        }
    }

    private void MergeSlides()
    {
        Slide[] theirSlides = [.. _theirsDeck.Slides];
        var added = new List<(Slide Source, Slide Copy)>();
        foreach (Slide slide in BaseDeck.Slides)
        {
            if (_ours.Find(slide) is { } own && _theirs.Find(slide) is { } theirs)
            {
                Know(theirs, own);
            }
        }

        // The slides that theirs added exist before their content is copied, because their links lead to each other.
        foreach (Slide slide in theirSlides.Where(slide => !_theirs.IsPaired(slide)))
        {
            added.Add((slide, CreateSlide(slide)));
        }

        foreach (Slide slide in BaseDeck.Slides.ToArray())
        {
            Slide? own = _ours.Find(slide);
            Slide? theirs = _theirs.Find(slide);
            if (own is null && theirs is not null && IsEdited(_savedBase, slide, _savedTheirs, theirs)
                && _conflicts.AddDeletion(PlaceOf(DiffElementKind.Slide, slide, null, theirs), Title(slide), Title(theirs)) == MergeResolution.Theirs)
            {
                added.Add((theirs, CreateSlide(theirs)));
            }
        }

        foreach ((Slide source, Slide copy) in added)
        {
            Fill(source, copy);
        }

        foreach (Slide slide in BaseDeck.Slides.ToArray())
        {
            if (_ours.Find(slide) is not { } own)
            {
                continue;
            }

            if (_theirs.Find(slide) is { } theirs)
            {
                MergeSlide(slide, own, theirs);
            }
            else if (!IsEdited(_savedBase, slide, _savedOurs, own)
                || _conflicts.AddDeletion(PlaceOf(DiffElementKind.Slide, slide, own, null), Title(slide), Title(own)) == MergeResolution.Theirs)
            {
                own.Remove();
            }
        }

        MoveSlides(theirSlides, added);
    }

    private void MergeSlide(Slide ancestor, Slide own, Slide theirs)
    {
        int before = _conflicts.Conflicts.Count;
        MergePage(ancestor, own, theirs);
        MergeNotes(ancestor, own, theirs);
        MergeComments(ancestor, own, theirs);

        // A copy of a shape shows the conflicts of that shape; those of the slide itself need a copy of the slide.
        if (_conflicts.Conflicts.Skip(before).Any(static conflict => conflict is { Resolution: MergeResolution.Both, ElementKind: DiffElementKind.Slide or DiffElementKind.Notes or DiffElementKind.Comment }))
        {
            Slide copy = CreateSlide(theirs, isCopy: true);
            Fill(theirs, copy);
            copy.Name = (theirs.Name ?? theirs.GetTitle() ?? "Slide") + Suffix;
            _merged.Slides.Move(copy, own.Index + 1);
        }
    }

    private static bool IsEdited(SavedDeck savedBase, Slide ancestor, SavedDeck savedSide, Slide side)
    {
        return !SavedPage.AreEqual(savedBase.Find(ancestor), savedSide.Find(side));
    }

    private static JsonElement Title(Slide slide)
    {
        return ChangeSink.Quote(slide.GetTitle() ?? slide.Name ?? ElementRef.Of(slide).ToString());
    }

    private void Know(Slide theirs, Slide own)
    {
        _copies[theirs] = own;
        _references.Add(theirs, own);
    }

    private Slide CreateSlide(Slide source, bool isCopy = false)
    {
        Slide copy = SlideCloner.CreateEmpty(_merged, source.Layout is { } layout ? _layouts.GetValueOrDefault(layout) ?? CounterpartOf(layout) : null);
        if (!isCopy)
        {
            _ids.Settle(source, copy);
            Know(source, copy);
        }

        _merged.Slides.AttachAt(_merged.Slides.Count, copy);
        if (!isCopy)
        {
            _ids.Record(ElementRef.Of(source), ElementRef.Of(copy));
        }

        return copy;
    }

    // The layout is gone from ours. Its content comes along as a new one, so that the slide looks as it did.
    private SlideLayout CounterpartOf(SlideLayout layout)
    {
        SlideMaster master = _merged.Masters.FirstOrDefault(own => layout.Master is { } theirs && own.Id == theirs.Id) ?? _merged.Masters[0];
        AddLayout(master, layout);
        return _layouts[layout];
    }

    private void Fill(Slide source, Slide copy)
    {
        SlideCloner.Fill(source, copy, CloneOptions.Default, _importer);
        _references.CopyComments(source, copy);
        ReferenceRemapper.ReportMacros(source, copy, _importer);
    }

    // A slide goes behind the one that it follows in theirs.
    private void MoveSlides(Slide[] theirSlides, List<(Slide Source, Slide Copy)> added)
    {
        var fresh = new HashSet<Slide>(added.Select(static pair => pair.Copy), ReferenceEqualityComparer.Instance);
        var baseOf = new Dictionary<Slide, Slide>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in BaseDeck.Slides)
        {
            if (_theirs.Find(slide) is { } theirs)
            {
                baseOf.Add(theirs, slide);
            }
        }

        Slide? previous = null;
        foreach (Slide slide in theirSlides)
        {
            if (!_copies.TryGetValue(slide, out Slide? own) || own.Index < 0)
            {
                continue;
            }

            Slide? ancestor = baseOf.GetValueOrDefault(slide);
            bool isMoved = fresh.Contains(own);
            if (!isMoved && ancestor is not null && _theirs.IsMoved(ancestor))
            {
                isMoved = !_ours.IsMoved(ancestor) || PreviousOf(own) == previous
                    || _conflicts.Add(PlaceOf(DiffElementKind.Slide, ancestor, own, slide), "index", ChangeSink.Quote(Number(ancestor.Number)), ChangeSink.Quote(Number(own.Number)), ChangeSink.Quote(Number(slide.Number)), canCopy: false) == MergeResolution.Theirs;
            }

            if (isMoved)
            {
                int target = previous is null ? 0 : previous.Index + (previous.Index < own.Index ? 1 : 0);
                if (target != own.Index)
                {
                    _merged.Slides.Move(own, target);
                }
            }

            previous = own;
        }

        Slide? PreviousOf(Slide slide)
        {
            return slide.Index > 0 ? _merged.Slides[slide.Index - 1] : null;
        }
    }

    private static string Number(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private void MergeNotes(Slide ancestor, Slide own, Slide theirs)
    {
        SavedPage? was = _savedBase.Find(ancestor.Notes);
        SavedPage? now = _savedOurs.Find(own.Notes);
        SavedPage? other = _savedTheirs.Find(theirs.Notes);
        if (SavedPage.AreEqual(was, other) || SavedPage.AreEqual(now, other))
        {
            return;
        }

        if (!SavedPage.AreEqual(was, now))
        {
            if (ancestor.Notes is { } old && own.Notes is { } mine && theirs.Notes is { } another)
            {
                MergePage(old, mine, another);
                return;
            }

            if (_conflicts.Add(
                PlaceOf(DiffElementKind.Notes, ancestor, own, theirs), "notes.text", ChangeSink.Quote(ancestor.Notes?.Text), ChangeSink.Quote(own.Notes?.Text), ChangeSink.Quote(theirs.Notes?.Text)) != MergeResolution.Theirs)
            {
                return;
            }
        }

        if (theirs.Notes is { } notes)
        {
            _ = _merged.EnsureNotesMaster();
            own.Notes = PageCloner.Clone(notes, _importer);
        }
        else
        {
            own.RemoveNotes();
        }
    }

    /// <summary>Something that was taken from theirs: a shape or a property of a page.</summary>
    internal sealed record Check(Shape? BaseShape, Shape? Shape, Shape? TheirShape, string? Property, SlideBase Page, SlideBase TheirPage)
    {
        /// <summary>Gets the page of the base.</summary>
        public SlideBase? BasePage { get; init; }
    }
}

/// <summary>What theirs changed beyond the properties that a merge knows, where ours changed something too.</summary>
/// <param name="Shapes">The shapes of the base.</param>
/// <param name="Themes">The masters of the base with their theme.</param>
internal sealed record MergeResidues(HashSet<Shape> Shapes, HashSet<SlideMaster> Themes)
{
    /// <summary>Creates an empty list.</summary>
    public static MergeResidues Create()
    {
        return new MergeResidues(new HashSet<Shape>(ReferenceEqualityComparer.Instance), new HashSet<SlideMaster>(ReferenceEqualityComparer.Instance));
    }
}

/// <summary>The decks of a merge.</summary>
/// <param name="Base">The deck that both sides started from.</param>
/// <param name="Theirs">The other side.</param>
/// <param name="TheirChanges">What theirs did to the base.</param>
/// <param name="SavedBase">The base as saved.</param>
/// <param name="SavedTheirs">Theirs as saved.</param>
internal sealed record MergeInput(Presentation Base, Presentation Theirs, ChangeSet TheirChanges, SavedDeck SavedBase, SavedDeck SavedTheirs);
