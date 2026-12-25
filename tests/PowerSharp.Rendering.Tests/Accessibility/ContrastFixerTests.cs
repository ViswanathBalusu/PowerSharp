// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Agent.Lint;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Accessibility;

/// <summary><c>fixContrast</c> with the measurement of the rendering package (T40.28.04), and its part of the remediation fixtures (T40.28.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-223")]
[Requirement("TR-ENH-011")]
public sealed class ContrastFixerTests
{
    [TestMethod]
    [DataRow("solid")]
    [DataRow("gradient")]
    [DataRow("picture")]
    [DataRow("slide")]
    public void TheNearestColor_IsProposedAndThenApplied(string background)
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = TextOn(deck, background);
        long version = deck.Presentation.Version;

        ApplyResult proposed = Apply(deck, new FixContrastOperation());

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.IsFalse(Data(proposed).GetProperty("applied").GetBoolean());
        JsonElement proposal = Data(proposed).GetProperty("proposals").EnumerateArray().Single();
        Assert.StartsWith(ElementRef.Of(box).ToString(), proposal.GetProperty("ref").GetString()!);
        Assert.IsLessThan(proposal.GetProperty("required").GetDouble(), proposal.GetProperty("ratio").GetDouble());
        Assert.IsGreaterThanOrEqualTo(proposal.GetProperty("required").GetDouble(), proposal.GetProperty("newRatio").GetDouble());
        Assert.HasCount(1, deck.Findings("PSL3823"));

        ApplyResult applied = Apply(deck, new FixContrastOperation { Targets = [ElementRef.Of(deck.Slide).ToString()], Apply = true });

        Assert.AreEqual(proposal.GetProperty("color").GetRawText(), Data(applied).GetProperty("proposals").EnumerateArray().Single().GetProperty("color").GetRawText());
        Assert.IsEmpty(deck.Findings("PSL3823"));
        Assert.AreEqual(0, Data(Apply(deck, new FixContrastOperation())).GetProperty("proposedCount").GetInt32());
    }

    [TestMethod]
    public void TheReport_ChangesFromFailToPass()
    {
        using var deck = new LayoutLintDeck();
        _ = TextOn(deck, "solid");
        Assert.AreEqual(AccessibilityStatus.Fail, Status(deck));

        _ = Apply(deck, new FixContrastOperation { Apply = true });

        Assert.AreEqual(AccessibilityStatus.Pass, Status(deck));
    }

    // Text of 18 points or more needs 3:1, smaller text 4.5:1.
    [TestMethod]
    [DataRow(12, 4.5)]
    [DataRow(24, 3)]
    public void LargeText_NeedsLess(double size, double required)
    {
        using var deck = new LayoutLintDeck();
        LayoutLintDeck.Color(deck.Box("aaaa", height: 40, size: size), 200, 200, 200);

        JsonElement proposal = Data(Apply(deck, new FixContrastOperation())).GetProperty("proposals").EnumerateArray().Single();

        Assert.AreEqual(required, proposal.GetProperty("required").GetDouble());
    }

    // Black on the left and white on the right: every color fails on one of them.
    [TestMethod]
    public void ABackgroundWithoutAnyRightColor_IsReportedAndTheTextStays()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaaaaaaaaaaaaaaaaaa", height: 40);
        box.Format.Fill = Gradient(0, 255);
        LayoutLintDeck.Color(box, 255, 255, 255);
        long version = deck.Presentation.Version;

        JsonElement data = Data(Apply(deck, new FixContrastOperation { Apply = true }));

        Assert.AreEqual("noColor", data.GetProperty("undecided").EnumerateArray().Single().GetProperty("reason").GetString());
        Assert.AreEqual(0, data.GetProperty("proposedCount").GetInt32());
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void OnlyTheTargets_AreChanged()
    {
        using var deck = new LayoutLintDeck();
        AutoShape first = deck.Box("aaaa");
        AutoShape second = deck.Box("aaaa", y: 200);
        LayoutLintDeck.Color(first, 200, 200, 200);
        LayoutLintDeck.Color(second, 200, 200, 200);

        _ = Apply(deck, new FixContrastOperation { Targets = [ElementRef.Of(second).ToString()], Apply = true });

        Assert.AreEqual(ElementRef.Of(first), deck.Findings("PSL3823").Single().Ref);
    }

    [TestMethod]
    public void TextThatIsLocked_IsReported()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa");
        LayoutLintDeck.Color(box, 200, 200, 200);
        box.Locks = ShapeLockFlags.EditText;

        JsonElement data = Data(Apply(deck, new FixContrastOperation { Apply = true }));

        Assert.AreEqual("locked", data.GetProperty("undecided").EnumerateArray().Single().GetProperty("reason").GetString());
    }

    [TestMethod]
    public void WithoutTheLayoutServices_ItIsRefused()
    {
        using var deck = new LayoutLintDeck();

        ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(deck.Presentation, [new FixContrastOperation()], new ApplyOptions { Layout = new LayoutServices() });

        Assert.AreEqual("PSA2401", result.Errors.Single().Code);
    }

    // White text on a middle gray that comes from a shape behind the box: the color that the rule suggests has to work on that gray, not on the old color of the text.
    [TestMethod]
    [Requirement("FR-AIX-051")]
    public void TheSuggestionOfTheRule_IsCheckedAgainstTheBackground()
    {
        using var deck = new LayoutLintDeck();
        AutoShape panel = deck.Slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(50, 50, 400, 200));
        panel.Format.Fill = LayoutLintDeck.Solid(150, 150, 150);
        LayoutLintDeck.Color(deck.Box("aaaa", size: 12), 255, 255, 255);

        _ = deck.FixAndRecheck("PSL3823");
    }

    private static AutoShape TextOn(LayoutLintDeck deck, string background)
    {
        if (background == "picture")
        {
            using var png = new MemoryStream();
            using (var image = RasterImage.Create(8, 8, PixelFormat.Rgba32))
            {
                for (int y = 0; y < 8; y++)
                {
                    image.GetRowSpan(y).Fill(255);
                }

                image.Encode(png, new PngEncoderOptions());
            }

            _ = deck.Slide.Shapes.Shapes.AddPicture(deck.Presentation.Images.Add(png.ToArray()).Reference, FitTestDeck.Bounds(90, 90, 240, 60), PictureFit.Stretch);
        }

        AutoShape box = deck.Box("aaaaaaaa", height: 40, size: 12);
        box.Format.Fill = background switch
        {
            "solid" => LayoutLintDeck.Solid(20, 40, 90),
            "gradient" => Gradient(200, 255),
            _ => box.Format.Fill,
        };
        (byte r, byte g, byte b) = background == "solid" ? ((byte)60, (byte)80, (byte)130) : ((byte)220, (byte)220, (byte)220);
        LayoutLintDeck.Color(box, r, g, b);
        return box;
    }

    private static GradientFill Gradient(byte from, byte to)
    {
        return new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(from, from, from)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(to, to, to))], new LinearShading(Angle.FromDegrees(0), null), null, TileFlip.None, null);
    }

    private static AccessibilityStatus Status(LayoutLintDeck deck)
    {
        AccessibilityReport report = new AccessibilityReporter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(deck.Measurement)).Build()).Create(deck.Presentation);
        return report.Criteria.Single(static result => result.Id == "1.4.3").Status;
    }

    private static ApplyResult Apply(LayoutLintDeck deck, FixContrastOperation operation)
    {
        ApplyResult result = deck.Apply([operation]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }

    private static JsonElement Data(ApplyResult result)
    {
        return result.Operations[0].Data ?? throw new InvalidOperationException("The result has no data.");
    }
}
