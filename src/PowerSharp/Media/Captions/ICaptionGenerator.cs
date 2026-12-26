// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Media;

/// <summary>
/// Makes captions from the sound of a video (spec 15 section 3.2, IR-MED-007). The library makes no network call: the caller supplies the implementation, such as the one of
/// <c>PowerSharp.Ai</c> (spec 39).
/// </summary>
/// <remarks>The result is a W3C WebVTT file.</remarks>
public interface ICaptionGenerator
{
    /// <summary>Transcribes a media stream.</summary>
    /// <param name="media">The media, to be read from its start. The caller of the method disposes it.</param>
    /// <param name="contentType">The content type of the media.</param>
    /// <param name="request">What is asked for.</param>
    /// <param name="ct">A token that cancels the call.</param>
    /// <returns>A WebVTT file as text.</returns>
    ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct);
}
