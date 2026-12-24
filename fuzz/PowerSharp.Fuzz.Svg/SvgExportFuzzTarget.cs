// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Fuzz.Svg;

/// <summary>
/// The SVG and EMF export of random display lists (T29.16.04, spec 29 TR-SVG-009). An input is the seed of a list of <see cref="RandomDisplayListGenerator"/> and a byte of
/// choices (the profile, the text mode, the preset). The export gives well-formed XML, or an EMF file whose records add up, or a documented error
/// (<see cref="SvgExportException"/>, a limit). The digest is that of the output.
/// </summary>
/// <param name="emf">Whether the target exports to EMF.</param>
internal sealed class SvgExportFuzzTarget(bool emf = false) : IFuzzTarget
{
    private const int Length = 5;
    private const uint HeaderRecord = 1;
    private const uint EndRecord = 14;

    /// <inheritdoc />
    public string Name => emf ? "emf-export" : "svg-export";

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
        CancellationToken ct = scope.Cancellation;
        var runtime = new ExportRuntimeOptions { Limits = scope.Limits };
        Span<byte> record = stackalloc byte[Length];
        record.Clear();
        input[..Math.Min(input.Length, Length)].CopyTo(record);
        GeneratedScene scene = RandomDisplayListGenerator.Generate(BinaryPrimitives.ReadInt32LittleEndian(record));
        byte choices = record[4];
        using var output = new MemoryStream();
        string label;
        if (emf)
        {
            _ = EmfDocumentWriter.WriteList(scene.Page, output, EmfExportOptions.Default with { Runtime = runtime }, ct);
            CheckRecords(output.ToArray());
            label = "emf";
        }
        else
        {
            SvgExportOptions options = (choices & 2) != 0 ? SvgExportOptions.Simple : SvgExportOptions.Default;
            options = options with
            {
                Profile = (choices & 4) != 0 ? SvgProfile.Svg2 : SvgProfile.Svg11,
                Text = (choices & 8) != 0 ? SvgTextMode.Outlines : SvgTextMode.Text,
                Runtime = runtime,
            };
            using var presentation = Presentation.Create();
            using var writer = SvgDocumentWriter.Start(presentation, options, SlidePageLayout.Default);
            _ = writer.WriteList(scene.Page, output, "page", 1, declaration: true, ct);
            CheckWellFormed(output.ToArray());
            label = "svg";
        }

        return new FuzzRunResult(scene.Page.CommandCount, label, Convert.ToHexString(SHA256.HashData(output.ToArray())));
    }

    /// <summary>Creates an input.</summary>
    internal static byte[] Input(int seed, byte choices)
    {
        byte[] input = new byte[Length];
        BinaryPrimitives.WriteInt32LittleEndian(input, seed);
        input[4] = choices;
        return input;
    }

    private static void CheckWellFormed(byte[] document)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(document, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            throw new InvalidOperationException("The SVG document is not well-formed: " + exception.Message, exception);
        }
    }

    // [MS-EMF] 2.3: every record starts with its type and its size; the header comes first and gives the length and the number of records, the end record comes last.
    private static void CheckRecords(ReadOnlySpan<byte> file)
    {
        int offset = 0;
        int records = 0;
        uint last = 0;
        while (offset < file.Length)
        {
            if (file.Length - offset < 8)
            {
                throw new InvalidOperationException(FormattableString.Invariant($"A record is cut short at {offset}."));
            }

            last = BinaryPrimitives.ReadUInt32LittleEndian(file[offset..]);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(file[(offset + 4)..]);
            if (size < 8 || size % 4 != 0 || size > file.Length - offset || (records == 0 && (last != HeaderRecord || size < 88)))
            {
                throw new InvalidOperationException(FormattableString.Invariant($"The record at {offset} of the type {last} has the size {size}."));
            }

            offset += (int)size;
            records++;
        }

        if (last != EndRecord || BinaryPrimitives.ReadUInt32LittleEndian(file[48..]) != (uint)file.Length || BinaryPrimitives.ReadUInt32LittleEndian(file[52..]) != (uint)records)
        {
            throw new InvalidOperationException("The header or the end of the EMF file does not agree with its records.");
        }
    }
}
