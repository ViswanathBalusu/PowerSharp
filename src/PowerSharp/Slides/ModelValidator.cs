// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Checks the invariants INV-DOM-1 to INV-DOM-8 of the document model (spec 07 section 3.2, FR-DOM-008). The editing methods keep them, so a finding means a file whose repair was turned
/// off, a presentation without a master, or a defect. One pass over the pages; it changes nothing.
/// </summary>
internal sealed class ModelValidator
{
    private readonly Presentation _presentation;
    private readonly OutlineViewProperties? _outline;
    private readonly List<ModelFinding> _findings = [];
    private readonly HashSet<Slide> _slides;

    private ModelValidator(Presentation presentation, OutlineViewProperties? outline)
    {
        _presentation = presentation;
        _outline = outline;
        _slides = new HashSet<Slide>(presentation.Slides, ReferenceEqualityComparer.Instance);
    }

    /// <summary>Checks a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="outline">Its outline view properties, or <see langword="null"/> when it has none.</param>
    /// <returns>The findings in the order of the invariants; empty for a consistent model.</returns>
    internal static IReadOnlyList<ModelFinding> Validate(Presentation presentation, OutlineViewProperties? outline)
    {
        var validator = new ModelValidator(presentation, outline);
        validator.CheckPages();
        validator.CheckIds();
        validator.CheckMasters();
        validator.CheckNotes();
        validator.CheckSections();
        validator.CheckComments();
        validator.CheckSlideReferences();
        validator.CheckCustomData();
        return validator._findings.AsReadOnly();
    }

    private void CheckPages()
    {
        const string Invariant = "INV-DOM-1";
        foreach (Slide slide in _presentation.Slides)
        {
            if (!ReferenceEquals(slide.HomePresentation, _presentation))
            {
                Add(Invariant, slide.DiagnosticName + " belongs to another presentation.", "Remove the slide and copy it from its presentation.", slide);
            }

            if (slide.Layout is not { } layout)
            {
                Add(Invariant, slide.DiagnosticName + " has no layout.", "Replace the slide with one that Slides.Add makes from a layout.", slide);
            }
            else if (layout.Master is not { } master || !ReferenceEquals(master.Presentation, _presentation))
            {
                Add(Invariant, slide.DiagnosticName + " is based on a layout that no master of the presentation has.", "Base the slide on a layout of the presentation.", slide);
            }
        }

        foreach (SlideLayout layout in _presentation.Layouts)
        {
            if (!ReferenceEquals(layout.HomePresentation, _presentation))
            {
                Add(Invariant, layout.DiagnosticName + " belongs to another presentation.", "Remove the layout and copy it from its presentation.", layout);
            }
        }
    }

    private void CheckIds()
    {
        var used = new HashSet<uint>();
        foreach (Slide slide in _presentation.Slides)
        {
            Check(slide, slide.Id is >= IdAllocator.MinSlideId and <= IdAllocator.MaxSignedId, "256 to 2147483647");
        }

        foreach (SlideMaster master in _presentation.Masters)
        {
            Check(master, master.PageId >= IdAllocator.MinMasterLayoutId, "2147483648 to 4294967295");
            foreach (SlideLayout layout in master.Layouts)
            {
                Check(layout, layout.Id >= IdAllocator.MinMasterLayoutId, "2147483648 to 4294967295");
            }
        }

        void Check(SlideBase page, bool inRange, string range)
        {
            string id = page.PageId.ToString(CultureInfo.InvariantCulture);
            if (!inRange)
            {
                Add("INV-DOM-2", page.DiagnosticName + " has the ID " + id + ", which is not in the range " + range + ".", "Give the page a new ID: save the presentation and load it again with repair.", page);
            }

            if (!used.Add(page.PageId))
            {
                Add("INV-DOM-2", page.DiagnosticName + " has the ID " + id + ", which another page has too.", "Give the page a new ID: save the presentation and load it again with repair.", page);
            }
        }
    }

    private void CheckMasters()
    {
        if (_presentation.Masters.Count == 0)
        {
            Add("INV-DOM-3", "The presentation has no slide master.", "Add a slide master with a layout before saving.", null);
        }

        foreach (SlideMaster master in _presentation.Masters)
        {
            if (master.Layouts.Count == 0)
            {
                Add("INV-DOM-3", master.DiagnosticName + " has no layout.", "Add a layout to the master, or remove the master.", master);
            }
        }
    }

    private void CheckNotes()
    {
        if (_presentation.NotesMaster is not null)
        {
            return;
        }

        foreach (Slide slide in _presentation.Slides)
        {
            if (slide.Notes is not null)
            {
                Add("INV-DOM-4", slide.DiagnosticName + " has notes, but the presentation has no notes master.", "Add a notes master, or remove the notes.", slide);
            }
        }
    }

