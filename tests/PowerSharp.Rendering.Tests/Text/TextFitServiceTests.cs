// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The recomputation of autofit at save and on demand (T12.10.04). Lines are 24 pt high at 20 pt; a shape gets 1.009765625 times the size that its text needs.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextFitServiceTests
{
    private const double Factor = 1.009765625;

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Apply_WritesNormalAutofitOfEditedBodies()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal());
        TextBody fits = deck.AddTextBox("a", autofit: new Autofit.Normal(Ratio.FromPercent(40), Ratio.FromPercent(20)));
        TextBody none = deck.AddTextBox("a\nb", autofit: new Autofit.None());

        TextFitReport report = Apply(deck);

        // Two lines at 92.5 % have the size 19 pt and are 45.6 pt high.
        Assert.AreEqual(new TextFitReport(2, 2), report);
        Assert.AreEqual(new Autofit.Normal(Ratio.FromPercent(92.5)), body.Properties.Autofit);
        Assert.AreEqual(new Autofit.Normal(), fits.Properties.Autofit);
        Assert.IsFalse(body.IsLayoutDirty || fits.IsLayoutDirty);
        Assert.IsTrue(none.IsLayoutDirty);
        Assert.AreEqual(new TextFitReport(0, 0), Apply(deck));
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Apply_DoesNotCountAsAnEditButIsSeenByEffectiveValues()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal());
        _ = deck.Presentation.EnableHistory(HistoryOptions.Default);
        _ = body.AddParagraph("c");
        long version = deck.Presentation.Version;
        Assert.AreEqual(new Autofit.Normal(), body.GetEffective().Autofit);

        _ = Apply(deck);

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreNotEqual(new Autofit.Normal(), body.GetEffective().Autofit);
        Assert.AreEqual(body.Properties.Autofit, body.GetEffective().Autofit);
        Assert.AreEqual(1, deck.Presentation.History!.ChangeSets.Count);
        _ = body.AddParagraph("d");
        Assert.IsTrue(deck.Presentation.Version > version);
        Assert.AreEqual(2, deck.Presentation.History.ChangeSets.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Apply_ResizesShapesThatFollowTheirText()
    {
        using var deck = new FitTestDeck();
        TextBody top = deck.AddTextBox("a\nb");
        TextBody bottom = deck.AddTextBox("a\nb");
        bottom.Properties.Anchor = TextAnchor.Bottom;

        Assert.AreEqual(new TextFitReport(2, 2), Apply(deck));

        CheckFrame(100, 100, 200, 48 * Factor, top);
        CheckFrame(100, 124 - (48 * Factor), 200, 48 * Factor, bottom);
        Assert.AreEqual(0, Apply(deck, AutofitRecompute.Always).BodiesUpdated);
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Apply_ConvertsTheScaleOfGroups()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a\nb");
        GroupShape group = deck.Slide.Shapes.Group([(AutoShape)body.Owner!, (AutoShape)deck.AddTextBox("x", autofit: new Autofit.None()).Owner!]);
        Size2D size = group.GetEffectiveFrame().Value.Extent;
        ((Shape)group).Transform = new DeclaredTransform(null, new Size2D(size.Width * 2, size.Height * 2), null, null, null);

        _ = Apply(deck);

        // The slide shows the shape 48 pt high; in the group, which doubles everything, that is half as much.
        Assert.AreEqual(24 * Factor, ((AutoShape)body.Owner!).GetEffectiveFrame().Value.Height.ToPoints(), 0.001);
        Assert.AreEqual(200, ((AutoShape)body.Owner!).GetEffectiveFrame().Value.Width.ToPoints(), 0.001);
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void SavedDecks_KeepUneditedBodiesUnlessAllAreRecomputed()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal(Ratio.FromPercent(55)));
        _ = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal(Ratio.FromPercent(55)));
        LayoutServices services = RenderingLayoutServices.Create(deck.Fonts);
        byte[] file = Save(deck.Presentation);

        using Presentation unedited = Open(file);
        Assert.AreEqual(new TextFitReport(0, 0), services.TextFit!.Apply(unedited, AutofitRecompute.Dirty, CancellationToken.None));
        CheckScales(unedited, 55, 55);

        using Presentation edited = Open(file);
        BodyOf(edited, 1).Paragraphs[0].Items.OfType<Run>().Single().Text = "c";
        Assert.AreEqual(new TextFitReport(1, 1), services.TextFit.Apply(edited, AutofitRecompute.Dirty, CancellationToken.None));
        CheckScales(edited, 55, 92.5);

        // The slide was not edited, so only the new values make the save write it.
        using Presentation always = Open(file);
        TextFitReport report = services.TextFit.Apply(always, AutofitRecompute.Always, CancellationToken.None);
        Assert.IsTrue(report.BodiesUpdated >= 2);
        CheckScales(always, 92.5, 92.5);
    }

    [TestMethod]
    [Requirement("FR-LYT-266")]
    public void RecomputeAutofit_IsOneEdit()
    {
        using var deck = new FitTestDeck();
        var options = new MeasureOptions { Fonts = deck.Fonts };
        TextBody normal = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal());
        TextBody shape = deck.AddTextBox("a\nb");
        TextBody none = deck.AddTextBox("a\nb", autofit: new Autofit.None());
        long version = deck.Presentation.Version;

        normal.RecomputeAutofit(options);
        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(new Autofit.Normal(Ratio.FromPercent(92.5)), normal.GetEffective().Autofit);

        shape.RecomputeAutofit(options);
        Assert.AreEqual(version + 2, deck.Presentation.Version);
        CheckFrame(100, 100, 200, 48 * Factor, shape);

        normal.RecomputeAutofit(options);
        shape.RecomputeAutofit(options);
        none.RecomputeAutofit(options);
        Assert.AreEqual(version + 2, deck.Presentation.Version);
        Assert.IsFalse(normal.IsLayoutDirty || shape.IsLayoutDirty);
        Assert.ThrowsExactly<OperationCanceledException>(() => shape.RecomputeAutofit(options, new CancellationToken(canceled: true)));
        Assert.ThrowsExactly<ArgumentNullException>(() => ((TextBody)null!).RecomputeAutofit(options));
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Measure_TellsWhatShapesNeed()
    {
        using var deck = new FitTestDeck();
        ITextFitService service = RenderingLayoutServices.Create(deck.Fonts).TextFit!;
        TextBody body = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.None());
        long version = deck.Presentation.Version;

        Assert.AreEqual(new TextFitMeasurement(true, Ratio.FromPercent(92.5), Ratio.Zero, Length.FromPoints(48)), service.Measure(body.Owner!, CancellationToken.None));
        Assert.AreEqual(new TextFitMeasurement(false, Ratio.One, Ratio.Zero, Length.FromPoints(24)), service.Measure(deck.AddTextBox("a").Owner!, CancellationToken.None));
        Assert.IsTrue(deck.Presentation.Version > version);

        Assert.ThrowsExactly<ArgumentNullException>(() => service.Measure(null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentException>(() => service.Measure(deck.Slide, CancellationToken.None));
        Assert.ThrowsExactly<OperationCanceledException>(() => service.Measure(body.Owner!, new CancellationToken(canceled: true)));
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Measure_UsesTheMarginsOfTableCells()
    {
        using var deck = new FitTestDeck();
        var table = new Table([Length.FromPoints(60), Length.FromPoints(60)], [Length.FromPoints(40)]);
        deck.Slide.Shapes.Shapes.Add(table);
        TableCell cell = table[0, 0];
        TextBody body = cell.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("aaaa aaaa");
        FitTestDeck.SetSize(body, 20);
        cell.Format.MarginLeft = cell.Format.MarginRight = Length.FromPoints(5);
        cell.Format.MarginTop = cell.Format.MarginBottom = Length.FromPoints(2);
        ITextFitService service = RenderingLayoutServices.Create(deck.Fonts).TextFit!;

        // Fifty points take five characters of ten.
        TextFitMeasurement measured = service.Measure(cell, CancellationToken.None);
        Assert.IsTrue(measured.Overflows);
        Assert.AreEqual(Length.FromPoints(52), measured.RequiredHeight);
        Assert.AreEqual(0, Apply(deck, AutofitRecompute.Always).BodiesUpdated);
    }

    [TestMethod]
    [Requirement("FR-LYT-265")]
    public void Sets_HaveTheService()
    {
        Assert.IsNotNull(RenderingLayoutServices.Default.TextFit);
        Assert.AreEqual(AutofitRecompute.Dirty, RenderingLayoutServices.Default.RecomputeAutofit);
        Assert.ThrowsExactly<ArgumentNullException>(() => RenderingLayoutServices.Create(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RenderingLayoutServices.Default.TextFit!.Apply(null!, AutofitRecompute.Dirty, CancellationToken.None));
    }

    private static TextFitReport Apply(FitTestDeck deck, AutofitRecompute scope = AutofitRecompute.Dirty)
    {
        return RenderingLayoutServices.Create(deck.Fonts).TextFit!.Apply(deck.Presentation, scope, CancellationToken.None);
    }

    private static void CheckFrame(double x, double y, double width, double height, TextBody body)
    {
        Shapes.ShapeFrame frame = ((AutoShape)body.Owner!).GetEffectiveFrame().Value;
        Assert.AreEqual(x, frame.X.ToPoints(), 0.001);
        Assert.AreEqual(y, frame.Y.ToPoints(), 0.001);
        Assert.AreEqual(width, frame.Width.ToPoints(), 0.001);
        Assert.AreEqual(height, frame.Height.ToPoints(), 0.001);
    }

    // Saves the deck and reads the file again.
    private static void CheckScales(Presentation presentation, params double[] percent)
    {
        using Presentation saved = Open(Save(presentation));
        for (int i = 0; i < percent.Length; i++)
        {
            Assert.AreEqual(new Autofit.Normal(Ratio.FromPercent(percent[i])), BodyOf(saved, i).Properties.Autofit);
        }
    }

    private static TextBody BodyOf(Presentation presentation, int index)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.IsTextBox).ElementAt(index).TextBody!;
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static Presentation Open(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file));
    }
}
