// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media.Models;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-204")]
[Requirement("FR-MED-205")]
public sealed class Model3DEditingTests
{
    private static byte[] Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddModel3D(new MemoryStream(AddModel3DTests.Glb("0,0,0", "1,1,0")), new Rect2D(default, new Size2D(new Primitives.Length(1_000_000), new Primitives.Length(1_000_000))));
        return ObjectDecks.Save(presentation);
    }

    private static Model3DFrame Model(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<Model3DFrame>().Single();
    }

    private static bool HasPS1510(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS1510");
    }

    [TestMethod]
    public void AnotherView_KeepsTheModelAndMarksThePosterStale()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] deck = Deck();
        Presentation presentation = ObjectDecks.Load(deck, sink);
        Model3DFrame frame = Model(presentation);
        Assert.IsFalse(frame.IsPosterStale);
        frame.View = frame.View with { MetersPerModelUnit = frame.View.MetersPerModelUnit };
        Assert.IsFalse(frame.IsPosterStale);

        frame.View = frame.View with { MetersPerModelUnit = 3 };

        Assert.IsTrue(frame.IsPosterStale);
        Assert.IsTrue(HasPS1510(sink));
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, "ppt/media/model3d1.glb"), ObjectDecks.Part(ObjectDecks.Save(presentation), "ppt/media/model3d1.glb"));
        frame.Poster = frame.Poster;
        Assert.IsFalse(frame.IsPosterStale);
    }

    [TestMethod]
    public void ReplaceModel_WritesTheNewModelInPlaceOfTheOld()
    {
        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(Deck(), sink);
        Model3DFrame frame = Model(presentation);
        byte[] other = AddModel3DTests.Glb("0,0,0", "2,2,2");

        frame.ReplaceModel(new MemoryStream(other));
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.IsTrue(frame.IsPosterStale);
        Assert.IsTrue(HasPS1510(sink));
        string[] models = [.. ObjectDecks.PartNames(saved).Where(static name => name.EndsWith(".glb", StringComparison.Ordinal))];
        Assert.HasCount(1, models);
        CollectionAssert.AreEqual(other, ObjectDecks.Part(saved, models[0]));
        Assert.AreEqual(2, Model(ObjectDecks.Load(saved)).Info.Bounds!.Value.MaxZ);
        XElement element = ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(XName.Get("model3d", "http://schemas.microsoft.com/office/drawing/2017/model3d")).Single();
        Assert.IsNotNull(element.Attribute(XName.Get("embed", "http://schemas.openxmlformats.org/officeDocument/2006/relationships")));
    }

    [TestMethod]
    public void ReplaceModel_WithOtherData_ChangesNothing()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        Model3DFrame frame = Model(presentation);
        Primitives.Blobs.BlobId before = frame.Model;

        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.ReplaceModel(new MemoryStream([1, 2, 3, 4])));

        Assert.AreEqual(before, frame.Model);
        Assert.IsFalse(frame.IsPosterStale);
    }
}
