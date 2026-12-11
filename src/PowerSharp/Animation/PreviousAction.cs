// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// What a sequence does with the timed content of the current step when the user goes back (<c>p:seq@prevAc</c>,
/// <c>ST_TLPreviousActionType</c>, spec 20 section 3.4, FR-ANI-007). The property that holds one is
/// <c>PreviousAction?</c> in the model, where <see langword="null"/> means that the attribute is absent.
/// </summary>
public enum PreviousAction
{
    /// <summary>Going back does nothing special to the timed content (<c>none</c>).</summary>
    None,

    /// <summary>Going back skips the timed content of the current step (<c>skipTimed</c>).</summary>
    SkipTimed,
}
