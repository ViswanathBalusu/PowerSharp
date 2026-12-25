// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;

namespace PowerSharp.Ai;

/// <summary>Writes a deck as a file that a part of the library reads itself, without its encryption (FR-SEC-060, FR-ODP-349). Such a file is no save and leaves the process never.</summary>
internal static class PlainDeckCopy
{
    /// <summary>Gets whether a save of the deck has to be encrypted, so that a copy of it belongs in no file on a disk.</summary>
    internal static bool IsProtected(Presentation presentation)
    {
        return presentation.ExistingSecurity is { HasPassword: true } or { WasEncryptedToOpenPgp: true };
    }

    /// <summary>Writes the deck, which stays as it is.</summary>
    internal static Task WriteAsync(Presentation presentation, Stream stream, CancellationToken cancellationToken)
    {
        return Task.Run(() => presentation.WritePlainPackage(stream, DocumentFormat.Pptx, null, cancellationToken), cancellationToken);
    }
}
