// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Operations;

/// <summary>Where the bytes of media, a picture or a caption file come from (spec 15 section 12.3). Exactly one member is given.</summary>
public sealed record MediaSourceSpecJson
{
    /// <summary>Gets a blob of the presentation: <c>image:</c> and at least eight hexadecimal digits of its identifier.</summary>
    public string? Blob { get; init; }

    /// <summary>Gets a <c>data:</c> URI that holds the bytes.</summary>
    public string? DataUri { get; init; }

    /// <summary>Gets a path that the resource resolver of the caller understands (<see cref="ApplyOptions.Resources"/>).</summary>
    public string? Path { get; init; }

    /// <summary>Gets the address of linked media; the bytes stay outside the presentation.</summary>
    public string? Link { get; init; }
}
