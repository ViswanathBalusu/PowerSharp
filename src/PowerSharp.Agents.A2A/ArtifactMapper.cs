// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Makes A2A artifacts of the files that a run has made (FR-AGT-260): the answer to a message has a small file in it, when the client takes its media type, and every other file is
/// named by the URL of the endpoint of the application, which asks again who the client is.
/// </summary>
/// <param name="host">The host.</param>
/// <param name="options">The settings.</param>
/// <param name="request">The request that is answered.</param>
/// <param name="acceptedModes">What the client takes, where an empty list stands for all, or <see langword="null"/> for a request that cannot say so and gets URLs only.</param>
internal sealed class ArtifactMapper(AgentHost host, A2AOptions options, HttpRequest request, IReadOnlyList<string>? acceptedModes)
{
    /// <summary>How many times the size of one file all files of an answer may have together.</summary>
    private const int MaxInlineFactor = 4;

    private long _left = options.MaxInlineArtifactBytes > long.MaxValue / MaxInlineFactor ? long.MaxValue : options.MaxInlineArtifactBytes * MaxInlineFactor;

    internal async ValueTask<WireArtifact> MapAsync(Principal principal, string workspaceId, ArtifactSummary artifact, CancellationToken cancellationToken)
    {
        byte[]? content = await ReadAsync(principal, workspaceId, artifact, cancellationToken).ConfigureAwait(false);
        var part = new WirePart
        {
            Raw = content,
            Url = content is null ? UrlOf(workspaceId, artifact) : null,
            Filename = artifact.Name,
            MediaType = artifact.MediaType,
        };
        return new WireArtifact(artifact.Id, artifact.Name, Describe(artifact), [part]);
    }

    /// <summary>Tells whether a client takes a media type. The list has media types and ranges such as <c>image/*</c>, and an empty one takes everything.</summary>
    internal static bool Accepts(IReadOnlyList<string> modes, string mediaType)
    {
        return modes.Count == 0 || modes.Any(mode =>
        {
            string range = mode.Split(';')[0].Trim();
            return range == "*/*"
                || range.Equals(mediaType, StringComparison.OrdinalIgnoreCase)
                || (range.EndsWith("/*", StringComparison.Ordinal) && mediaType.StartsWith(range[..^1], StringComparison.OrdinalIgnoreCase));
        });
    }

    private static string Describe(ArtifactSummary artifact)
    {
        return artifact.Version is { } version
            ? FormattableString.Invariant($"A file of the type {artifact.MediaType}, made from version {version} of the deck.")
            : FormattableString.Invariant($"A file of the type {artifact.MediaType}.");
    }

    private string UrlOf(string workspaceId, ArtifactSummary artifact)
    {
        Uri url = options.ArtifactUrl(request, workspaceId, artifact.Id);
        return url is { IsAbsoluteUri: true } ? url.AbsoluteUri : throw new InvalidOperationException("The address of an artifact is an absolute URL.");
    }

    private async ValueTask<byte[]?> ReadAsync(Principal principal, string workspaceId, ArtifactSummary artifact, CancellationToken cancellationToken)
    {
        if (acceptedModes is null || artifact.Size >= options.MaxInlineArtifactBytes || artifact.Size > _left || !Accepts(acceptedModes, artifact.MediaType))
        {
            return null;
        }

        try
        {
            Stream stream = await host.Artifacts.OpenArtifactAsync(principal, workspaceId, artifact.Id, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                byte[] content = new byte[artifact.Size];
                int count = await stream.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                if (count < content.Length)
                {
                    return null;
                }

                _left -= content.Length;
                return content;
            }
        }
        catch (AgentHostException)
        {
            // It is gone or cannot be read now. The endpoint says so when the client asks for it.
            return null;
        }
    }
}
