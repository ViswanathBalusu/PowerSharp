// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Reporting;
using PresentationLoadOptions = PowerSharp.LoadOptions;
using PresentationSaveOptions = PowerSharp.SaveOptions;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>The two chains of FR-TST-096 with the library itself, over a deck that the library made (T36.25.01).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-096")]
public sealed class CrossFormatRoundTripTests
{
    private const string LogVariable = "POWERSHARP_HARNESS_LOGS";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    // The chains run, twice with the same bytes, and the losses that a step reports are named by the rules, which count what they accept. That the profiles cover every difference of a real chain is
    // not claimed: the writers of PPT and ODP state inherited text properties explicitly, for which chapters 22 and 23 have no normalization yet.
    [TestMethod]
    [DataRow("pptx-ppt", "NR-22-02")]
    [DataRow("pptx-odp", "NR-23-01")]
    public void ReportedLosses_AreCountedByTheRulesThatNameThem(string profile, string counted)
    {
        var rules = CrossFormatProfile.Load(profile);
        CrossFormatReport report = new CrossFormatRoundTrip(Steps(profile == "pptx-ppt" ? DocumentFormat.Ppt : DocumentFormat.Odp), rules).RunFiles(new KeyValuePair<string, byte[]>("generated-deck", BuildDeck()));

        CrossFormatFileResult file = report.Files.Single();
        TestContext.WriteLine(report.ToString());
        TestContext.WriteLine(string.Join('\n', file.ReportedLosses));
        Assert.IsFalse(file.Result.Failures.Any(static failure => failure.RuleId is "PSH-RT-006" or "PSH-RT-008" or "PSH-RT-009"), report.ToString());
        foreach (string loss in file.ReportedLosses)
        {
            Assert.IsTrue(rules.Rules.Any(rule => rule.Explains(loss)), "No rule names " + loss);
        }

        // The dashboard of the night shows the log (T36.25.03).
        if (Environment.GetEnvironmentVariable(LogVariable) is { Length: > 0 } folder)
        {
            string version = typeof(Presentation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
            SarifLog.Create(report.ToSarif(new Dictionary<string, string> { ["PowerSharp"] = version })).WriteTo(Path.Combine(folder, "crossformat-" + profile + ".sarif"));
        }

        // PPT has no glow, and ODF no theme.
        Assert.IsTrue(report.LossesByRule.ContainsKey(counted), report.ToString());
    }

    private static FormatConversion[] Steps(DocumentFormat middle)
    {
        string name = middle == DocumentFormat.Ppt ? "ppt" : "odp";
        return
        [
            new("pptx", name, (input, losses) =>
            {
                var collector = new ConversionReportCollector();
                using var presentation = Presentation.Load(new MemoryStream(input), new PresentationLoadOptions { Format = DocumentFormat.Pptx });
                byte[] output = Save(presentation, middle, new PresentationSaveOptions { Ppt = new PptSaveOptions { ReportCollector = collector }, Odp = new OdpSaveOptions { ReportCollector = collector } });
                foreach (ConversionLoss loss in collector.Report?.Losses ?? [])
                {
                    losses.Add(loss.Code + ":" + loss.Feature);
                }

                return output;
            }),
            new(name, "pptx", (input, _) =>
            {
                using var presentation = Presentation.Load(new MemoryStream(input), new PresentationLoadOptions { Format = middle });
                return Save(presentation, DocumentFormat.Pptx, new PresentationSaveOptions());
            }),
        ];
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, PresentationSaveOptions options)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format, options);
        return output.ToArray();
    }

    private static byte[] BuildDeck()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(1)), "Text");
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(10, 120, 200));
        shape.Format.Effects = new EffectList { Glow = new Glow(ColorSpec.FromSrgb(255, 200, 0), Length.FromPoints(8)) };
        return Save(presentation, DocumentFormat.Pptx, new PresentationSaveOptions());
    }
}
