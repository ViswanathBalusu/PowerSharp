// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation;

namespace PowerSharp.RichText;

// What the text tells the animation of its shape (T20.12.06, FR-ANI-093). Paragraphs that come, go and move do it where they are attached, in TextRange.cs and TextBody.cs.
public sealed partial class TextBody
{
    /// <summary>Gives a paragraph that was empty its effect in a build by paragraph. PowerPoint does so when one writes into it.</summary>
    /// <param name="paragraph">The paragraph, which has its first items.</param>
    internal void OnParagraphFilled(Paragraph paragraph)
    {
        if (TextTargets.Find(this) is { } targets)
        {
            using var batch = ChangeBatch.Begin(this);
            int index = IndexOf(paragraph);
            targets.AddToBuilds(index, index + 1);
        }
    }

    /// <summary>Changes the level of a paragraph, and with it what it comes in with.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="change">Sets the level.</param>
    internal void ChangeLevel(Paragraph paragraph, Action change)
    {
        if (TextTargets.Find(this) is not { } targets)
        {
            change();
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        change();
        targets.ChangeLevel(IndexOf(paragraph));
    }
}
