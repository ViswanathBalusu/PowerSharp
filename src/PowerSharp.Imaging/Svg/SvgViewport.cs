// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>The alignment of <c>preserveAspectRatio</c> (SVG 1.1 section 7.8).</summary>
internal enum SvgAlign : byte
{
    /// <summary><c>none</c>: the content is scaled to the viewport with different factors on the two axes.</summary>
    None,

    /// <summary><c>xMinYMin</c>.</summary>
    XMinYMin,

    /// <summary><c>xMidYMin</c>.</summary>
    XMidYMin,

    /// <summary><c>xMaxYMin</c>.</summary>
    XMaxYMin,

    /// <summary><c>xMinYMid</c>.</summary>
    XMinYMid,

    /// <summary><c>xMidYMid</c>, the default.</summary>
    XMidYMid,

    /// <summary><c>xMaxYMid</c>.</summary>
    XMaxYMid,

    /// <summary><c>xMinYMax</c>.</summary>
    XMinYMax,

    /// <summary><c>xMidYMax</c>.</summary>
    XMidYMax,

    /// <summary><c>xMaxYMax</c>.</summary>
    XMaxYMax,
}

/// <summary>How <c>preserveAspectRatio</c> fits the <c>viewBox</c> into the viewport.</summary>
internal enum SvgMeetOrSlice : byte
{
    /// <summary><c>meet</c>, the default: the whole <c>viewBox</c> is visible (the smaller scale factor).</summary>
    Meet,

    /// <summary><c>slice</c>: the viewport is covered (the larger scale factor) and the rest is cut off.</summary>
    Slice,
}

/// <summary>A <c>preserveAspectRatio</c> value (FR-IMG-505).</summary>
/// <param name="Align">The alignment.</param>
/// <param name="MeetOrSlice">Whether the <c>viewBox</c> is fitted inside the viewport or covers it.</param>
internal readonly record struct SvgAspectRatio(SvgAlign Align, SvgMeetOrSlice MeetOrSlice)
{
    /// <summary>Gets the default, <c>xMidYMid meet</c>.</summary>
    internal static SvgAspectRatio Default => new(SvgAlign.XMidYMid, SvgMeetOrSlice.Meet);

    /// <summary>
    /// Parses <c>[defer] align [meet | slice]</c>. <c>defer</c> is accepted and ignored: it only matters for <c>image</c> elements
    /// whose referenced image has its own aspect ratio, which SVG 2 dropped. The keywords are case-sensitive, as in SVG.
    /// </summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="aspectRatio">The value; <see cref="Default"/> when the text is not valid.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out SvgAspectRatio aspectRatio)
    {
        aspectRatio = Default;
        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        ReadOnlySpan<char> token = ReadToken(text, ref position);
        if (token.SequenceEqual("defer"))
        {
            SvgNumber.SkipWhitespace(text, ref position);
            token = ReadToken(text, ref position);
        }

        if (!TryGetAlign(token, out SvgAlign align))
        {
            return false;
        }

        SvgNumber.SkipWhitespace(text, ref position);
        SvgMeetOrSlice meetOrSlice = SvgMeetOrSlice.Meet;
        if (position < text.Length)
        {
            token = ReadToken(text, ref position);
            if (token.SequenceEqual("slice"))
            {
                meetOrSlice = SvgMeetOrSlice.Slice;
            }
            else if (!token.SequenceEqual("meet"))
            {
                return false;
            }

            SvgNumber.SkipWhitespace(text, ref position);
            if (position < text.Length)
            {
                return false;
            }
        }

        aspectRatio = new SvgAspectRatio(align, meetOrSlice);
        return true;
    }

    private static bool TryGetAlign(ReadOnlySpan<char> token, out SvgAlign align)
    {
        switch (token)
        {
            case "none":
                align = SvgAlign.None;
                return true;
            case "xMinYMin":
                align = SvgAlign.XMinYMin;
                return true;
            case "xMidYMin":
                align = SvgAlign.XMidYMin;
                return true;
            case "xMaxYMin":
                align = SvgAlign.XMaxYMin;
                return true;
            case "xMinYMid":
                align = SvgAlign.XMinYMid;
                return true;
            case "xMidYMid":
                align = SvgAlign.XMidYMid;
                return true;
            case "xMaxYMid":
                align = SvgAlign.XMaxYMid;
                return true;
            case "xMinYMax":
                align = SvgAlign.XMinYMax;
                return true;
            case "xMidYMax":
                align = SvgAlign.XMidYMax;
                return true;
            case "xMaxYMax":
                align = SvgAlign.XMaxYMax;
                return true;
            default:
                align = SvgAlign.None;
                return false;
        }
    }

    private static ReadOnlySpan<char> ReadToken(ReadOnlySpan<char> text, ref int position)
    {
        int start = position;
        while (position < text.Length && !SvgNumber.IsWhitespace(text[position]))
        {
            position++;
        }

        return text[start..position];
    }
}

