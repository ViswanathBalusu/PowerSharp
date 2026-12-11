// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Packaging.Zip;

/// <summary>When <see cref="DeterministicZipWriter"/> writes Zip64 extended information (FR-PKG-058; PKWARE APPNOTE 4.3.14, 4.3.15 and 4.5.3).</summary>
public enum Zip64Mode
{
    /// <summary>Never: an archive that would need a Zip64 field or record fails with a <c>PowerSharpException</c> carrying PS0620.</summary>
    Never,

    /// <summary>
    /// Only where needed (the default): Zip64 fields for the entries whose sizes or offset reach 0xFFFFFFFF, and the Zip64 end records when the
    /// archive has more than 65,535 entries or the directory size or offset reaches 0xFFFFFFFF.
    /// </summary>
    IfNecessary,

    /// <summary>Always: Zip64 fields for every entry and the Zip64 end records, whatever the sizes.</summary>
    Always,
}

/// <summary>How <see cref="DeterministicZipWriter"/> lays out an entry (FR-PKG-059, FR-PKG-060).</summary>
public enum ZipWriteMode
{
    /// <summary>
    /// Each entry is compressed completely before its local header is written, so the header holds the final CRC and sizes and no data
    /// descriptor follows; the output is never sought (the default).
    /// </summary>
    Buffered,

    /// <summary>
    /// Each entry is written as it is produced, with general-purpose bit 3 and a signed data descriptor after the data; nothing is buffered and the
    /// output is never sought (FR-PKG-060). The ODF <c>mimetype</c> entry is the exception (FR-PKG-064): it has no data descriptor.
    /// </summary>
    Streaming,
}

/// <summary>Whether content that is already compressed is deflated again (FR-PKG-056).</summary>
public enum IncompressibleContentPolicy
{
    /// <summary>Every entry is compressed at the archive's level.</summary>
    Compress,

    /// <summary>Entries whose content type or signature identifies an already-compressed format are stored (the default).</summary>
    Store,
}

/// <summary>How one entry of <see cref="DeterministicZipWriter.CreateEntry"/> is compressed.</summary>
public enum EntryCompression
{
    /// <summary>As the archive's options say: <see cref="ZipWriteOptions.CompressionLevel"/> and <see cref="ZipWriteOptions.IncompressibleContent"/>.</summary>
    Default,

    /// <summary>Stored (method 0), whatever the archive's level; for example the ODF <c>mimetype</c> entry.</summary>
    Store,

    /// <summary>
    /// Deflated (method 8) even where <see cref="ZipWriteOptions.IncompressibleContent"/> would store the content, at
    /// <see cref="ZipWriteOptions.CompressionLevel"/>, or at <see cref="ZipWriteOptions.DefaultCompressionLevel"/> when the archive's level is 0.
    /// Empty entries are stored anyway (FR-PKG-057).
    /// </summary>
    Compress,
}

/// <summary>
/// The options of <see cref="DeterministicZipWriter"/> (spec 06 section 3.2; FR-PKG-052, FR-PKG-055, FR-PKG-058, FR-PKG-059, SR-PKG-013).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Equal options and equal entries give byte-identical archives
/// (FR-PKG-063): nothing that the writer writes comes from the clock, the culture, the host or the file system.
/// </para>
/// <para>
/// Deflate output comes from the runtime's encoder (System.IO.Compression, which bundles zlib-ng). Its bytes for a given level are the same
/// on every platform that runs the same runtime build, but a runtime update may change them; the determinism test of T06.01.08 compares
/// archives across the Tier 1 RIDs and reports such a change. Stored entries (level 0) do not depend on the encoder at all.
/// </para>
/// </remarks>
public sealed record ZipWriteOptions
{
    /// <summary>The default of <see cref="CompressionLevel"/>: 6, the zlib default (FR-PKG-055).</summary>
    public const int DefaultCompressionLevel = 6;

    /// <summary>The smallest <see cref="CompressionLevel"/>: 0, which stores entries.</summary>
    public const int MinCompressionLevel = 0;

    /// <summary>The largest <see cref="CompressionLevel"/>: 9.</summary>
    public const int MaxCompressionLevel = 9;

