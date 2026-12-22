// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;
using static PowerSharp.Tests.Agent.Operations.Pictures.PictureOps;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>T14.23.05: <c>replaceImage</c> and <c>cropImage</c> (FR-IMG-661, FR-IMG-662, FR-IMG-669).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-661")]
[Requirement("FR-IMG-662")]
[Requirement("FR-IMG-669")]
public sealed class ReplaceCropOperationTests
{
    [TestMethod]
    public void ReplaceImage_OfAPicture_AndOfEveryUse()
    {
        using Presentation presentation = Deck();
        PictureFrame first = Photo(presentation);
        PictureFrame second = presentation.Slides[0].Shapes.Shapes.AddPicture(first.Image!.Value);
        string old = presentation.Images.Single().Ref;

        _ = Kit.Apply(presentation, new ReplaceImageOperation { Target = old, Source = Source(30, 30) }).Applied();

        Assert.AreEqual(first.Image, second.Image);
        Assert.AreNotEqual(old, presentation.Images.Find(first.Image!.Value.Id)!.Ref);

        // The frame of 2 : 1 covered by a square image: a quarter off the top and the bottom.
        _ = Kit.Apply(presentation, new ReplaceImageOperation { Target = Ref(first), Source = Source(50, 50) }).Applied();
        Assert.AreEqual((0, 25_000, 0, 25_000), PictureDeck.CropOf(first));
    }

    [TestMethod]
    public void CropImage_Forms()
    {
        using Presentation presentation = Deck();
        PictureFrame photo = Photo(presentation);
        string target = Ref(photo);

        _ = Kit.Apply(presentation, new CropImageOperation { Target = target, Crop = new CropJson { Left = 0.1, Bottom = -0.25 } }).Applied();
        Assert.AreEqual((10_000, 0, 0, -25_000), PictureDeck.CropOf(photo));
        _ = Kit.Apply(presentation, new CropImageOperation { Target = target, Mode = CropMode.Reset }).Applied();
        Assert.IsNull(photo.Fill.SourceRect);
        _ = Kit.Apply(presentation, new CropImageOperation { Target = target, AspectRatio = Json.Aspect("\"1:1\""), Shape = "ellipse" }).Applied();
        Assert.AreEqual((25_000, 0, 25_000, 0), PictureDeck.CropOf(photo));
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Ellipse), photo.DeclaredGeometry);
    }

    [TestMethod]
    public void ReplaceAndCrop_DryRunAndRollback()
    {
        using Presentation dry = Deck();
        using Presentation real = Deck();
        string target = Ref(Photo(real));
        var replace = new ReplaceImageOperation { Target = target, Source = Source(7, 9) };
        var crop = new CropImageOperation { Target = target, Mode = CropMode.Fit };
        _ = Saved.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, replace, crop);

        using Presentation rejected = Deck();
        _ = Saved.RollsBack(rejected, replace, crop, new CropImageOperation { Target = "slide:999/shape:1", Mode = CropMode.Reset });
    }

    [TestMethod]
    public void Errors()
    {
        using Presentation presentation = Deck();
        PictureFrame photo = Photo(presentation);
        var crop = new CropImageOperation { Target = Ref(photo) };
        string Code(DeckOperation operation)
        {
            return Error(presentation, operation).Code;
        }

        Assert.AreEqual("PSA1407", Code(crop));
        Assert.AreEqual("PSA1407", Code(crop with { Mode = CropMode.Fill, Crop = new CropJson() }));
        Assert.AreEqual("PSA1405", Code(crop with { Crop = new CropJson { Left = 0.5, Right = 0.5 } }));
        Assert.AreEqual("PSA1405", Code(crop with { Crop = new CropJson { Top = -1.5 } }));
        Assert.AreEqual("PSA1415", Code(crop with { AspectRatio = Json.Aspect("21") }));
        Assert.AreEqual("PSA1415", Code(crop with { AspectRatio = Json.Aspect("\"wide\"") }));
        Assert.AreEqual("PSA1413", Code(crop with { Mode = CropMode.Fill, DeleteCroppedAreas = true }));
        Assert.AreEqual("PSA3806", Code(crop with { Mode = CropMode.Fill, Shape = "blob" }));
        Assert.AreEqual("PSA1408", Code(new ReplaceImageOperation { Target = "image:00000000", Source = Source(2, 2) }));
        Assert.AreEqual("PSA3804", Code(new ReplaceImageOperation { Target = SlideRef(presentation), Source = Source(2, 2) }));

        photo.Locks = photo.Locks with { NoCrop = true };
        OpError locked = Error(presentation, crop with { Mode = CropMode.Fill });
        Assert.AreEqual(("PSA1409", "noCrop"), (locked.Code, locked.Found));
        _ = Kit.Apply(presentation, crop with { Mode = CropMode.Fill, OverrideLocks = true }).Applied();
    }
}
