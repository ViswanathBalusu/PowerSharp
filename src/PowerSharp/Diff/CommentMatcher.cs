// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Diffing;

/// <summary>
/// Finds the comments that two versions of a slide both have (spec 40 FR-ENH-001). The ref number alone does not tell: a load numbers the comments of a deck in the order of its slides, so a comment that is
/// new on an earlier slide moves the numbers of all that follow.
/// </summary>
internal static class CommentMatcher
{
    /// <summary>Matches the comments of two slides.</summary>
    /// <param name="before">The comments of the older version.</param>
    /// <param name="after">The comments of the newer version.</param>
    /// <returns>The comments that both have, with those of <paramref name="before"/> as the keys.</returns>
    public static Dictionary<Comment, Comment> Match(IEnumerable<Comment> before, IEnumerable<Comment> after)
    {
        var pairs = new Dictionary<Comment, Comment>(ReferenceEqualityComparer.Instance);
        List<Comment> old = [.. before];
        List<Comment> young = [.. after];

        // IDs are counted, so new comments of two people may have the same one, and a copy may have to take another. An ID therefore only decides when who wrote it, when and what do not.
        Take(static (was, now) => IsSameOrigin(was, now) && was.Text == now.Text && was.ModernId == now.ModernId);
        Take(static (was, now) => IsSameOrigin(was, now) && was.Text == now.Text);
        Take(static (was, now) => was.ModernId is { } id && id == now.ModernId);
        Take(static (was, now) => IsSameOrigin(was, now) && was.RefNumber == now.RefNumber);
        Take(static (was, now) => IsSameOrigin(was, now));
        Take(static (was, now) => was.RefNumber == now.RefNumber && was.Text == now.Text);
        return pairs;

        void Take(Func<Comment, Comment, bool> isSame)
        {
            foreach (Comment was in old.ToArray())
            {
                if (young.Find(now => isSame(was, now)) is { } match)
                {
                    pairs.Add(was, match);
                    _ = old.Remove(was);
                    _ = young.Remove(match);
                }
            }
        }
    }

    private static bool IsSameOrigin(Comment was, Comment now)
    {
        return was.Author.Name == now.Author.Name && was.Created == now.Created;
    }
}
