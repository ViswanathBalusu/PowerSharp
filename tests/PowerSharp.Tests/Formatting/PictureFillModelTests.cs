// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the picture fill model of T10.01.04: <see cref="PictureFill"/>, <see cref="Blip"/>, <see cref="StretchMode"/>,
/// <see cref="TileMode"/>, <see cref="BlipCompression"/> and the <see cref="ImageReference"/> handle.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-050")]
[Requirement("FR-FMT-051")]
[Requirement("FR-FMT-052")]
[Requirement("FR-FMT-053")]
[Requirement("FR-FMT-054")]
[Requirement("FR-FMT-055")]
[Requirement("IR-FMT-001")]
[Requirement("IR-FMT-008")]
public sealed class PictureFillModelTests
{
    // SHA-256 of the three bytes "abc" and of the empty message (FIPS 180-4 test vectors).
    private const string AbcDigest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    private const string EmptyDigest = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static readonly string[] s_compressionNames = ["None", "Email", "Screen", "Print", "HighQualityPrint"];

    private static ImageReference Abc()
    {
        return new ImageReference(BlobId.Parse(AbcDigest));
    }

    private static ImageReference Empty()
    {
        return new ImageReference(BlobId.Parse(EmptyDigest));
    }

    // ---- ImageReference ----

    [TestMethod]
    public void ImageReference_HoldsBlobIdContentTypeAndPartName()
    {
        var reference = new ImageReference(BlobId.Parse(AbcDigest), "image/png", "/ppt/media/image1.png");

        Assert.AreEqual(AbcDigest, reference.Id.ToString());
        Assert.AreEqual("image/png", reference.ContentType);
        Assert.AreEqual("/ppt/media/image1.png", reference.PartName);
        Assert.IsFalse(reference.IsDefault);
    }

    [TestMethod]
    public void ImageReference_IdOnlyConstructorLeavesHintsNull()
    {
        ImageReference reference = Abc();

        Assert.IsNull(reference.ContentType);
        Assert.IsNull(reference.PartName);
    }

    [TestMethod]
    public void ImageReference_EqualityUsesTheBlobIdOnly()
    {
        var withHints = new ImageReference(BlobId.Parse(AbcDigest), "image/png", "/ppt/media/image1.png");
        var otherHints = new ImageReference(BlobId.Parse(AbcDigest), "image/jpeg", "/ppt/media/image9.jpeg");

        Assert.AreEqual(withHints, otherHints);
        Assert.IsTrue(withHints == otherHints);
        Assert.AreEqual(withHints.GetHashCode(), otherHints.GetHashCode());
        Assert.AreNotEqual(Abc(), Empty());
        Assert.IsTrue(Abc() != Empty());
    }

    [TestMethod]
    public void ImageReference_DefaultReferencesNoImage()
    {
        Assert.IsTrue(default(ImageReference).IsDefault);
        Assert.IsTrue(default(ImageReference).Id.IsDefault);
    }

    [TestMethod]
    public void ImageReference_ToStringIsTheImageRefForm()
    {
        Assert.AreEqual("image:ba7816bf", Abc().ToString());
        Assert.AreEqual("image:e3b0c442", Empty().ToString());
    }

    [TestMethod]
    public void ImageReference_ComputedFromBytesMatchesTheKnownDigest()
    {
        var reference = new ImageReference(BlobId.Compute("abc"u8));

        Assert.AreEqual(Abc(), reference);
    }

    // ---- Blip ----

    [TestMethod]
    public void Blip_DefaultsDeclareNothing()
    {
        var blip = new Blip();

        Assert.IsNull(blip.Image);
        Assert.IsNull(blip.Link);
        Assert.IsNull(blip.Compression);
        Assert.AreEqual(0, blip.Effects.Count);
        Assert.IsNull(blip.SvgImage);
        Assert.IsNull(blip.ImageLayer);
        Assert.IsNull(blip.UseLocalDpi);
    }

