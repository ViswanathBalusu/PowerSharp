// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <content>The options of saving equations (spec 19 FR-MTH-213).</content>
public sealed partial record PptxSaveOptions
{
    /// <summary>
    /// Gets what is written for programs that do not read equations when the math of a shape is new or changed (spec 19 FR-MTH-213). The default is <see langword="null"/>:
    /// <see cref="MathFallbackPolicy.Picture"/> when <see cref="LayoutServices.MathSnapshot"/> is present, and <see cref="MathFallbackPolicy.LinearText"/> without it.
    /// </summary>
    public MathFallbackPolicy? MathFallback { get; init; }
}
