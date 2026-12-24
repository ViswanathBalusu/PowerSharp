// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Inspection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Sanitization;

/// <summary>What the removers of one sanitize run share: the presentation, the selection, and what was removed and what could not be.</summary>
internal sealed class SanitizeContext(Presentation presentation, SanitizeOptions options, bool isDryRun, CancellationToken cancellationToken)
{
    private readonly HashSet<SanitizeCategory> _selected = [.. options.Categories];
    private readonly List<SanitizeRemoval> _removals = [];
    private readonly List<SanitizeRemainder> _remainders = [];

    /// <summary>Gets the presentation.</summary>
    public Presentation Presentation { get; } = presentation;

    /// <summary>Gets the options.</summary>
    public SanitizeOptions Options { get; } = options;

    /// <summary>Gets a value that tells whether the changes will be undone, so that nothing outside the journal may change.</summary>
    public bool IsDryRun { get; } = isDryRun;

    /// <summary>Gets the token.</summary>
    public CancellationToken CancellationToken { get; } = cancellationToken;

    /// <summary>Tells whether a category is selected.</summary>
    /// <param name="category">The category.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Selects(SanitizeCategory category)
    {
        CancellationToken.ThrowIfCancellationRequested();
        return _selected.Contains(category);
    }

    /// <summary>Runs the inspector for one category.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The findings.</returns>
    public IReadOnlyList<InspectionFinding> Inspect(InspectionCategory category)
    {
        return Presentation.Inspect(new InspectionOptions { Categories = [category] }).Findings;
    }

    /// <summary>Notes a removal; one without a ref and a part is noted for the deck.</summary>
    /// <param name="category">The category.</param>
    /// <param name="refs">The refs that the removed elements had.</param>
    /// <param name="partNames">The names of the removed parts.</param>
    /// <param name="bytes">The size that is known.</param>
    /// <param name="note">What the elements can no longer do, in English, without anything of the deck.</param>
    public void Removed(SanitizeCategory category, IReadOnlyCollection<ElementRef>? refs = null, IReadOnlyCollection<string>? partNames = null, long bytes = 0, string? note = null)
    {
        _removals.Add(new SanitizeRemoval(category, refs is { Count: > 0 } || partNames is { Count: > 0 } ? refs : [ElementRef.Deck], partNames, bytes) { Note = note });
    }

    /// <summary>Notes something of a selected category that stays.</summary>
    /// <param name="category">The category.</param>
    /// <param name="reason">Why it stays, in English, without anything of the deck.</param>
    /// <param name="refs">The refs.</param>
    /// <param name="partNames">The parts.</param>
    public void Stays(SanitizeCategory category, string reason, IReadOnlyCollection<ElementRef>? refs = null, IReadOnlyCollection<string>? partNames = null)
    {
        _remainders.Add(new SanitizeRemainder(category, reason, refs, partNames));
    }

    /// <summary>Removes preserved parts and what only they lead to.</summary>
    /// <param name="category">The category that selects them.</param>
    /// <param name="partNames">The names of the parts.</param>
    /// <param name="bytes">Their size, when it is known.</param>
    public void RemoveParts(SanitizeCategory category, IReadOnlyCollection<string> partNames, long bytes = 0)
    {
        if (partNames.Count > 0)
        {
            Presentation.RemovePreservedParts([.. partNames.Select(static name => PartName.Parse(name))]);
            Removed(category, partNames: partNames, bytes: bytes);
        }
    }

    /// <summary>Gives the page of a node and then the ref of the node itself, or of its page when it has none.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The ref; the deck when neither has one.</returns>
    public static ElementRef RefOf(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (ElementRef.TryOf(current, out ElementRef? reference))
            {
                return reference;
            }
        }

        return ElementRef.Deck;
    }

    /// <summary>Lists the slides, and then each master with its layouts.</summary>
    /// <returns>The pages.</returns>
    public IEnumerable<SlideBase> Pages()
    {
        return Presentation.Slides.Cast<SlideBase>().Concat(Presentation.Masters.SelectMany(static master => master.Layouts.Cast<SlideBase>().Prepend(master)));
    }

    /// <summary>Lists the pages of <see cref="Pages"/>, the notes pages, and the notes and handout masters.</summary>
    /// <returns>The pages.</returns>
    public SlideBase[] AllPages()
    {
        return [.. ImageUsageTracker.EnumeratePages(Presentation).Distinct()];
    }

    /// <summary>Removes a shape from the page or group that holds it.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when it was there; a shape that went with its group is not there any more.</returns>
    public static bool Remove(Shape shape)
    {
        return shape.Presentation is not null && shape.ParentCollection is { } shapes && shapes.Remove(shape);
    }

    /// <summary>Makes the result.</summary>
    /// <returns>The result.</returns>
    public SanitizeResult ToResult()
    {
        return new SanitizeResult(_removals, _remainders);
    }

    /// <summary>Lists the items that a reader kept because the model has nothing for them.</summary>
    /// <returns>The items.</returns>
    public IReadOnlyList<PreservedItem> PreservedItems()
    {
        return Presentation.PreservedContent.Items;
    }
}
