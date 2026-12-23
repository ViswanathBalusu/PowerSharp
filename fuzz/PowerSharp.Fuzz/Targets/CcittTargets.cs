// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The CCITT decoder (spec 14 TR-IMG-017, T14.27.03) with parameters from the input: six bytes give K, the columns, the rows, the flags and the
/// tolerated damaged rows, the rest is the stream. The limits are those of the <c>Untrusted</c> preset with a lower pixel count.
/// </summary>
internal sealed class CcittTarget : IFuzzTarget
{
    private const int HeaderBytes = 6;

    public string Name => "ccitt";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // Group 4, 16 columns: white rows and the end of the block.
        new byte[] { 0, 16, 0, 4, 0x08, 0, 0xF0, 0x01, 0x00, 0x10 },

        // Group 3 one-dimensional and mixed, with EOL before the rows.
        new byte[] { 1, 8, 0, 2, 0x18, 1, 0x00, 0x19, 0x80, 0x0C, 0xC0 },
        new byte[] { 2, 24, 0, 0, 0x08, 2, 0x00, 0x1D, 0x40, 0x06, 0xA8, 0x00, 0x80, 0x08, 0x00, 0x80 },

        // Modified Huffman rows as TIFF compression 2 writes them.
        new byte[] { 1, 0xC0, 0x06, 0, 0x20, 0, 0x4D, 0x9A, 0x80, 0x35, 0x14 },
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["\0\u0001", "\0\u0010\u0001", "\u00ff\u00ff", "\0\0", "\u0001\u0001"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Span<byte> header = stackalloc byte[HeaderBytes];
        input[..Math.Min(input.Length, HeaderBytes)].CopyTo(header);
        var limits = ImageLimits.From(scope.Limits);
        int columns = BinaryPrimitives.ReadUInt16LittleEndian(header[1..]) % (limits.MaxDimension + 1);
        int flags = header[4];
        var parameters = new CcittFaxParameters(
            K: (header[0] % 3) - 1,
            Columns: Math.Max(1, columns),
            Rows: header[3],
            EncodedByteAlign: (flags & 1) != 0,
            BlackIs1: (flags & 2) != 0,
            EndOfBlock: (flags & 8) != 0,
            EndOfLine: (flags & 16) != 0,
            DamagedRowsBeforeError: header[5],
            ByteAlignedRowsWithoutEol: (flags & 32) != 0,
            LeastSignificantBitFirst: (flags & 64) != 0);
        var options = new DecodeOptions { Limits = limits with { MaxPixels = Math.Min(limits.MaxPixels, 1 << 22), Action = LimitAction.Fail } };
        Bitonal image = CcittFax.Decode(input[Math.Min(input.Length, HeaderBytes)..], parameters, scope.Cancellation, options);
        string digest = string.Create(CultureInfo.InvariantCulture, $"{image.Width}x{image.Height} {Convert.ToHexString(SHA256.HashData(image.Rows))}");
        return new FuzzRunResult(image.Height, TextInput.Ok, digest);
    }
}
