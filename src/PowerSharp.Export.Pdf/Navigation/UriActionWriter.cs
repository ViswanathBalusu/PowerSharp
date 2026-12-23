// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>The targets of URI actions (spec 27 FR-PDF-231, FR-PDF-234), which the exporters share.</summary>
internal static class UriActionWriter
{
    /// <inheritdoc cref="LinkTargetMapper.ToUri"/>
    public static string? ToUri(string target)
    {
        return LinkTargetMapper.ToUri(target);
    }

    /// <inheritdoc cref="LinkTargetMapper.ToMailto"/>
    public static string ToMailto(string address, string? subject)
    {
        return LinkTargetMapper.ToMailto(address, subject);
    }
}
