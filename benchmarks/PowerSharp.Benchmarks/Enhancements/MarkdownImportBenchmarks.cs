// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Import.Markdown;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>T40.38.05: the import of a Markdown document of 50 slides without pictures (under 100 ms, NFR-ENH-006).</summary>
internal static class MarkdownImportBenchmarks
{
    private const int Slides = 50;

    public static IEnumerable<IBenchmark> Create()
    {
        var text = new StringBuilder();
        for (int i = 1; i <= Slides; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"## Results of region {i}\n\nRevenue grew in **region {i}** this year.\n\n- Sales are up\n- Costs are *down*\n  - mostly travel\n\n| Quarter | Value |\n| --- | --- |\n| Q1 | {i} |\n\n");
        }

        string markdown = text.ToString();
        yield return Micro.Of("enh.markdown.import.50", "enhancements", () =>
        {
            using Presentation presentation = MarkdownImporter.Import(markdown).Presentation!;
            if (presentation.Slides.Count < Slides)
            {
                throw new InvalidOperationException("The import made too few slides.");
            }
        }, "NFR-ENH-006");
    }
}
