// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Testing.Visual.Pages;

namespace PowerSharp.Export.Xps.Tests.Visual;

/// <summary>
/// Draws the pages of an XPS package with the consumer of TR-XPS-010 that has a command line: MuPDF, for both variants (T28.12.01). <c>POWERSHARP_MUTOOL</c> names the program; without it
/// <c>PATH</c> is searched. WPF on the Windows runner waits for a decision (D-071), and the XPS Viewer of Windows is checked by hand.
/// </summary>
internal sealed class XpsConsumerRenderers
{
    private readonly ViewerProgram _program;

    private XpsConsumerRenderers(ViewerProgram program)
    {
        _program = program;
    }

    /// <summary>Gets the renderer; the test is inconclusive when MuPDF is not installed.</summary>
    public static XpsConsumerRenderers Require()
    {
        return new XpsConsumerRenderers(ViewerProgram.Require("POWERSHARP_MUTOOL", "mutool"));
    }

    /// <summary>Draws every page, by default at the resolution of RR-XPS-001.</summary>
    /// <param name="package">The package.</param>
    /// <param name="variant">Its variant, which decides the extension of the file.</param>
    /// <param name="pages">The number of pages that it has.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The pages in order.</returns>
    public async Task<IReadOnlyList<RgbaImage>> RenderAsync(byte[] package, XpsVariant variant, int pages, CancellationToken ct, int dpi = VisualPages.Dpi)
    {
        using var folder = new TestTempDirectory();
        string input = Path.Combine(folder.Path, variant == XpsVariant.OpenXps ? "file.oxps" : "file.xps");
        await File.WriteAllBytesAsync(input, package, ct);
        string resolution = dpi.ToString(CultureInfo.InvariantCulture);
        _ = await _program.RunAsync(["draw", "-q", "-r", resolution, "-c", "rgb", "-o", Path.Combine(folder.Path, "page-%d.png"), input], ct);
        Assert.HasCount(pages, Directory.GetFiles(folder.Path, "*.png"), "MuPDF drew another number of pages.");
        var images = new List<RgbaImage>(pages);
        foreach (int page in Enumerable.Range(1, pages))
        {
            images.Add(TestPng.Read(await File.ReadAllBytesAsync(Path.Combine(folder.Path, string.Create(CultureInfo.InvariantCulture, $"page-{page}.png")), ct)).Over(255));
        }

        return images;
    }
}
