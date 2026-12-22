// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web;

/// <summary>Where in an export a hook is called (spec 30 section 3.3, FR-WEB-104). The presentation may be read and must not be changed.</summary>
public sealed class HtmlHookContext
{
    internal HtmlHookContext(Presentation presentation, Slide? slide, Shape? shape, ElementRef? reference, int slideIndex, int slideCount, SizeF size, SvgSizing sizing)
    {
        Presentation = presentation;
        Slide = slide;
        Shape = shape;
        Ref = reference;
        SlideIndex = slideIndex;
        PreviousSlideIndex = slideIndex > 0 ? slideIndex - 1 : -1;
        NextSlideIndex = slideIndex >= 0 && slideIndex < slideCount - 1 ? slideIndex + 1 : -1;
        SlideImageSize = size;
        SlideImageUnit = sizing.Unit;
        SlideImageUnitCode = sizing.UnitSuffix;
    }

    /// <summary>Gets the presentation.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the slide, or <see langword="null"/> on a page that has none or all of them.</summary>
    public Slide? Slide { get; }

    /// <summary>Gets the shape, or <see langword="null"/> outside the shape hooks.</summary>
    public Shape? Shape { get; }

    /// <summary>Gets the ref of the shape or the slide, or <see langword="null"/>.</summary>
    public ElementRef? Ref { get; }

    /// <summary>Gets the place of the slide among the exported slides, from 0, or -1 without a slide.</summary>
    public int SlideIndex { get; }

    /// <summary>Gets the place of the slide before it, or -1 at the first one.</summary>
    public int PreviousSlideIndex { get; }

    /// <summary>Gets the place of the slide after it, or -1 at the last one.</summary>
    public int NextSlideIndex { get; }

    /// <summary>Gets the size of the picture of a slide in <see cref="SlideImageUnit"/>.</summary>
    public SizeF SlideImageSize { get; }

    /// <summary>Gets the unit of <see cref="SlideImageSize"/>.</summary>
    public SvgUnit SlideImageUnit { get; }

    /// <summary>Gets the CSS name of the unit, for example <c>px</c> or <c>pt</c>.</summary>
    public string SlideImageUnitCode { get; }
}
