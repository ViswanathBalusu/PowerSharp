// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

public sealed partial class SlideBackground
{
    /// <summary>Gives the page its own background with a fill (FR-FMT-076); the effects and the <c>shadeToTitle</c> flag of an own background stay. Layouts and masters are not changed.</summary>
    /// <param name="fill">The fill.</param>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public void SetFill(Fill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        Properties = Properties is { } properties ? properties with { Fill = fill } : new BackgroundProperties(fill);
    }

    /// <summary>Gives the page a picture background that covers it without distortion (FR-FMT-077).</summary>
    /// <param name="image">The image of the presentation.</param>
    /// <param name="focus">The point of the image to keep in view; the center when <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The image states no size.</exception>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public void SetPicture(PresentationImage image, FocalPoint? focus = null)
    {
        SetFill(PictureFill.Cover(image, PageSize, focus));
    }

    /// <summary>Gives the page a background style of the theme (<c>p:bgRef</c>, FR-FMT-077).</summary>
    /// <param name="index">The background fill style from 1; it is written as 1000 plus the index, which indexes 1001 and above are as they are.</param>
    /// <param name="color">The color the style takes for its placeholder color, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is below 1.</exception>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public void SetThemeStyle(int index, ColorSpec? color = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(index, 1);
        StyleReference = new BackgroundStyleReference(index < 1000 ? 1000 + index : index, color);
    }

    /// <summary>Removes the own background of the page, so that it shows that of its layout or master again (FR-FMT-076).</summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public void Clear()
    {
        using var batch = ChangeBatch.Begin(this);
        Properties = null;
        StyleReference = null;
        BlackWhiteMode = null;
    }

    private Size2D PageSize
    {
        get
        {
            var page = (SlideBase)Parent!;
            Presentation presentation = page.HomePresentation;
            return page is Slide or SlideLayout or SlideMaster
                ? new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height)
                : presentation.NotesSize;
        }
    }
}
