// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Transitions;

namespace PowerSharp;

// The transition of the master (p:transition, spec 20 section 3.7, T20.02.01, FR-ANI-300).
public sealed partial class SlideMaster
{
    private SlideTransition? _transition;

    /// <summary>Gets the transition that the master declares (<c>p:transition</c>), or <see langword="null"/> when it declares none. Use <see cref="GetOrCreateTransition"/> to create it (FR-ANI-300).</summary>
    public SlideTransition? Transition => Volatile.Read(ref _transition);

    /// <summary>Returns the transition of the master, and creates one of the kind <see cref="TransitionKind.None"/> when it has none (FR-ANI-300).</summary>
    /// <returns>The transition, which is the same object on every later call.</returns>
    public SlideTransition GetOrCreateTransition()
    {
        if (_transition is { } existing)
        {
            return existing;
        }

        var created = new SlideTransition();
        _ = SetChild(ref _transition, created);
        return created;
    }

    /// <summary>Replaces the transition, or removes it.</summary>
    /// <param name="transition">The new transition, which has no owner, or <see langword="null"/>.</param>
    internal void SetTransition(SlideTransition? transition)
    {
        _ = SetChild(ref _transition, transition);
    }
}
