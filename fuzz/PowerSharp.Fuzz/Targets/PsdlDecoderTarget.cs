// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The managed decoder of the binary display list (T03.10.06, TR-DLS-004, FR-DLS-083, FR-DLS-085, FR-DLS-086):
/// <see cref="PsdlReader.Read(ReadOnlySpan{byte}, PsdlReadOptions)"/> with the limits of the run's <see cref="OperationScope"/> and a font
/// face resolver that knows every face, so that the glyph runs of a file are rebuilt too. The decoder's documented way to reject a file is
/// the <see cref="InvalidDataException"/> whose message names the error class and the byte offset; the target reports it as an outcome
/// (<c>malformed</c>, <c>unsupported-version</c>, <c>unsupported</c> or <c>limit</c>, with the bucket of the offset) and lets any other
/// exception escape as a finding.
/// </summary>
/// <remarks>
/// The seeds are the golden files of <c>tests/fixtures/psdl</c> (TR-DLS-001, TR-DLS-006), one per conformance scene, read from the
/// repository when the tool runs inside it, and a display list written by <see cref="PsdlWriter"/> with an empty page. The golden files
/// of minor versions 0 and 1 are the starting points for the mutations; a file that is longer than the input length of the run (4096
/// bytes by default) is cut by the engine, so a longer one starts the mutations from its first bytes.
/// </remarks>
internal sealed class PsdlDecoderTarget : IFuzzTarget
{
    // The location of the golden files below the repository root, and the extension of a golden file.
    private const string GoldenFolder = "tests/fixtures/psdl";
    private const string GoldenExtension = ".psdl";

    // The prefix of the message of every InvalidDataException of the decoder (PsdlReader: "PSDL <class> at byte offset <n>: <message>.").
    private const string MessagePrefix = "PSDL ";
    private const string OffsetMarker = " at byte offset ";

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    /// <inheritdoc />
    public string Name => "psdl";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        // The magic, then major 1 with minor 0, 1 and 2 (docs/formats/psdl.md section 3.1), and major 2.
        "PSDL", "PSDL\u0001\0\0\0", "PSDL\u0001\0\u0001\0", "PSDL\u0001\0\u0002\0", "PSDL\u0002\0\0\0",

        // Small little-endian counts and lengths (the dictionary is UTF-8, so it holds no byte above 0x7F; the byte mutators write those).
        "\0\0\0\0", "\u0001\0\0\0", "\u0008\0\0\0", "\u007F\0\0\0",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new PsdlReadOptions { FontFaceResolver = AnyFaceResolver.Instance, Limits = scope.Limits };
        DisplayList list;
        try
        {
            list = PsdlReader.Read(input, options);
        }
        catch (InvalidDataException e)
        {
            return new FuzzRunResult(0, Outcome(e.Message));
        }

        string text = DisplayListTextWriter.ToText(list);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        return new FuzzRunResult(list.CommandCount, TextInput.Ok, digest);
    }

    /// <summary>
    /// Gets the outcome label of a rejection from the message of the decoder: the error class, and the bucket of the byte offset
    /// (<see cref="Engine.Bucket"/>), which tells the engine how far into the file the decoder got. A message of another form is
    /// <c>invalid</c>: the labels stay a small fixed set whatever the message says.
    /// </summary>
    /// <param name="message">The message of the <see cref="InvalidDataException"/>.</param>
    /// <returns>The label.</returns>
    internal static string Outcome(string message)
    {
        string? label = null;
        if (message.StartsWith(MessagePrefix, StringComparison.Ordinal))
        {
            int end = message.IndexOf(OffsetMarker, StringComparison.Ordinal);
            if (end > 0)
            {
                label = message[MessagePrefix.Length..end] switch
                {
                    "Malformed" => "malformed",
                    "UnsupportedVersion" => "unsupported-version",
                    "Unsupported" => "unsupported",
                    "Limit" => TextInput.LimitExceeded,
                    _ => null,
                };

                if (label is not null)
                {
                    int start = end + OffsetMarker.Length;
                    int digits = 0;
                    while (start + digits < message.Length && char.IsAsciiDigit(message[start + digits]))
                    {
                        digits++;
                    }

                    if (digits > 0 && long.TryParse(message.AsSpan(start, digits), NumberStyles.None, CultureInfo.InvariantCulture, out long offset))
                    {
                        label = string.Concat(label, "@", Engine.Bucket((int)Math.Min(offset, int.MaxValue)).ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
        }

        return label ?? "invalid";
    }

    private static ReadOnlyMemory<byte>[] CreateSeeds()
    {
        List<ReadOnlyMemory<byte>> seeds = [];
        string? folder = FindGoldenFolder();
        if (folder is not null)
        {
            foreach (string file in Directory.GetFiles(folder, "*" + GoldenExtension).Order(StringComparer.Ordinal))
            {
                if (string.Equals(System.IO.Path.GetExtension(file), GoldenExtension, StringComparison.Ordinal))
                {
                    seeds.Add(File.ReadAllBytes(file));
                }
            }
        }

        // A list that the encoder writes without a command, so that the target has a seed when the tool runs outside the repository.
        var buffer = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(new DisplayListBuilder(new SizeF(100, 100)).Build(), buffer);
        seeds.Add(buffer.WrittenSpan.ToArray());
        return [.. seeds];
    }

    // Looks for tests/fixtures/psdl in the folders above the tool's assembly and above the current directory, as FuzzFolders.Find does for fuzz/.
    private static string? FindGoldenFolder()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
            {
                string candidate = System.IO.Path.Combine(directory.FullName, GoldenFolder);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>Resolves every identity to a face that reports it, so that the decoder rebuilds every glyph run of a file.</summary>
    private sealed class AnyFaceResolver : IFontFaceResolver
    {
        public static AnyFaceResolver Instance { get; } = new AnyFaceResolver();

        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            return new UnitBoxFace(identity);
        }
    }

    /// <summary>A face whose every glyph is the same box, on a uniform advance: enough for a glyph run to be built from the file.</summary>
    private sealed class UnitBoxFace : IFontFaceRef
    {
        private const int GlyphCountValue = 65536;
        private static readonly FontProgram s_program = FontProgram.Create(FontProgramFormat.TrueType, new byte[] { 0, 1, 0, 0 });
        private static readonly Path s_box = CreateBox();

        public UnitBoxFace(FontFaceIdentity identity)
        {
            Identity = identity;
        }

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => GlyphCountValue;

        public FontFaceMetrics Metrics { get; } = new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

        public FontProgram Program => s_program;

        public Path GetOutline(uint glyphId)
        {
            Require(glyphId);
            return s_box;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            Require(glyphId);
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            Require(glyphId);
            return 1f;
        }

        private static Path CreateBox()
        {
            var builder = new PathBuilder();
            builder.MoveTo(new Vector2(0.05f, 0f));
            builder.LineTo(new Vector2(0.55f, 0f));
            builder.LineTo(new Vector2(0.55f, 0.7f));
            builder.LineTo(new Vector2(0.05f, 0.7f));
            builder.Close();
            return builder.ToPath();
        }

        private static void Require(uint glyphId)
        {
            if (glyphId >= GlyphCountValue)
            {
                throw new ArgumentOutOfRangeException(nameof(glyphId), glyphId, "The glyph ID must be less than the glyph count of 65536.");
            }
        }
    }
}
