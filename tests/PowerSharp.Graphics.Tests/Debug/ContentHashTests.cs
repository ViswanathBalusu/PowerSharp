// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Hashing;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Debug;

// DisplayList.ContentHash (T03.09.06, FR-DLS-095): an XxHash128 over the canonical traversal of the text writer. The expected values are
// computed here with XxHash128 over the UTF-8 bytes of the text, which the text-writer tests pin down on their own, and with a committed
// known answer, so a change of the traversal, of the number rounding or of the hash function shows.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-095")]
public sealed class ContentHashTests
{
    // The hash of the text "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\n", computed with the reference implementation of XXH3-128 (the Python `xxhash` package, seed 0) over its
    // UTF-8 bytes and committed so that a change of the hash function or of the text header cannot go unnoticed.
    private const string EmptyPageHashHex = "3eea1494f4bd41cb77e4aaabb66b184a";

    // ------------------------------------------------------------------ what the hash is

    [TestMethod]
    public void Hash_IsTheXxHash128OfTheUtf8CanonicalText()
    {
        DisplayList list = Scene(new SceneOptions());

        UInt128 expected = XxHash128.HashToUInt128(Encoding.UTF8.GetBytes(DisplayListTextWriter.ToText(list)));

        Assert.AreEqual(expected, list.ContentHash);
    }

    [TestMethod]
    public void Hash_OfALargeSlide_CoversTheWholeTextEvenThoughItIsFedInChunks()
    {
        DisplayList list = TypicalSlideScene.Build();
        string text = DisplayListTextWriter.ToText(list);

        UInt128 expected = XxHash128.HashToUInt128(Encoding.UTF8.GetBytes(text));

        Assert.IsGreaterThan(8192, text.Length, "The text is larger than one chunk of the writer.");
        Assert.AreEqual(expected, list.ContentHash);
    }

