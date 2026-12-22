// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// The agent text of an equation (chapter 19 section 3.4, FR-MTH-011): canonical LaTeX between <c>$</c> for inline math and between
/// <c>$$</c> for display math. An equation whose LaTeX is empty (an empty equation, or one that holds only content the model does not
/// know) stays one U+FFFC, so that it is still an item of the text.
/// </summary>
internal static class MathAgentText
{
    // Outside the items, so that a kept text is not part of the state of the model.
    private static readonly ConditionalWeakTable<MathItem, Cached> s_cache = new();

    /// <summary>Gets the agent text of content.</summary>
    public static string Format(MathContent content)
    {
        string latex = LatexWriter.Write(content);
        if (latex.Length == 0)
        {
            return TextValidation.ObjectReplacement.ToString();
        }

        return content is MathParagraph ? "$$" + latex + "$$" : "$" + latex + "$";
    }

    /// <summary>
    /// Gets the agent text of an item. In a presentation it is kept until the presentation changes; a detached item is written each time.
    /// </summary>
    public static string Of(MathItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var stamp = PresentationVersion.Find(item);
        if (stamp is null || stamp.InBatch)
        {
            return Format(item.Content);
        }

        long version = stamp.Current;
        if (s_cache.TryGetValue(item, out Cached? cached) && ReferenceEquals(cached.Stamp, stamp) && cached.Version == version)
        {
            return cached.Text;
        }

        string text = Format(item.Content);
        s_cache.AddOrUpdate(item, new Cached(stamp, version, text));
        return text;
    }

    /// <summary>A kept agent text and the state of the presentation it belongs to.</summary>
    private sealed record Cached(PresentationVersion Stamp, long Version, string Text);
}
