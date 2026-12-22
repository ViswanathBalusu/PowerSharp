// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>The diagrams of the corpus, laid out without their drawings, have the shapes of the drawings that PowerPoint saved (T18.18.08).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-186")]
[Requirement("TR-SMA-005")]
public sealed class CorpusLayoutTests
{
    // docs/smartart/engine-notes.md says what is different in each. PowerPoint saved an empty drawing for the first line of them.
    private static readonly string[] s_known =
    [
        "r6-base", "r7-rootrev", "r7-itemvars", "r7-newvar", "r7-dropvar",
        "pictures", "r4-lbl1", "r4-lbl2", "r8-asst",
        "r6-sty1",
        "r9-org",
    ];

    [TestMethod]
    [Timeout(60_000)]
    [DataRow("smartart:row")]
    [DataRow("smartart:position")]
    [DataRow("smartart:pictures")]
    [DataRow("smartart:build")]
    public void Layout_GivesTheDrawingOfPowerPoint(string tag)
    {
        CorpusFile[] files = [.. Corpus.Query("format:pptx and " + tag).Where(static file => file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck tagged " + tag + " (not added to the manifests, or corpus fetch has not run).");
        }

        var wrong = new List<string>();
        foreach (CorpusFile file in files)
        {
            using var presentation = Presentation.Load(new MemoryStream(file.ReadAllBytes(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
            foreach (SmartArtFrame frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<SmartArtFrame>())
            {
                if (frame.Diagram.Drawing is not { } drawing || frame.Diagram.Definitions?.Layout is not { } layout)
                {
                    continue;
                }

                string name = layout.UniqueId[(layout.UniqueId.LastIndexOf('/') + 1)..];
                OracleShape[] expected = [.. drawing.Shapes.Select(Read)];
                frame.Diagram.Load(null);
                OracleReport report = Compare(frame, expected, presentation.Masters[0].Theme.Fonts.Minor.Latin.Typeface);
                if (!report.Passes && !s_known.Contains(name))
                {
                    wrong.Add(name + ": " + report);
                }
            }
        }

        Assert.IsEmpty(wrong, string.Join("\n\n", wrong));
    }

    private static OracleReport Compare(SmartArtFrame frame, OracleShape[] expected, string? font)
    {
        Size2D size = frame.GetLocalToSlideTransform().LocalSize;
        SmartArtLayoutEngine.Result result = SmartArtLayoutEngine.Run(
            frame.Diagram, size.Width, size.Height, static () => SharedFonts.Provider, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        bool hasFont = font is not null && SharedFonts.Provider.Resolve(new FontRequest(font)).Face?.FamilyName == font;
        return LayoutOracle.Compare(expected, LayoutOracle.Read(result.Shapes), Math.Max(size.Width.Emu, size.Height.Emu), hasFont);
    }

    private static OracleShape Read(SmartArtDrawingShape shape)
    {
        DeclaredTransform transform = shape.Properties!.Transform!;
        (double? first, double? bullet) = (null, null);
        foreach (Paragraph paragraph in shape.Text?.Paragraphs ?? [])
        {
            if (paragraph.Items.OfType<Run>().FirstOrDefault(static run => run.Text.Length > 0)?.Properties.Size is { } size)
            {
                double points = size.Emu / 12700.0;
                if (paragraph.Properties.Bullet is Bullet.Character or Bullet.AutoNumber || paragraph.Properties.Indent is { Emu: < 0 })
                {
                    bullet ??= points;
                }
                else
                {
                    first ??= points;
                }
            }
        }

        return new OracleShape(
            shape.Name ?? shape.ModelId,
            shape.Properties.Geometry is PresetGeometry preset ? PresetShapeTokens.ToToken(preset.Preset) : "custom",
            transform.Offset!.Value.X.Emu,
            transform.Offset.Value.Y.Emu,
            transform.Extent!.Value.Width.Emu,
            transform.Extent.Value.Height.Emu,
            transform.Rotation?.Degrees ?? 0,
            first,
            bullet);
    }
}
