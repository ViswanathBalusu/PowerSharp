// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Localization;
using PowerSharp.SecurityScanning;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// T40.38.06: the XLIFF export of a deck of 100 slides (under 200 ms, NFR-ENH-007) and its security scan (under 300 ms, NFR-ENH-008). The bound
/// of 64 KiB read per embedded object is not measured here; this deck has none.
/// </summary>
internal static class XliffScanBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("enh.xliff.export.100", "enhancements", Deck, static presentation => presentation.ExportXliff(Stream.Null, XliffOptions.Default), "NFR-ENH-007");
        yield return Micro.Of("enh.scan.100", "enhancements", Deck, static presentation => _ = presentation.ScanSecurity(), "NFR-ENH-008");
    }

    private static Presentation Deck()
    {
        return BenchmarkDeck.Create(100, seed: 1);
    }
}
