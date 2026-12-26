// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Agent;
using PowerSharp.Benchmarks.Agents;
using PowerSharp.Benchmarks.Diagnostics;
using PowerSharp.Benchmarks.Enhancements;
using PowerSharp.Benchmarks.Export;
using PowerSharp.Benchmarks.Formats;
using PowerSharp.Benchmarks.Graphics;
using PowerSharp.Benchmarks.Import;
using PowerSharp.Benchmarks.Limits;
using PowerSharp.Benchmarks.Load;
using PowerSharp.Benchmarks.Mcp;
using PowerSharp.Benchmarks.Memory;
using PowerSharp.Benchmarks.Native;
using PowerSharp.Benchmarks.Packaging;
using PowerSharp.Benchmarks.Progress;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.Benchmarks.Resources;
using PowerSharp.Benchmarks.Save;
using PowerSharp.Benchmarks.Scaling;
using PowerSharp.Benchmarks.Telemetry;
using PowerSharp.Benchmarks.Text;
using PowerSharp.Benchmarks.Values;
using PowerSharp.Benchmarks.Vba;
using PowerSharp.Benchmarks.Web;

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
            .. TextBudgetBenchmarks.Create(),
            .. TextBenchmarks.Create(),
            .. PptxLoadBenchmarks.Create(),
            .. EncryptedLoadBenchmarks.Create(),
            .. PptxSaveBenchmarks.Create(),
            .. LegacyFormatBenchmarks.Create(),
            .. RenderBenchmarks.Create(),
            .. RichContentRenderBenchmarks.Create(),
            .. NativeCopyBenchmarks.Create(),
            .. ExportBenchmarks.Create(),
            .. WebExportBenchmarks.Create(),
            .. DeckViewBenchmarks.Create(),
            .. DescribeBudgetBenchmarks.Create(),
            .. OperationBenchmarks.Create(),
            .. ApplyBudgetBenchmarks.Create(),
            .. VisionAndBuilderBenchmarks.Create(),
            .. McpLatencyBenchmarks.Create(),
            .. StreamingOverheadBenchmarks.Create(),
            .. ValueCodecBenchmarks.Create(),
            .. ColorBenchmarks.Create(),
            .. DeterministicMathBenchmarks.Create(),
            .. DiagnosticsBenchmarks.Create(),
            .. OverheadBenchmarks.Create(),
            .. BudgetBenchmarks.Create(),
            .. MonitoredStreamBenchmarks.Create(),
            .. ProgressBenchmarks.Create(),
            .. ResolutionBenchmarks.Create(),
            .. ZipBenchmarks.Create(),
            .. CfbBenchmarks.Create(),
            .. DetectionBenchmarks.Create(),
            .. XmlStackBenchmarks.Create(),
            .. DisplayListBuildBenchmarks.Create(),
            .. PsdlBenchmarks.Create(),
            .. DiffBenchmarks.Create(),
            .. BindBenchmarks.Create(),
            .. InspectSanitizeBenchmarks.Create(),
            .. VbaBenchmarks.Create(),
            .. RenderCacheBenchmarks.Create(),
            .. ImagingBenchmarks.Create(),
            .. MarkdownImportBenchmarks.Create(),
            .. HtmlImportBenchmarks.Create(),
            .. XliffScanBenchmarks.Create(),
            .. StateUpdateBenchmarks.Create(),
            .. RunStartBenchmarks.Create(),
            .. CanvasBenchmarks.Create(),
            .. WebExportBudgetBenchmarks.Create(),
            .. SmartArtBenchmarks.Create(),
            .. TableBenchmarks.Create(),
            .. ChartModelBenchmarks.Create(),
            .. ModelMemoryBenchmarks.Create(),
            .. BatchScalingBenchmarks.Create(),
        ];
    }
}
