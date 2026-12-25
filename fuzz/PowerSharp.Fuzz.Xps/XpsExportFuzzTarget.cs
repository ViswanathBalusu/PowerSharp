// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Export.Xps;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Xps;

/// <summary>
/// The XPS export of random display lists (T28.12.04, spec 28 TR-XPS-011). An input is the seed of a list of <see cref="RandomDisplayListGenerator"/> and a byte of choices
/// (the variant, shared content). The export gives a package whose markup parts are well-formed XML, or a documented error; the regression tests validate the packages against
/// the schemas. The digest is that of the package.
/// </summary>
internal sealed class XpsExportFuzzTarget : IFuzzTarget
{
    private const int Length = 5;

    // The properties of a new deck hold the time of its creation, which must not differ between the runs of one input.
    private static readonly CreateOptions s_create = new() { TimeProvider = new FixedTime() };

    // The lists bring their own fonts. Without this the first input opened every font of the machine.
    private static readonly FontOptions s_fonts = new() { Sources = new FontSources { IncludeSystemFonts = false } };

    /// <inheritdoc />
    public string Name => "xps-export";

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
        byte[] package = Export(input, scope, out int commands);
        CheckWellFormed(package);
        return new FuzzRunResult(commands, "package", Convert.ToHexString(SHA256.HashData(package)));
    }

    /// <summary>Creates an input.</summary>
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
        XpsVariant variant = (record[4] & 1) != 0 ? XpsVariant.OpenXps : XpsVariant.MsXps;
        using var presentation = Presentation.Create(s_create);
        _ = presentation.Slides.Add(presentation.Layouts[^1]);
        var defaults = new XpsExportOptions { Variant = variant, Thumbnail = null, ReuseSharedContent = (record[4] & 2) != 0 };
        XpsExportOptions options = defaults with
        {
            Rendering = defaults.Rendering with { Fonts = s_fonts },
            Runtime = defaults.Runtime with { Limits = scope.Limits, MaxDegreeOfParallelism = 1 },
        };
        using var output = new MemoryStream();
        _ = XpsExportPipeline.Export(presentation, output, options, variant, extensionMismatch: false, scope.Cancellation, _ => scene.Page);
        return output.ToArray();
    }

    private static void CheckWellFormed(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => Path.GetExtension(entry.Name) is ".fdseq" or ".fdoc" or ".fpage" or ".struct" or ".dict" or ".rels" or ".xml"))
        {
            using Stream content = entry.Open();
            using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            try
            {
                while (reader.Read())
                {
                }
            }
            catch (XmlException exception)
            {
                throw new InvalidOperationException("The part " + entry.FullName + " is not well-formed: " + exception.Message, exception);
            }
        }
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
