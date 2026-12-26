// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>The structural rules of the document model, <c>PSL0701</c> to <c>PSL0712</c> (spec 07 section 12.4, FR-DOM-405).</summary>
internal static class DocumentRules
{
    private const int MaxListed = 20;

    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new UnusedLayoutsRule(),
        new UnusedMastersRule(),
        new EmptySectionRule(),
        new DeckTitleRule(),
        new UnresolvedCommentsRule(),
        new BrokenInternalLinkRule(),
        new MissingSectionsRule(),
        new InconsistentFootersRule(),
        new DuplicateLayoutNamesRule(),
        new UnsafeHyperlinkRule(),
        new PersonalDataRule(),
        new HiddenSlidesRule(),
    ]);

    // The first refs of a list, for a message and a value; a long list ends with "...".
    internal static string Listed(IEnumerable<ModelNode> nodes)
    {
        var refs = new List<string>(MaxListed + 1);
        foreach (ModelNode node in nodes)
        {
            if (refs.Count == MaxListed)
            {
                refs.Add("...");
                break;
            }

            if (ElementRef.TryOf(node, out ElementRef? reference))
            {
                refs.Add(reference.ToString());
            }
        }

        return string.Join(", ", refs);
    }
}
