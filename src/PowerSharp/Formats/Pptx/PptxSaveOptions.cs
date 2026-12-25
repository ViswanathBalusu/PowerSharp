// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The options of saving a presentation to the PPTX family of formats: the six variants and flat OPC XML (spec 21 sections 3.4 and 4.10,
/// FR-PPTX-220, IR-PPTX-001). They are composed into <c>SaveOptions.Pptx</c>, not inherited.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable. There is no factory (IR-PPTX-004): create the options with <see langword="new"/> and change a copy with a <c>with</c>
/// expression, for example <c>new PptxSaveOptions { Conformance = OoxmlConformance.Strict }</c>. A member is checked by <see cref="Validate"/>, which
/// every save calls, and not as it is assigned.
/// </para>
/// <para>
/// The members that concern the ZIP container, <see cref="Zip64"/>, <see cref="Compression"/> and <see cref="ZipTimestamp"/>, go to the ZIP writer of
/// chapter 06 unchanged (FR-PPTX-225, FR-PPTX-066). The members that every format shares (diagnostics, progress, layout services, the clock and the
/// property updates) are members of <c>SaveOptions</c>.
/// </para>
/// </remarks>
public sealed partial record PptxSaveOptions
{
    /// <summary>
    /// Gets the conformance class to write (FR-PPTX-182). The default is <see cref="OoxmlConformance.AsLoaded"/>: the class the presentation was
    /// loaded in, and Transitional for a presentation made by <c>Create</c>.
    /// </summary>
    public OoxmlConformance Conformance { get; init; } = OoxmlConformance.AsLoaded;

    /// <summary>Gets when Zip64 fields and records are written. The default is <see cref="Zip64Mode.IfNecessary"/> (FR-PPTX-225, FR-PKG-058).</summary>
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;

    /// <summary>
    /// Gets how hard the ZIP writer compresses the parts that it writes anew. The default is <see cref="CompressionLevel.Optimal"/>
    /// (FR-PPTX-225). The ZIP writer maps the level to a zlib level (spec 06 FR-PKG-055).
    /// </summary>
    public CompressionLevel Compression { get; init; } = CompressionLevel.Optimal;

    /// <summary>
    /// Gets what the save does with the thumbnail (FR-PPTX-210). The default is <see cref="ThumbnailPolicy.RegenerateWhenAvailable"/>.
    /// </summary>
    public ThumbnailPolicy Thumbnail { get; init; } = ThumbnailPolicy.RegenerateWhenAvailable;

    /// <summary>
    /// Gets a value that tells whether every part is written anew, also the ones that are unchanged since the load and would be copied byte for byte
    /// (FR-PPTX-067, FR-ARC-050). The default is <see langword="false"/>.
    /// </summary>
    public bool ForceRewrite { get; init; }

    /// <summary>
    /// Gets a value that tells whether the operation log of the presentation is written into the package (spec 40 FR-ENH-263), as the part <c>/powersharp/oplog/log.jsonl</c>, which Office ignores and keeps. The default is
    /// <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// The log names who made a change and holds the text of every operation, also text that was removed from the deck since, so do not turn it on for a file that leaves the people who may know that. A presentation without a log
    /// (<see cref="LoadOptions.EnableOperationLog"/>), and one that saves only some of its slides, gets none. A log that was in the loaded package is kept as it is unless it is written anew.
    /// </remarks>
    public bool EmbedOperationLog { get; init; }

    /// <summary>Gets how the parts of a numbered family are named (FR-PPTX-063). The default is <see cref="PartNamingPolicy.Preserve"/>.</summary>
    public PartNamingPolicy PartNaming { get; init; } = PartNamingPolicy.Preserve;

    /// <summary>Gets how image parts with the same bytes are shared (spec 14 SR-IMG-023). The default is <see cref="ImageDeduplication.PreserveParts"/>.</summary>
    public ImageDeduplication ImageDeduplication { get; init; } = ImageDeduplication.PreserveParts;

