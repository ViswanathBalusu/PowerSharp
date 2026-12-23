// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.Formatting;

/// <summary>The limits of spec 10 section 8 (T10.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-300")]
[Requirement("FR-FMT-305")]
public sealed class FormattingLimitTests
{
    [TestMethod]
    public void TheLimits_HaveTheDefaultsOfTheChapter()
    {
        ResourceLimits limits = ResourceLimits.Server;

        Assert.AreEqual(1024, limits.MaxGradientStops);
        Assert.AreEqual(256, limits.MaxCustomDashStops);
        Assert.AreEqual(64, limits.MaxImageEffectsPerBlip);
        Assert.AreEqual(32, limits.MaxEffectDagDepth);
        Assert.AreEqual(500d, limits.MaxEffectRadiusPoints);
        Assert.IsGreaterThan(0L, limits.MaxImagePixels);
    }

    [TestMethod]
    public void AGradientWithMoreStopsThanTheLimit_KeepsThemAllAndReportsTheClamp()
    {
        byte[] deck = DeckWithGradient();

        (Presentation within, List<DiagnosticCode> quiet) = Load(deck, ResourceLimits.Server);
        using (within)
        {
            Assert.IsEmpty(quiet.Where(static code => code.ToString() == "PS1007").ToList());
        }

        (Presentation over, List<DiagnosticCode> reported) = Load(deck, ResourceLimits.Server with { MaxGradientStops = 2 });
        using (over)
        {
            Assert.Contains("PS1007", reported.Select(static code => code.ToString()).ToList());
            Assert.HasCount(3, FillOf(over).Stops);
        }
    }

    [TestMethod]
    public void AScRgbComponentThatIsNotFinite_ReadsAsZeroWithPS1007()
    {
        byte[] deck = Rewrite(DeckWithGradient(), "<a:srgbClr val=\"010000\"/>", "<a:scrgbClr r=\"NaN\" g=\"50000\" b=\"0\"/>");

        (Presentation presentation, List<DiagnosticCode> reported) = Load(deck, ResourceLimits.Server);
        using (presentation)
        {
            ScRgbOf(FillOf(presentation).Stops[0].Color, 0, 50_000);
            Assert.Contains("PS1007", reported.Select(static code => code.ToString()).ToList());
        }
    }

    private static void ScRgbOf(ColorSpec color, int red, int green)
    {
        Assert.AreEqual(red, color.ScRgb.R.Units);
        Assert.AreEqual(green, color.ScRgb.G.Units);
    }

    private static GradientFill FillOf(Presentation presentation)
    {
        return (GradientFill)presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Last().Format.Fill!;
    }

    private static byte[] DeckWithGradient()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(default, "x");
        box.Format.Fill = new GradientFill(
            [
                new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(1, 0, 0)),
                new GradientStop(Ratio.FromPercent(50), ColorSpec.FromSrgb(2, 0, 0)),
                new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(3, 0, 0)),
            ],
            null,
            null,
            TileFlip.None,
            null);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] Rewrite(byte[] package, string from, string to)
    {
        using var buffer = new MemoryStream();
        buffer.Write(package);
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.Entries.Single(static part => part.FullName == "ppt/slides/slide1.xml");
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            xml = xml.Replace("<a:srgbClr val=\"010000\" />", from).Replace(from, to);
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return buffer.ToArray();
    }

    private static (Presentation Presentation, List<DiagnosticCode> Codes) Load(byte[] deck, ResourceLimits limits)
    {
        var codes = new List<DiagnosticCode>();
        var presentation = Presentation.Load(deck, new LoadOptions
        {
            Format = DocumentFormat.Pptx,
            Limits = limits,
            Diagnostics = DiagnosticsOptions.Default with
            {
                Sink = DiagnosticsSinks.Callback(diagnostic =>
                {
                    codes.Add(diagnostic.Code);
                    return DiagnosticAction.Continue;
                }),
            },
        });
        _ = FillOf(presentation);
        return (presentation, codes);
    }
}
