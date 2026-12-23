// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Layers, clips and islands (T29.14.05, FR-SVG-128, FR-SVG-129). What they look like is in <see cref="EmfSceneTests"/>.</summary>
[TestClass]
public sealed class EmfLayerWriterTests
{
    [TestMethod]
    public void OneOperation_TakesTheOpacityOfItsLayer()
    {
        using var scene = new EmfScene(white: false);
        using (scene.Builder.Layer(new LayerParams(0.5f)))
        {
            scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0x102030, 0.5f);
        }

        EmfFile file = scene.Write();
        Assert.AreEqual(0, scene.Result!.RasterIslands);
        Assert.AreEqual(0x40102030u, file.OfType(0x4014).Single().U32(0));
    }

    [TestMethod]
    public void SeveralOperations_AreOnePictureInBothRecordSets()
    {
        using var scene = new EmfScene(white: false);
        using (scene.Builder.Layer(new LayerParams(0.5f)))
        {
            scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0x102030);
            scene.Fill(EmfScene.Rectangle(30f, 30f, 50f, 50f), 0x302010);
        }

        EmfFile file = scene.Write();
        Assert.AreEqual(1, scene.Result!.RasterIslands);
        Assert.AreEqual(0, file.Count(0x4014));
        Assert.AreEqual(1, file.Count(0x401B));
        Assert.AreEqual(1, file.Count(114));
    }

    [TestMethod]
    public void OpaqueGroup_IsDrawnInPlace()
    {
        using var scene = new EmfScene(white: false);
        using (scene.Builder.Layer(new LayerParams(1f)))
        {
            scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0x102030);
            scene.Fill(EmfScene.Rectangle(30f, 30f, 50f, 50f), 0x302010);
        }

        Assert.AreEqual(2, scene.Write().Count(0x4014));
        Assert.AreEqual(0, scene.Result!.RasterIslands);
    }

    [TestMethod]
    public void InvisibleLayer_WritesNothing()
    {
        using var scene = new EmfScene(white: false);
        using (scene.Builder.Layer(new LayerParams(0f)))
        {
            scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0x102030);
        }

        using var empty = new EmfScene(white: false);
        CollectionAssert.AreEqual(empty.Write().Bytes, scene.Write().Bytes);
    }

    [TestMethod]
    public void Clip_IsInsideASavedState()
    {
        using var scene = new EmfScene(white: false);
        scene.Builder.PushClip(scene.Builder.AddPath(EmfScene.Ellipse(20f, 10f, 100f, 90f)));
        scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0x102030);
        scene.Builder.PopClip();
        EmfFile file = scene.Write();
        uint[] kinds = [0x4025, 0x4033, 0x4014, 0x4026, 33, 67, 62, 34];
        List<uint> order = [.. file.Order.Where(kinds.Contains)];
        EmfFile.AreEqual([0x4025, 0x4033, 0x4014, 0x4026], order.Where(o => o > 0x4000).ToArray());
        EmfFile.AreEqual([33, 67, 62, 34], order.Where(o => o < 0x4000).ToArray());

        // Both intersect: CombineModeIntersect in bits 8 to 11, and RGN_AND.
        Assert.AreEqual(1, (file.OfType(0x4033).Single().Flags >> 8) & 0xF);
        Assert.AreEqual(1u, file.OfType(67).Single().U32(0));
    }
}