    /// <summary>
    /// Gets a value that tells whether the save leaves out the data that undoes picture edits: the image layer of every picture (its original image and the list of corrections and artistic effects,
    /// <c>a14:imgProps</c>), and the original image when nothing else uses it (spec 14 SR-IMG-016). The default is <see langword="false"/>; <see cref="ImageSettings.DiscardEditingData"/> of the
    /// presentation asks for the same. The presentation keeps its layers.
    /// </summary>
    public bool DiscardImageEditingData { get; init; }

    /// <summary>
    /// Gets how the pictures of the saved file are compressed, or <see langword="null"/>, the default, to write every image as it is, whatever
    /// <see cref="ImageSettings.AutoCompressPictures"/> says (spec 14 FR-IMG-132). The presentation keeps its images. Compression needs the image processing service of
    /// <c>SaveOptions.Layout.Images</c>; without it the images are written as they are and PS1420 is reported.
    /// </summary>
    public PictureCompressionOptions? PictureCompression { get; init; }

    /// <summary>
    /// Gets what the save does with a VBA project that the target variant cannot carry (FR-PPTX-161). The default is
    /// <see cref="MacroPolicy.DropWithWarning"/>.
    /// </summary>
    public MacroPolicy Macros { get; init; } = MacroPolicy.DropWithWarning;

    /// <summary>Gets what a save as <see cref="OoxmlConformance.Strict"/> does with content that Strict cannot hold (FR-PPTX-184). The default is <see cref="StrictContentPolicy.DropWithWarning"/>.</summary>
    public StrictContentPolicy StrictContent { get; init; } = StrictContentPolicy.DropWithWarning;

    /// <summary>
    /// Gets the modification time that every ZIP entry carries (FR-PPTX-066). The default is 1980-01-01 00:00:00, as Office writes, so that saving
    /// the same presentation twice gives the same bytes. The kind is ignored, and the value must lie in the range of an MS-DOS date, 1980 to 2107;
    /// see <see cref="ZipWriteOptions.EntryTimestamp"/> for how odd seconds and fractions of a second are treated.
    /// </summary>
    public DateTime ZipTimestamp { get; init; } = ZipWriteOptions.MinEntryTimestamp;

    /// <summary>Checks the options (FR-PPTX-220).</summary>
    /// <exception cref="ArgumentException">
    /// An enumeration member is not defined, <see cref="ZipTimestamp"/> is outside the MS-DOS date range (1980 to 2107), or <see cref="PictureCompression"/> is invalid;
    /// <see cref="ArgumentException.ParamName"/> is the name of the invalid member.
    /// </exception>
    public void Validate()
    {
        RequireDefined(Conformance, nameof(Conformance));
        RequireDefined(Zip64, nameof(Zip64));
        RequireDefined(Compression, nameof(Compression));
        RequireDefined(Thumbnail, nameof(Thumbnail));
        RequireDefined(PartNaming, nameof(PartNaming));
        RequireDefined(ImageDeduplication, nameof(ImageDeduplication));
        RequireDefined(Macros, nameof(Macros));
        RequireDefined(StrictContent, nameof(StrictContent));
        RequireDefined(SmartArtDrawing, nameof(SmartArtDrawing));
        PictureCompression?.Validate();
        if (MathFallback is { } mathFallback)
        {
            RequireDefined(mathFallback, nameof(MathFallback));
        }

        if (ZipTimestamp < ZipWriteOptions.MinEntryTimestamp || ZipTimestamp >= ZipWriteOptions.MaxEntryTimestamp.AddSeconds(2))
        {
            Invalid(nameof(ZipTimestamp), "The ZIP timestamp must lie between 1980-01-01 and 2107-12-31, the range of an MS-DOS date.");
        }
    }

    private static void RequireDefined<TEnum>(TEnum value, string propertyName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            Invalid(propertyName, FormattableString.Invariant($"The value {Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture)} is not a member of {typeof(TEnum).Name}."));
        }
    }

    [DoesNotReturn]
    private static void Invalid(string propertyName, string message)
    {
        throw new ArgumentException(message, propertyName);
    }
}
