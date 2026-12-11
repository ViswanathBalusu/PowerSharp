// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The rule of spec 07 section 6.1 that bound a placeholder to its parent on the page it is based on, or <see cref="None"/>
/// when it bound to none (FR-DOM-110). The values are stable: they appear in diagnostics, in agent views and in test
/// expectations.
/// </summary>
public enum PlaceholderBindingRule
{
    /// <summary>
    /// No parent: the page has no counterpart page, the placeholder declares that it has no layout counterpart
    /// (<see cref="Placeholder.NoLayoutCounterpart"/>), or no placeholder of the counterpart page fits.
    /// </summary>
    None = 0,

    /// <summary>
    /// A slide placeholder found the placeholder of its layout with the same effective index (<c>[MS-OI29500]</c> 2.1.1127).
    /// </summary>
    Index = 1,

    /// <summary>
    /// A slide placeholder found no placeholder with its index and took the first placeholder of the same title or
    /// singleton class on its layout; a repair for files of other producers, reported as <c>PS0710</c>.
    /// </summary>
    TypeFallback = 2,

    /// <summary>A layout placeholder found the placeholder of its master by the type class of its type.</summary>
    TypeClass = 3,

    /// <summary>A notes-slide placeholder found the notes-master placeholder of the same type (<c>[MS-OI29500]</c> 2.1.1127).</summary>
    Type = 4,
}

/// <summary>
/// Which rule bound a placeholder to its parent and which placeholders the rule considered (spec 07 section 6.1, FR-DOM-110):
/// what <see cref="Shape.ExplainPlaceholderBinding"/> returns, for diagnostics, the command line and agents.
/// </summary>
/// <remarks>
/// <para>
/// A binding is a snapshot of the model at one presentation version: it keeps the shapes it names and does not follow later
/// edits, so read it again after changing the model.
/// </para>
/// <para>
/// <see cref="Counterpart"/> is the page that was searched: the layout of a slide, the master of a layout or the notes master
/// of a notes slide. It is <see langword="null"/> when there is nothing to search, which is the case for the placeholders of
/// masters, for a page that is not attached, and for a page whose counterpart is missing; the missing counterpart itself is
/// reported where it is repaired (<c>PS0704</c>, <c>PS0711</c>), not as an unmatched placeholder.
/// </para>
/// <para>
/// <see cref="Candidates"/> are the placeholders of <see cref="Counterpart"/> that satisfy the criterion of the rule that was
/// applied last, in z-order; <see cref="Parent"/> is the first of them. For <see cref="PlaceholderBindingRule.Index"/> they are
/// all placeholders with the same effective index (more than one means the file breaks the uniqueness of indexes, and the
/// first in z-order wins), for <see cref="PlaceholderBindingRule.TypeFallback"/>, <see cref="PlaceholderBindingRule.TypeClass"/>
/// and <see cref="PlaceholderBindingRule.Type"/> all placeholders of the class or type. When the rule is
/// <see cref="PlaceholderBindingRule.None"/> nothing satisfied the criterion, so there are none.
/// </para>
/// </remarks>
public sealed class PlaceholderBinding
{
    /// <summary>Initializes the explanation of one placeholder.</summary>
    /// <param name="shape">The placeholder (or other shape) that was explained.</param>
    /// <param name="rule">The rule that bound it.</param>
    /// <param name="counterpart">The page that was searched, or <see langword="null"/>.</param>
    /// <param name="candidates">The placeholders the rule considered, in z-order; the binding keeps the array, so the caller gives it up.</param>
    internal PlaceholderBinding(Shape shape, PlaceholderBindingRule rule, SlideBase? counterpart, Shape[] candidates)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(candidates);
        Shape = shape;
        Rule = rule;
        Counterpart = counterpart;
        Candidates = Array.AsReadOnly(candidates);
        Parent = candidates.Length > 0 && rule != PlaceholderBindingRule.None ? candidates[0] : null;
    }

    /// <summary>Gets the shape that was explained.</summary>
    public Shape Shape { get; }

    /// <summary>Gets the rule that bound the shape to its parent, or <see cref="PlaceholderBindingRule.None"/>.</summary>
    public PlaceholderBindingRule Rule { get; }

    /// <summary>Gets the parent placeholder on <see cref="Counterpart"/>, or <see langword="null"/> when the rule is <see cref="PlaceholderBindingRule.None"/>.</summary>
    public Shape? Parent { get; }

    /// <summary>Gets the page that was searched for the parent, or <see langword="null"/> when there was none to search.</summary>
    public SlideBase? Counterpart { get; }

    /// <summary>Gets the placeholders of <see cref="Counterpart"/> that the applied rule considered, in z-order; <see cref="Parent"/> is the first. Never <see langword="null"/>.</summary>
    public IReadOnlyList<Shape> Candidates { get; }
}
