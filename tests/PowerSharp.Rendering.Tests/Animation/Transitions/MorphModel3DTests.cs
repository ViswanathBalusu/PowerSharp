// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.06: the frames of 3D models.</summary>
[TestClass]
[TestCategory("req:FR-ANI-577")]
public sealed class MorphModel3DTests
{
    [TestMethod]
    public void MatchedModels_MoveAndGrow()
    {
        using MorphProbe probe = NewProbe(isTurned: false);
        using RasterImage image = probe.Draw(MorphProbe.Middle);
        (int left, int top, int right, int bottom) = MorphProbe.Bounds(image);

        // From (100, 100) with 200 by 100 points to (300, 200) with 100 by 200 points.
        Assert.AreEqual(200, left, 1);
        Assert.AreEqual(150, top, 1);
        Assert.AreEqual(150, right - left, 2);
        Assert.AreEqual(150, bottom - top, 2);
        Assert.IsFalse(probe.Scene.Sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2018"));
    }

    [TestMethod]
    public void ATurnOfTheModel_IsReported()
    {
        using MorphProbe probe = NewProbe(isTurned: true);
        _ = probe.Frame(0.5);
        _ = probe.Frame(0.6);
        Assert.AreEqual(1, probe.Scene.Sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2018"));
    }

    /// <summary>A deck of the team, made in PowerPoint 16.0 build 20625: a cube moves, grows and is turned.</summary>
    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void TheTeamDeck_KeepsItsModelsAndIsDrawn()
    {
        CorpusFile? file = Corpus.Query("format:pptx").FirstOrDefault(static item => item.IsCached && item.Id == "team-authored/morph-model3d");
        if (file is null)
        {
            Assert.Inconclusive("The deck team-authored/morph-model3d is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        using var source = Presentation.Load(new MemoryStream(file.ReadAllBytes()));
        using var stream = new MemoryStream();
        source.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var deck = Presentation.Load(stream);
        Model3DFrame[] models = [.. deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Model3DFrame>()];
        Assert.HasCount(2, models);
        CollectionAssert.AreEqual(source.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<Model3DFrame>().Select(static model => model.View).ToArray(), models.Select(static model => model.View).ToArray());
        Assert.AreEqual(TransitionKind.Morph, deck.Slides[1].GetEffectiveTransition().Kind);

        // The frame goes from (80, 60) with 240 points to (520, 180) with 320; in the middle its corner is at (300, 120).
        using var session = RenderSession.Create(deck);
        var morph = MorphScene.Create(session, deck.Slides[0], deck.Slides[1]);
        DisplayList frame = morph.Compose(MorphProbe.Middle);
        using RasterImage image = MorphProbe.Draw(frame, new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer });
        Assert.IsLessThan(200, image.At(400, 250).Blue);
        Assert.AreEqual((255, 255, 255), image.At(290, 110));
        Assert.AreEqual((255, 255, 255), image.At(600, 420));
    }

    // Fills the box of the model.
    private sealed class FilledBox : IModel3DRenderer
    {
        public bool CanRender(Shape model)
        {
            return true;
        }

        public void Render(Shape model, SceneContext context, DisplayListBuilder builder)
        {
            Rect2D box = model.GetSlideBounds();
            Graphics.Paths.Path path = TransitionFrame.Rectangle(0, 0, (float)box.Width.ToPoints(), (float)box.Height.ToPoints());
            builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
        }
    }

    private static MorphProbe NewProbe(bool isTurned)
    {
        var probe = new MorphProbe { Options = new RenderOptions { Contributors = SceneContributors.Default with { Models3D = new FilledBox() } } };
        _ = Model3DEffectRenderTests.AddModel(probe.First, 100, 100, 200, 100);
        Model3DFrame second = Model3DEffectRenderTests.AddModel(probe.Second, 300, 200, 100, 200);
        if (isTurned)
        {
            second.View = second.View with { ModelRotation = new Rotation3D(default, Angle.FromDegrees(40), default) };
        }

        return probe;
    }
}
