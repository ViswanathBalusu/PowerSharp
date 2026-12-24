// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Decides which file a <c>.ppt</c> presentation names for media that the format cannot embed (FR-PPT-329). The format embeds only WAV sounds; other sounds and all
/// videos are files beside the presentation.
/// </summary>
/// <remarks>
/// The library writes no file for the target: the application stores the media, for example with <see cref="MediaAsset.OpenRead"/>, and returns where it is.
/// </remarks>
public interface IMediaLinkHandler
{
    /// <summary>Gives the link target of embedded media.</summary>
    /// <param name="media">The media.</param>
    /// <returns>The path or address that the file names, written as given; <see langword="null"/> or an empty string keeps only the poster picture.</returns>
    string? GetLinkTarget(MediaAsset media);
}
