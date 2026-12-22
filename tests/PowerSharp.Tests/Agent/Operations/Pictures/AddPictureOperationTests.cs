// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Pictures;
using static PowerSharp.Tests.Agent.Operations.Pictures.PictureOps;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>T14.23.04 and T14.23.07: <c>addPicture</c> (FR-IMG-660, FR-IMG-670).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-660")]
[Requirement("FR-IMG-670")]
public sealed class AddPictureOperationTests
{
    private const long Px = PictureDeck.Px;

    [TestMethod]
    public void AddPicture_SetsWhatIsAsked()
    {
        using Presentation presentation = Deck();

        _ = Kit.Apply(presentation, new AddPictureOperation
        {
            Target = SlideRef(presentation),
            Source = Source(400, 200),
            Bounds = Box(100, 200, 600, 500),
            Fit = PictureFit.Cover,
            FocalPoint = Json.Focal("{\"x\":0,\"y\":0}"),
            Name = "Team",
            AltText = "The team",
            Title = "Title",
            Decorative = false,
            LockAspect = false,
            ZIndex = 0,
        }).Applied();

        var frame = (PictureFrame)presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(("Team", "The team", "Title"), (frame.Name, frame.AltText, frame.AltTextTitle));
        Assert.AreEqual((100L, 200L, 600L, 500L), PictureDeck.FrameOf(frame));
        Assert.AreEqual((0, 0, 40_000, 0), PictureDeck.CropOf(frame));
        Assert.IsFalse(frame.Locks.NoChangeAspect);
    }

    [TestMethod]
    public void AddPicture_DryRunRollbackAndTypedPathSaveTheSame()
    {
        using Presentation dry = Deck();
        using Presentation real = Deck();
        var add = new AddPictureOperation { Target = SlideRef(real), Source = Source(20, 10) };
        _ = Saved.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, add);

        using Presentation typed = Deck();
        _ = typed.Slides[0].Shapes.Shapes.AddPicture(typed.Images.Add(PictureDeck.Png(20, 10)).Reference);
        CollectionAssert.AreEqual(ObjectDecks.Save(typed), ObjectDecks.Save(real));

        using Presentation rejected = Deck();
        _ = Saved.RollsBack(rejected, add, new CropImageOperation { Target = "slide:999/shape:1", Mode = CropMode.Reset });
    }

    [TestMethod]
    public void AddPicture_Errors()
    {
        using Presentation presentation = Deck();
        string slide = SlideRef(presentation);
        var add = new AddPictureOperation { Target = slide, Source = Source(2, 2) };
        string photo = Ref(Photo(presentation));
        string Code(AddPictureOperation operation)
        {
            return Error(presentation, operation).Code;
        }

        Assert.AreEqual("PSA1407", Code(add with { Target = null }));
        Assert.AreEqual("PSA1407", Code(add with { Placeholder = photo }));
        Assert.AreEqual("PSA1404", Code(add with { Target = null, Placeholder = photo }));
        Assert.AreEqual("PSA1406", Code(add with { FocalPoint = Json.Focal("{\"x\":2,\"y\":0}") }));
        Assert.AreEqual("PSA1413", Code(add with { FocalPoint = Json.Focal("\"auto\"") }));
        Assert.AreEqual("PSA1407", Code(add with { Link = true }));
        Assert.AreEqual("PSA3806", Code(add with { ZIndex = 99 }));
        Assert.AreEqual("PSA3806", Code(add with { Name = new string('n', 256) }));
        Assert.AreEqual("PSA1407", Code(add with { SvgFallback = Uri(1, 1) }));
    }

    private static BoundsJson Box(long x, long y, long width, long height)
    {
        return new BoundsJson { X = LengthJson.FromEmu(x), Y = LengthJson.FromEmu(y), Width = LengthJson.FromEmu(width), Height = LengthJson.FromEmu(height) };
    }
}
