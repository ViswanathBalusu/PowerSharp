// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>What a write needs to know about a shape that the part that is written did not hold when it was read: a clone, or a shape that was moved here from another page.</summary>
/// <param name="Extensions">The order of the extension list of the shape as read, or <see langword="null"/> when it had none.</param>
/// <param name="DeclaredBackgroundFill">Whether the <c>p:sp</c> declared <c>useBgFill</c>.</param>
/// <param name="Blocks">The alternate content of the part that the shape, or the original of the clone, was read from.</param>
/// <param name="MapRelationship">
/// Gives the relationship of the part that is written for one of the part that the shape was read from, or <see langword="null"/> when that is the same part and the identifiers of the preserved content are right.
/// </param>
internal sealed record CarriedShape(ExtensionListLayout? Extensions, bool DeclaredBackgroundFill, AlternateContentLayout Blocks, Func<string, string?>? MapRelationship);

/// <summary>The shapes of a part that is written that the part did not hold when it was read (<see cref="CarriedShape"/>).</summary>
internal sealed class CarriedShapes
{
    private readonly Dictionary<Shape, CarriedShape> _shapes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Records a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="carried">What the write needs to know.</param>
    public void Set(Shape shape, CarriedShape carried)
    {
        _shapes[shape] = carried;
    }

    /// <summary>Gets what is known about a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="carried">The record, or <see langword="null"/> for a shape that belongs to the part or was made in memory.</param>
    /// <returns><see langword="true"/> when the shape is a clone or came from another page.</returns>
    public bool TryGet(Shape shape, [NotNullWhen(true)] out CarriedShape? carried)
    {
        return _shapes.TryGetValue(shape, out carried);
    }
}
