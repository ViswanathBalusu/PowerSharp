// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>Selects what <see cref="TextBody.SetText(string, TextSetMode)"/> does with the formatting of the text it replaces (spec 11 section 6.6.1).</summary>
public enum TextSetMode
{
    /// <summary>
    /// Each new paragraph takes the paragraph properties, the end-of-paragraph run properties and the formatting of the first run of the
    /// paragraph it replaces; paragraphs beyond the old ones take those of the last old paragraph.
    /// </summary>
    KeepFormatting,

    /// <summary>The new paragraphs and runs declare nothing and inherit everything.</summary>
    ClearFormatting,
}
