// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Text.Layout;

/// <summary>Where lines may break between two characters (chapter 12 section 6.9).</summary>
internal enum LineBreakBehavior
{
    /// <summary>
    /// The opportunities that PowerPoint uses. Outside East Asian text a line breaks after a space, a hyphen-minus, an en dash and an em
    /// dash and before a tab, not after characters such as <c>/</c>, <c>?</c> and <c>|</c>. Next to an East Asian character it breaks
    /// everywhere but at the characters that must not start or end a line.
    /// </summary>
    PowerPoint = 0,

    /// <summary>
    /// The opportunities of the Unicode line breaking algorithm (UAX #14) with the tailorings of the presentation. Text can then break at
    /// other places than in PowerPoint, for example inside a URL.
    /// </summary>
    Unicode = 1,
}

/// <summary>The options of text layout (chapter 12 section 3.4). The defaults lay text out like PowerPoint.</summary>
public sealed record TextLayoutOptions
{
    /// <summary>Gets the default options.</summary>
    public static TextLayoutOptions Default { get; } = new();

    /// <summary>Gets the constants and rules that place lines and characters: like PowerPoint, or by the fonts.</summary>
    public LayoutCompatibility Compatibility { get; init; } = LayoutCompatibility.PowerPoint;

    /// <summary>Gets a value indicating whether optional ligatures are off in all text.</summary>
    public bool DisableLigatures { get; init; }

    /// <summary>
    /// Gets a value indicating whether a word that is wider than its line is divided, as PowerPoint does. Without it such a word stays on one line and
    /// counts as <see cref="OverflowInfo.ExcessWidthPt"/>, from which the smallest width of the text without divided words follows.
    /// </summary>
    public bool BreakWords { get; init; } = true;

    /// <summary>
    /// Gets how the places are chosen where lines end. The default is <see cref="LineBreakingMode.Greedy"/>, as in PowerPoint;
    /// <see cref="LineBreakingMode.Optimal"/> gives lines of more even length that PowerPoint would break elsewhere (FR-LYT-196).
    /// </summary>
    [Experimental("PSEXP002")]
    public LineBreakingMode LineBreaking { get; init; }

    /// <summary>
    /// Gets where justified lines take the space from that fills them. The default is <see cref="JustificationQuality.Standard"/>, as in PowerPoint;
    /// with <see cref="JustificationQuality.High"/> the letters take a small part, so that the spaces between the words stay narrower (FR-LYT-204).
    /// </summary>
    [Experimental("PSEXP003")]
    public JustificationQuality Justification { get; init; }

    /// <summary>
    /// Gets a value indicating whether the autofit of text that changed since it was fitted (<see cref="LayoutAutofit.IsStale"/>) is computed for the
    /// layout; else the layout has the declared values. The presentation never changes.
    /// </summary>
    public bool RecomputeDirtyAutofit { get; init; } = true;

#pragma warning disable PSEXP002, PSEXP003 // The library reads its own experimental options.
    /// <summary>Gets a value indicating whether the lines of a paragraph are chosen together.</summary>
    internal bool IsOptimalLineBreaking => LineBreaking == LineBreakingMode.Optimal;

    /// <summary>Gets a value indicating whether the letters of justified lines take a part of the space.</summary>
    internal bool IsHighQualityJustification => Justification == JustificationQuality.High;
#pragma warning restore PSEXP002, PSEXP003
}
