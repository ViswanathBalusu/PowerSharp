// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp;

// The listeners to the removal of shapes (spec 09 FR-SHP-255, T09.08.05): ShapeCollection tells them before a shape leaves its tree.
public sealed partial class Presentation
{
    // Replaced as a whole with a compare-and-swap, never changed in place, so that readers need no lock (FR-ARC-070).
    private IShapeRemovalListener[] _shapeRemovalListeners = [];

    /// <summary>Gets the registered listeners in the order of registration, as a snapshot: the array is never changed after it is returned.</summary>
    internal IReadOnlyList<IShapeRemovalListener> ShapeRemovalListeners => Volatile.Read(ref _shapeRemovalListeners);

    /// <summary>
    /// Registers a listener that removes what refers to a removed shape. The listeners are told in the order of registration; registering the same instance again does nothing. It is not a change of the
    /// model: the version stays.
    /// </summary>
    /// <param name="listener">The listener.</param>
    /// <exception cref="ArgumentNullException"><paramref name="listener"/> is <see langword="null"/>.</exception>
    internal void RegisterShapeRemovalListener(IShapeRemovalListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        while (true)
        {
            IShapeRemovalListener[] current = Volatile.Read(ref _shapeRemovalListeners);
            if (Array.IndexOf(current, listener) >= 0)
            {
                return;
            }

            IShapeRemovalListener[] next = [.. current, listener];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _shapeRemovalListeners, next, current), current))
            {
                return;
            }
        }
    }
}
