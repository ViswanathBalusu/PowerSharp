// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Limits;

namespace PowerSharp.Mcp.Hosting;

/// <summary>
/// The limits preset of the server (spec 05 section 7.4, FR-DIA-132, FR-DIA-314): <see cref="ResourceLimits.Untrusted"/> unless the host chooses another one, with <c>--limits</c> or
/// in code. No request can change it, and the server info names it.
/// </summary>
internal static class McpLimitsOptions
{
    /// <summary>Gets the name of the preset that a host chose.</summary>
    /// <param name="limits">The limits of the sessions.</param>
    /// <returns>
    /// <c>untrusted</c>, <c>server</c>, <c>trusted-desktop</c>, or <c>custom</c>. The size of a file and the time of a call do not count, because the host has options of their own for them.
    /// </returns>
    internal static string NameOf(ResourceLimits limits)
    {
        return IsPreset(limits, ResourceLimits.Untrusted) ? "untrusted"
            : IsPreset(limits, ResourceLimits.Server) ? "server"
            : IsPreset(limits, ResourceLimits.TrustedDesktop) ? "trusted-desktop"
            : "custom";
    }

    /// <summary>Gets the sentence of the server info that names the preset.</summary>
    /// <param name="limits">The limits of the sessions.</param>
    /// <returns>The sentence.</returns>
    internal static string Describe(ResourceLimits limits)
    {
        return "Limits for the content of files: " + NameOf(limits) + ".";
    }

    private static bool IsPreset(ResourceLimits limits, ResourceLimits preset)
    {
        return limits with { MaxInputBytes = preset.MaxInputBytes, MaxDuration = preset.MaxDuration } == preset;
    }
}
