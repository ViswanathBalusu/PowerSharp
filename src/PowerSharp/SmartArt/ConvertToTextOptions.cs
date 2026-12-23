// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>How a diagram becomes bulleted text (spec 18 section 6.14).</summary>
/// <param name="IncludeHiddenNodes">Whether nodes that the layout does not show are written too.</param>
/// <param name="Bullets">Whether the paragraphs have bullets.</param>
public sealed record ConvertToTextOptions(bool IncludeHiddenNodes = false, bool Bullets = true);
