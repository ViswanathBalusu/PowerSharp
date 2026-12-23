// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The ref scopes of the document model (spec 07 section 12.2, FR-DOM-401): <c>slide:</c>, <c>layout:</c>, <c>master:</c>, <c>notes:</c>, <c>notesMaster</c>, <c>handoutMaster</c> and
/// <c>section:</c>, in both directions. The step <c>comment:</c> is one of the <see cref="CoreStepResolvers"/>.
/// </summary>
internal static class DocumentModelRefResolver
{
    /// <summary>Finds the page or section that a scope names.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">A ref with one of the scopes of this class.</param>
    /// <param name="error">Why there is none, with the nearest ancestor that exists.</param>
    /// <returns>The node, or <see langword="null"/>.</returns>
    internal static ModelNode? Resolve(Presentation presentation, ElementRef reference, out RefError? error)
    {
        RefScope scope = reference.Scope;
        ModelNode? node = scope.Kind switch
        {
            RefScopeKind.Slide => presentation.FindById(scope.Id) as Slide,
            RefScopeKind.Layout => presentation.FindById(scope.Id) as SlideLayout,
            RefScopeKind.Master => presentation.FindById(scope.Id) as SlideMaster,
            RefScopeKind.Notes => presentation.Slides.FindById(scope.Id)?.Notes,
            RefScopeKind.NotesMaster => presentation.NotesMaster,
            RefScopeKind.HandoutMaster => presentation.HandoutMaster,
            _ => FindSection(presentation, scope.Id),
        };
        error = node is null ? Missing(presentation, reference) : null;
        return node;
    }

    /// <summary>Gets the scope of a page or a section that its presentation holds.</summary>
    /// <param name="node">The page or the section.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="problem">Why the node has none, without text of the document.</param>
    /// <returns><see langword="true"/> when the node has a scope.</returns>
    internal static bool TryGetScope(ModelNode node, out RefScope scope, [NotNullWhen(false)] out string? problem)
    {
        scope = default;
        if (node.Presentation is not { } presentation)
        {
            problem = "A " + node.GetType().Name + " that is not part of a presentation has no ref.";
            return false;
        }

        RefScope? found = node switch
        {
            Slide slide when ReferenceEquals(presentation.FindById(slide.Id), slide) => RefScope.Slide(slide.Id),
            SlideLayout layout when ReferenceEquals(presentation.FindById(layout.Id), layout) => RefScope.Layout(layout.Id),
            SlideMaster master when ReferenceEquals(presentation.FindById(master.Id), master) => RefScope.Master(master.Id),
            NotesSlide { Slide: { } owner } notes when ReferenceEquals(owner.Notes, notes) && ReferenceEquals(presentation.FindById(owner.Id), owner) => RefScope.Notes(owner.Id),
            NotesMaster notesMaster when ReferenceEquals(presentation.NotesMaster, notesMaster) => RefScope.NotesMaster,
            HandoutMaster handoutMaster when ReferenceEquals(presentation.HandoutMaster, handoutMaster) => RefScope.HandoutMaster,
            Section section when section.RefNumber > 0 && ReferenceEquals(FindSection(presentation, (uint)section.RefNumber), section) => RefScope.Section((uint)section.RefNumber),
            _ => null,
        };
        scope = found ?? default;
        problem = found is null ? "A " + node.GetType().Name + " that the presentation does not hold has no ref." : null;
        return problem is null;
    }

    private static Section? FindSection(Presentation presentation, uint number)
    {
        if (presentation.SectionsOrNull is { } sections)
        {
            foreach (Section section in sections)
            {
                if (section.RefNumber > 0 && (uint)section.RefNumber == number)
                {
                    return section;
                }
            }
        }

        return null;
    }

    private static RefError Missing(Presentation presentation, ElementRef reference)
    {
        RefScope scope = reference.Scope;
        string id = scope.Id.ToString(CultureInfo.InvariantCulture);
        switch (scope.Kind)
        {
            case RefScopeKind.NotesMaster:
                return RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no notes master.");
            case RefScopeKind.HandoutMaster:
                return RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no handout master.");
            case RefScopeKind.Section:
                return RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no section with number " + id + ".");
            case RefScopeKind.Notes when presentation.Slides.FindById(scope.Id) is not null:
                return RefError.ForScope(reference, RefErrorReason.NotFound, "The slide has no notes.", new ElementRef(RefScope.Slide(scope.Id)));
            case RefScopeKind.Notes:
                return RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no slide with ID " + id + ".");
            default:
                string? actual = presentation.FindById(scope.Id) switch
                {
                    Slide => "slide",
                    SlideLayout => "layout",
                    SlideMaster => "master",
                    _ => null,
                };
                return RefError.ForScope(
                    reference,
                    RefErrorReason.NotFound,
                    actual is null
                        ? "The deck has no " + RefGrammar.NameOf(scope.Kind) + " with ID " + id + "."
                        : "ID " + id + " is a " + actual + "; address it as '" + actual + ":" + id + "'.");
        }
    }
}
