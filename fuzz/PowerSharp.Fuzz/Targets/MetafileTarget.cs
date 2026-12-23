// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The players of EMF, EMF+ and WMF (spec 14 TR-IMG-017) through <see cref="MetafileInterpreter"/>, with the limits of the run: any bytes give a
/// drawing, with damaged records left out, or a PowerSharp exception.
/// </summary>
internal sealed class MetafileTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(static () => [CreateEmf(CreateDrawing()), CreateEmf(CreatePlus()), CreateWmf()]);

    public string Name => "metafile";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } = [" EMF", "EMF+", "GDIC", "WMFC", "\u0001\0\0\0", "\0\0\0\u0080"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var sink = new CollectingDiagnosticsSink();
        using var blobs = new BlobStore();
        VectorImage image = MetafileInterpreter.Interpret(
            input, new MetafileOptions { Blobs = blobs, Limits = ImageLimits.From(scope.Limits), Diagnostics = sink }, scope.Cancellation);
        string text = DisplayListTextWriter.ToText(image.Content);
        string digest = string.Create(
            CultureInfo.InvariantCulture, $"{image.Size.Width:R}x{image.Size.Height:R} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}");

        // The messages tell which feature was left out and which record was damaged: new ones are new behaviour.
        string[] messages = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code + " " + diagnostic.Message).Distinct().Order(StringComparer.Ordinal)];
        string outcome = messages.Length == 0 ? TextInput.Ok : string.Join("; ", messages);
        return new FuzzRunResult(image.Content.Commands.Length, outcome, digest);
    }

    private static int F(float value)
    {
        return BitConverter.SingleToInt32Bits(value);
    }

    // A record is its type and its values; the size is put between them.
    internal static int[][] CreateDrawing()
    {
        return
        [
            [17, 8], [9, 200, 200], [11, 100, 100], [10, 0, 0], [12, 0, 0], [18, 1], [22, 0], [24, 0x0000FF],
            [38, 1, 0, 3, 3, 0xFF0000], [95, 2, 0, 0, 0, 0, 0x12200, 4, 0, 0xFF, 0, 0], [39, 3, 0, 0x00FF00, 0], [39, 4, 2, 0xFF00FF, 4],
            [37, 1], [37, 3], [43, 5, 5, 60, 40], [42, 50, 10, 90, 60], [44, 10, 10, 80, 80, 12, 12], [37, 2], [37, 4],
            [46, 10, 10, 90, 90, 90, 50, 50, 10], [47, 10, 10, 90, 90, 90, 50, 50, 10], [27, 5, 5], [54, 60, 60], [55, 10, 10, 50, 50, 50, 10, 10, 50],
            [2, 0, 0, 99, 99, 4, 10, 10, 20, 80, 80, 80, 90, 10], [3, 0, 0, 99, 99, 3, 10, 10, 90, 10, 50, 90], [86, 0, 0, 99, 99, 3, 0x000A000A, 0x000A005A, 0x005A0032],
            [8, 0, 0, 99, 99, 2, 6, 3, 3, 0, 0, 10, 0, 10, 10, 50, 50, 60, 50, 60, 60],
            [33], [35, F(0.5f), F(0.1f), 0, F(1), F(3), F(4)], [36, F(1), 0, F(0.2f), F(1), 0, 0, 2],
            [59], [27, 0, 0], [54, 50, 0], [54, 50, 50], [61], [60], [67, 1], [30, 5, 5, 95, 95], [29, 40, 40, 60, 60], [26, 3, 3], [34, -1],
            [75, 48, 1, 32, 1, 1, 16, 10, 10, 60, 60, 10, 10, 60, 60],
            [59], [43, 10, 10, 30, 30], [60], [62, 0, 0, 99, 99],
            [118, 0, 0, 99, 99, 2, 1, 0, 0, 0, 0xFF00, 0, 50, 50, 0, 0xFF00, 0, 0, 1],
            [81, 0, 0, 99, 99, 10, 10, 0, 0, 2, 2, 80, 40, 120, 16, 0, 0xCC0020, 40, 40, 40, 2, 2, 0x00200001, 0, 16, 0, 0, 0, 0, 0xFF, 0xFF00, 0xFF0000, 0],
            [76, 0, 0, 99, 99, 10, 10, 40, 40, 0xF00021, 0, 0, F(1), 0, 0, F(1), 0, 0, 0, 0, 0, 0, 0, 0],
            [82, 5, -16, 0, 0, 0, 400, 1, 0, .. new int[72]], [37, 5],
            [84, 0, 0, 99, 99, 1, F(1), F(1), 10, 50, 2, 76, 0, 0, 0, 0, 0, 80, 0x00420041, 9, 9],
            [40, 3], [70, 12, 0x2B464D45, 0, 0],
        ];
    }

    internal static int[][] CreatePlus()
    {
        const int Version = unchecked((int)0xDBC01002);
        const int Red = unchecked((int)0xFFFF0000);
        const int Blue = unchecked((int)0xFF0000FF);
        int[][] records =
        [
            [0x00014001, Version, 1, 96, 96],
            [0x01004008, Version, 4, 12, 0, F(0), F(0), F(50), F(50), Red, Blue, 0, 0, 2, F(0), F(1), F(0), F(1)],
            [0x0000400A, 0, 1, F(0), F(0), F(50), F(50)],
            [0x01014008, Version, 3, 0, 0, Red, F(20), F(20), 1, Blue, 3, F(0), F(0), F(50), F(0), F(0), F(50)],
            [0x0000400E, 1, F(0), F(0), F(50), F(50)],
            [0x01024008, Version, 1, 12, Red, Blue],
            [0x02034008, Version, 0, 0x2E, 2, F(4), 0x14, 2, 2, 1, Version, 0, Red],
            [0x0003400D, 3, F(0), F(0), F(50), F(50), F(90), F(10)],
            [0x00034012, F(10), F(200), F(0), F(0), F(50), F(50)],
            [0x03044008, Version, 4, 0, F(0), F(0), F(50), F(0), F(50), F(50), F(0), F(50), 0x03030300],
            [unchecked((int)0x80044014), Red], [0x00044015, 3], [0x03044033, 0],
            [0x04054008, Version, 2, 2, 0x10000000, F(0), F(0), F(60), F(60), 0x10000000, F(20), F(20), F(30), F(30)],
            [0x00054034, 0], [0x00004025, 1], [0x0000402D, F(5), F(5)], [0x2000402F, F(30)], [0x0000402E, F(2), F(1)],
            [0x05064008, Version, 1, 2, 1, 8, 0x0026200A, 0, Red, Blue],
            [0x0006401A, 0, 2, F(0), F(0), F(2), F(1), F(10), F(10), F(40), F(40)],
            [0x0006401B, 0, 2, F(0), F(0), F(2), F(1), 3, F(10), F(10), F(40), F(10), F(10), F(40)],
            [0x00004026, 1], [0x00004031],
            [0x06074008, Version, F(12), 2, 0, 0, 1, 65],
            [unchecked((int)0x80074036), Red, 1, 0, 1, 65, F(10), F(40)],
            [0x00034018, F(0.5f), 0, 2, 3, F(0), F(0), F(50), F(50), F(90), F(10)],
            [0x00004030, F(1)], [0x00004002],
        ];
        var comment = new List<int> { 70, 0, 0x2B464D45 };
        foreach (int[] record in records)
        {
            int size = (record.Length - 1) * 4;
            comment.AddRange([record[0], size + 12, size, .. record[1..]]);
        }

        comment[1] = (comment.Count - 2) * 4;
        return [[.. comment]];
    }

    internal static byte[] CreateEmf(int[][] records)
    {
        int[][] all =
        [
            [1, 0, 0, 99, 99, 0, 0, 2540, 2540, 0x464D4520, 0x10000, 0, 0, 10, 0, 0, 0, 1000, 1000, 254, 254],
            .. records,
            [14, 0, 16, 20],
        ];
        int[] data = [.. all.SelectMany(static record => (int[])[record[0], (record.Length + 1) * 4, .. record[1..]])];
        data[12] = data.Length * 4;
        data[13] = all.Length;
        byte[] bytes = new byte[data.Length * 4];
        for (int i = 0; i < data.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), data[i]);
        }

        return bytes;
    }

    internal static byte[] CreateWmf()
    {
        int[][] records =
        [
            [0x0103, 8], [0x020B, 0, 0], [0x020C, 100, 100], [0x02FA, 0, 2, 0, 0xFF, 0], [0x02FC, 0, 0xFF00, 0, 0], [0x012D, 0], [0x012D, 1],
            [0x041B, 50, 50, 10, 10], [0x0418, 90, 90, 40, 40], [0x061C, 10, 10, 90, 90, 5, 5], [0x0817, 10, 50, 50, 10, 90, 90, 10, 10],
            [0x081A, 10, 50, 50, 10, 90, 90, 10, 10], [0x0324, 3, 10, 10, 90, 10, 50, 90], [0x0325, 2, 10, 10, 90, 90],
            [0x0538, 2, 3, 3, 0, 0, 9, 0, 9, 9, 20, 20, 30, 20, 30, 30], [0x0214, 5, 5], [0x0213, 50, 50], [0x001E], [0x0416, 90, 90, 5, 5], [0x0127, -1],
            [0x02FB, -10, 0, 0, 0, 400, 0, 0, 0, 0, 0x7241, 0x6169, 0x006C], [0x012D, 2], [0x0209, 0xFF, 0], [0x0A32, 50, 10, 3, 0, 0x4241, 0x0043],
            [0x0521, 2, 0x4241, 60, 10],
            [0x0940, 0x20, 0xCC, 0, 0, 1, 8, 10, 10, 40, 0, 8, 0, 1, 0, 1, 1, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1, 255, 0xF0, 0],
            [0x0F43, 0x20, 0xCC, 0, 2, 2, 0, 0, 30, 30, 5, 5, 40, 0, 2, 0, 2, 0, 1, 32, 0, 0, 16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 255, 0, 0, 255, -1, 0, 9, 9],
            [0x01F0, 1], [0],
        ];
        int words = records.Sum(static record => record.Length + 2);
        int[] data =
        [
            0xCDD7, 0x9AC6, 0, 0, 0, 100, 100, 100, 0, 0, 0x5775,
            1, 9, 0x300, words + 9, 0, 4, 40, 0, 0,
            .. records.SelectMany(static record => (int[])[record.Length + 2, 0, .. record]),
        ];
        byte[] bytes = new byte[data.Length * 2];
        for (int i = 0; i < data.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), unchecked((short)data[i]));
        }

        return bytes;
    }
}
