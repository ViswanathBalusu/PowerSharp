// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering;

/// <summary>
/// The content preview of an embedded presentation: its first slide, rendered (FR-MED-097). The embedded file is only read and drawn; nothing in it is
/// run or activated.
/// </summary>
public static class EmbeddedPresentationPreview
{
    /// <summary>Renders the first slide of a presentation file into a picture of the presentation that embeds it.</summary>
    /// <param name="host">The presentation that takes the picture.</param>
    /// <param name="embedded">The bytes of the file to embed.</param>
    /// <returns>The preview, for <see cref="PowerSharp.Shapes.ShapeCollection.AddOleObject(PowerSharp.Objects.OleEmbeddingRequest, Rect2D, PictureFill?)"/>.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The bytes are no presentation that can be read, or a limit is exceeded.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no slide.</exception>
    public static PictureFill Create(Presentation host, ReadOnlyMemory<byte> embedded)
    {
        ArgumentNullException.ThrowIfNull(host);
        using var source = Presentation.Load(embedded);
        if (source.Slides.Count == 0)
        {
            throw new InvalidOperationException("The embedded presentation has no slide to preview.");
        }

        var size = new Size2D(source.SlideSize.Width, source.SlideSize.Height);
        ReadOnlyMemory<byte> png = ZoomImageRenderer.Render(source.Slides[0], size, showBackground: true);
        return new PictureFill(new Blip(host.Images.Add(png).Reference), null, new StretchMode(null));
    }
}
