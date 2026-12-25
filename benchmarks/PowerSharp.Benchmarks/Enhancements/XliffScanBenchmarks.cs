// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.CorpusGen;
using PowerSharp.Localization;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SecurityScanning;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// T40.38.06: the XLIFF export of a deck of 100 slides (under 200 ms, NFR-ENH-007) and its security scan (under 300 ms, NFR-ENH-008).
/// <c>enh.scan.objects.100</c> is the scan of the loaded file with an embedded object of 1 MB on every tenth slide; the ID of its input has the most bytes that the scan
/// read of one of them, of which 64 KiB are allowed.
/// </summary>
internal static class XliffScanBenchmarks
{
    private const int ObjectBytes = 1_000_000;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("enh.xliff.export.100", "enhancements", Deck, static presentation => presentation.ExportXliff(Stream.Null, XliffOptions.Default), "NFR-ENH-007");
        yield return new Case<Presentation>(
            static () => Micro.Describe("enh.scan.100", "enhancements", "NFR-ENH-008"), Deck, static presentation => _ = presentation.ScanSecurity(), before: Input.ChangeSharedContent);

        long largest = 0;
        yield return new Case<Loaded>(
            () => new BenchmarkDescriptor(
                "enh.scan.objects.100", "enhancements", "M", string.Create(CultureInfo.InvariantCulture, $"built:10-objects;{largest}-bytes-of-{64 * 1024}"), "not-hashed", ["NFR-ENH-008"]),
            () =>
            {
                byte[] file = CreateObjects();
                using var source = new EntryReadCounter(file, static name => name.StartsWith("ppt/embeddings/", StringComparison.Ordinal));
                using var presentation = Presentation.Load(source);
                source.Restart();
                _ = presentation.ScanSecurity();
                largest = source.Entries == 10 ? source.Largest : throw new InvalidOperationException("The deck does not have its objects.");
                return new Loaded(file);
            },
            static loaded => _ = loaded.Presentation!.ScanSecurity(),
            before: static loaded => loaded.Presentation = Presentation.Load(loaded.File),
            after: static loaded => loaded.Presentation?.Dispose());
    }

    private static Presentation Deck()
    {
        return BenchmarkDeck.Create(100, seed: 1);
    }

    private static byte[] CreateObjects()
    {
        using Presentation presentation = Deck();
        for (int i = 0; i < presentation.Slides.Count; i += 10)
        {
            // Numbers without a pattern, which do not get smaller in the file. The first byte is of no known kind of file.
            byte[] data = new byte[ObjectBytes];
            uint state = (uint)i + 1;
            for (int k = 1; k < data.Length; k++)
            {
                state = (state * 1_664_525) + 1_013_904_223;
                data[k] = (byte)(state >> 24);
            }

            _ = presentation.Slides[i].Shapes.Shapes.AddOleObject(
                new OleEmbeddingRequest(data, "data.bin"), new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(60), Length.FromPoints(60)));
        }

        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }

    private sealed class Loaded(byte[] file)
    {
        public byte[] File { get; } = file;

        public Presentation? Presentation { get; set; }
    }
}
