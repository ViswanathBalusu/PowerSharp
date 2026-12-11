// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

/// <summary>
/// The markup-compatibility block a shape was read from (ECMA-376 Part 3, <c>mc:AlternateContent</c>; spec 09 sections 3.3
/// and 5.6, FR-SHP-009): which branch the shape models, the namespaces that branch requires, the kind of the fallback
/// shape, and the whole block kept for re-emission. Immutable.
/// </summary>
/// <remarks>
/// The reader selects the first <c>mc:Choice</c> whose <c>Requires</c> prefixes are all supported, else the
/// <c>mc:Fallback</c>, and models the single shape of that branch (SR-SHP-070). The writer re-emits an unchanged shape from
/// <see cref="Block"/> and applies edits to every branch (SR-SHP-071, SR-SHP-072).
/// </remarks>
public sealed class AlternateContentInfo
{
    private readonly PreservedNamespace[] _requiredNamespaces;

    /// <summary>Initializes the information of a block.</summary>
    /// <param name="block">The whole <c>mc:AlternateContent</c> element; its MCE context records the selected branch.</param>
    /// <param name="requiredNamespaces">
    /// The prefixes of the selected <c>mc:Choice@Requires</c> with the namespaces they resolve to, in attribute order; empty
    /// when the fallback is selected.
    /// </param>
    /// <param name="fallbackKind">The kind of the shape in <c>mc:Fallback</c>, or <see langword="null"/> when the block has none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="block"/> or <paramref name="requiredNamespaces"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="block"/> is not an alternate-content payload or selects no branch; a required namespace has an empty
    /// prefix or name; the fallback is selected but namespaces are required or <paramref name="fallbackKind"/> is
    /// <see langword="null"/>; or <paramref name="fallbackKind"/> is not a defined kind.
    /// </exception>
    internal AlternateContentInfo(PreservedPayload block, IEnumerable<PreservedNamespace> requiredNamespaces, ShapeKind? fallbackKind)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(requiredNamespaces);
        if (block.Kind != PreservedKind.AlternateContent || block.Mce?.SelectedChoice is not { } selected)
        {
            throw new ArgumentException("The block must be an alternate-content payload that records its selected branch.", nameof(block));
        }

        if (selected == PreservedMceContext.NoChoice)
        {
            throw new ArgumentException("A shape is modeled from a selected branch; the block selects none.", nameof(block));
        }

        if (fallbackKind is { } kind && !Enum.IsDefined(kind))
        {
            throw new ArgumentException("The fallback kind is not a defined shape kind.", nameof(fallbackKind));
        }

        var required = new List<PreservedNamespace>();
        foreach (PreservedNamespace declaration in requiredNamespaces)
        {
            if (string.IsNullOrEmpty(declaration.Prefix) || string.IsNullOrEmpty(declaration.NamespaceUri))
            {
                throw new ArgumentException("A required namespace needs a prefix and a namespace name.", nameof(requiredNamespaces));
            }

            required.Add(declaration);
        }

        IsFallbackSelected = selected == PreservedMceContext.FallbackChoice;
        if (IsFallbackSelected && (required.Count != 0 || fallbackKind is null))
        {
            throw new ArgumentException(
                "When the fallback is selected, no namespaces are required and the fallback kind is the kind of the modeled shape.",
                nameof(requiredNamespaces));
        }

        Block = block;
        _requiredNamespaces = [.. required];
        FallbackKind = fallbackKind;
    }

    /// <summary>
    /// Gets the whole <c>mc:AlternateContent</c> element as read, with every branch; <see cref="PreservedPayload.Mce"/> records
    /// the selected branch.
    /// </summary>
    public PreservedPayload Block { get; }

    /// <summary>Gets a value indicating whether the shape models the <c>mc:Fallback</c> branch rather than an <c>mc:Choice</c>.</summary>
    public bool IsFallbackSelected { get; }

    /// <summary>
    /// Gets the namespaces the selected <c>mc:Choice</c> requires (its <c>Requires</c> prefixes and the namespaces they
    /// resolve to, in attribute order); empty when the fallback is selected.
    /// </summary>
    public IReadOnlyList<PreservedNamespace> RequiredNamespaces => _requiredNamespaces;

    /// <summary>
    /// Gets the kind of the shape of the <c>mc:Fallback</c> branch, which applications that do not support the selected
    /// choice show, or <see langword="null"/> when the block has no fallback shape.
    /// </summary>
    public ShapeKind? FallbackKind { get; }
}
