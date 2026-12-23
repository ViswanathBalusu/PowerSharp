// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// One metafile format each (spec 14 TR-IMG-017, FR-IMG-703, T14.27.02): EMF, EMF+ and WMF drawings with the record mutator of the format, run as
/// <see cref="MetafileTarget"/> under the limits of the <c>Untrusted</c> preset. The EMF+ seeds hold saves, containers and a metafile inside a
/// metafile, which the mutator repeats, so the nesting limits are exercised.
/// </summary>
internal sealed class MetafileFormatTarget : IFuzzTarget
{
    /// <summary>The number of metafiles inside each other in the nested seed.</summary>
    internal const int NestedDepth = 12;

    private readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> _seeds;

    private MetafileFormatTarget(string name, Func<IReadOnlyList<ReadOnlyMemory<byte>>> seeds, params string[] dictionary)
    {
        Name = name;
        _seeds = new Lazy<IReadOnlyList<ReadOnlyMemory<byte>>>(seeds);
        Dictionary = dictionary;
    }

    public string Name { get; }

    public FuzzInputFormat InputFormat => FuzzInputFormat.Metafile;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => _seeds.Value;

    public IReadOnlyList<string> Dictionary { get; }

    public bool CheckDeterminism => true;

    public static MetafileFormatTarget Emf()
    {
        return new("metafile-emf", static () => [MetafileTarget.CreateEmf(MetafileTarget.CreateDrawing())], " EMF", "GDIC", "BEGINGROUP");
    }

    public static MetafileFormatTarget EmfPlus()
    {
        return new(
        "metafile-emfplus",
        static () => [MetafileTarget.CreateEmf(MetafileTarget.CreatePlus()), Nested(NestedDepth)],
        " EMF", "EMF+", "\u0002\u0010\u00c0\u00db", "\b@", "\u001a@", "%@", "&@", "'@", "(@");
    }

    public static MetafileFormatTarget Wmf()
    {
        return new("metafile-wmf", static () => [MetafileTarget.CreateWmf()], "\u00d7\u00cd\u00c6\u009a", "WMFC", "\u0001\0\t\0");
    }

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return new MetafileTarget().Run(input, scope);
    }

    /// <summary>An EMF+ drawing that draws a metafile that draws a metafile, <paramref name="depth"/> levels in all.</summary>
    internal static byte[] Nested(int depth)
    {
        byte[] drawing = MetafileTarget.CreateEmf(MetafileTarget.CreatePlus());
        for (int level = 1; level < depth; level++)
        {
            var data = new MemoryStream();
            var writer = new BinaryWriter(data, Encoding.UTF8);

            // An image object that is a metafile (type 3, EMF), then a draw of it into a rectangle.
            writer.Write(unchecked((int)0xDBC01002));
            writer.Write(2);
            writer.Write(3);
            writer.Write(drawing.Length);
            writer.Write(drawing);
            writer.Write(new byte[(4 - (drawing.Length % 4)) % 4]);
            int[] body = [.. Enumerable.Range(0, (int)data.Length / 4).Select(i => BitConverter.ToInt32(data.GetBuffer(), i * 4))];
            int[] draw =
            [
                0, 2, BitConverter.SingleToInt32Bits(0), BitConverter.SingleToInt32Bits(0), BitConverter.SingleToInt32Bits(100),
                BitConverter.SingleToInt32Bits(100), BitConverter.SingleToInt32Bits(0), BitConverter.SingleToInt32Bits(0),
                BitConverter.SingleToInt32Bits(90), BitConverter.SingleToInt32Bits(90),
            ];
            List<int> comment =
            [
                70, 0, 0x2B464D45,
                0x00014001, 28, 16, unchecked((int)0xDBC01002), 1, 96, 96,
                0x05004008, (body.Length * 4) + 12, body.Length * 4, .. body,
                0x0000401A, (draw.Length * 4) + 12, draw.Length * 4, .. draw,
                0x00004002, 12, 0,
            ];
            comment[1] = (comment.Count - 2) * 4;
            drawing = MetafileTarget.CreateEmf([[.. comment]]);
        }

        return drawing;
    }
}
