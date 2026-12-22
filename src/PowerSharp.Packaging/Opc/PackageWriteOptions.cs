// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Zip;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The options for saving an OPC package (spec 06 section 3.3; FR-PKG-480, FR-PKG-481). The save options of chapter 21 compose it.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The members that concern the ZIP container
/// (<see cref="Zip64"/>, <see cref="CompressionLevel"/>, <see cref="IncompressibleContent"/>, <see cref="WriteMode"/> and
/// <see cref="EntryTimestamp"/>) map one to one to <see cref="ZipWriteOptions"/> through <see cref="ToZipWriteOptions"/>; the others steer the
/// package layer.
/// </remarks>
public sealed record PackageWriteOptions
{
    /// <summary>Gets the compression level: 0 stores entries, 1 to 9 are the zlib levels. The default is 6 (FR-PKG-055).</summary>
    public int CompressionLevel { get; init; } = ZipWriteOptions.DefaultCompressionLevel;

    /// <summary>Gets when Zip64 fields and records are written. The default is <see cref="Zip64Mode.IfNecessary"/> (FR-PKG-058).</summary>
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;

    /// <summary>Gets how entries are laid out. The default is <see cref="ZipWriteMode.Buffered"/> (FR-PKG-059).</summary>
    public ZipWriteMode WriteMode { get; init; } = ZipWriteMode.Buffered;

    /// <summary>Gets whether already-compressed content is stored. The default is <see cref="IncompressibleContentPolicy.Store"/> (FR-PKG-056).</summary>
    public IncompressibleContentPolicy IncompressibleContent { get; init; } = IncompressibleContentPolicy.Store;

    /// <summary>
    /// Gets the modification time of every entry. The default is 1980-01-01 00:00:00, as Office writes (FR-PKG-052); see
    /// <see cref="ZipWriteOptions.EntryTimestamp"/> for how the kind, odd seconds and fractions are treated.
    /// </summary>
    public DateTime EntryTimestamp { get; init; } = ZipWriteOptions.MinEntryTimestamp;

    /// <summary>
    /// Gets whether saving copies each unchanged part with its compressed bytes as they are in the source package (FR-PKG-186). The default
    /// is <see langword="true"/>; <see cref="ForceRecompress"/> overrides it.
    /// </summary>
    public bool CopyUnchangedPartsVerbatim { get; init; } = true;

    /// <summary>Gets whether every part is compressed again, which disables <see cref="CopyUnchangedPartsVerbatim"/> (FR-PKG-186). The default is <see langword="false"/>.</summary>
    public bool ForceRecompress { get; init; }

    /// <summary>
    /// Gets a value that tells the flat OPC writer to write the relationships of a part before the part, as the PPTX writer orders its entries
    /// (spec 21 section 6.7), and not after it (FR-PKG-185, the default). Only <see cref="FlatOpc.FlatOpcWriter"/> reads it.
    /// </summary>
    public bool RelationshipsBeforeSourcePart { get; init; }

    /// <summary>Gets the conformance class to write. The default is <see cref="ConformanceClass.Transitional"/>.</summary>
    public ConformanceClass Conformance { get; init; } = ConformanceClass.Transitional;

    /// <summary>Checks the options (FR-PKG-481).</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="CompressionLevel"/> is outside 0 to 9, <see cref="EntryTimestamp"/> is outside the MS-DOS date range (1980 to 2107), or an
    /// enumeration member is undefined; <see cref="ArgumentException.ParamName"/> names the property.
    /// </exception>
    public void Validate()
    {
        if (CompressionLevel is < ZipWriteOptions.MinCompressionLevel or > ZipWriteOptions.MaxCompressionLevel)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The compression level must be 0 to 9, but is {CompressionLevel}."),
                nameof(CompressionLevel));
        }

        if (EntryTimestamp < ZipWriteOptions.MinEntryTimestamp || EntryTimestamp >= ZipWriteOptions.MaxEntryTimestamp.AddSeconds(2))
        {
            throw new ArgumentException("The entry timestamp must lie between 1980-01-01 and 2107-12-31, the range of an MS-DOS date.", nameof(EntryTimestamp));
        }

        if (!Enum.IsDefined(Zip64))
        {
            throw new ArgumentException("The Zip64 mode is not a member of Zip64Mode.", nameof(Zip64));
        }

        if (!Enum.IsDefined(WriteMode))
        {
            throw new ArgumentException("The write mode is not a member of ZipWriteMode.", nameof(WriteMode));
        }

        if (!Enum.IsDefined(IncompressibleContent))
        {
            throw new ArgumentException("The policy is not a member of IncompressibleContentPolicy.", nameof(IncompressibleContent));
        }

        if (!Enum.IsDefined(Conformance))
        {
            throw new ArgumentException("The conformance class is not a member of ConformanceClass.", nameof(Conformance));
        }
    }

    /// <summary>Gets the options of the ZIP writer that these options map to: the ZIP members one to one, and the temporary storage policy at its default.</summary>
    /// <returns>Valid ZIP options.</returns>
    /// <exception cref="ArgumentException">The options are invalid (see <see cref="Validate"/>).</exception>
    public ZipWriteOptions ToZipWriteOptions()
    {
        Validate();

        return new ZipWriteOptions
        {
            CompressionLevel = CompressionLevel,
            Zip64 = Zip64,
            Mode = WriteMode,
            IncompressibleContent = IncompressibleContent,
            EntryTimestamp = EntryTimestamp,
        };
    }

    /// <summary>Gets whether saving copies an unchanged part with its compressed bytes: <see cref="CopyUnchangedPartsVerbatim"/> and not <see cref="ForceRecompress"/> (FR-PKG-186).</summary>
    public bool ShouldCopyUnchangedPartsVerbatim => CopyUnchangedPartsVerbatim && !ForceRecompress;
}
