// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Pdf;

/// <summary>
/// The PDF export of random display lists (T27.24.05, spec 27 TR-PDF-026). An input is the seed of a list of <see cref="RandomDisplayListGenerator"/> and a byte of choices
/// (the version, the form of the file, the profile, tags). The export gives a file whose objects are all there and used, and which the parser of the import opens without a
/// repair, or a documented error. The digest is that of the file.
/// </summary>
internal sealed class PdfExportFuzzTarget : IFuzzTarget
{
    private const int Length = 5;

    // Layers in layers become forms in forms, deeper than the importer follows them in a file of a stranger.
    private static readonly PdfInspectOptions s_reading = new() { Limits = new PdfImportLimits { MaxFormDepth = 1_000 } };

    /// <inheritdoc />
    public string Name => "pdf-export";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. Enumerable.Range(0, 32).Select(static seed => new ReadOnlyMemory<byte>(Input(seed, (byte)seed)))];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => [];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] file;
        int commands;
        try
        {
            file = Export(input, scope, out commands);
        }
        catch (PdfExportException exception)
        {
            return new FuzzRunResult(0, "rejected-" + exception.Code, exception.Message);
        }

        Check(file, isPacked: input.Length >= Length && (input[4] & 4) != 0, scope);
        return new FuzzRunResult(commands, "pdf", Convert.ToHexString(SHA256.HashData(file)));
    }

    /// <summary>Creates an input.</summary>
    /// <param name="seed">The seed of the list.</param>
    /// <param name="choices">Bits 0 and 1 for the version or profile, bit 2 for object streams, bit 3 for tags, bit 4 for content streams that are not compressed.</param>
    internal static byte[] Input(int seed, byte choices)
    {
        byte[] input = new byte[Length];
        BinaryPrimitives.WriteInt32LittleEndian(input, seed);
        input[4] = choices;
        return input;
    }

    /// <summary>Exports the list that an input names; what is missing of the input is zero.</summary>
    internal static byte[] Export(ReadOnlySpan<byte> input, OperationScope scope, out int commands)
    {
        Span<byte> record = stackalloc byte[Length];
        record.Clear();
        input[..Math.Min(input.Length, Length)].CopyTo(record);
        GeneratedScene scene = RandomDisplayListGenerator.Generate(BinaryPrimitives.ReadInt32LittleEndian(record));
        commands = scene.Page.CommandCount;
        byte choices = record[4];
        using var blobs = new BlobStore();
        PdfDocumentWriterSettings settings = PdfDocumentWriterSettings.Default with
        {
            ObjectStreams = (choices & 4) != 0,
            Tagged = (choices & 8) != 0,
            CompressContentStreams = (choices & 16) == 0,
            CompressionLevel = CompressionLevel.Fastest,
            RasterIslandDpi = 72,
            RasterIslandPixelLimit = scope.Limits.MaxRasterIslandPixels,
            Diagnostics = scope.Diagnostics,

            // The pictures of the lists have no data: they become placeholders.
            ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }),
        };
        settings = (choices & 3) switch
        {
            0 => settings,
            1 => settings with { MinorVersion = 4 },
            2 => settings with { MajorVersion = 2, MinorVersion = 0 },
            _ => settings with
            {
                MinorVersion = 4,
                Information = new PdfInformation { Title = "Random list" },
                Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 1, PdfAConformance = "B" } },
            },
        };
        using var output = new MemoryStream();
        using var writer = new PdfDocumentWriter(output, settings);
        writer.BeginDocument(new DocumentInfo(pageCountHint: 1));
        var planner = new PlannerOptions { IslandDpi = 72, Limits = scope.Limits, Diagnostics = scope.Diagnostics, BackendName = "pdf" };
        DisplayList page = writer.PrepareForProfile(scene.Page, 72, scope.Limits, scope.Cancellation);
        writer.RenderPage(FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, writer.Capabilities), planner), scope.Cancellation);
        writer.FinishToken = scope.Cancellation;
        writer.EndDocument();
        return output.ToArray();
    }

    /// <summary>Fails when an object is missing or not used, or when the parser of the import has to repair the file or finds a fault in it.</summary>
    /// <param name="file">The file.</param>
    /// <param name="isPacked">Whether the file has object streams.</param>
    /// <param name="scope">The operation.</param>
    internal static void Check(byte[] file, bool isPacked, OperationScope scope)
    {
        // The check of the references reads classic files only; a packed one has the same objects.
        if (!isPacked)
        {
            ReachabilityReport report = ReachabilityCheck.Analyze(file);
            if (!report.IsClean)
            {
                throw new InvalidOperationException("The file has unreachable objects " + string.Join(' ', report.Unreachable) + " and misses " + string.Join(' ', report.Missing) + ".");
            }
        }

        // The parser repairs quietly, so what it reports counts as well.
        var found = new CollectingDiagnosticsSink();
        using var reading = new OperationScope(scope.Limits, new DiagnosticsReporter(found), cancellation: scope.Cancellation);
        using var stream = new MemoryStream(file, writable: false);
        PdfSourceInfo info = PdfImporter.InspectWithin(stream, s_reading, reading);
        Diagnostic? fault = found.Diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        if (info.Repaired || info.PageCount != 1 || fault is not null)
        {
            throw new InvalidOperationException(FormattableString.Invariant($"The parser read {info.PageCount} pages, repaired the file: {info.Repaired}, and reported: {fault?.Code} {fault?.Message} {(fault is null ? null : string.Join(' ', fault.Arguments.Select(static argument => argument.Value)))}"));
        }
    }
}
