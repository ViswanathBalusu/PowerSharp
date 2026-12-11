// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Animation;

namespace PowerSharp;

// The animation timing of the layout (p:timing, spec 20 sections 3.4 and 4.1, T20.04.07, FR-ANI-001).
public sealed partial class SlideLayout
{
    private SlideTiming? _timing;

    /// <summary>
    /// Gets the animation timing of the layout (<c>p:timing</c>), or <see langword="null"/> when the layout has none. Use
    /// <see cref="GetOrCreateTiming"/> to create it (FR-ANI-001).
    /// </summary>
    public SlideTiming? Timing => Volatile.Read(ref _timing);

    /// <summary>
    /// Returns the animation timing of the layout and creates it when the layout has none: an empty timing whose root is a
    /// <c>tmRoot</c> parallel container (FR-ANI-001, FR-ANI-002). Creating it is one mutation of the presentation.
    /// </summary>
    /// <returns>The timing, which is the same object on every later call.</returns>
    public SlideTiming GetOrCreateTiming()
    {
        SlideTiming? existing = _timing;
        if (existing is not null)
        {
            return existing;
        }

        var created = SlideTiming.Create();
        _ = SetChild(ref _timing, created);
        return created;
    }

    /// <summary>Replaces the timing, or removes it when <paramref name="timing"/> is <see langword="null"/>; used by the readers and by operations that rebuild it.</summary>
    /// <param name="timing">The new timing, which must not be owned, or <see langword="null"/>.</param>
    /// <exception cref="System.InvalidOperationException"><paramref name="timing"/> is owned elsewhere.</exception>
    internal void SetTiming(SlideTiming? timing)
    {
        _ = SetChild(ref _timing, timing);
    }
}
