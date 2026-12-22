// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Reflection;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the picture frame model types: defaults, locks, natural size and relative scale, the defaults of API-created
/// pictures and the open-hierarchy opt-in (T14.01.01).
/// </summary>
/// <remarks>
/// Expected sizes are computed by hand: 1 inch is 914,400 EMU and 1 point 12,700 EMU, so a pixel at 96 DPI is 9,525 EMU and a
/// PNG <c>pHYs</c> of 5,000 pixels per metre is 127 DPI exactly.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-001")]
[Requirement("FR-IMG-002")]
[Requirement("FR-IMG-003")]
[Requirement("FR-IMG-004")]
[Requirement("FR-IMG-005")]
[Requirement("FR-IMG-006")]
[Requirement("FR-IMG-007")]
[Requirement("FR-IMG-009")]
[Requirement("FR-IMG-020")]
[Requirement("FR-IMG-021")]
[Requirement("IR-IMG-001")]
public sealed class PictureFrameModelTests
{
    private static readonly Guid s_seed = new("5d0c7a14-3e2b-4f61-8a9d-0b1c2d3e4f50");

    // ---- Fixtures ----

    private static (Presentation Presentation, ShapeTree Tree) NewTree()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        return (presentation, tree);
    }

    private static PictureFrame AddFrame(ShapeTree tree, Blip blip)
    {
        var frame = new PictureFrame { Fill = new PictureFill(blip) };
        tree.Shapes.Add(frame);
        return frame;
    }

    // A PNG header: signature, IHDR (8-bit RGBA) and, when given, pHYs in pixels per metre; then IEND. CRCs are not checked by the sniffer.
    private static byte[] Png(int width, int height, uint? pixelsPerMetre = null)
    {
        var bytes = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 6;
        AddChunk(bytes, "IHDR", ihdr);
        if (pixelsPerMetre is { } ppm)
        {
            byte[] phys = new byte[9];
            BinaryPrimitives.WriteUInt32BigEndian(phys, ppm);
            BinaryPrimitives.WriteUInt32BigEndian(phys.AsSpan(4), ppm);
            phys[8] = 1;
            AddChunk(bytes, "pHYs", phys);
        }

        AddChunk(bytes, "IEND", []);
        return [.. bytes];
    }

    private static void AddChunk(List<byte> bytes, string type, byte[] body)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)body.Length);
        bytes.AddRange(length);
        bytes.AddRange(Encoding.ASCII.GetBytes(type));
        bytes.AddRange(body);
        bytes.AddRange(new byte[4]);
    }

    private static Size2D Emu(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static void AssertOneChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before + 1, presentation.Version);
    }

    private static void AssertNoChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Hierarchy (FR-IMG-001, IR-IMG-001, PSR001) ----

    [TestMethod]
    public void PictureFrame_IsAnOpenModelHierarchyShape_DerivableOnlyInsideTheLibrary()
    {
        Type type = typeof(PictureFrame);

        Assert.IsTrue(type.IsPublic);
        Assert.IsFalse(type.IsSealed, "The chapter 15 media and camera-feed frames derive from PictureFrame.");
        Assert.IsFalse(type.IsAbstract);
        Assert.AreEqual(typeof(Shape), type.BaseType);

        // PSR001 accepts an unsealed public class only with this opt-in; the library is compiled with the analyzer as an error,
        // and NonSealedPublicClassAnalyzerTests.ClassWithModelHierarchyOptIn_IsAccepted covers the concrete-class case.
        Assert.IsTrue(type.GetCustomAttributes(inherit: false).Any(static a => a.GetType().Name == "ModelHierarchyAttribute"));
        Assert.IsFalse(
            type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Any(static c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly),
            "PictureFrame must not be derivable outside the document model.");
    }

    [TestMethod]
    public void ValueTypes_AreReadOnlyRecordStructs()
    {
        foreach (Type type in new[] { typeof(PictureLocks), typeof(CropInsets), typeof(FocalPoint), typeof(ScaleFactors) })
        {
            Assert.IsTrue(type.IsValueType, type.Name);
            Assert.IsTrue(type.IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), inherit: false), type.Name + " is readonly.");
            Assert.IsTrue(typeof(IEquatable<>).MakeGenericType(type).IsAssignableFrom(type), type.Name);
        }
    }

    // ---- Defaults (FR-IMG-002, FR-IMG-004, FR-IMG-007, FR-IMG-020) ----

    [TestMethod]
    public void NewFrame_HasTheDefaultsOfAPicThatDeclaresNothing()
    {
        var frame = new PictureFrame();

        Assert.AreEqual(ShapeKind.Picture, frame.Kind);
        Assert.IsNotNull(frame.Fill);
        Assert.IsNull(frame.Fill.Blip.Image);
        Assert.IsNull(frame.Fill.SourceRect);
        Assert.IsNull(frame.Fill.Mode);
        Assert.IsNull(frame.Image);
        Assert.AreEqual(default, frame.Locks);
        Assert.IsFalse(frame.Locks.HasAny);
        Assert.AreEqual(ShapeLockFlags.None, ((Shape)frame).Locks);
        Assert.IsTrue(frame.PreferRelativeResize);
        Assert.IsFalse(frame.IsPhoto);
        Assert.IsFalse(frame.IsCameo);
        Assert.IsNull(frame.NaturalSize);
        Assert.AreEqual(ScaleFactors.Identity, frame.RelativeScale);
        Assert.AreEqual(string.Empty, frame.Name);
        Assert.IsNotNull(frame.Format);
        Assert.IsNull(frame.Format.Fill);
    }

    [TestMethod]
    public void Fill_RejectsNull_AndImageFollowsTheBlip()
    {
        var frame = new PictureFrame();
        var image = new ImageReference(BlobId.Compute([1, 2, 3]));

        Assert.ThrowsExactly<ArgumentNullException>(() => frame.Fill = null!);
        Assert.IsNotNull(frame.Fill);

        frame.Fill = new PictureFill(new Blip(image));

        Assert.AreEqual(image, frame.Image);
    }

    [TestMethod]
    public void Setters_RecordOneChangeEach_AndNoOpsRecordNothing()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        PictureFrame frame = AddFrame(tree, new Blip());

        AssertOneChange(presentation, () => frame.PreferRelativeResize = false);
        AssertNoChange(presentation, () => frame.PreferRelativeResize = false);
        AssertOneChange(presentation, () => frame.Locks = frame.Locks with { NoMove = true });
        AssertNoChange(presentation, () => frame.Locks = new PictureLocks(NoMove: true));
        AssertOneChange(presentation, () => frame.Fill = frame.Fill.WithCrop(new Ratio(1000), Ratio.Zero, Ratio.Zero, Ratio.Zero));
        AssertNoChange(presentation, () => frame.Fill = frame.Fill with { });
    }

    // ---- Locks (FR-IMG-020, FR-IMG-021) ----

    [TestMethod]
    public void EveryLock_RoundTripsThroughWith_AndMapsToItsShapeLockFlag()
    {
        (Func<PictureLocks, PictureLocks> Set, Func<PictureLocks, bool> Get, ShapeLockFlags Flag)[] locks =
        [
            (static l => l with { NoGrouping = true }, static l => l.NoGrouping, ShapeLockFlags.Grouping),
            (static l => l with { NoSelect = true }, static l => l.NoSelect, ShapeLockFlags.Select),
            (static l => l with { NoRotation = true }, static l => l.NoRotation, ShapeLockFlags.Rotate),
            (static l => l with { NoChangeAspect = true }, static l => l.NoChangeAspect, ShapeLockFlags.AspectRatio),
            (static l => l with { NoMove = true }, static l => l.NoMove, ShapeLockFlags.Move),
            (static l => l with { NoResize = true }, static l => l.NoResize, ShapeLockFlags.Resize),
            (static l => l with { NoEditPoints = true }, static l => l.NoEditPoints, ShapeLockFlags.EditPoints),
            (static l => l with { NoAdjustHandles = true }, static l => l.NoAdjustHandles, ShapeLockFlags.AdjustHandles),
            (static l => l with { NoChangeArrowheads = true }, static l => l.NoChangeArrowheads, ShapeLockFlags.ChangeArrowheads),
            (static l => l with { NoChangeShapeType = true }, static l => l.NoChangeShapeType, ShapeLockFlags.ChangeShapeType),
            (static l => l with { NoCrop = true }, static l => l.NoCrop, ShapeLockFlags.Crop),
        ];

        Assert.HasCount(11, locks);
        ShapeLockFlags all = ShapeLockFlags.None;
        foreach ((Func<PictureLocks, PictureLocks> set, Func<PictureLocks, bool> get, ShapeLockFlags flag) in locks)
        {
            var frame = new PictureFrame();

            frame.Locks = set(frame.Locks);

            Assert.IsTrue(get(frame.Locks), flag.ToString());
            Assert.IsTrue(frame.Locks.HasAny, flag.ToString());
            Assert.AreEqual(flag, ((Shape)frame).Locks, "The picture lock is the " + flag + " flag of the shape.");

            frame.Locks = frame.Locks with { };
            Assert.AreEqual(set(default), frame.Locks, "Writing the value back changes nothing.");

            frame.Locks = default;
            Assert.IsFalse(get(frame.Locks), flag.ToString());
            Assert.AreEqual(ShapeLockFlags.None, ((Shape)frame).Locks);
            all |= flag;
        }

        Assert.AreEqual(Shape.GetSupportedLocks(ShapeKind.Picture), all, "The eleven locks are the a:picLocks set.");
    }

    [TestMethod]
    public void ShapeLocks_SetThroughTheBase_AreSeenAsPictureLocks()
    {
        var frame = new PictureFrame();

        ((Shape)frame).Locks = ShapeLockFlags.Crop | ShapeLockFlags.AspectRatio;

        Assert.AreEqual(new PictureLocks(NoChangeAspect: true, NoCrop: true), frame.Locks);
    }

    [TestMethod]
    public void Locks_AreNotEnforcedByTheTypedApi()
    {
        var frame = new PictureFrame
        {
            Locks = new PictureLocks(true, true, true, true, true, true, true, true, true, true, true),
        };

        frame.Fill = frame.Fill.WithCrop(new Ratio(10_000), Ratio.Zero, Ratio.Zero, Ratio.Zero);
        frame.PreferRelativeResize = false;
        frame.Name = "Locked";

        Assert.AreEqual(new Ratio(10_000), frame.Fill.SourceRect!.Value.Left);
        Assert.AreEqual("Locked", frame.Name);
    }

    // ---- Natural size (FR-IMG-003, FR-IMG-005, spec 14 section 6.1) ----

    [TestMethod]
    public void NaturalSize_IsNull_WithoutAnImage()
    {
        (_, ShapeTree tree) = NewTree();
        PictureFrame frame = AddFrame(tree, new Blip());

        Assert.IsNull(frame.NaturalSize);
        Assert.AreEqual(ScaleFactors.Identity, frame.RelativeScale);
    }

    [TestMethod]
    public void NaturalSize_OfAPngWithoutResolution_Uses96Dpi()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId id = presentation.Blobs.Add(Png(200, 100));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(id)));

        // 200 px and 100 px at 9,525 EMU per pixel.
        Assert.AreEqual(Emu(1_905_000, 952_500), frame.NaturalSize);
    }

    [TestMethod]
    public void NaturalSize_OfAPngWithPhys_UsesItsResolution()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId id = presentation.Blobs.Add(Png(254, 127, pixelsPerMetre: 5_000));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(id)));

        // 5,000 px/m is 127 DPI: 254 px is 2 in and 127 px is 1 in.
        Assert.AreEqual(Emu(1_828_800, 914_400), frame.NaturalSize);
    }

    [TestMethod]
    public void NaturalSize_OfAnSvgOnlyBlip_IsTheSvgIntrinsicSize()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId id = presentation.Blobs.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"></svg>"));
        PictureFrame frame = AddFrame(tree, new Blip(svgImage: new ImageReference(id)));

        // 96 px by 48 px at 96 px per inch is 1 in by 0.5 in.
        Assert.AreEqual(Emu(914_400, 457_200), frame.NaturalSize);
    }

    [TestMethod]
    public void NaturalSize_PrefersTheRasterImage_OverTheSvg()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId raster = presentation.Blobs.Add(Png(96, 96));
        BlobId svg = presentation.Blobs.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"></svg>"));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(raster), svgImage: new ImageReference(svg)));

        Assert.AreEqual(Emu(914_400, 914_400), frame.NaturalSize);
    }

    [TestMethod]
    public void NaturalSize_IsNull_ForAStaleHandleAnUnknownFormatOrADetachedFrame()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        PictureFrame stale = AddFrame(tree, new Blip(new ImageReference(BlobId.Compute(Png(11, 11)))));
        BlobId text = presentation.Blobs.Add("not an image"u8);
        PictureFrame unknown = AddFrame(tree, new Blip(new ImageReference(text)));
        var detached = new PictureFrame { Fill = new PictureFill(new Blip(new ImageReference(presentation.Blobs.Add(Png(10, 10))))) };

        Assert.IsNull(stale.NaturalSize, "A stale handle remains a valid frame without a size (FR-IMG-003).");
        Assert.IsNull(unknown.NaturalSize);
        Assert.IsNull(detached.NaturalSize);
        Assert.AreEqual(ScaleFactors.Identity, stale.RelativeScale);
    }

    [TestMethod]
    public void NaturalSize_FollowsAReplacedImage()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId first = presentation.Blobs.Add(Png(96, 48));
        BlobId second = presentation.Blobs.Add(Png(48, 96));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(first)));

        Assert.AreEqual(Emu(914_400, 457_200), frame.NaturalSize);

        frame.Fill = frame.Fill with { Blip = new Blip(new ImageReference(second)) };

        Assert.AreEqual(Emu(457_200, 914_400), frame.NaturalSize);
    }

    // ---- Relative scale (FR-IMG-006) ----

    [TestMethod]
    public void RelativeScale_OfAnUncroppedFrame_IsFrameOverNaturalSize()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId id = presentation.Blobs.Add(Png(200, 100));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(id)));
        frame.FrameExtent = Emu(3_810_000, 476_250);

        // 3,810,000 ÷ 1,905,000 = 200 %, 476,250 ÷ 952,500 = 50 %.
        Assert.AreEqual(new ScaleFactors(new Ratio(200_000), new Ratio(50_000)), frame.RelativeScale);
    }

    [TestMethod]
    public void RelativeScale_OfACroppedFrame_DividesByTheVisiblePart()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        BlobId id = presentation.Blobs.Add(Png(200, 100));
        PictureFrame frame = AddFrame(tree, new Blip(new ImageReference(id)));
        frame.Fill = frame.Fill.WithCrop(new Ratio(25_000), new Ratio(10_000), new Ratio(25_000), Ratio.Zero);
        frame.FrameExtent = Emu(952_500, 1_714_500);

        // Visible width 50 % of 1,905,000 = 952,500 → 100 %; visible height 90 % of 952,500 = 857,250 → 1,714,500 is 200 %.
        Assert.AreEqual(new ScaleFactors(new Ratio(100_000), new Ratio(200_000)), frame.RelativeScale);
    }

    [TestMethod]
    public void RelativeScale_WithANegativeCrop_CountsThePadding()
    {
        // Natural 1,905,000 wide, padded by 50 % on the right: the visible region is 150 %, 2,857,500 EMU; a frame of 1,428,750 is 50 %.
        ScaleFactors scale = PictureFrame.ComputeRelativeScale(
            Emu(1_428_750, 952_500),
            Emu(1_905_000, 952_500),
            new RelativeRect(Ratio.Zero, Ratio.Zero, new Ratio(-50_000), Ratio.Zero));

        Assert.AreEqual(new ScaleFactors(new Ratio(50_000), Ratio.One), scale);
    }

    [TestMethod]
    public void RelativeScale_IsIdentity_WhenASizeIsUnknown_AndPerAxisWhenTheCropLeavesNothing()
    {
        Size2D natural = Emu(1_905_000, 952_500);

        Assert.AreEqual(ScaleFactors.Identity, PictureFrame.ComputeRelativeScale(null, natural, null));
        Assert.AreEqual(ScaleFactors.Identity, PictureFrame.ComputeRelativeScale(Emu(1, 1), null, null));
        Assert.AreEqual(
            new ScaleFactors(Ratio.One, new Ratio(200_000)),
            PictureFrame.ComputeRelativeScale(Emu(500, 1_905_000), natural, new RelativeRect(new Ratio(60_000), Ratio.Zero, new Ratio(40_000), Ratio.Zero)));
        Assert.AreEqual(
            new ScaleFactors(new Ratio(int.MaxValue), Ratio.One),
            PictureFrame.ComputeRelativeScale(Emu(long.MaxValue / 4, 1), Emu(1, 1), null),
            "A scale beyond the range of Ratio is clamped.");
        Assert.AreEqual(
            new ScaleFactors(Ratio.One, new Ratio(200_000)),
            PictureFrame.ComputeRelativeScale(Emu(500, 2), Emu(0, 1), null),
            "A zero natural extent is unknown on that axis.");
    }

    // ---- API-created pictures (FR-IMG-009) ----

    [TestMethod]
    public void CreateNew_HasThePowerPointDefaults_AndIsNamedAfterItsId()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var blip = new Blip(new ImageReference(presentation.Blobs.Add(Png(10, 10))));

        var frame = PictureFrame.CreateNew(blip);
        frame.ApplyDefaultName();

        Assert.AreEqual(string.Empty, frame.Name, "A frame without an ID keeps its name.");
        Assert.AreEqual(new PictureLocks(NoChangeAspect: true), frame.Locks);
        Assert.IsTrue(frame.PreferRelativeResize);
        Assert.AreSame(blip, frame.Fill.Blip);
        Assert.AreEqual(new StretchMode(RelativeRect.None), frame.Fill.Mode);
        Assert.IsNull(frame.Fill.SourceRect);

        tree.Shapes.Add(new AutoShape());
        tree.Shapes.Add(frame);
        frame.ApplyDefaultName();

        Assert.AreEqual(3u, frame.Id);
        Assert.AreEqual("Picture 2", frame.Name, "PowerPoint names a picture after its ID less one.");
        Assert.ThrowsExactly<ArgumentNullException>(() => PictureFrame.CreateNew(null!));
    }

    // ---- Value types ----

    [TestMethod]
    public void CropInsets_ConvertToAndFromTheSourceRectangle()
    {
        var crop = new CropInsets(new Ratio(1), new Ratio(-2), new Ratio(3), new Ratio(100_001));

        Assert.AreEqual(new RelativeRect(new Ratio(1), new Ratio(-2), new Ratio(3), new Ratio(100_001)), crop.ToRelativeRect());
        Assert.AreEqual(crop, CropInsets.FromRelativeRect(crop.ToRelativeRect()));
        Assert.IsTrue(CropInsets.None.IsNone);
        Assert.AreEqual(default, CropInsets.None);
        Assert.IsFalse(crop.IsNone);
    }

    [TestMethod]
    public void FocalPoint_AcceptsFractionsOfTheImage_AndRejectsOthers()
    {
        Assert.AreEqual(0.5, FocalPoint.Center.X);
        Assert.AreEqual(0.5, FocalPoint.Center.Y);
        Assert.AreEqual(new FocalPoint(0, 1), new FocalPoint(0, 0) with { Y = 1 });
        (double x, double y) = new FocalPoint(0.25, 0.75);
        Assert.AreEqual(0.25, x);
        Assert.AreEqual(0.75, y);

        Assert.AreEqual("x", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FocalPoint(-0.01, 0)).ParamName);
        Assert.AreEqual("y", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FocalPoint(0, double.NaN)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FocalPoint.Center with { X = 1.5 });
        Assert.AreEqual("FocalPoint { X = 0.25, Y = 0.5 }", new FocalPoint(0.25, 0.5).ToString());
    }

    [TestMethod]
    public void ScaleFactors_Identity_IsOneHundredPercentOnBothAxes()
    {
        Assert.AreEqual(100_000, ScaleFactors.Identity.Width.Units);
        Assert.AreEqual(100_000, ScaleFactors.Identity.Height.Units);
        Assert.AreEqual(new ScaleFactors(Ratio.Zero, Ratio.Zero), default(ScaleFactors));
    }
}
