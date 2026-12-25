// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What a file had beyond the records of the fill, outline, effects and underline formatting of run properties, such as unknown tokens and extensions, which the writer gives back. The object is immutable; the run
/// properties hold it and drop the details of a member that is removed.
/// </summary>
/// <param name="Fill">What the fill record cannot hold, or <see langword="null"/>.</param>
/// <param name="Outline">What the line record of <c>a:ln</c> cannot hold, or <see langword="null"/>.</param>
/// <param name="Effects">What the effect records of <c>a:effectLst</c> cannot hold, or <see langword="null"/>.</param>
/// <param name="EffectGraph">The <c>a:effectDag</c> as read when it has branches that its tree does not show, or <see langword="null"/>.</param>
/// <param name="UnderlineLine">What the line record of <c>a:uLn</c> cannot hold, or <see langword="null"/>.</param>
/// <param name="UnderlineFill">What the fill record of <c>a:uFill</c> cannot hold, or <see langword="null"/>.</param>
internal sealed record RunFormattingDetails(
    FillReadDetails? Fill = null,
    LineReadDetails? Outline = null,
    EffectListReadDetails? Effects = null,
    EffectDagSource? EffectGraph = null,
    LineReadDetails? UnderlineLine = null,
    FillReadDetails? UnderlineFill = null);