/// <summary>A <c>viewBox</c>: the rectangle of user space that fills the viewport (FR-IMG-505).</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width; zero or negative disables rendering of the element (spec 14 section 6.9.4).</param>
/// <param name="Height">The height; zero or negative disables rendering of the element.</param>
internal readonly record struct SvgViewBox(double X, double Y, double Width, double Height)
{
    /// <summary>Gets a value that tells whether the width or height is zero or negative, which disables rendering.</summary>
    internal bool IsEmpty => !(Width > 0.0 && Height > 0.0);

    /// <summary>
    /// Parses <c>min-x min-y width height</c>, separated by whitespace and/or one comma each (SVG 1.1 section 7.7). A text with
    /// anything else (fewer or more numbers, other characters) is in error and the attribute counts as absent.
    /// </summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="viewBox">The value.</param>
    /// <returns><see langword="true"/> when the text is four numbers; the width and height may still be zero or negative (<see cref="IsEmpty"/>).</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out SvgViewBox viewBox)
    {
        viewBox = default;
        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        Span<double> values = stackalloc double[4];
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                SvgNumber.SkipSeparator(text, ref position);
            }

            if (!SvgNumber.TryRead(text, ref position, out values[i]))
            {
                return false;
            }
        }

        SvgNumber.SkipWhitespace(text, ref position);
        if (position != text.Length)
        {
            return false;
        }

        viewBox = new SvgViewBox(values[0], values[1], values[2], values[3]);
        return true;
    }
}

