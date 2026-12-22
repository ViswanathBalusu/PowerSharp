// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;

namespace PowerSharp.Pictures;

// Editing the link of a picture (spec 14 FR-IMG-072, FR-IMG-075, T14.10.04).
public partial class PictureFrame
{
    /// <summary>
    /// Sets or clears the link of the picture (<c>a:blip@r:link</c>). The embedded image, the crop, the effects and everything else of the fill stay as they are. The link is kept
    /// as it is given: a relative target stays relative, and nothing is opened or fetched; only a resource resolver gives a link a meaning.
    /// </summary>
    /// <param name="link">The target, relative or absolute (for example <c>file:</c> or <c>https:</c>), or <see langword="null"/> to remove the link.</param>
    /// <exception cref="ArgumentException"><paramref name="link"/> is empty.</exception>
    public void SetLink(Uri? link)
    {
        if (link is { OriginalString.Length: 0 })
        {
            throw new ArgumentException("The link of a picture must not be empty; pass null to remove the link.", nameof(link));
        }

        PictureFill fill = _fill;
        if (string.Equals(fill.Blip.Link?.OriginalString, link?.OriginalString, StringComparison.Ordinal))
        {
            return;
        }

        PictureFill linked = fill with { Blip = fill.Blip with { Link = link } };
        using var batch = ChangeBatch.Begin(this);
        if (linked.Equals(fill))
        {
            // Uri equality ignores what differs only in spelling (the case of a host, a fragment), so the old link goes first and the new text is stored as it is given.
            Fill = fill with { Blip = fill.Blip with { Link = null } };
        }

        Fill = linked;
    }
}
