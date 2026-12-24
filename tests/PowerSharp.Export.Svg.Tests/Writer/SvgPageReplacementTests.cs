// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Export.Svg.Tests.Emf;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>Composite operators that no layer isolates (spec 03 FR-DLS-079, spec 29 FR-SVG-047): the page up to them is one picture.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SVG-047")]
public sealed class SvgPageReplacementTests
{
    private static readonly ColorF s_yellow = new(1f, 1f, 0f, 0.6f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 0.8f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    public static IEnumerable<object[]> Operators()
    {
        return from composite in Enum.GetValues<CompositeOperator>()
               where composite != CompositeOperator.SourceOver
               from profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 }
               select new object[] { composite, profile };
    }

    [TestMethod]
    [DynamicData(nameof(Operators))]
    public void AnOperatorOnThePage_GivesThePixelsOfThePage(CompositeOperator composite, SvgProfile profile)
    {
        var scene = new SvgPictureScene { Profile = profile };
        DisplayListBuilder builder = scene.Builder;
        SvgPictureScene.Fill(builder, 0f, 0f, 100f, 60f, s_yellow);
        Layer(builder, new LayerParams(0.5f, composite: composite), 60f);

        string svg = scene.Emit();

        if (composite == CompositeOperator.Destination)
        {
            Assert.DoesNotContain("<image", svg);
            Assert.Contains("#ffff00", svg);
            return;
        }

        Assert.DoesNotContain("<path", svg);
        if (composite == CompositeOperator.Clear)
        {
            // Nothing is left of the page, so there is nothing to show.
            Assert.IsTrue(Render(scene).All(static value => value == 0));
            Assert.IsEmpty(scene.Written);
            return;
        }

        CollectionAssert.AreEqual(Render(scene), SvgPictureScene.Pixels(scene.Written.Single(), out _, out _));
    }

    [TestMethod]
    [DataRow(CompositeOperator.DestinationOver)]
    [DataRow(CompositeOperator.DestinationAtop)]
    public void AnOperatorInAList_AGroupOrAVectorPicture_ActsOnThePageToo(CompositeOperator composite)
    {
        foreach (string place in new[] { "list", "group", "picture" })
        {
            var scene = new SvgPictureScene();
            DisplayListBuilder builder = scene.Builder;
            SvgPictureScene.Fill(builder, 0f, 0f, 100f, 60f, s_yellow);
            if (place == "group")
            {
                builder.PushLayer(new LayerParams(1f));
                Layer(builder, new LayerParams(1f, composite: composite), 60f);
                builder.PopLayer();
            }
            else
            {
                DisplayListBuilder content = builder.BeginSubList();
                Layer(content, new LayerParams(1f, composite: composite), 60f);
                SubListId id = content.EndSubList();
                if (place == "list")
                {
                    builder.DrawList(id, Matrix3x2.CreateTranslation(5f, 5f));
                }
                else
                {
                    ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), Graphics.Images.ImageFormat.Svg, id, new SizeF(200f, 100f)));
                    builder.DrawImage(image, new Matrix3x2(200f, 0f, 0f, 100f, 0f, 0f), SvgPictureScene.Whole);
                }
            }

            string svg = scene.Emit();

            Assert.DoesNotContain("<path", svg, place);
            CollectionAssert.AreEqual(Render(scene), SvgPictureScene.Pixels(scene.Written.Single(), out _, out _), place);
        }
    }

    [TestMethod]
    public void WhatFollowsInTheOpenScopes_StaysAsItIs()
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        SvgPictureScene.Fill(builder, 0f, 0f, 100f, 60f, s_yellow);
        builder.PushTransform(Matrix3x2.CreateTranslation(7f, 0f));
        SvgPictureScene.Fill(builder, 0f, 0f, 10f, 10f, s_yellow);
        Layer(builder, new LayerParams(1f, composite: CompositeOperator.DestinationOver), 60f);
        SvgPictureScene.Fill(builder, 1f, 2f, 3f, 4f, s_red);
        builder.PopTransform();

        string svg = scene.Emit();

        Assert.HasCount(1, Regex.Matches(svg, "<image", RegexOptions.CultureInvariant));
        Assert.DoesNotContain("#ffff00", svg);
        Assert.IsTrue(Regex.IsMatch(svg, "<image.*<g transform=\"[^\"]*\\b7\\b[^\"]*\"><[^>]*fill=\"#ff0000\"", RegexOptions.CultureInvariant | RegexOptions.Singleline), svg);
    }

    [TestMethod]
    public void AnOperatorInAnIsolatedLayer_IsAPictureOfThatLayer()
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        SvgPictureScene.Fill(builder, 0f, 0f, 100f, 60f, s_yellow);
        builder.PushLayer(new LayerParams(1f, isolated: true));
        SvgPictureScene.Fill(builder, 10f, 10f, 50f, 50f, s_blue);
        Layer(builder, new LayerParams(1f, composite: CompositeOperator.DestinationAtop), 30f);
        builder.PopLayer();

        string svg = scene.Emit();

        Assert.Contains("#ffff00", svg);
        Assert.HasCount(1, scene.Written);
    }

    [TestMethod]
    [Requirement("FR-SVG-128")]
    [DataRow(CompositeOperator.DestinationOver, false)]
    [DataRow(CompositeOperator.DestinationOver, true)]
    [DataRow(CompositeOperator.DestinationAtop, false)]
    [DataRow(CompositeOperator.DestinationAtop, true)]
    public void AMetafile_ShowsThePageToo(CompositeOperator composite, bool gdi)
    {
        using var scene = new EmfScene(white: false);
        SvgPictureScene.Fill(scene.Builder, 0f, 0f, 100f, 60f, s_yellow);
        Layer(scene.Builder, new LayerParams(1f, composite: composite), 60f);
        SvgPictureScene.Fill(scene.Builder, 150f, 90f, 20f, 20f, s_red);

        EmfFile file = scene.Write(EmfMode.Dual);

        Assert.AreEqual(1, scene.Result!.RasterIslands);
        Assert.IsGreaterThan(0.98, scene.Compare(file, gdi, FormattableString.Invariant($"{composite}")));
    }

    private static void Layer(DisplayListBuilder builder, LayerParams layer, float x)
    {
        builder.PushLayer(layer);
        SvgPictureScene.Fill(builder, x, 20f, 80f, 60f, s_blue);
        builder.PopLayer();
    }

    // The page as the rasterizer of the library draws it, at 72 pixels per inch.
    private static byte[] Render(SvgPictureScene scene)
    {
        using RasterImage page = new ManagedRasterBackend().Rasterize(scene.Page!, new PixelSize(200, 100), CancellationToken.None);
        using RasterImage straight = PixelConverter.Convert(page, PixelFormat.Rgba32);
        byte[] pixels = new byte[4 * 200 * 100];
        for (int y = 0; y < 100; y++)
        {
            straight.GetRowSpan(y)[..800].CopyTo(pixels.AsSpan(800 * y));
        }

        return pixels;
    }
}