/// <summary>
/// The result of establishing a viewport (spec 14 section 6.9.1 and 6.9.4, FR-IMG-502, FR-IMG-505): the transform from the content's
/// user space to the user space of the parent, the user-space size that percentages in the content refer to, and the clip.
/// </summary>
/// <remarks>
/// <para>
/// The transform is the matrix of spec 14 section 6.9.4 when the viewport has a <c>viewBox</c> (scale factors s_x = e_w ÷ v_w and
/// s_y = e_h ÷ v_h, equal and the smaller (<c>meet</c>) or larger (<c>slice</c>) of the two unless the alignment is <c>none</c>,
/// and t_x = e_x − v_x × s_x + k_x (e_w − v_w × s_x) with k_x = 0, 0.5 and 1 for xMin, xMid and xMax, likewise for y), and a translation
/// to the viewport's corner otherwise. It is computed in double precision and converted to <see cref="float"/> once; negative zero
/// is stored as zero. The clip is the viewport rectangle in the parent's user space; it applies before <see cref="Transform"/>, and
/// is absent when <c>overflow</c> is <c>visible</c> or <c>auto</c>.
/// </para>
/// <para>
/// A viewport with a width or height that is zero, negative or not finite, or with a <c>viewBox</c> of zero or negative width or
/// height, does not render: <see cref="IsRenderable"/> is <see langword="false"/> and the element, with its content, is omitted.
/// </para>
/// </remarks>
internal readonly struct SvgViewport
{
    private SvgViewport(bool isRenderable, Matrix3x2 transform, RectangleF bounds, bool clips, double userWidth, double userHeight)
    {
        IsRenderable = isRenderable;
        Transform = transform;
        Bounds = bounds;
        Clips = clips;
        UserWidth = userWidth;
        UserHeight = userHeight;
    }

    /// <summary>Gets a value that tells whether the element renders; <see langword="false"/> disables it and its content.</summary>
    internal bool IsRenderable { get; }

    /// <summary>Gets the transform from the content's user space to the user space of the parent; the identity when not renderable.</summary>
    internal Matrix3x2 Transform { get; }

    /// <summary>Gets the viewport rectangle in the user space of the parent.</summary>
    internal RectangleF Bounds { get; }

    /// <summary>Gets a value that tells whether the content is clipped to <see cref="Bounds"/> (<c>overflow</c> is not <c>visible</c> or <c>auto</c>).</summary>
    internal bool Clips { get; }

    /// <summary>Gets the width of the content's user space that percentages refer to: the width of the <c>viewBox</c>, or of the viewport without one.</summary>
    internal double UserWidth { get; }

    /// <summary>Gets the height of the content's user space that percentages refer to: the height of the <c>viewBox</c>, or of the viewport without one.</summary>
    internal double UserHeight { get; }

    /// <summary>Tells whether an <c>overflow</c> value clips: <c>hidden</c>, <c>scroll</c> and <c>clip</c> do, <c>visible</c> and <c>auto</c> do not.</summary>
    /// <param name="overflow">The computed value of the property.</param>
    /// <returns><see langword="true"/> when content outside the viewport is cut off.</returns>
    internal static bool ClipsOverflow(string overflow)
    {
        ArgumentNullException.ThrowIfNull(overflow);
        ReadOnlySpan<char> value = overflow.AsSpan().Trim();
        return !(value.Equals("visible", StringComparison.OrdinalIgnoreCase) || value.Equals("auto", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Reads the <c>viewBox</c> attribute of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The <c>viewBox</c>, or <see langword="null"/> when the element has none or it is in error.</returns>
    internal static SvgViewBox? GetViewBox(SvgElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetAttribute("viewBox") is { } text && SvgViewBox.TryParse(text, out SvgViewBox viewBox) ? viewBox : null;
    }

    /// <summary>Reads the <c>preserveAspectRatio</c> attribute of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The value; <c>xMidYMid meet</c> when the element has none or it is in error.</returns>
    internal static SvgAspectRatio GetAspectRatio(SvgElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetAttribute("preserveAspectRatio") is { } text && SvgAspectRatio.TryParse(text, out SvgAspectRatio aspectRatio)
            ? aspectRatio
            : SvgAspectRatio.Default;
    }

    /// <summary>
    /// Establishes the viewport of an <c>svg</c>, <c>symbol</c>, <c>image</c>, <c>marker</c> or <c>pattern</c> (FR-IMG-505): maps the
    /// <c>viewBox</c> into the viewport rectangle.
    /// </summary>
    /// <param name="x">The left edge of the viewport in the user space of the parent (<c>x</c>).</param>
    /// <param name="y">The top edge of the viewport (<c>y</c>).</param>
    /// <param name="width">The width of the viewport.</param>
    /// <param name="height">The height of the viewport.</param>
    /// <param name="viewBox">The <c>viewBox</c>, or <see langword="null"/> for none.</param>
    /// <param name="aspectRatio">The <c>preserveAspectRatio</c>; ignored without a <c>viewBox</c>.</param>
    /// <param name="clips">Whether content outside the viewport is clipped.</param>
    /// <returns>The viewport.</returns>
    internal static SvgViewport Create(double x, double y, double width, double height, SvgViewBox? viewBox, SvgAspectRatio aspectRatio, bool clips)
    {
        if (!(width > 0.0 && height > 0.0) || !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height))
        {
            return Disabled;
        }

        double userWidth = width;
        double userHeight = height;
        double scaleX = 1.0;
        double scaleY = 1.0;
        double translateX = x;
        double translateY = y;
        if (viewBox is { } box)
        {
            if (box.IsEmpty)
            {
                return Disabled;
            }

            userWidth = box.Width;
            userHeight = box.Height;
            scaleX = width / box.Width;
            scaleY = height / box.Height;
            double alignX = 0.0;
            double alignY = 0.0;
            if (aspectRatio.Align != SvgAlign.None)
            {
                double scale = aspectRatio.MeetOrSlice == SvgMeetOrSlice.Meet ? Math.Min(scaleX, scaleY) : Math.Max(scaleX, scaleY);
                scaleX = scale;
                scaleY = scale;
                (alignX, alignY) = GetAlignmentFractions(aspectRatio.Align);
            }

            translateX = x - (box.X * scaleX) + (alignX * (width - (box.Width * scaleX)));
            translateY = y - (box.Y * scaleY) + (alignY * (height - (box.Height * scaleY)));
        }

        var transform = new Matrix3x2(Entry(scaleX), 0f, 0f, Entry(scaleY), Entry(translateX), Entry(translateY));
        var bounds = new RectangleF(Entry(x), Entry(y), Entry(width), Entry(height));
        if (!float.IsFinite(transform.M11) || !float.IsFinite(transform.M22) || !float.IsFinite(transform.M31) || !float.IsFinite(transform.M32)
            || !float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height))
        {
            return Disabled;
        }

        return new SvgViewport(true, transform, bounds, clips, userWidth, userHeight);
    }

    /// <summary>
    /// Establishes the viewport of the root <c>svg</c>: the rectangle of the given size at the origin, the <c>viewBox</c> and
    /// <c>preserveAspectRatio</c> of the element, clipped by its <c>overflow</c> (<c>hidden</c> by the user-agent style sheet).
    /// </summary>
    /// <param name="root">The root element.</param>
    /// <param name="style">The style of the root element.</param>
    /// <param name="width">The width of the image in user units (spec 14 section 6.1.9).</param>
    /// <param name="height">The height of the image in user units.</param>
    /// <returns>The viewport.</returns>
    internal static SvgViewport ForRoot(SvgElement root, SvgStyle style, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(style);
        return Create(0.0, 0.0, width, height, GetViewBox(root), GetAspectRatio(root), ClipsOverflow(style.GetValue(CssProperty.Overflow)));
    }

    /// <summary>
    /// Establishes the viewport of a nested <c>svg</c> element (spec 14 section 6.9.1): <c>x</c> and <c>y</c> default to 0, <c>width</c>
    /// and <c>height</c> to 100% of the viewport that the element lies in; content is clipped to it unless <c>overflow</c> is
    /// <c>visible</c> or <c>auto</c>. A value that is not a length counts as absent.
    /// </summary>
    /// <param name="element">The nested <c>svg</c> element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="context">The length context of the element: its font size and the viewport that it lies in.</param>
    /// <returns>The viewport.</returns>
    internal static SvgViewport ForNestedSvg(SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        double x = context.Resolve(element.GetAttribute("x"), SvgLengthAxis.X, 0.0);
        double y = context.Resolve(element.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
        double width = context.Resolve(element.GetAttribute("width"), SvgLengthAxis.X, context.ViewportWidth);
        double height = context.Resolve(element.GetAttribute("height"), SvgLengthAxis.Y, context.ViewportHeight);
        return Create(x, y, width, height, GetViewBox(element), GetAspectRatio(element), ClipsOverflow(style.GetValue(CssProperty.Overflow)));
    }

    private static SvgViewport Disabled => new(false, Matrix3x2.Identity, default, false, 0.0, 0.0);

    private static (double X, double Y) GetAlignmentFractions(SvgAlign align)
    {
        return align switch
        {
            SvgAlign.XMinYMin => (0.0, 0.0),
            SvgAlign.XMidYMin => (0.5, 0.0),
            SvgAlign.XMaxYMin => (1.0, 0.0),
            SvgAlign.XMinYMid => (0.0, 0.5),
            SvgAlign.XMidYMid => (0.5, 0.5),
            SvgAlign.XMaxYMid => (1.0, 0.5),
            SvgAlign.XMinYMax => (0.0, 1.0),
            SvgAlign.XMidYMax => (0.5, 1.0),
            _ => (1.0, 1.0),
        };
    }

    // Converts to float once; adding +0.0 turns negative zero into positive zero (the convention of Affine).
    private static float Entry(double value)
    {
        return (float)(value + 0.0);
    }
}
