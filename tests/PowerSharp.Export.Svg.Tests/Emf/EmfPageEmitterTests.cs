// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Emf;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>What a page has besides its drawing commands (T29.13.04, FR-SVG-115, FR-SVG-132, FR-SVG-133) and the acceptance of S29.13.</summary>
[TestClass]
public sealed class EmfPageEmitterTests
{
    [TestMethod]
    public void EmptyPage_IsAValidFileOfBothRecordSets()
    {
        using var scene = new EmfScene();
        EmfFile file = scene.Write();
        Assert.AreEqual(1.0, scene.Compare(file, gdi: false), 1e-9);
        Assert.AreEqual(1.0, scene.Compare(file, gdi: true), 1e-9);
        CollectionAssert.AreEqual(file.Bytes, scene.Write().Bytes);
        Imaging.VectorImage read = EmfScene.Read(file.Bytes, gdi: false, scene.Blobs);
        Assert.AreEqual(200f, read.Size.Width, 0.02f);
        Assert.AreEqual(120f, read.Size.Height, 0.02f);
    }

    [TestMethod]
    public void Hints_AreSetOnce()
    {
        using var scene = new EmfScene();
        for (int i = 0; i < 5; i++)
        {
            scene.Fill(EmfScene.Rectangle(10f * i, 10f, 8f, 50f), 0xFF0000);
        }

        EmfFile file = scene.Write();

        // 8 x 8 anti-aliasing, anti-aliased text, no pixel offset, blending of the colors as they are; points as units.
        (uint Type, ushort Flags)[] hints = [(0x401E, 0x0B), (0x401F, 4), (0x4022, 3), (0x4024, 1), (0x4030, 3)];
        foreach ((uint type, ushort flags) in hints)
        {
            Assert.AreEqual(flags, file.OfType(type).Single().Flags & 0xFF, $"{type:X}");
        }

        Assert.AreEqual(1f, file.OfType(0x4030).Single().F32(0));
    }

    [TestMethod]
    public void LogicalSpace_HasTwentyUnitsPerPoint()
    {
        using var scene = new EmfScene();
        EmfFile file = scene.Write();
        EmfFileRecord window = file.OfType(9).Single();
        EmfFileRecord viewport = file.OfType(11).Single();
        Assert.AreEqual(8u, file.OfType(17).Single().U32(0));

        // 1,440 units are 600 pixels.
        Assert.AreEqual(1440.0 / 600.0, (double)window.I32(0) / viewport.I32(0));
        Assert.AreEqual(1440.0 / 600.0, (double)window.I32(4) / viewport.I32(4));
    }

    [TestMethod]
    public void Background_IsAFilledRectangle()
    {
        using var scene = new EmfScene();
        EmfFile file = scene.Write();
        EmfFileRecord fill = file.OfType(0x4014).Single();
        Assert.AreEqual(0xFFFFFFFFu, fill.U32(0));
        Assert.AreEqual(1, file.Count(62));
        using var transparent = new EmfScene(white: false);
        file = transparent.Write();
        Assert.AreEqual(0, file.Count(0x4014));
        Assert.AreEqual(0, file.Count(62));
    }

    [TestMethod]
    public void LinksTagsAndArtifacts_AreSkipped()
    {
        using var plain = new EmfScene();
        plain.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0xFF0000);
        using var tagged = new EmfScene();
        DisplayListBuilder builder = tagged.Builder;
        using (builder.Artifact(ArtifactKind.Background))
        {
            using (builder.Element("s7"))
            {
                tagged.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0xFF0000);
            }
        }

        CollectionAssert.AreEqual(plain.Write().Bytes, tagged.Write().Bytes);
    }

    [TestMethod]
    public void Cancellation_StopsTheExport()
    {
        using var scene = new EmfScene();
        scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0xFF0000);
        using var output = new MemoryStream();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => EmfDocumentWriter.WriteList(scene.Page, output, EmfExportOptions.Default, new CancellationToken(true)));
        Assert.AreEqual(0L, output.Length);
    }
}