    /// <summary>The first instant that an MS-DOS date can hold: 1980-01-01 00:00:00 (APPNOTE 4.4.6).</summary>
    public static readonly DateTime MinEntryTimestamp = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>The last instant that an MS-DOS date and time can hold: 2107-12-31 23:59:58, since the seconds are stored halved.</summary>
    public static readonly DateTime MaxEntryTimestamp = new(2107, 12, 31, 23, 59, 58, DateTimeKind.Unspecified);

    /// <summary>Gets the options with every member at its default.</summary>
    public static ZipWriteOptions Default { get; } = new();

    /// <summary>
    /// Gets the compression level: 0 writes stored entries, 1 to 9 deflate with the zlib level of the same number and the default strategy
    /// (<c>ZLibCompressionOptions</c>). The default is <see cref="DefaultCompressionLevel"/> (FR-PKG-055).
    /// </summary>
    public int CompressionLevel { get; init; } = DefaultCompressionLevel;

    /// <summary>Gets when Zip64 fields and records are written. The default is <see cref="Zip64Mode.IfNecessary"/> (FR-PKG-058).</summary>
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;

    /// <summary>Gets how entries are laid out. The default is <see cref="ZipWriteMode.Buffered"/> (FR-PKG-059).</summary>
    public ZipWriteMode Mode { get; init; } = ZipWriteMode.Buffered;

    /// <summary>Gets whether already-compressed content is stored. The default is <see cref="IncompressibleContentPolicy.Store"/> (FR-PKG-056).</summary>
    public IncompressibleContentPolicy IncompressibleContent { get; init; } = IncompressibleContentPolicy.Store;

    /// <summary>
    /// Gets the modification time that every entry carries in its MS-DOS date and time fields; the default is 1980-01-01 00:00:00, as Office
    /// writes, which encodes as date 0x0021 and time 0x0000 (FR-PKG-052, SR-PKG-013). The kind is ignored, seconds are rounded down to an even
    /// number and fractions of a second are dropped, because the format has no zone and a two-second resolution.
    /// </summary>
    public DateTime EntryTimestamp { get; init; } = MinEntryTimestamp;

    /// <summary>
    /// Gets where a buffered entry is kept between compressing it and writing it: in memory up to <see cref="BlobStoreOptions.MaxInMemoryBytes"/>
    /// bytes of compressed data, then in a temporary file of the operation when <see cref="BlobStoreOptions.AllowTemporaryFiles"/> allows it
    /// (in <see cref="BlobStoreOptions.TemporaryDirectory"/>), and otherwise the write fails with PS0511. The default is
    /// <see cref="BlobStoreOptions.Default"/>, the policy of the blob store.
    /// </summary>
    public BlobStoreOptions TemporaryStorage { get; init; } = BlobStoreOptions.Default;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="CompressionLevel"/> is outside 0 to 9, an enumeration member is undefined, <see cref="EntryTimestamp"/> is outside the MS-DOS range
    /// (1980 to 2107), or <see cref="TemporaryStorage"/> is <see langword="null"/> or invalid; <see cref="ArgumentException.ParamName"/> names the
    /// property.
    /// </exception>
    public void Validate()
    {
        if (CompressionLevel is < MinCompressionLevel or > MaxCompressionLevel)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The compression level must be 0 to 9, but is {CompressionLevel}."),
                nameof(CompressionLevel));
        }

        if (!Enum.IsDefined(Zip64))
        {
            throw new ArgumentException("The Zip64 mode is not a member of Zip64Mode.", nameof(Zip64));
        }

        if (!Enum.IsDefined(Mode))
        {
            throw new ArgumentException("The write mode is not a member of ZipWriteMode.", nameof(Mode));
        }

        if (!Enum.IsDefined(IncompressibleContent))
        {
            throw new ArgumentException("The policy is not a member of IncompressibleContentPolicy.", nameof(IncompressibleContent));
        }

        if (EntryTimestamp < MinEntryTimestamp || EntryTimestamp >= MaxEntryTimestamp.AddSeconds(2))
        {
            throw new ArgumentException("The entry timestamp must lie between 1980-01-01 and 2107-12-31, the range of an MS-DOS date.", nameof(EntryTimestamp));
        }

        if (TemporaryStorage is null)
        {
            throw new ArgumentException("The temporary storage policy must not be null.", nameof(TemporaryStorage));
        }

        try
        {
            TemporaryStorage.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("The temporary storage policy is invalid: " + exception.Message, nameof(TemporaryStorage), exception);
        }
    }
}
