// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Media;

public sealed partial class CaptionTrackCollection
{
    /// <summary>Has a generator transcribe the video and adds the result as a track (FR-MED-065). Nothing changes when the generator fails, is cancelled or returns an invalid file.</summary>
    /// <param name="generator">The generator.</param>
    /// <param name="request">The label, the language hint and the maximum cue length.</param>
    /// <param name="ct">A token that cancels the call.</param>
    /// <returns>The new track.</returns>
    /// <exception cref="ArgumentException">The request is not valid, or the generator returned something that is not a valid WebVTT file within the limit of 10 MiB.</exception>
    /// <exception cref="InvalidOperationException">The video has no embedded media.</exception>
    public async ValueTask<CaptionTrack> GenerateAsync(ICaptionGenerator generator, CaptionGenerationRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.Label, nameof(request));
        CaptionTrack.CheckLanguage(request.Language, nameof(request));
        if (request.MaxCueLength is { } length)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length, nameof(request));
        }

        ct.ThrowIfCancellationRequested();
        MediaAsset asset = _video.Source.EmbeddedAsset ?? throw new InvalidOperationException("Captions are generated from embedded media, which this video has not.");
        string text;
        using (Stream media = asset.OpenRead())
        {
            text = await generator.GenerateWebVttAsync(media, asset.ContentType, request, ct).ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        if (text is null || text.Length > WebVttParser.MaxBytes)
        {
            throw new ArgumentException("The generator returned no file within the caption limit of 10 MiB.", nameof(generator));
        }

        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text), writable: false);
        return AddWebVtt(content, request.Label, request.Language);
    }
}