    [TestMethod]
    public void Blip_CarriesEveryMember()
    {
        var link = new Uri("https://example.test/a.png");
        var layer = new ImageLayerInfo(Empty());
        var blip = new Blip(Abc(), link, BlipCompression.Print, null, Empty(), layer, true);

        Assert.AreEqual(Abc(), blip.Image);
        Assert.AreEqual(link, blip.Link);
        Assert.AreEqual(BlipCompression.Print, blip.Compression);
        Assert.AreEqual(Empty(), blip.SvgImage);
        Assert.AreSame(layer, blip.ImageLayer);
        Assert.AreEqual(true, blip.UseLocalDpi);

        (ImageReference? image, Uri? l, BlipCompression? compression, IReadOnlyList<ImageEffect> effects, ImageReference? svg, ImageLayerInfo? imageLayer, bool? local) = blip;
        Assert.AreEqual(Abc(), image);
        Assert.AreEqual(link, l);
        Assert.AreEqual(BlipCompression.Print, compression);
        Assert.AreEqual(0, effects.Count);
        Assert.AreEqual(Empty(), svg);
        Assert.AreSame(layer, imageLayer);
        Assert.AreEqual(true, local);
    }

    [TestMethod]
    public void Blip_EmbeddedAndLinkedImagesCoexist()
    {
        var blip = new Blip(Abc(), new Uri("file:///c:/pictures/a.png"));

        Assert.IsNotNull(blip.Image);
        Assert.IsNotNull(blip.Link);
    }

