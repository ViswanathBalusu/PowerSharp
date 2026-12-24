// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Ai;

/// <content>The limits preset of the session (spec 05 section 7.4, FR-DIA-132, FR-DIA-314).</content>
public sealed partial class PresentationSession
{
    /// <summary>
    /// Gets the name of the limits preset in effect, for the host to show: <c>untrusted</c> (the default), <c>server</c>, <c>trusted-desktop</c>, or <c>custom</c> when
    /// <see cref="PresentationSessionOptions.Limits"/> equals none of them. The host chooses the limits; no tool can change them.
    /// </summary>
    public string LimitsPreset =>
        Options.Limits == ResourceLimits.Untrusted ? "untrusted"
        : Options.Limits == ResourceLimits.Server ? "server"
        : Options.Limits == ResourceLimits.TrustedDesktop ? "trusted-desktop"
        : "custom";

    /// <summary>Gets the clock that the time limit of a tool call is measured with.</summary>
    internal TimeProvider Clock => _clock;
}
