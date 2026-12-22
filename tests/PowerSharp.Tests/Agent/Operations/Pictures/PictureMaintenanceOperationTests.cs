// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Pictures;
using static PowerSharp.Tests.Agent.Operations.Pictures.PictureOps;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>T14.23.06: scale, locks and links (FR-IMG-663, FR-IMG-665).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-663")]
[Requirement("FR-IMG-665")]
public sealed class PictureMaintenanceOperationTests
{
    private const long Px = PictureDeck.Px;

    [TestMethod]
    public void ScaleAndLocks()
    {
        using Presentation presentation = Deck();
        PictureFrame photo = Photo(presentation);
        string target = Ref(photo);

        var unequal = new ScalePictureOperation { Target = target, Scale = new PictureScaleJson { Width = 50, Height = 200 } };
        Assert.AreEqual(("PSA1409", "noChangeAspect"), (Error(presentation, unequal).Code, Error(presentation, unequal).Found));
        _ = Kit.Apply(presentation, unequal with { OverrideLocks = true }).Applied();
        Assert.AreEqual((200 * Px, 400 * Px), (PictureDeck.FrameOf(photo).Width, PictureDeck.FrameOf(photo).Height));
        _ = Kit.Apply(presentation, new ScalePictureOperation { Target = target, Reset = ScalePictureReset.KeepWidth }).Applied();
        Assert.AreEqual((200 * Px, 100 * Px), (PictureDeck.FrameOf(photo).Width, PictureDeck.FrameOf(photo).Height));

        _ = Kit.Apply(presentation, new SetPictureLocksOperation { Target = target, Locks = new PictureLocksJson { NoResize = true, NoChangeAspect = false } }).Applied();
        Assert.AreEqual(new PictureLocks(NoResize: true), photo.Locks);
        OpError locked = Error(presentation, new ScalePictureOperation { Target = target, Reset = ScalePictureReset.Natural });
        Assert.AreEqual(("PSA1409", "noResize"), (locked.Code, locked.Found));
    }

    [TestMethod]
    public void Errors()
    {
        using Presentation presentation = Deck();
        string target = Ref(Photo(presentation));
        string Code(DeckOperation operation)
        {
            return Error(presentation, operation).Code;
        }

        Assert.AreEqual("PSA1407", Code(new ScalePictureOperation { Target = target }));
        Assert.AreEqual("PSA3806", Code(new ScalePictureOperation { Target = target, Scale = new PictureScaleJson { Width = 0, Height = 100 } }));
        Assert.AreEqual("PSA1414", Code(new SetImageLinkOperation { Target = target, Link = "ftp://host/a.png" }));
        Assert.AreEqual("PSA1414", Code(new SetImageLinkOperation { Target = target, Link = "javascript:alert(1)" }));
    }

    [TestMethod]
    public void UnknownLockName_IsASchemaViolation()
    {
        using Presentation presentation = Deck();
        string json = "{\"ops\":[{\"op\":\"setPictureLocks\",\"target\":\"" + Ref(Photo(presentation)) + "\",\"locks\":{\"noFly\":true}}]}";

        ApplyResult result = Kit.Engine.ApplyJson(presentation, json);

        Assert.AreEqual("PSA3805", result.Errors[0].Code);
    }

    [TestMethod]
    public void Links_AreSetEmbeddedAndReported()
    {
        using Presentation presentation = Deck();
        PictureFrame photo = Photo(presentation);
        var files = new MediaOps.Files(new Dictionary<string, byte[]> { ["cat.png"] = PictureDeck.Png(5, 5) });
        var options = new ApplyOptions { Resources = files };

        _ = Kit.Apply(presentation, new SetImageLinkOperation { Target = Ref(photo), Link = "cat.png" }).Applied();
        ImageReference before = photo.Image!.Value;
        _ = Kit.Apply(presentation, options, new EmbedLinkedImagesOperation { KeepLink = true }).Applied();
        Assert.AreNotEqual(before, photo.Image!.Value);
        Assert.IsNotNull(photo.Fill.Blip.Link);

        _ = Kit.Apply(presentation, new SetImageLinkOperation { Target = Ref(photo), Link = "gone.png" }).Applied();
        Assert.AreEqual("PSA1402", Error(presentation, new EmbedLinkedImagesOperation(), options).Code);
        ApplyResult partial = presentation.Apply([new EmbedLinkedImagesOperation()], options with { Atomic = false });
        Assert.AreNotEqual(ApplyStatus.Rejected, partial.Status);
        Assert.IsTrue(partial.Operations[0].Diagnostics.Any(static warning => warning.Code == "PSA1402"));
    }

    [TestMethod]
    public void RemoveUnusedImages_RemovesOnlyWhatNothingUses()
    {
        using Presentation presentation = Deck();
        _ = presentation.Images.Add(PictureDeck.Png(3, 3));

        _ = Kit.Apply(presentation, new RemoveUnusedImagesOperation()).Applied();

        Assert.HasCount(1, presentation.Images);
    }
}
