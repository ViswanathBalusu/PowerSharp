// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>
/// The audit log of a <see cref="PowerSharpMcpServer"/> (NFR-NFR-180): one line of JSON for each call of a tool that changes a deck or writes a file.
/// </summary>
/// <remarks>
/// A line has the members <c>time</c> (UTC), <c>session</c> (a random name of the session), <c>tool</c>, <c>operations</c> (the SHA-256 hash of each
/// operation), <c>outcome</c> (<c>applied</c>, <c>denied</c>, <c>failed</c> or <c>cancelled</c>) and <c>code</c> when there is an error. It never has text of a deck, a path,
/// a handle or a token. A hash is not a secret: whoever guesses a short operation can confirm the guess.
/// </remarks>
public sealed record McpAuditOptions : OptionsBase
{
    /// <summary>Gets the file, as an absolute path. It is made when it does not exist, and lines are only ever added.</summary>
    public required string File { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (string.IsNullOrEmpty(File) || !Path.IsPathFullyQualified(File))
        {
            ThrowInvalid(nameof(File), "File takes the absolute path of a file.");
        }
    }
}
