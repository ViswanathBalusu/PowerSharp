// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The refs that restrict a call to subtrees of a presentation: the <c>Scope</c> of the describe options (FR-AIX-111) and of the lint
/// options (FR-AIX-161).
/// </summary>
/// <remarks>
/// A ref covers itself and everything below it: <c>deck</c> covers everything, a slide covers its notes, a section covers its slides and
/// their notes. Text ranges are ignored. The slides of the sections are read when the set is created.
/// </remarks>
internal sealed class RefScopeSet
{
    // The scopes that are named as a whole, such as the slides of a batch: there can be thousands, and every element is looked up.
    private readonly HashSet<RefScope> _whole = [];

    // The elements inside a scope.
    private readonly List<ElementRef> _elements = [];

    // The IDs of the slides of the sections that the set names; null when it names none.
    private readonly HashSet<uint>? _sectionSlides;

    private readonly bool _isDeck;

    /// <summary>Creates a set.</summary>
    /// <param name="presentation">The presentation the refs address.</param>
    /// <param name="targets">The refs, none of them <see langword="null"/>.</param>
    internal RefScopeSet(Presentation presentation, IReadOnlyList<ElementRef> targets)
    {
        foreach (ElementRef target in targets)
        {
            if (target.Steps.Count > 0)
            {
                _elements.Add(target.WithRange(null));
                continue;
            }

            _ = _whole.Add(target.Scope);
            _isDeck |= target.Scope.Kind == RefScopeKind.Deck;
            if (target.Scope.Kind == RefScopeKind.Section)
            {
                _sectionSlides ??= [];
                AddSectionSlides(presentation, target.Scope.Id, _sectionSlides);
            }
        }
    }

    /// <summary>Tells whether a ref of the set covers an element.</summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <returns><see langword="true"/> when a ref of the set addresses the element or an ancestor of it.</returns>
    internal bool Contains(ElementRef reference)
    {
        if (IsInWholeScope(reference.Scope))
        {
            return true;
        }

        foreach (ElementRef target in _elements)
        {
            if (IsWithin(reference, target))
            {
                return true;
            }
        }

        return InScopedSection(reference);
    }

    /// <summary>Tells whether an element is covered by a ref of the set or lies on the path to one.</summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <returns><see langword="true"/> when a ref of the set addresses the element, an ancestor of it or something below it.</returns>
    internal bool Touches(ElementRef reference)
    {
        if (IsInWholeScope(reference.Scope) || (reference.Steps.Count == 0 && HoldsWholeScope(reference.Scope)))
        {
            return true;
        }

        foreach (ElementRef target in _elements)
        {
            if (IsWithin(reference, target) || IsWithin(target, reference))
            {
                return true;
            }
        }

        return InScopedSection(reference);
    }

    // Whether a scope that is named as a whole covers all of another one: the deck covers everything, and a slide its notes.
    private bool IsInWholeScope(RefScope scope)
    {
        return _isDeck || _whole.Contains(scope) || (scope.Kind == RefScopeKind.Notes && _whole.Contains(RefScope.Slide(scope.Id)));
    }

    private bool HoldsWholeScope(RefScope scope)
    {
        return scope.Kind switch
        {
            RefScopeKind.Deck => _whole.Count > 0,
            RefScopeKind.Slide => _whole.Contains(RefScope.Notes(scope.Id)),
            _ => false,
        };
    }

    // Whether outer addresses inner or one of its ancestors: the deck holds everything, a slide holds its notes, and otherwise the
    // scopes are equal and the steps of outer are a prefix of those of inner.
    private static bool IsWithin(ElementRef inner, ElementRef outer)
    {
        IReadOnlyList<RefStep> outerSteps = outer.Steps;
        if (outer.Scope.Kind == RefScopeKind.Deck && outerSteps.Count == 0)
        {
            return true;
        }

        if (outer.Scope.Kind == RefScopeKind.Slide && outerSteps.Count == 0
            && inner.Scope.Kind == RefScopeKind.Notes && inner.Scope.Id == outer.Scope.Id)
        {
            return true;
        }

        IReadOnlyList<RefStep> innerSteps = inner.Steps;
        if (inner.Scope != outer.Scope || outerSteps.Count > innerSteps.Count)
        {
            return false;
        }

        for (int i = 0; i < outerSteps.Count; i++)
        {
            if (outerSteps[i] != innerSteps[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void AddSectionSlides(Presentation presentation, uint refNumber, HashSet<uint> slides)
    {
        if (presentation.SectionsOrNull is not { } sections)
        {
            return;
        }

        foreach (Section section in sections)
        {
            if ((uint)section.RefNumber == refNumber)
            {
                foreach (Slide slide in section.Slides)
                {
                    _ = slides.Add(slide.Id);
                }
            }
        }
    }

    // Whether the element is a slide of a section that the set names, or lies inside such a slide or its notes.
    private bool InScopedSection(ElementRef reference)
    {
        return _sectionSlides is not null
            && reference.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes
            && _sectionSlides.Contains(reference.Scope.Id);
    }
}
