// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>
/// Selects where <see cref="TextBody.InsertParagraph(int, string?, FormatSource)"/> takes the formatting of a new paragraph from
/// (spec 11 FR-TXT-240).
/// </summary>
public enum FormatSource
{
    /// <summary>
    /// Copy the paragraph properties and end-of-paragraph run properties of the previous paragraph, or of the next one when
    /// the paragraph is inserted at index 0. This is what pressing Enter does in PowerPoint.
    /// </summary>
    Neighbor,

    /// <summary>Copy nothing: the new paragraph declares no properties and inherits everything.</summary>
    None,
}
