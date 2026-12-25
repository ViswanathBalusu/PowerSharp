// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Graphics;

/// <summary>T03.10.07: the binary form of the display list of the typical slide, written and read (under 0.5 ms each, NFR-DLS-002).</summary>
internal static class PsdlBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("dls.encode.typical", "graphics", static () => new Encoded(), static state =>
        {
            state.Output.ResetWrittenCount();
            PsdlWriter.Write(state.List, state.Output);
        }, "NFR-DLS-002");
        yield return Micro.Of(
            "dls.decode.typical",
            "graphics",
            static () => new Encoded(),
            static state => _ = PsdlReader.Read(state.Output.WrittenSpan, state.ReadOptions),
            "NFR-DLS-002");
    }

    // The faces of the written list, so that a read finds them without asking the computer for its fonts.
    private sealed class Faces : IFontFaceResolver
    {
        private readonly Dictionary<FontFaceIdentity, IFontFaceRef> _faces = [];

        public Faces(DisplayList list)
        {
            for (int i = 0; i < list.Resources.GlyphRunCount; i++)
            {
                IFontFaceRef face = ((GlyphRun)list.Resources.GlyphRuns[new GlyphRunId(i)]).Face;
                _faces[face.Identity] = face;
            }
        }

        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            return _faces.GetValueOrDefault(identity);
        }
    }

    private sealed class Encoded : IDisposable
    {
        private readonly Presentation _presentation = BenchmarkDeck.Create(1, seed: 1);

        public Encoded()
        {
            List = _presentation.Slides[0].BuildDisplayList();
            PsdlWriter.Write(List, Output);
            ReadOptions = new PsdlReadOptions { FontFaceResolver = new Faces(List) };
        }

        public PsdlReadOptions ReadOptions { get; }

        public DisplayList List { get; }

        public ArrayBufferWriter<byte> Output { get; } = new();

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }
}
