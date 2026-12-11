// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The shared levels of the effective-value resolver that area chapters build their chains from (spec 01 section 6.3,
/// FR-ARC-030). This part holds the placeholder levels: <see cref="SourceLevel.Layout"/> and <see cref="SourceLevel.Master"/>
/// (spec 07 FR-DOM-106, T07.02.04).
/// </summary>
/// <remarks>
/// <para>
/// A chapter that declares a property group inheritable (chapters 09, 10 and 11) adds these levels to its chain, after its own
/// declared and list-style levels, and reads the group from the node each level locates: for a shape frame the placeholder
/// itself (<see cref="LayoutPlaceholder"/>, <see cref="MasterPlaceholder"/>), for text the list style of the placeholder's text
/// body (<see cref="Layout{TContext, TNode}"/>, <see cref="Master{TContext, TNode}"/>). A level is absent when the element has
/// no placeholder at that level, so a missing link skips the level without error (FR-TXT-135).
/// </para>
/// <para>
/// The levels locate their placeholder through <see cref="PlaceholderChain"/>, which is cached per presentation version, so a
/// level lookup costs a cache read; the providers hold static delegates only and are NativeAOT and trimming safe.
/// </para>
/// </remarks>
internal static partial class ChainLevels
{
    private static readonly LevelProvider<Shape, Shape>[] s_placeholderLevels =
    [
        new(SourceLevel.Layout, PlaceholderChain.FindLayoutPlaceholder),
        new(SourceLevel.Master, PlaceholderChain.FindMasterPlaceholder),
    ];

    /// <summary>
    /// Gets the <see cref="SourceLevel.Layout"/> level of a shape: the placeholder on the slide layout that the shape inherits
    /// from, which exists for slide placeholders bound to a layout placeholder.
    /// </summary>
    public static LevelProvider<Shape, Shape> LayoutPlaceholder => s_placeholderLevels[0];

    /// <summary>
    /// Gets the <see cref="SourceLevel.Master"/> level of a shape: the placeholder on the slide master or the notes master that
    /// the shape inherits from, which exists for slide placeholders bound through their layout placeholder, for layout
    /// placeholders and for notes-slide placeholders.
    /// </summary>
    public static LevelProvider<Shape, Shape> MasterPlaceholder => s_placeholderLevels[1];

    /// <summary>Gets the placeholder levels of a shape in the order a chain walks them: <see cref="LayoutPlaceholder"/>, then <see cref="MasterPlaceholder"/>.</summary>
    public static ReadOnlySpan<LevelProvider<Shape, Shape>> Placeholders => s_placeholderLevels;

    /// <summary>
    /// Returns the <see cref="SourceLevel.Layout"/> level of an element that belongs to a shape, for example a paragraph whose
    /// level is the list style of the layout placeholder's text body.
    /// </summary>
    /// <typeparam name="TContext">The element whose properties are resolved.</typeparam>
    /// <typeparam name="TNode">The node that holds the declarations on the placeholder.</typeparam>
    /// <param name="placeholderOf">Returns the shape the element belongs to, or <see langword="null"/> when there is none.</param>
    /// <param name="nodeOf">
    /// Returns the node of the layout placeholder that holds the declarations, or <see langword="null"/> when the placeholder has
    /// none, which makes the level absent.
    /// </param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="placeholderOf"/> or <paramref name="nodeOf"/> is <see langword="null"/>.</exception>
    public static LevelProvider<TContext, TNode> Layout<TContext, TNode>(Func<TContext, Shape?> placeholderOf, Func<Shape, TNode?> nodeOf)
        where TNode : ModelNode
    {
        return Through(SourceLevel.Layout, placeholderOf, PlaceholderChain.FindLayoutPlaceholder, nodeOf);
    }

    /// <summary>
    /// Returns the <see cref="SourceLevel.Master"/> level of an element that belongs to a shape, for example a paragraph whose
    /// level is the list style of the master placeholder's text body.
    /// </summary>
    /// <typeparam name="TContext">The element whose properties are resolved.</typeparam>
    /// <typeparam name="TNode">The node that holds the declarations on the placeholder.</typeparam>
    /// <param name="placeholderOf">Returns the shape the element belongs to, or <see langword="null"/> when there is none.</param>
    /// <param name="nodeOf">
    /// Returns the node of the master placeholder that holds the declarations, or <see langword="null"/> when the placeholder has
    /// none, which makes the level absent.
    /// </param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="placeholderOf"/> or <paramref name="nodeOf"/> is <see langword="null"/>.</exception>
    public static LevelProvider<TContext, TNode> Master<TContext, TNode>(Func<TContext, Shape?> placeholderOf, Func<Shape, TNode?> nodeOf)
        where TNode : ModelNode
    {
        return Through(SourceLevel.Master, placeholderOf, PlaceholderChain.FindMasterPlaceholder, nodeOf);
    }

    private static LevelProvider<TContext, TNode> Through<TContext, TNode>(
        SourceLevel level,
        Func<TContext, Shape?> placeholderOf,
        Func<Shape, Shape?> link,
        Func<Shape, TNode?> nodeOf)
        where TNode : ModelNode
    {
        ArgumentNullException.ThrowIfNull(placeholderOf);
        ArgumentNullException.ThrowIfNull(nodeOf);
        return new LevelProvider<TContext, TNode>(level, context =>
            placeholderOf(context) is { } shape && link(shape) is { } placeholder ? nodeOf(placeholder) : null);
    }
}
