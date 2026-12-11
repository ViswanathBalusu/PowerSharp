// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Packaging.Opc;

// Interleaved parts (FR-PKG-189): the content of a part that the package stores as several items.
public sealed partial class OpcPackage
{
    /// <summary>
    /// Opens the content of an interleaved part: its pieces one after another, each decompressed, monitored and CRC-checked like any other entry
    /// (FR-PKG-189). The pieces together are bounded by <c>MaxEntryUncompressedBytes</c> like one entry, so that many small pieces cannot get
    /// around the limit of an entry.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns>The stream; the caller disposes it.</returns>
    internal Stream OpenInterleaved(InterleavedPart part)
    {
        ThrowIfDisposed();
        var location = new DiagnosticLocation(PartName: MessageText.Sanitize(part.Name.Value));
        Stream chain = new PieceChainStream(part.Pieces, _reader.OpenEntry);
        return new LimitedReadStream(chain, _scope.Limits.MaxEntryUncompressedBytes, LimitIds.MaxEntryUncompressedBytes, _scope.Diagnostics, location);
    }

    private PartContent CreateContent(ZipPartMapping mapped, ZipEntryInfo entry)
    {
        return mapped.Interleaved.TryGetValue(entry.Index, out InterleavedPart? part)
            ? new InterleavedContent(this, part)
            : new SourceEntryContent(this, entry);
    }
}
