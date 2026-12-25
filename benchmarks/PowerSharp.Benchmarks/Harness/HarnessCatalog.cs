// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Agent;
using PowerSharp.Benchmarks.Agents;
using PowerSharp.Benchmarks.Export;
using PowerSharp.Benchmarks.Formats;
using PowerSharp.Benchmarks.Load;
using PowerSharp.Benchmarks.Mcp;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.Benchmarks.Save;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>Every benchmark of this project that is on the harness.</summary>
public static class HarnessCatalog
{
    public static IReadOnlyList<IBenchmark> Create()
    {
        return
        [
            new PptxLoadBenchmark(),
            new PptxSaveUnchangedBenchmark(),
            .. PptxPartBenchmarks.Create(),
            .. EarlierEpicBenchmarks.Create(),
            .. PptxLoadBenchmarks.Create(),
            .. EncryptedLoadBenchmarks.Create(),
            .. PptxSaveBenchmarks.Create(),
            .. LegacyFormatBenchmarks.Create(),
            .. RenderBenchmarks.Create(),
            .. RichContentRenderBenchmarks.Create(),
            .. ExportBenchmarks.Create(),
            .. WebExportBenchmarks.Create(),
            .. DeckViewBenchmarks.Create(),
            .. OperationBenchmarks.Create(),
            .. VisionAndBuilderBenchmarks.Create(),
            .. McpLatencyBenchmarks.Create(),
            .. StreamingOverheadBenchmarks.Create(),
        ];
    }
}
