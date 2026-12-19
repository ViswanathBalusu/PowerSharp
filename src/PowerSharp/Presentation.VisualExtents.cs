// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp;

// The providers of the visual extents of shapes (spec 09 section 6.3, T09.06.04, FR-SHP-056): the formatting chapter registers the one that measures
// lines, arrowheads and effects, and Shape.GetSlideBounds asks them.
public sealed partial class Presentation
{
    // Replaced as a whole with a compare-and-swap, never changed in place, so that readers need no lock (FR-ARC-070).
    private IVisualExtentProvider[] _visualExtentProviders = [];

    /// <summary>Gets the registered providers in the order of registration, as a snapshot: the array is never changed after it is returned.</summary>
    internal IReadOnlyList<IVisualExtentProvider> VisualExtentProviders => Volatile.Read(ref _visualExtentProviders);

    /// <summary>
    /// Registers a provider that extends the <see cref="BoundsKind.Visual"/> bounds of the shapes of this presentation. The providers are asked in the
    /// order of registration, each seeing what the earlier ones included; registering the same instance again does nothing. It is not a change of the
    /// model: the version stays, and visual bounds, which are not cached, include the provider from the next call on.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
    internal void RegisterVisualExtentProvider(IVisualExtentProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        while (true)
        {
            IVisualExtentProvider[] current = Volatile.Read(ref _visualExtentProviders);
            if (Array.IndexOf(current, provider) >= 0)
            {
                return;
            }

            IVisualExtentProvider[] next = [.. current, provider];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _visualExtentProviders, next, current), current))
            {
                return;
            }
        }
    }
}
