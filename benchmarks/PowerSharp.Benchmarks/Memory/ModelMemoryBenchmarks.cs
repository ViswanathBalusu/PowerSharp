// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Benchmarks.Memory;

/// <summary>
/// T35.07.01: what a deck of each size class keeps in memory after it was loaded, next to the size of its XML parts (NFR-NFR-100), and what its model keeps for each shape once every slide was
/// read (NFR-NFR-101). The operation is loading and reading; the figures are read once after it, when no other deck is open.
/// </summary>
internal static class ModelMemoryBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        return Enum.GetValues<SizeClass>().Select(static size => new ModelMemory(size));
    }

    private sealed class ModelMemory(SizeClass size) : IBenchmark
    {
        // The text of a shape has a budget of its own, 4 bytes for each character.
        private const int BytesPerCharacter = 4;

        private readonly Input _deck = Input.Deck(size);

        public BenchmarkDescriptor Descriptor => _deck.Describe("memory.model." + _deck.SizeClass, "memory", "NFR-NFR-100", "NFR-NFR-101");

        public void Setup(int degreeOfParallelism)
        {
            _ = _deck.Bytes;
        }

        public void Run(int worker)
        {
            using var presentation = Presentation.Load(_deck.Bytes);
            _ = Count(presentation);
        }

        public IReadOnlyDictionary<string, double> Measure()
        {
            // The bytes of the file are there before and after, and so are the caches that the process keeps after the first deck: neither belongs to the deck.
            long before = RetainedMemory.Read();
            using var presentation = Presentation.Load(_deck.Bytes);
            long loaded = RetainedMemory.Read() - before;
            (long shapes, long characters) = Count(presentation);
            long read = RetainedMemory.Read() - before;
            GC.KeepAlive(presentation);
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["heapAfterLoadBytes"] = loaded,
                ["heapAfterReadingBytes"] = read,
                ["xmlPartsBytes"] = XmlBytes(_deck.Bytes),
                ["shapes"] = shapes,
                ["textCharacters"] = characters,

                // All that the deck keeps, its masters, theme, pictures' entries and charts too, divided by its shapes: the memory of a shape is not more than this.
                ["modelPerShapeBytes"] = (double)(read - (BytesPerCharacter * characters)) / shapes,
            };
        }

        // Reading a slide builds its model.
        private static (long Shapes, long Characters) Count(Presentation presentation)
        {
            long shapes = 0;
            long characters = 0;
            foreach (Slide slide in presentation.Slides)
            {
                foreach (Shape shape in slide.Shapes.Descendants())
                {
                    shapes++;
                    characters += (shape as AutoShape)?.TextBody?.Paragraphs.Sum(static paragraph => paragraph.Text.Length) ?? 0;
                }
            }

            return (shapes, characters);
        }

        private static long XmlBytes(byte[] deck)
        {
            using var package = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
            return package.Entries
                .Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                .Sum(static entry => entry.Length);
        }
    }
}
