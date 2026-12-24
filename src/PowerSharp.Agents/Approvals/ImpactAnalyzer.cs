// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <summary>What a batch would do to a deck, computed by the host from its dry run (spec 41 section 6.4).</summary>
/// <param name="DeletedSlides">The slides that would be gone.</param>
/// <param name="DeletedElements">How many elements would be gone, without those slides.</param>
/// <param name="ChangedSlides">The slides that were there before and would look different.</param>
/// <param name="IsBeyondSlides">Whether something would change that is not on a slide: a master, a layout, the theme, the slide size, the properties of the deck.</param>
internal sealed record ChangeImpact(IReadOnlyList<ElementRef> DeletedSlides, int DeletedElements, IReadOnlyList<ElementRef> ChangedSlides, bool IsBeyondSlides);

/// <summary>Computes the impact of a dry run. What it does not know counts as far-reaching.</summary>
internal static class ImpactAnalyzer
{
    internal static ChangeImpact Analyze(ApplyResult dryRun)
    {
        var created = new HashSet<ElementRef>();
        var changed = new List<ElementRef>();
        var deletedSlides = new List<ElementRef>();
        int deletedElements = 0;
        bool isBeyond = false;
        bool isNamed = false;
        foreach (OperationResult operation in dryRun.Operations)
        {
            created.UnionWith(operation.Created.Where(IsSlide));
            foreach (ElementRef item in operation.Deleted)
            {
                if (IsSlide(item))
                {
                    deletedSlides.Add(item);
                }
                else
                {
                    deletedElements++;
                }
            }

            foreach (ElementRef item in operation.Created.Concat(operation.Changed).Concat(operation.Deleted))
            {
                isNamed = true;
                if (item.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes)
                {
                    changed.Add(new ElementRef(RefScope.Slide(item.Scope.Id)));
                }
                else if (item.Scope.Kind != RefScopeKind.Section)
                {
                    isBeyond = true;
                }
            }
        }

        // A change that no operation names could be anything.
        isBeyond |= !isNamed && dryRun.VersionAfter != dryRun.VersionBefore;
        ElementRef[] present = [.. changed.Distinct().Where(slide => !created.Contains(slide) && !deletedSlides.Contains(slide))];
        return new ChangeImpact(deletedSlides, deletedElements, present, isBeyond);
    }

    private static bool IsSlide(ElementRef item)
    {
        return item.Scope.Kind == RefScopeKind.Slide && item.Steps.Count == 0 && item.Range is null;
    }
}
