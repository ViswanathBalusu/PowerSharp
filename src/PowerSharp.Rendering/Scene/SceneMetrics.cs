// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering;

/// <summary>What an element of a page is.</summary>
public enum ElementKind
{
    /// <summary>A shape, with or without text.</summary>
    Shape = 0,

    /// <summary>A text box.</summary>
    TextBox = 1,

    /// <summary>A connector.</summary>
    Connector = 2,

    /// <summary>A picture.</summary>
    Picture = 3,

    /// <summary>Audio, video or a camera feed, which shows its picture.</summary>
    Media = 4,

    /// <summary>A group; its children follow it.</summary>
    Group = 5,

    /// <summary>A table; its cells follow it.</summary>
    Table = 6,

    /// <summary>A chart.</summary>
    Chart = 7,

    /// <summary>A SmartArt diagram.</summary>
    SmartArt = 8,

    /// <summary>An embedded or linked object, which shows its picture.</summary>
    OleObject = 9,

    /// <summary>A slide, section or summary zoom.</summary>
    Zoom = 10,

    /// <summary>A 3D model.</summary>
    Model3D = 11,

    /// <summary>Ink.</summary>
    Ink = 12,

    /// <summary>A part of the element before it: the cell of a table, or a part that a renderer of <see cref="SceneContributors"/> reported.</summary>
    Part = 13,

    /// <summary>Content that this version does not know.</summary>
    Unknown = 14,
}

/// <summary>Where the elements of a page are (FR-SCN-450). Hidden elements and others that are not drawn are absent.</summary>
/// <remarks>
/// Places and sizes are in points from the top left corner of the page, with y downwards, whatever the scale of an output. The metrics are immutable and safe to use from several
/// threads, and stay valid after the session is disposed.
/// </remarks>
public sealed class SceneMetrics
{
    private readonly Dictionary<ElementRef, ElementMetrics> _byRef;

    /// <summary>Numbers the elements and finds how much of them is outside of a page.</summary>
    internal SceneMetrics(IReadOnlyList<ElementMetrics> elements, SizeF page)
    {
        var numbered = new ElementMetrics[elements.Count];
        _byRef = new Dictionary<ElementRef, ElementMetrics>(elements.Count);
        for (int i = 0; i < numbered.Length; i++)
        {
            numbered[i] = elements[i] with { ZIndex = i, OffPageFraction = GetOffPageFraction(elements[i].VisualBounds, page) };
            _ = _byRef.TryAdd(numbered[i].Ref, numbered[i]);
        }

        Elements = Array.AsReadOnly(numbered);
    }

    /// <summary>Gets the elements in drawing order, those of the master and the layout first. A group comes before its children and a table before its cells.</summary>
    public IReadOnlyList<ElementMetrics> Elements { get; }

    /// <summary>Finds an element.</summary>
    /// <param name="element">The ref of the element.</param>
    /// <returns>Its metrics, or <see langword="null"/> when the page does not draw it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public ElementMetrics? Find(ElementRef element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _byRef.GetValueOrDefault(element);
    }

    private static float GetOffPageFraction(RectangleF bounds, SizeF page)
    {
        return (float)Math.Clamp(1 - (GetShare(bounds.Left, bounds.Right, page.Width) * GetShare(bounds.Top, bounds.Bottom, page.Height)), 0, 1);
    }

    // The share of a side that is on the page; that of a line without a width is all or nothing.
    private static double GetShare(double start, double end, double length)
    {
        return end > start
            ? Math.Max(0, Math.Min(end, length) - Math.Max(start, 0)) / (end - start)
            : start >= 0 && start <= length ? 1 : 0;
    }
}

/// <summary>Where an element is on its page, in points from the top left corner of the page (spec 24 section 6.18). The bounds are upright boxes, also around a turned element.</summary>
/// <param name="Ref">The ref of the element.</param>
/// <param name="Kind">What it is.</param>
/// <param name="ZIndex">Its place in <see cref="SceneMetrics.Elements"/>.</param>
/// <param name="GeometryBounds">The bounds of its outline, without the line around it.</param>
/// <param name="VisualBounds">The bounds of everything it can draw but its text: the outline with the line, the arrowheads and the effects.</param>
/// <param name="Outline">Its outline on the page; <see langword="null"/> for groups, tables and parts, which are the rectangle of <paramref name="GeometryBounds"/>.</param>
/// <param name="IsOpaque">Whether it certainly hides everything behind its outline: it has an opaque solid fill, or a picture without an alpha channel, and no effects (FR-SCN-453).</param>
/// <param name="OffPageFraction">How much of the area of <paramref name="VisualBounds"/> is outside of the page, from 0 to 1 (FR-SCN-452).</param>
/// <param name="Text">How its text fits; <see langword="null"/> without text.</param>
public sealed record ElementMetrics(
    ElementRef Ref, ElementKind Kind, int ZIndex, RectangleF GeometryBounds, RectangleF VisualBounds, Path? Outline, bool IsOpaque, float OffPageFraction, TextMetrics? Text);
