// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Html;

/// <summary>
/// What is known of a slide before the import writes on it. New slides of one layout are all the same then, so they share it: to look it up again for each slide takes longer than to fill it, because each
/// change of the presentation makes the effective values of all of it stale.
/// </summary>
internal sealed class PageLook
{
    /// <summary>Gets or sets the area of the content in points, or <see langword="null"/> when it is not known yet.</summary>
    internal (double Left, double Top, double Width, double Height)? Area { get; set; }

    /// <summary>Gets or sets the room for the text.</summary>
    internal TextRoom? Room { get; set; }

    /// <summary>Gets or sets what makes the paragraphs of the text.</summary>
    internal StyleMapper? Text { get; set; }

    /// <summary>Gets or sets what makes the paragraph of the title.</summary>
    internal StyleMapper? Title { get; set; }
}
