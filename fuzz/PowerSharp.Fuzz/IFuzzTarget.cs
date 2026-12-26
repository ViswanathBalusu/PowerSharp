// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz;

/// <summary>
/// The input formats of FR-TST-212. The format of a target decides which structure-aware mutators the engine applies to its inputs
/// before the generic byte mutators (spec 36 section 6.7).
/// </summary>
public enum FuzzInputFormat
{
    /// <summary>Opaque bytes: only the generic byte mutators apply.</summary>
    Bytes,

    /// <summary>UTF-8 text in a small grammar (formulas, paths, refs, templates, Markdown).</summary>
    Text,

    /// <summary>An XML document or part.</summary>
    Xml,

    /// <summary>A ZIP archive (an OPC package).</summary>
    Zip,

    /// <summary>A compound file (CFB, the container of PPT and OLE objects).</summary>
    Cfb,

    /// <summary>A stream of binary records ([MS-PPT] or EMF records).</summary>
    BinaryRecords,

    /// <summary>An image (PNG, JPEG, GIF, TIFF and the other raster formats).</summary>
    Image,

    /// <summary>A font file (sfnt tables).</summary>
    Font,

    /// <summary>A ZIP archive that is the package of a presentation (PPTX): the entries, the content types, the relationships, the XML of the parts and its MCE blocks (T21.18.01).</summary>
    Pptx,

    /// <summary>A metafile: EMF, EMF+ or WMF.</summary>
    Metafile,

    /// <summary>A PowerPoint 97-2003 file: the records, the persist directories, the compressed data and the property sets in a compound file (T22.27.02).</summary>
    Ppt,
}

/// <summary>
/// What one run of a target produced, as far as the engine needs it: the behaviour signature of spec 36 section 6.7 and the
/// determinism check of FR-TST-213.
/// </summary>
/// <param name="Elements">
/// The number of elements, records, nodes or points the target parsed. The engine only uses its bucket (0, 1, 2 to 3, 4 to 7 and so on),
/// so an input that parses a new order of magnitude counts as new behaviour.
/// </param>
/// <param name="Outcome">
/// A short label of how the target's API answered, from a small fixed set (<c>ok</c>, <c>syntax-error</c>, <c>limit</c>, <c>xml-error</c>),
/// or <see langword="null"/>. Never text taken from the input or from an error message: the label becomes part of the behaviour signature,
/// and a label without a fixed set of values would make every input look new.
/// </param>
/// <param name="Digest">
/// A text that describes the result completely (a canonical form), for the determinism check of FR-TST-213; <see langword="null"/> when the
/// target has none. Compared only when <see cref="IFuzzTarget.CheckDeterminism"/> is <see langword="true"/>.
/// </param>
public readonly record struct FuzzRunResult(int Elements, string? Outcome = null, string? Digest = null);

/// <summary>
/// A fuzz target (FR-TST-211): a named entry point that feeds one input to one parser of the library. The engine runs every input inside an
/// <see cref="OperationScope"/> whose limits are <see cref="Primitives.Limits.ResourceLimits.Untrusted"/> and judges the run with the oracle of
/// FR-TST-213.
/// </summary>
/// <remarks>
/// <para>
/// A target ends a run in one of three ways: it returns (the input was accepted or rejected through the API's own result, such as a
/// <c>TryParse</c> that returns <see langword="false"/>), it lets a <c>PowerSharpException</c> or a cancellation escape (an accepted failure),
/// or anything else escapes (a finding). A target may catch an exception that its API documents as the way it rejects input, for example
/// the <see cref="System.Xml.XmlException"/> of an XML reader, and report it through <see cref="FuzzRunResult.Outcome"/>.
/// </para>
/// <para>
/// Targets are registered by name in <see cref="TargetRegistry"/>. NFR-NFR-170 requires a target for every parser and importer of the
/// libraries; a target refers to the parser type it feeds, which is how the architecture test finds the coverage.
/// </para>
/// </remarks>
public interface IFuzzTarget
{
    /// <summary>Gets the name of the target: ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c> (<see cref="FindingLayout.ValidateTargetName"/>); it names the finding folder and the regression folder.</summary>
    string Name { get; }

    /// <summary>Gets the input format, which selects the structure-aware mutators.</summary>
    FuzzInputFormat InputFormat { get; }

    /// <summary>Gets the built-in seed inputs: small valid and nearly valid inputs that the engine runs first and mutates from. T36.06.08 adds seed corpora built from files.</summary>
    IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    /// <summary>Gets tokens of the input grammar (keywords, operators, delimiters) that the text mutators insert; empty for none.</summary>
    IReadOnlyList<string> Dictionary { get; }

    /// <summary>Gets a value indicating whether the engine runs every input twice and compares <see cref="FuzzRunResult.Digest"/> (FR-TST-213).</summary>
    bool CheckDeterminism { get; }

    /// <summary>Gets the length that inputs of the target need, for a format whose smallest file is longer than the limit of the engine; a campaign uses the larger of the two. 0 for a target that has no such need.</summary>
    int RequiredInputLength => 0;

    /// <summary>Runs one input.</summary>
    /// <param name="input">The input bytes.</param>
    /// <param name="scope">The operation scope of the run, with <see cref="Primitives.Limits.ResourceLimits.Untrusted"/>, its diagnostics and its budget.</param>
    /// <returns>What the run produced.</returns>
    FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope);
}