    private void CheckSections()
    {
        if (_presentation.SectionsOrNull is { } sections && !sections.Index.IsConsistent(_slides.Count))
        {
            Add("INV-DOM-5", "The sections do not cover every slide exactly once in slide order.", "Remove the sections with Sections.Clear and add them again.", null);
        }
    }

    private void CheckComments()
    {
        const string Invariant = "INV-DOM-6";
        foreach (Slide slide in _presentation.Slides)
        {
            if (slide.CommentsOrNull is not { } comments)
            {
                continue;
            }

            foreach (Comment comment in comments)
            {
                CheckAuthor(comment);
                foreach (Comment reply in comment.Replies)
                {
                    CheckAuthor(reply);
                    if (reply.Replies.Count > 0)
                    {
                        Add(Invariant, reply.DiagnosticName + " is a reply and has replies of its own.", "Add the replies to the top-level comment of the thread.", reply);
                    }
                }
            }
        }

        void CheckAuthor(Comment comment)
        {
            if (!_presentation.CommentAuthors.Contains(comment.Author))
            {
                Add(Invariant, comment.DiagnosticName + " has an author that is not one of the comment authors.", "Remove the comment and add it again with an author of CommentAuthors.", comment);
            }
        }
    }

    private void CheckSlideReferences()
    {
        const string Invariant = "INV-DOM-7";
        foreach (HyperlinkUse use in _presentation.Hyperlinks)
        {
            if ((use.Value.TargetSlide is { } target && !_slides.Contains(target))
                || (use.Value.CustomShowTarget is { } show && !ReferenceEquals(show.Presentation, _presentation)))
            {
                Add(Invariant, "A link of " + use.Container.DiagnosticName + " jumps to a slide or custom show that is not in the presentation.", "Set the link to a slide of the presentation, or remove it.", use.Container);
            }
        }

        foreach (CustomShow show in _presentation.CustomShows)
        {
            if (show.Slides.Any(slide => !_slides.Contains(slide)))
            {
                Add(Invariant, "The " + show.DiagnosticName + " lists a slide that is not in the presentation.", "Set the slides of the custom show again with SetSlides.", null);
            }
        }

        if (_outline?.Entries.Any(entry => !_slides.Contains(entry.Slide)) == true)
        {
            Add(Invariant, "The outline view has an entry for a slide that is not in the presentation.", "Remove the entry from ViewProperties.Outline.", null);
        }
    }

    private void CheckCustomData()
    {
        var itemIds = new HashSet<Guid>();
        foreach (CustomXmlPart part in _presentation.CustomXmlParts)
        {
            if (!itemIds.Add(part.ItemId))
            {
                Add("INV-DOM-8", "Two custom XML parts have the item ID " + part.ItemId.ToString("B").ToUpperInvariant() + ".", "Remove one of the parts and add it again without an item ID.", null);
            }
        }

        CheckTags(_presentation.ExistingCustomData, null);
        foreach (SlideBase page in Pages())
        {
            CheckTags(page.ExistingCustomData, page);
            foreach (Shape shape in page.Shapes.Descendants())
            {
                CheckTags(shape.ExistingCustomData, page);
            }
        }

        void CheckTags(CustomData? data, SlideBase? page)
        {
            if (data is null || data.Tags.Count < 2)
            {
                return;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Tag tag in data.Tags)
            {
                if (!names.Add(tag.Name))
                {
                    Add("INV-DOM-8", "Two tags of " + (page?.DiagnosticName ?? "the presentation") + " have the name '" + tag.Name + "'.", "Remove one of the tags.", page);
                }
            }
        }
    }

    private IEnumerable<SlideBase> Pages()
    {
        foreach (Slide slide in _presentation.Slides)
        {
            yield return slide;
            if (slide.Notes is { } notes)
            {
                yield return notes;
            }
        }

        foreach (SlideMaster master in _presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }

        if (_presentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }

        if (_presentation.HandoutMaster is { } handoutMaster)
        {
            yield return handoutMaster;
        }
    }

    private void Add(string invariant, string message, string fix, ModelNode? node)
    {
        ElementRef? reference = null;
        for (ModelNode? candidate = node; candidate is not null && !ElementRef.TryOf(candidate, out reference); candidate = candidate.Parent)
        {
        }

        _findings.Add(new ModelFinding(invariant, message, fix, [reference ?? ElementRef.Deck]));
    }
}

/// <content>The check of the invariants.</content>
public sealed partial class Presentation
{
    /// <summary>
    /// Checks the invariants of the document model, INV-DOM-1 to INV-DOM-8, for example before saving: layouts, IDs, masters, notes, sections, comments, references to slides, and custom
    /// data (FR-DOM-008). It changes nothing.
    /// </summary>
    /// <returns>What is broken, each with refs and a suggested fix; empty when the model is consistent. A presentation without a slide master has a finding.</returns>
    public IReadOnlyList<ModelFinding> ValidateModel()
    {
        return ModelValidator.Validate(this, Volatile.Read(ref _viewProperties)?.Outline);
    }
}