    [TestMethod]
    public void Hash_OfAnEmptyPage_IsTheCommittedKnownAnswer()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));

        DisplayList list = builder.Build();

        Assert.AreEqual("psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\n", DisplayListTextWriter.ToText(list));
        Assert.AreEqual(UInt128.Parse(EmptyPageHashHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture), list.ContentHash);
    }

    [TestMethod]
    public void Hash_OfTextWithNonAsciiCharacters_HashesTheUtf8Bytes()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f), new PageInfo(PageKind.Slide, 1, "Grüße 中文 😀"));
        builder.BeginElement("elément");
        builder.EndElement();
        DisplayList list = builder.Build();

        byte[] utf8 = Encoding.UTF8.GetBytes(DisplayListTextWriter.ToText(list));

        Assert.IsGreaterThan(utf8.Length / 2, utf8.Count(b => b < 0x80));
        Assert.IsTrue(utf8.Any(b => b >= 0x80));
        Assert.AreEqual(XxHash128.HashToUInt128(utf8), list.ContentHash);
    }

    // ------------------------------------------------------------------ lists that are the same

    [TestMethod]
    public void ListsBuiltInDifferentOrders_HaveTheSameHash()
    {
        DisplayList first = BuildTwoShapes(pathsFirst: true, decoys: false);
        DisplayList second = BuildTwoShapes(pathsFirst: false, decoys: true);

        Assert.AreNotEqual(first.Resources.PathCount, second.Resources.PathCount, "The second list holds resources that no command reaches.");
        Assert.AreEqual(first.ContentHash, second.ContentHash);
    }

    [TestMethod]
    public void ListsWithTheResourcesAddedInAnotherOrder_HaveTheSameHash()
    {
        DisplayList plain = Scene(new SceneOptions());
        DisplayList reversed = Scene(new SceneOptions { ResourcesFirstInReverse = true });

        Assert.AreEqual(plain.ContentHash, reversed.ContentHash);
    }

    [TestMethod]
    public void NumbersThatRoundToTheSameStep_HaveTheSameHash()
    {
        DisplayList a = Scene(new SceneOptions { X = 10.00001f, Green = 0.100001f });
        DisplayList b = Scene(new SceneOptions { X = 10f, Green = 0.1f });

        Assert.AreEqual(a.ContentHash, b.ContentHash);
    }

    [TestMethod]
    public void TheSameSceneBuiltTwice_HasTheSameHash()
    {
        Assert.AreEqual(Scene(new SceneOptions()).ContentHash, Scene(new SceneOptions()).ContentHash);
        Assert.AreEqual(TypicalSlideScene.Build().ContentHash, TypicalSlideScene.Build().ContentHash);
    }

    [TestMethod]
    public void InformationAboutHowTheListWasProduced_IsNotPartOfTheHash()
    {
        // The second list has a command that the builder drops (a fill of an empty path); the dropped count differs, the commands do not.
        DisplayList plain = Scene(new SceneOptions());
        DisplayList withDropped = Scene(new SceneOptions { DroppedFill = true });

        Assert.AreNotEqual(plain.DroppedCommandCount, withDropped.DroppedCommandCount);
        Assert.AreEqual(plain.ContentHash, withDropped.ContentHash);
    }

    [TestMethod]
    public void Hash_DoesNotDependOnTheCurrentCulture()
    {
        DisplayList list = Scene(new SceneOptions());
        UInt128 expected = list.ContentHash;
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "de-DE", "ar-SA", "fa-IR", "fr-FR", "tr-TR" })
            {
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue;
                }

                Assert.AreEqual(expected, Scene(new SceneOptions()).ContentHash, name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ------------------------------------------------------------------ lists that differ

    [TestMethod]
    public void AMoveOfOneStep_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { X = 10f + (1f / 4096f) }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { X = 10f - (1f / 4096f) }).ContentHash);
    }

    [TestMethod]
    public void AColorChange_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Green = 0.5f + (1f / 4096f) }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Green = 0.75f }).ContentHash);
    }

    [TestMethod]
    public void AnElementRefChange_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { ElementRef = "slide:256/shape:3" }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { ElementRef = null }).ContentHash, "Without the element annotation the hash differs.");
    }

    [TestMethod]
    public void AnImageBlobChange_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { ImageName = "another picture" }).ContentHash);
    }

    [TestMethod]
    public void AnImageIccProfileChange_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions { IccName = "profile one" }).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { IccName = "profile two" }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions()).ContentHash);
    }

    [TestMethod]
    public void AFontIdentityChange_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Face = new BoxGlyphFontFace(weight: 700) }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Face = new BoxGlyphFontFace(family: "Another Family") }).ContentHash);
    }

    [TestMethod]
    public void AChangeOfThePageDescription_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Label = "Other title" }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { PageIndex = 1 }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { PageWidth = 960.5f }).ContentHash);
        Assert.AreNotEqual(baseline, Scene(new SceneOptions { Background = new ColorF(0.9f, 0.9f, 0.9f, 1f) }).ContentHash);
    }

    [TestMethod]
    public void AChangeOfTheCommandOrder_ChangesTheHash()
    {
        UInt128 baseline = Scene(new SceneOptions()).ContentHash;

        Assert.AreNotEqual(baseline, Scene(new SceneOptions { SwapFills = true }).ContentHash);
    }

    [TestMethod]
    public void AStructureOnlyChange_ChangesTheHash()
    {
        // The same numbers in another structure: a sub-list drawn once instead of the same commands drawn directly.
        var direct = new DisplayListBuilder(new SizeF(50f, 50f));
        direct.FillPath(direct.AddPath(Rect(0f, 0f, 5f, 5f)), direct.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));

        var viaList = new DisplayListBuilder(new SizeF(50f, 50f));
        DisplayListBuilder inner = viaList.BeginSubList();
        inner.FillPath(inner.AddPath(Rect(0f, 0f, 5f, 5f)), inner.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        viaList.DrawList(inner.EndSubList());

        Assert.AreNotEqual(direct.Build().ContentHash, viaList.Build().ContentHash);
    }

    // ------------------------------------------------------------------ once, from any thread

    [TestMethod]
    public void ReadingTheHashAgain_ReturnsTheSameValue()
    {
        DisplayList list = TypicalSlideScene.Build();

        UInt128 first = list.ContentHash;

        Assert.AreEqual(first, list.ContentHash);
        Assert.AreEqual(first, list.ContentHash);
    }

    [TestMethod]
    public void ReadingTheHashFromManyThreadsAtOnce_ReturnsOneValue()
    {
        DisplayList list = TypicalSlideScene.Build();
        UInt128 expected = XxHash128.HashToUInt128(Encoding.UTF8.GetBytes(DisplayListTextWriter.ToText(list)));
        var results = new UInt128[16];

        Parallel.For(0, results.Length, i => results[i] = list.ContentHash);

        Assert.IsTrue(results.All(value => value == expected));
    }

    // ------------------------------------------------------------------ constructs without a text form

    [TestMethod]
    public void AListWithAForeignLinkOrTagEntry_HasNoHash_AndSaysSoOnEveryRead()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        PathId region = builder.AddPath(Rect(0f, 0f, 1f, 1f));
        builder.Link(region, builder.AddLink(new object()));
        DisplayList withLink = builder.Build();

        var tagged = new DisplayListBuilder(new SizeF(10f, 10f));
        TagId tag = tagged.AddTag(new object());
        tagged.BeginTag(tag);
        tagged.EndTag();
        DisplayList withTag = tagged.Build();

        Assert.ThrowsExactly<InvalidOperationException>(() => withLink.ContentHash);
        Assert.ThrowsExactly<InvalidOperationException>(() => withLink.ContentHash);
        Assert.ThrowsExactly<InvalidOperationException>(() => withTag.ContentHash);
    }

    // ------------------------------------------------------------------ scenes

    private sealed class SceneOptions
    {
        internal float X { get; init; } = 10f;

        internal float Green { get; init; } = 0.5f;

        internal string? ElementRef { get; init; } = "slide:256/shape:2";

        internal string ImageName { get; init; } = "content hash picture";

        internal string? IccName { get; init; }

        internal IFontFaceRef Face { get; init; } = BoxGlyphFontFace.Default;

        internal string Label { get; init; } = "Title slide";

        internal int PageIndex { get; init; }

        internal float PageWidth { get; init; } = 960f;

        internal ColorF? Background { get; init; } = new ColorF(1f, 1f, 1f, 1f);

        internal bool SwapFills { get; init; }

        internal bool DroppedFill { get; init; }

        internal bool ResourcesFirstInReverse { get; init; }
    }

    // A page with an element scope, two fills, an image and a glyph run; each option changes one thing.
    private static DisplayList Scene(SceneOptions options)
    {
        var builder = new DisplayListBuilder(
            new SizeF(options.PageWidth, 540f),
            new PageInfo(PageKind.Slide, options.PageIndex, options.Label, "en-US", "slide:256"),
            options.Background);
        Path frame = Rect(options.X, 40f, 400f, 300f);
        Path bar = Rect(40f, 400f, 260f, 80f);
        Paint fill = new SolidPaint(new ColorF(0.9f, options.Green, 0.1f, 1f));
        Paint ink = new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1f));
        if (options.ResourcesFirstInReverse)
        {
            builder.AddPaint(ink);
            builder.AddPaint(fill);
            builder.AddPath(bar);
            builder.AddPath(frame);
            builder.AddPath(Rect(1f, 2f, 3f, 4f));
        }

        BlobId? profile = options.IccName is { } iccName ? BlobId.Compute(Encoding.UTF8.GetBytes(iccName)) : null;
        ImageId picture = builder.AddImage(ImageResource.CreateRaster(
            BlobId.Compute(Encoding.UTF8.GetBytes(options.ImageName)),
            ImageFormat.Png,
            new Size2I(640, 320),
            96f,
            96f,
            profile is null ? ImageColorSpace.Srgb : ImageColorSpace.ProfiledRgb,
            profile));

        if (options.ElementRef is { } elementRef)
        {
            builder.BeginElement(elementRef);
        }

        PathId framePath = builder.AddPath(frame);
        PathId barPath = builder.AddPath(bar);
        PaintId fillPaint = builder.AddPaint(fill);
        if (options.SwapFills)
        {
            builder.FillPath(barPath, fillPaint);
            builder.FillPath(framePath, fillPaint);
        }
        else
        {
            builder.FillPath(framePath, fillPaint);
            builder.FillPath(barPath, fillPaint);
        }

        if (options.DroppedFill)
        {
            builder.FillPath(builder.AddPath(new PathBuilder().ToPath()), fillPaint);
        }

        builder.DrawImage(picture, new Matrix3x2(200f, 0f, 0f, 100f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        if (options.ElementRef is not null)
        {
            builder.EndElement();
        }

        GlyphRunId run = builder.AddGlyphRun(GlyphRun.Create(
            options.Face,
            24f,
            [43u, 44u],
            GlyphPositions.FromAdvances([14.4f, 14.4f]),
            new PointF(60f, 90f),
            GlyphOrientation.Horizontal,
            0,
            "en-US",
            "Hi",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)]));
        builder.DrawGlyphRun(run, builder.AddPaint(ink));
        return builder.Build();
    }

    private static DisplayList BuildTwoShapes(bool pathsFirst, bool decoys)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f), new PageInfo(PageKind.Slide, 0, "two"));
        if (decoys)
        {
            builder.AddPath(Rect(90f, 90f, 1f, 1f));
            builder.AddStroke(new StrokeStyle(9f));
        }

        PathId a;
        PathId b;
        PaintId red;
        PaintId blue;
        if (pathsFirst)
        {
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
            blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        }
        else
        {
            blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
            red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
            b = builder.AddPath(Rect(20f, 20f, 10f, 10f));
            a = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        }

        builder.FillPath(a, red);
        builder.FillPath(b, blue);
        builder.StrokePath(a, builder.AddStroke(new StrokeStyle(1f)), blue);
        return builder.Build();
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }
}
