// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Media;

namespace PowerSharp.Tests.Media.Captions;

/// <summary>A scripted caption generator (T15.05.03).</summary>
internal sealed class FakeCaptionGenerator(Func<CancellationToken, string> script) : ICaptionGenerator
{
    public byte[]? Media { get; private set; }

    public string? ContentType { get; private set; }

    public CaptionGenerationRequest? Request { get; private set; }

    public async ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct)
    {
        using var copy = new MemoryStream();
        await media.CopyToAsync(copy, ct).ConfigureAwait(false);
        Media = copy.ToArray();
        ContentType = contentType;
        Request = request;
        return script(ct);
    }
}
