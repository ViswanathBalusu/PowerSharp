// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// What a sequence does with the timed content of the current step when the user advances (<c>p:seq@nextAc</c>,
/// <c>ST_TLNextActionType</c>, spec 20 section 3.4, FR-ANI-007). The property that holds one is <c>NextAction?</c> in the
/// model, where <see langword="null"/> means that the attribute is absent.
/// </summary>
public enum NextAction
{
    /// <summary>Advancing does nothing special to the timed content (<c>none</c>).</summary>
    None,

    /// <summary>Advancing seeks the timed content of the current step to its end before the next step begins (<c>seek</c>, FR-ANI-404).</summary>
    Seek,
}
