// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The master text style that the text of a shape falls back to (spec 07 FR-DOM-107, spec 11 section 6.1.6): the title style
/// (<c>p:titleStyle</c>), the body style (<c>p:bodyStyle</c>) or the style of everything else (<c>p:otherStyle</c>) of
/// <see cref="RichText.MasterTextStyles"/>.
/// </summary>
internal enum TextStyleClass
{
    /// <summary>The title style: placeholders of the title class (<c>title</c>, <c>ctrTitle</c>).</summary>
    Title,

    /// <summary>The body style: placeholders of the body class, <see cref="PlaceholderType.Unknown"/> included.</summary>
    Body,

    /// <summary>The other style: the singleton placeholders (date, footer, slide number, header, slide image) and shapes that are not placeholders.</summary>
    Other,
}

/// <summary>
/// The links of the placeholder chain of one shape, strongest first: the parent placeholder, its own parent and so on (spec 07
/// section 6.1, FR-DOM-105), with the placeholders that stand for the <see cref="SourceLevel.Layout"/> and
/// <see cref="SourceLevel.Master"/> levels of the effective-value resolver (FR-DOM-106).
/// </summary>
/// <remarks>
/// A snapshot of one presentation version: the cache of <see cref="PlaceholderChain"/> replaces it after any change of the model.
/// </remarks>
internal sealed class PlaceholderChainLinks
{
    private PlaceholderChainLinks(Shape[] shapes)
    {
        Links = Array.AsReadOnly(shapes);
        foreach (Shape link in shapes)
        {
            switch (link.FindAncestor<SlideBase>()?.Kind)
            {
                case PageKind.Layout:
                    Layout ??= link;
                    break;
                case PageKind.Master or PageKind.NotesMaster:
                    Master ??= link;
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Gets the links of a shape without a parent.</summary>
    public static PlaceholderChainLinks Empty { get; } = new([]);

    /// <summary>
    /// Gets the placeholders the shape inherits from, nearest first: for a slide placeholder its layout placeholder and that
    /// placeholder's master placeholder, for a layout placeholder its master placeholder, for a notes-slide placeholder its
    /// notes-master placeholder. The shape itself is not a link. Never <see langword="null"/>.
    /// </summary>
    public ReadOnlyCollection<Shape> Links { get; }

    /// <summary>Gets the link on a slide layout, the <see cref="SourceLevel.Layout"/> level, or <see langword="null"/>.</summary>
    public Shape? Layout { get; }

    /// <summary>
    /// Gets the link on a slide master or the notes master, the <see cref="SourceLevel.Master"/> level, or <see langword="null"/>.
    /// </summary>
    public Shape? Master { get; }

    /// <summary>Returns the links that start with <paramref name="links"/>.</summary>
    /// <param name="links">The links, nearest first; the instance keeps the array, so the caller gives it up.</param>
    /// <returns>The links.</returns>
    internal static PlaceholderChainLinks Create(Shape[] links)
    {
        return links.Length == 0 ? Empty : new PlaceholderChainLinks(links);
    }
}

/// <summary>
/// The placeholder chain (spec 07 section 4.6, FR-DOM-105 to FR-DOM-107): the parent of a placeholder, the ordered chain of the
/// placeholders it inherits from, the placeholders that stand for the <see cref="SourceLevel.Layout"/> and
/// <see cref="SourceLevel.Master"/> levels of the effective-value resolver, and the master text style class of a shape.
/// </summary>
/// <remarks>
/// <para>
/// Each link is the binding of the previous one (<see cref="PlaceholderMatcher.Bind"/>): a slide placeholder binds to its layout,
/// the layout placeholder to its master, a notes-slide placeholder to the notes master. Both the bindings and the chain are cached
/// per (shape, presentation version) in the effective-value cache (FR-ARC-031), so any change of the model, in the shape, its
/// layout or its master, makes the next read walk the chain again. Walking reads the model and nothing else, so the same model
/// gives the same chain (deterministic output); binding a link may report <c>PS0710</c> as <see cref="PlaceholderMatcher"/> does.
/// </para>
/// <para>
/// Area chapters plug their inheritable property groups into the chain through the level providers of
/// <see cref="ChainLevels"/> (FR-DOM-106) and never walk it themselves.
/// </para>
/// </remarks>
internal static class PlaceholderChain
{
    private static readonly EffectiveGroup<Shape, PlaceholderChainLinks> s_links = new(
        "placeholderChain",
        static shape => Build(shape, PlaceholderMatcher.Bind(shape).Parent));

    /// <summary>
    /// Returns the parent placeholder of <paramref name="shape"/> (FR-DOM-105), from the cache when it was bound for the current
    /// version of the presentation.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>
    /// The parent; <see langword="null"/> for a shape that is not a placeholder, a placeholder without a matching counterpart, a
    /// placeholder of a master and a shape that is not attached to a page.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static Shape? GetParent(Shape shape)
    {
        return PlaceholderMatcher.Bind(shape).Parent;
    }

    /// <summary>Returns the placeholders <paramref name="shape"/> inherits from, nearest first (FR-DOM-105).</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The chain without the shape itself; empty when it has no parent. The same instance until the model changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Shape> GetChain(Shape shape)
    {
        return GetLinks(shape).Links;
    }

    /// <summary>Returns the links of the chain of <paramref name="shape"/> from the cache when they are current.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The links.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static PlaceholderChainLinks GetLinks(Shape shape)
    {
        return s_links.Get(shape);
    }

    /// <summary>Returns the placeholder of the layout that <paramref name="shape"/> inherits from: the <see cref="SourceLevel.Layout"/> level.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The layout placeholder, or <see langword="null"/> when the level does not exist for the shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static Shape? FindLayoutPlaceholder(Shape shape)
    {
        return GetLinks(shape).Layout;
    }

    /// <summary>
    /// Returns the placeholder of the slide master or notes master that <paramref name="shape"/> inherits from: the
    /// <see cref="SourceLevel.Master"/> level.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The master placeholder, or <see langword="null"/> when the level does not exist for the shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static Shape? FindMasterPlaceholder(Shape shape)
    {
        return GetLinks(shape).Master;
    }

    /// <summary>
    /// Returns the master text style class of <paramref name="shape"/> (FR-DOM-107, spec 11 section 6.1.6): the class of its
    /// placeholder type, and <see cref="TextStyleClass.Other"/> for a shape that is not a placeholder. Chapter 11 takes text
    /// defaults from the master text style of this class, which is what an orphan placeholder (one without a parent) inherits.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The class.</returns>
    /// <remarks>
    /// The class depends on the marker alone, not on the page: the text of notes slides and the notes master takes the notes
    /// style, and the text of the handout master no master text style, which chapter 11 decides before it asks for the class.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static TextStyleClass GetTextStyleClass(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Placeholder is { } marker ? GetTextStyleClass(marker.Type) : TextStyleClass.Other;
    }

    /// <summary>Returns the master text style class of a placeholder type (spec 07 section 6.1, spec 11 section 6.1.6).</summary>
    /// <param name="type">The type.</param>
    /// <returns>
    /// <see cref="TextStyleClass.Title"/> for the title class, <see cref="TextStyleClass.Body"/> for the body class and
    /// <see cref="TextStyleClass.Other"/> for the singleton classes.
    /// </returns>
    public static TextStyleClass GetTextStyleClass(PlaceholderType type)
    {
        return PlaceholderMatcher.ClassOf(type) switch
        {
            PlaceholderTypeClass.Title => TextStyleClass.Title,
            PlaceholderTypeClass.Body => TextStyleClass.Body,
            _ => TextStyleClass.Other,
        };
    }

    /// <summary>
    /// Walks the chain of <paramref name="shape"/> from <paramref name="parent"/>: each further link is the cached binding of
    /// the previous one.
    /// </summary>
    /// <param name="shape">The shape whose chain is walked.</param>
    /// <param name="parent">The first link, or <see langword="null"/> for an empty chain.</param>
    /// <returns>The links.</returns>
    /// <remarks>
    /// Each link lies on a page further from the slides (layout, then master), so a chain has at most two links; the walk still
    /// stops at a shape it has seen, so a malformed model cannot make it loop.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static PlaceholderChainLinks Build(Shape shape, Shape? parent)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (parent is null)
        {
            return PlaceholderChainLinks.Empty;
        }

        var links = new List<Shape>(2);
        for (Shape? link = parent; link is not null && !ReferenceEquals(link, shape) && !links.Contains(link); link = PlaceholderMatcher.Bind(link).Parent)
        {
            links.Add(link);
        }

        return PlaceholderChainLinks.Create(links.ToArray());
    }
}