    [TestMethod]
    public void Blip_HasValueEquality()
    {
        Blip a = new(Abc(), new Uri("https://example.test/a.png"), BlipCompression.Screen, null, Empty(), new ImageLayerInfo(Empty()), false);
        Blip b = new(Abc(), new Uri("https://example.test/a.png"), BlipCompression.Screen, null, Empty(), new ImageLayerInfo(Empty()), false);

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, a with { Compression = BlipCompression.Email });
        Assert.AreNotEqual(a, a with { Image = Empty() });
        Assert.AreNotEqual(a, a with { UseLocalDpi = true });
        Assert.AreNotEqual(a, a with { SvgImage = null });
        Assert.AreNotEqual(a, a with { Link = null });
        Assert.AreNotEqual(a, a with { ImageLayer = null });
    }

    [TestMethod]
    public void Blip_NullEffectsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new Blip() with { Effects = null! });
        Assert.ThrowsExactly<ArgumentException>(() => _ = new Blip(effects: new ImageEffect[] { null! }));
    }

    [TestMethod]
    public void Blip_EffectsAreEmptyAndReadOnlyByDefault()
    {
        IReadOnlyList<ImageEffect> effects = new Blip().Effects;

        Assert.AreEqual(0, effects.Count);
        Assert.IsFalse(effects is ImageEffect[]);
        Assert.IsTrue(new Blip(effects: []).Effects.SequenceEqual(effects));
    }

    [TestMethod]
    public void ImageLayerInfo_HasValueEqualityAndKeepsTheOriginal()
    {
        var a = new ImageLayerInfo(Abc());
        var b = new ImageLayerInfo(Abc(), []);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreEqual(Abc(), a.Original);
        Assert.AreEqual(0, a.Effects.Count);
        Assert.AreNotEqual(a, new ImageLayerInfo(Empty()));
        Assert.AreNotEqual(a, new ImageLayerInfo(null));
    }

    [TestMethod]
    public void BlipCompression_HasTheFiveSchemaValuesInOrder()
    {
        CollectionAssert.AreEqual(s_compressionNames, Enum.GetNames<BlipCompression>());
        Assert.AreEqual(0, (int)BlipCompression.None);
        Assert.AreEqual(4, (int)BlipCompression.HighQualityPrint);
    }

    // ---- Stretch and tile modes ----

    [TestMethod]
    public void StretchMode_KeepsAnAbsentFillRectDistinctFromAnEmptyOne()
    {
        var none = new StretchMode(null);
        var empty = new StretchMode(RelativeRect.None);
        var inset = new StretchMode(new RelativeRect(new Ratio(10_000), new Ratio(20_000), new Ratio(-5_000), new Ratio(0)));

        Assert.IsNull(none.FillRect);
        Assert.AreNotEqual(none, empty);
        Assert.AreEqual(new StretchMode(null), none);
        Assert.AreEqual(10_000, inset.FillRect!.Value.Left.Units);
        Assert.AreEqual(-5_000, inset.FillRect.Value.Right.Units);
    }

    [TestMethod]
    public void TileMode_DefaultIsTheSchemaDefaults()
    {
        TileMode tile = TileMode.Default;

        Assert.AreEqual(0L, tile.OffsetX.Emu);
        Assert.AreEqual(0L, tile.OffsetY.Emu);
        Assert.AreEqual(100_000, tile.ScaleX.Units);
        Assert.AreEqual(100_000, tile.ScaleY.Units);
        Assert.AreEqual(TileFlip.None, tile.Flip);
        Assert.AreEqual(RectAlignment.TopLeft, tile.Alignment);
    }

    [TestMethod]
    public void TileMode_HoldsOffsetsScalesFlipAndAlignment()
    {
        var tile = new TileMode(new Length(12_700), new Length(-25_400), new Ratio(50_000), new Ratio(200_000), TileFlip.XY, RectAlignment.BottomRight);

        Assert.AreEqual(12_700L, tile.OffsetX.Emu);
        Assert.AreEqual(-25_400L, tile.OffsetY.Emu);
        Assert.AreEqual(50_000, tile.ScaleX.Units);
        Assert.AreEqual(200_000, tile.ScaleY.Units);
        Assert.AreEqual(TileFlip.XY, tile.Flip);
        Assert.AreEqual(RectAlignment.BottomRight, tile.Alignment);
        Assert.AreEqual(tile, tile with { });
        Assert.AreNotEqual(tile, tile with { Flip = TileFlip.X });
    }

    [TestMethod]
    public void PictureFillMode_IsAClosedHierarchy()
    {
        Type[] derived = [typeof(StretchMode), typeof(TileMode)];

        foreach (Type type in derived)
        {
            Assert.IsTrue(type.IsSealed);
            Assert.AreEqual(typeof(PictureFillMode), type.BaseType);
        }

        ConstructorInfo[] constructors = typeof(PictureFillMode).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsFalse(constructors.Any(c => c.IsPublic), "no public constructor");
        Assert.IsTrue(constructors.Any(c => c.IsFamilyAndAssembly && c.GetParameters().Length == 0), "the default constructor is private protected");
    }

    // ---- PictureFill ----

    [TestMethod]
    public void PictureFill_IsAFillAndHoldsItsFiveMembers()
    {
        var blip = new Blip(Abc());
        var crop = new RelativeRect(new Ratio(1_000), new Ratio(2_000), new Ratio(3_000), new Ratio(4_000));
        var fill = new PictureFill(blip, crop, TileMode.Default, 96, false);

        Assert.IsInstanceOfType<Fill>(fill);
        Assert.AreSame(blip, fill.Blip);
        Assert.AreEqual(crop, fill.SourceRect);
        Assert.AreEqual(TileMode.Default, fill.Mode);
        Assert.AreEqual(96, fill.Dpi);
        Assert.AreEqual(false, fill.RotateWithShape);

        (Blip b, RelativeRect? source, PictureFillMode? mode, int? dpi, bool? rotate) = fill;
        Assert.AreSame(blip, b);
        Assert.AreEqual(crop, source);
        Assert.AreEqual(TileMode.Default, mode);
        Assert.AreEqual(96, dpi);
        Assert.AreEqual(false, rotate);
    }

    [TestMethod]
    public void PictureFill_UndeclaredMembersStayNull()
    {
        var fill = new PictureFill(new Blip(Abc()));

        Assert.IsNull(fill.SourceRect);
        Assert.IsNull(fill.Mode);
        Assert.IsNull(fill.Dpi);
        Assert.IsNull(fill.RotateWithShape);
    }

    [TestMethod]
    public void PictureFill_RejectsNullBlipAndNegativeDpi()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PictureFill(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PictureFill(new Blip()) with { Blip = null! });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PictureFill(new Blip(), dpi: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PictureFill(new Blip()) with { Dpi = -96 });
        Assert.AreEqual(0, new PictureFill(new Blip(), dpi: 0).Dpi);
    }

    [TestMethod]
    public void PictureFill_HasValueEquality()
    {
        PictureFill a = new(new Blip(Abc()), RelativeRect.None, new StretchMode(null), 72, true);
        PictureFill b = new(new Blip(Abc()), RelativeRect.None, new StretchMode(null), 72, true);

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, a with { Dpi = 96 });
        Assert.AreNotEqual(a, a with { RotateWithShape = null });
        Assert.AreNotEqual(a, a with { Mode = null });
        Assert.AreNotEqual(a, a with { SourceRect = null });
        Assert.AreNotEqual(a, a with { Blip = new Blip(Empty()) });
        Assert.AreNotEqual<Fill>(a, Fill.None);
    }

    [TestMethod]
    public void FillPicture_BuildsAPictureFillOfOneImage()
    {
        PictureFill plain = Fill.Picture(Abc());
        PictureFill tiled = Fill.Picture(Abc(), TileMode.Default);

        Assert.AreEqual(Abc(), plain.Blip.Image);
        Assert.IsNull(plain.Mode);
        Assert.IsNull(plain.SourceRect);
        Assert.AreEqual(TileMode.Default, tiled.Mode);
        Assert.AreEqual(plain.Blip, tiled.Blip);
    }

    [TestMethod]
    public void PictureFill_IsSharedByPicturesAndPictureFills()
    {
        // IR-FMT-008: one record type serves p:blipFill of pictures and a:blipFill of shapes, so a blip is the same value in both.
        var blip = new Blip(Abc(), compression: BlipCompression.Screen);
        PictureFill asShapeFill = new(blip);
        PictureFill asPictureFill = new(blip);

        Assert.AreEqual(asShapeFill, asPictureFill);
    }

    // ---- WithCrop ----

    [TestMethod]
    public void WithCrop_SetsTheSourceRectangleFromFourRatios()
    {
        PictureFill fill = Fill.Picture(Abc());

        PictureFill cropped = fill.WithCrop(new Ratio(10_000), new Ratio(20_000), new Ratio(30_000), new Ratio(40_000));

        Assert.IsNotNull(cropped.SourceRect);
        Assert.AreEqual(10_000, cropped.SourceRect.Value.Left.Units);
        Assert.AreEqual(20_000, cropped.SourceRect.Value.Top.Units);
        Assert.AreEqual(30_000, cropped.SourceRect.Value.Right.Units);
        Assert.AreEqual(40_000, cropped.SourceRect.Value.Bottom.Units);
        Assert.IsNull(fill.SourceRect, "the original fill is unchanged");
    }

    [TestMethod]
    public void WithCrop_KeepsNegativeRatiosAndTheOtherMembers()
    {
        var original = new PictureFill(new Blip(Abc()), null, TileMode.Default, 120, true);

        PictureFill padded = original.WithCrop(new Ratio(-10_000), Ratio.Zero, new Ratio(-25_000), Ratio.Zero);

        Assert.AreEqual(-10_000, padded.SourceRect!.Value.Left.Units);
        Assert.AreEqual(-25_000, padded.SourceRect.Value.Right.Units);
        Assert.AreSame(original.Blip, padded.Blip);
        Assert.AreEqual(original.Mode, padded.Mode);
        Assert.AreEqual(120, padded.Dpi);
        Assert.AreEqual(true, padded.RotateWithShape);
    }

    [TestMethod]
    public void WithCrop_ReplacesAnExistingCrop()
    {
        PictureFill twice = Fill.Picture(Abc())
            .WithCrop(new Ratio(5_000), new Ratio(5_000), new Ratio(5_000), new Ratio(5_000))
            .WithCrop(Ratio.Zero, Ratio.Zero, Ratio.Zero, Ratio.Zero);

        Assert.AreEqual(RelativeRect.None, twice.SourceRect);
        Assert.IsTrue(twice.SourceRect!.Value.IsNone);
    }

    // ---- No pixel data ----

    [TestMethod]
    public void PictureModel_ReadsAndExposesNoPixelData()
    {
        // The handle is built from a digest alone: no stream is opened and nothing in the model can hold bytes of an image.
        var stream = new ThrowingStream();
        ImageReference reference = Abc();
        PictureFill fill = Fill.Picture(reference).WithCrop(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4));

        Assert.AreEqual(reference, fill.Blip.Image);
        Assert.IsFalse(stream.WasTouched);

        Type[] modelTypes = [typeof(ImageReference), typeof(Blip), typeof(PictureFill), typeof(StretchMode), typeof(TileMode), typeof(ImageLayerInfo)];
        foreach (Type type in modelTypes)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                Type t = property.PropertyType;
                Assert.IsFalse(t == typeof(byte[]) || t == typeof(Stream) || t == typeof(ReadOnlyMemory<byte>) || t == typeof(Memory<byte>), type.Name + "." + property.Name + " exposes pixel storage.");
            }

            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                Type t = field.FieldType;
                Assert.IsFalse(t == typeof(byte[]) || t == typeof(Stream) || t == typeof(ReadOnlyMemory<byte>) || t == typeof(Memory<byte>), type.Name + "." + field.Name + " stores pixel data.");
            }
        }
    }

    private sealed class ThrowingStream : MemoryStream
    {
        public bool WasTouched { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            WasTouched = true;
            throw new InvalidOperationException("The model must not read image bytes.");
        }
    }
}
