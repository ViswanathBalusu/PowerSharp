// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.06: every editing method is one change set that undo and redo restore exactly (FR-IMG-121).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-121")]
public sealed class PictureHistoryTests
{
    [TestMethod]
    public void EveryEditingMethod_IsOneUndoableChange()
    {
        using var deck = PictureDeck.Create(new CreateOptions { EnableHistory = true });
        ImageReference wide = deck.Image(400, 200);
        ImageReference tall = deck.Image(200, 400);
        PictureFrame frame = deck.Shapes.AddPicture(wide, PictureDeck.Box(0, 0, 1_000_000, 1_000_000), PictureFit.Stretch);

        Action[] edits =
        [
            () => frame.SetCrop(new CropInsets(new Ratio(1_000), Ratio.Zero, Ratio.Zero, Ratio.Zero)),
            () => frame.CropToFill(),
            () => frame.CropToFit(),
            () => frame.CropToAspectRatio(3),
            () => frame.CropToShape(PresetShape.Ellipse),
            () => frame.ResetCrop(),
            () => frame.ResetSize(),
            () => frame.SetRelativeScale(new ScaleFactors(new Ratio(30_000), new Ratio(30_000))),
            () => frame.ReplaceImage(tall),
        ];
        foreach (Action edit in edits)
        {
            string before = Snapshot(frame);
            int sets = deck.Presentation.History!.ChangeSets.Count;
            edit();
            string after = Snapshot(frame);
            Assert.AreEqual(sets + 1, deck.Presentation.History.ChangeSets.Count);
            _ = deck.Presentation.History.Undo();
            Assert.AreEqual(before, Snapshot(frame));
            _ = deck.Presentation.History.Redo();
            Assert.AreEqual(after, Snapshot(frame));
        }
    }

    [TestMethod]
    public void Insertions_AreUndone()
    {
        using var deck = PictureDeck.Create(new CreateOptions { EnableHistory = true });
        ImageReference image = deck.Image(400, 200);
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(0, 0, 100, 100));
        uint id = holder.Id;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, image);
        _ = deck.Presentation.History!.Undo();

        Assert.AreSame(holder, deck.Shapes[0]);
        Assert.AreEqual(id, holder.Id);
        _ = deck.Presentation.History.Redo();
        Assert.AreSame(frame, deck.Shapes[0]);
        Assert.AreEqual(id, frame.Id);
        _ = deck.Shapes.AddPicture(image);
        _ = deck.Presentation.History.Undo();
        Assert.HasCount(1, deck.Shapes);
    }

    private static string Snapshot(PictureFrame frame)
    {
        return string.Join('|', frame.Fill, frame.Fill.SourceRect, frame.Fill.Blip.Image, frame.Transform, frame.DeclaredGeometry);
    }
}
