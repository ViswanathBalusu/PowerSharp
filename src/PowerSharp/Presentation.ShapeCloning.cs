// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;

namespace PowerSharp;

// The listeners to the cloning of shapes (spec 09 FR-SHP-253, T09.08.06): ShapeCloner tells them which node was made from which.
public sealed partial class Presentation
{
    // Replaced as a whole with a compare-and-swap, never changed in place, so that readers need no lock (FR-ARC-070).
    private IShapeCloneListener[] _shapeCloneListeners = [];

    /// <summary>Gets the registered listeners in the order of registration, as a snapshot: the array is never changed after it is returned.</summary>
    internal IReadOnlyList<IShapeCloneListener> ShapeCloneListeners => Volatile.Read(ref _shapeCloneListeners);

    /// <summary>Gets where the state of the shapes is that were imported from another presentation, and of their clones. An entry lives as long as its shape.</summary>
    internal ConditionalWeakTable<Shape, ShapeHome> ImportedShapes { get; } = [];

    /// <summary>Gets where the preserved content of the copied pages was read, by copy; the save takes the relationships that the content names from there.</summary>
    internal ConditionalWeakTable<SlideBase, ShapeHome> CopiedPages { get; } = [];

    /// <summary>
    /// Registers a listener that copies what is kept beside the model for a cloned node. Registering the same instance again does nothing. It is not a change of the model: the version stays.
    /// </summary>
    /// <param name="listener">The listener.</param>
    /// <exception cref="ArgumentNullException"><paramref name="listener"/> is <see langword="null"/>.</exception>
    internal void RegisterShapeCloneListener(IShapeCloneListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        while (true)
        {
            IShapeCloneListener[] current = Volatile.Read(ref _shapeCloneListeners);
            if (Array.IndexOf(current, listener) >= 0)
            {
                return;
            }

            IShapeCloneListener[] next = [.. current, listener];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _shapeCloneListeners, next, current), current))
            {
                return;
            }
        }
    }
}
