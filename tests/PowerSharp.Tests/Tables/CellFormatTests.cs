// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>
/// Tests of the cell format model (T13.01.03): the declared margins, anchor, text direction, overflow, six borders, fill and cell 3D format of spec 13 section 4.4,
/// their effective defaults, the rejected group fill, the chapter 10 and 11 types they reuse, images in a cell fill counting as used, and the format through
/// rollback, undo and redo.
/// </summary>
/// <remarks>
/// The expected defaults are the numbers of ECMA-376-1:2016 §21.1.3.17 and spec 13 FR-TBL-040 to FR-TBL-043, written out here, not read from the code.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-040")]
[Requirement("FR-TBL-041")]
[Requirement("FR-TBL-042")]
[Requirement("FR-TBL-043")]
[Requirement("FR-TBL-044")]
[Requirement("FR-TBL-045")]
[Requirement("FR-TBL-046")]
[Requirement("IR-TBL-004")]
[Requirement("IR-TBL-003")]
public sealed class CellFormatTests
{
    // ---- Fixtures ----

    private static Table NewTable(int rows, int columns)
    {
        var widths = new Length[columns];
        Array.Fill(widths, new Length(1000));
        var heights = new Length[rows];
        Array.Fill(heights, new Length(500));
        return new Table(widths, heights);
    }

    private static Table AddTable(Presentation presentation, int rows, int columns)
    {
        Table table = NewTable(rows, columns);
        AddSlide(presentation).Shapes.Shapes.Add(table);
        return table;
    }

    private static ColorSpec Color(byte red)
    {
        return ColorSpec.FromSrgb(red, 0x20, 0x30);
    }

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 4);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static void SameValue<T>(T expected, T actual)
        where T : notnull
    {
        Assert.AreEqual(expected, actual);
    }

    private static CellFormat NewFormat()
    {
        return new TableCell().Format;
    }

    // ---- Defaults ----

    [TestMethod]
    public void ANewFormat_DeclaresNothing()
    {
        CellFormat format = NewFormat();

        Assert.IsNull(format.MarginLeft);
        Assert.IsNull(format.MarginRight);
        Assert.IsNull(format.MarginTop);
        Assert.IsNull(format.MarginBottom);
        Assert.IsNull(format.Anchor);
        Assert.IsNull(format.AnchorRawToken);
        Assert.IsNull(format.AnchorCenter);
        Assert.IsNull(format.Vertical);
        Assert.IsNull(format.VerticalRawToken);
        Assert.IsNull(format.HorizontalOverflow);
        Assert.IsNull(format.HorizontalOverflowRawToken);
        Assert.IsNull(format.BorderLeft);
        Assert.IsNull(format.BorderRight);
        Assert.IsNull(format.BorderTop);
        Assert.IsNull(format.BorderBottom);
        Assert.IsNull(format.BorderDiagonalDown);
        Assert.IsNull(format.BorderDiagonalUp);
        Assert.IsNull(format.Fill);
        Assert.IsNull(format.Cell3D);
        Assert.IsTrue(format.IsEmpty);
        Assert.IsFalse(format.HasPreserved);
    }

    // FR-TBL-040 to FR-TBL-043 and SR-TBL-020: the numbers of the standard, independent of the code.
    [TestMethod]
    public void TheEffectiveDefaults_AreThoseOfTheStandard()
    {
        Assert.AreEqual(91_440L, CellFormat.DefaultHorizontalMargin.Emu);
        Assert.AreEqual(45_720L, CellFormat.DefaultVerticalMargin.Emu);
        SameValue(TextAnchor.Top, CellFormat.DefaultAnchor);
        Assert.AreEqual("t", TextTokens.Anchor.ToToken(CellFormat.DefaultAnchor));
        SameValue(false, CellFormat.DefaultAnchorCenter);
        SameValue(VerticalTextKind.Horizontal, CellFormat.DefaultVertical);
        Assert.AreEqual("horz", TextTokens.VerticalText.ToToken(CellFormat.DefaultVertical));
        SameValue(TextHorizontalOverflow.Clip, CellFormat.DefaultHorizontalOverflow);
        Assert.AreEqual("clip", TextTokens.HorizontalOverflow.ToToken(CellFormat.DefaultHorizontalOverflow));
        SameValue(PresetMaterial.Plastic, CellFormat.DefaultMaterial);
        Assert.AreEqual("plastic", PresetMaterialTokens.GetToken(CellFormat.DefaultMaterial));

        // 0.1 inch and 0.05 inch at 914,400 EMU per inch.
        Assert.AreEqual(914_400L / 10, CellFormat.DefaultHorizontalMargin.Emu);
        Assert.AreEqual(914_400L / 20, CellFormat.DefaultVerticalMargin.Emu);
    }

    [TestMethod]
    public void TheEffectiveDefaults_AreNotDeclaredValues()
    {
        CellFormat format = NewFormat();

        // A format that declares the default is not empty: the file said it, and it is written back (SR-TBL-023).
        format.MarginLeft = CellFormat.DefaultHorizontalMargin;
        Assert.AreEqual(CellFormat.DefaultHorizontalMargin, format.MarginLeft);
        Assert.IsFalse(format.IsEmpty);
        format.MarginLeft = null;
        Assert.IsTrue(format.IsEmpty);

        format.HorizontalOverflow = TextHorizontalOverflow.Clip;
        Assert.AreEqual(TextHorizontalOverflow.Clip, format.HorizontalOverflow);
        Assert.IsFalse(format.IsEmpty);
    }

    // ---- Margins ----

    [TestMethod]
    public void EachMargin_IsItsOwnValue()
    {
        CellFormat format = NewFormat();

        format.MarginLeft = new Length(1);
        format.MarginRight = new Length(2);
        format.MarginTop = new Length(3);
        format.MarginBottom = new Length(4);

        Assert.AreEqual(new Length(1), format.MarginLeft);
        Assert.AreEqual(new Length(2), format.MarginRight);
        Assert.AreEqual(new Length(3), format.MarginTop);
        Assert.AreEqual(new Length(4), format.MarginBottom);
        format.MarginTop = null;
        Assert.IsNull(format.MarginTop);
        Assert.AreEqual(new Length(4), format.MarginBottom);
    }

    [TestMethod]
    [DataRow(-1L)]
    [DataRow(int.MaxValue + 1L)]
    [DataRow(long.MaxValue)]
    public void AMargin_OutsideZeroToInt32_IsRefused_AndNothingChanges(long emu)
    {
        using Presentation presentation = NewPresentation();
        CellFormat format = AddTable(presentation, 1, 1)[0, 0].Format;
        format.MarginLeft = new Length(7);
        long version = presentation.Version;

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.MarginLeft = new Length(emu)).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.MarginRight = new Length(emu)).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.MarginTop = new Length(emu)).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.MarginBottom = new Length(emu)).ParamName);

        Assert.AreEqual(new Length(7), format.MarginLeft);
        Assert.IsNull(format.MarginRight);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void TheMarginLimits_AreAccepted()
    {
        CellFormat format = NewFormat();

        format.MarginLeft = new Length(0);
        format.MarginRight = new Length(int.MaxValue);

        Assert.AreEqual(0L, format.MarginLeft!.Value.Emu);
        Assert.AreEqual((long)int.MaxValue, format.MarginRight!.Value.Emu);
    }

    [TestMethod]
    public void AFile_MayDeclareANegativeMargin_AsOneChange()
    {
        using Presentation presentation = NewPresentation();
        CellFormat format = AddTable(presentation, 1, 1)[0, 0].Format;
        long version = presentation.Version;

        format.LoadMargins(new Length(-5), null, new Length(int.MinValue), new Length(9));

        Assert.AreEqual(new Length(-5), format.MarginLeft);
        Assert.IsNull(format.MarginTop);
        Assert.AreEqual(new Length(int.MinValue), format.MarginRight);
        Assert.AreEqual(new Length(9), format.MarginBottom);
        Assert.AreEqual(version + 1, presentation.Version);

        format.LoadMargins(new Length(-5), null, new Length(int.MinValue), new Length(9));
        Assert.AreEqual(version + 1, presentation.Version);

        Assert.AreEqual("top", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.LoadMargins(null, new Length(int.MaxValue + 1L), null, null)).ParamName);
        Assert.AreEqual("bottom", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.LoadMargins(null, null, null, new Length(int.MinValue - 1L))).ParamName);
        Assert.AreEqual(new Length(-5), format.MarginLeft);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    // ---- Anchor, direction and overflow ----

    [TestMethod]
    [DataRow(TextAnchor.Top, "t")]
    [DataRow(TextAnchor.Center, "ctr")]
    [DataRow(TextAnchor.Bottom, "b")]
    [DataRow(TextAnchor.Justified, "just")]
    [DataRow(TextAnchor.Distributed, "dist")]
    public void EveryAnchor_IsSupported_AndMapsToItsSchemaToken(TextAnchor anchor, string token)
    {
        CellFormat format = NewFormat();
        format.Anchor = anchor;

        Assert.AreEqual(anchor, format.Anchor);
        Assert.IsNull(format.AnchorRawToken);

        CellFormat fromFile = NewFormat();
        fromFile.SetAnchorToken(token);
        Assert.AreEqual(anchor, fromFile.Anchor);
        Assert.IsNull(fromFile.AnchorRawToken);
    }

    [TestMethod]
    [DataRow(VerticalTextKind.Horizontal, "horz")]
    [DataRow(VerticalTextKind.Vertical, "vert")]
    [DataRow(VerticalTextKind.Vertical270, "vert270")]
    [DataRow(VerticalTextKind.WordArtVertical, "wordArtVert")]
    [DataRow(VerticalTextKind.EastAsianVertical, "eaVert")]
    [DataRow(VerticalTextKind.MongolianVertical, "mongolianVert")]
    [DataRow(VerticalTextKind.WordArtVerticalRtl, "wordArtVertRtl")]
    public void EveryTextDirection_IsSupported_AndMapsToItsSchemaToken(VerticalTextKind kind, string token)
    {
        CellFormat format = NewFormat();
        format.Vertical = kind;

        Assert.AreEqual(kind, format.Vertical);
        Assert.IsNull(format.VerticalRawToken);

        CellFormat fromFile = NewFormat();
        fromFile.SetVerticalToken(token);
        Assert.AreEqual(kind, fromFile.Vertical);
        Assert.IsNull(fromFile.VerticalRawToken);
    }

    [TestMethod]
    [DataRow(TextHorizontalOverflow.Clip, "clip")]
    [DataRow(TextHorizontalOverflow.Overflow, "overflow")]
    public void BothOverflows_AreSupported_AndMapToTheirSchemaToken(TextHorizontalOverflow overflow, string token)
    {
        CellFormat format = NewFormat();
        format.HorizontalOverflow = overflow;

        Assert.AreEqual(overflow, format.HorizontalOverflow);
        Assert.IsNull(format.HorizontalOverflowRawToken);

        CellFormat fromFile = NewFormat();
        fromFile.SetHorizontalOverflowToken(token);
        Assert.AreEqual(overflow, fromFile.HorizontalOverflow);
        Assert.IsNull(fromFile.HorizontalOverflowRawToken);
    }

    [TestMethod]
    public void TheSetters_RefuseUnknownAndUndefinedMembers_AndNothingChanges()
    {
        using Presentation presentation = NewPresentation();
        CellFormat format = AddTable(presentation, 1, 1)[0, 0].Format;
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => format.Anchor = TextAnchor.Unknown);
        _ = Assert.ThrowsExactly<ArgumentException>(() => format.Vertical = VerticalTextKind.Unknown);
        _ = Assert.ThrowsExactly<ArgumentException>(() => format.HorizontalOverflow = TextHorizontalOverflow.Unknown);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.Anchor = (TextAnchor)77).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.Vertical = (VerticalTextKind)77).ParamName);
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => format.HorizontalOverflow = (TextHorizontalOverflow)77).ParamName);

        Assert.IsTrue(format.IsEmpty);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ATokenThatTheSchemaDoesNotList_IsKeptForWriteBack_AndReplacedByAMember()
    {
        CellFormat format = NewFormat();

        format.SetAnchorToken("middle");
        format.SetVerticalToken("Vert");
        format.SetHorizontalOverflowToken("ellipsis");

        Assert.AreEqual(TextAnchor.Unknown, format.Anchor);
        Assert.AreEqual("middle", format.AnchorRawToken);
        Assert.AreEqual(VerticalTextKind.Unknown, format.Vertical);
        Assert.AreEqual("Vert", format.VerticalRawToken);
        Assert.AreEqual(TextHorizontalOverflow.Unknown, format.HorizontalOverflow);
        Assert.AreEqual("ellipsis", format.HorizontalOverflowRawToken);

        format.Anchor = TextAnchor.Bottom;
        format.Vertical = VerticalTextKind.Vertical;
        format.HorizontalOverflow = TextHorizontalOverflow.Overflow;
        Assert.IsNull(format.AnchorRawToken);
        Assert.IsNull(format.VerticalRawToken);
        Assert.IsNull(format.HorizontalOverflowRawToken);

        Assert.AreEqual("token", Assert.ThrowsExactly<ArgumentException>(() => format.SetAnchorToken(string.Empty)).ParamName);
        Assert.AreEqual("token", Assert.ThrowsExactly<ArgumentNullException>(() => format.SetVerticalToken(null!)).ParamName);
        Assert.AreEqual("token", Assert.ThrowsExactly<ArgumentException>(() => format.SetHorizontalOverflowToken("a\u0001b")).ParamName);
    }

    [TestMethod]
    public void TheAnchorCentring_IsANullableFlag()
    {
        CellFormat format = NewFormat();

        format.AnchorCenter = false;
        Assert.AreEqual(false, format.AnchorCenter);
        Assert.IsFalse(format.IsEmpty);
        format.AnchorCenter = true;
        Assert.AreEqual(true, format.AnchorCenter);
        format.AnchorCenter = null;
        Assert.IsNull(format.AnchorCenter);
    }

    // IR-TBL-004: the chapter 11 types are reused, not copied.
    [TestMethod]
    public void TheTextTypes_AreThoseOfChapter11_AndThereIsNoSecondHorizontalOverflow()
    {
        Type format = typeof(CellFormat);

        Assert.AreEqual(typeof(TextAnchor?), format.GetProperty(nameof(CellFormat.Anchor))!.PropertyType);
        Assert.AreEqual(typeof(VerticalTextKind?), format.GetProperty(nameof(CellFormat.Vertical))!.PropertyType);
        Assert.AreEqual(typeof(TextHorizontalOverflow?), format.GetProperty(nameof(CellFormat.HorizontalOverflow))!.PropertyType);
        Assert.AreEqual(typeof(TextHorizontalOverflow?), typeof(TextBodyProperties).GetProperty(nameof(TextBodyProperties.HorizontalOverflow))!.PropertyType);
        Assert.IsFalse(typeof(CellFormat).Assembly.GetTypes().Any(static type => type.Name == "HorizontalOverflow"));
        Assert.AreEqual(typeof(LineProperties), format.GetProperty(nameof(CellFormat.BorderLeft))!.PropertyType);
        Assert.AreEqual(typeof(Fill), format.GetProperty(nameof(CellFormat.Fill))!.PropertyType);
        Assert.AreEqual(typeof(Bevel3D), typeof(Cell3D).GetProperty(nameof(Cell3D.Bevel))!.PropertyType);
        Assert.AreEqual(typeof(LightRig3D), typeof(Cell3D).GetProperty(nameof(Cell3D.LightRig))!.PropertyType);
        Assert.AreEqual(typeof(PresetMaterial?), typeof(Cell3D).GetProperty(nameof(Cell3D.Material))!.PropertyType);
    }

    // ---- Borders ----

    [TestMethod]
    public void TheSixBorders_AreIndependent()
    {
        CellFormat format = NewFormat();
        LineProperties[] lines = [.. Enumerable.Range(1, 6).Select(static i => LineProperties.Solid(ColorSpec.FromSrgb((byte)i, 0, 0), new Length(i * 100)))];

        format.BorderLeft = lines[0];
        format.BorderRight = lines[1];
        format.BorderTop = lines[2];
        format.BorderBottom = lines[3];
        format.BorderDiagonalDown = lines[4];
        format.BorderDiagonalUp = lines[5];

        Assert.AreSame(lines[0], format.BorderLeft);
        Assert.AreSame(lines[1], format.BorderRight);
        Assert.AreSame(lines[2], format.BorderTop);
        Assert.AreSame(lines[3], format.BorderBottom);
        Assert.AreSame(lines[4], format.BorderDiagonalDown);
        Assert.AreSame(lines[5], format.BorderDiagonalUp);
        format.BorderTop = null;
        Assert.IsNull(format.BorderTop);
        Assert.AreSame(lines[3], format.BorderBottom);
    }

    // FR-TBL-044: a line that declares no fill is "no border", which is not "inherit".
    [TestMethod]
    public void ALineWithoutAFill_IsADeclaredBorder_AndIsNotTheSameAsInheriting()
    {
        CellFormat format = NewFormat();
        var noFill = new LineProperties(width: new Length(12700));
        var explicitNone = new LineProperties(width: new Length(12700), fill: Fill.None);

        format.BorderLeft = noFill;
        format.BorderRight = explicitNone;

        Assert.IsNotNull(format.BorderLeft);
        Assert.IsNull(format.BorderLeft.Fill);
        Assert.IsNotNull(format.BorderRight);
        Assert.AreEqual(Fill.None, format.BorderRight.Fill);
        Assert.IsNull(format.BorderTop);
        Assert.IsFalse(format.IsEmpty);
        Assert.AreNotEqual(noFill, explicitNone);
    }

    // ---- Fill ----

    [TestMethod]
    public void EveryFillKindExceptTheGroupFill_IsAccepted()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage image = presentation.Images.Add(Png(3));
        Fill[] fills =
        [
            Fill.None,
            Fill.Solid(Color(1)),
            Fill.LinearGradient(Angle.Quarter, new GradientStop(Ratio.Zero, Color(1)), new GradientStop(Ratio.One, Color(2))),
            Fill.Pattern(PresetPattern.Percent5, Color(1), Color(2)),
            Fill.Picture(image.Reference),
        ];
        CellFormat format = NewFormat();

        foreach (Fill fill in fills)
        {
            format.Fill = fill;
            Assert.AreEqual(fill, format.Fill);
        }

        format.Fill = null;
        Assert.IsNull(format.Fill);
    }

    [TestMethod]
    public void TheGroupFill_IsRejected_AndNothingChanges()
    {
        using Presentation presentation = NewPresentation();
        CellFormat format = AddTable(presentation, 1, 1)[0, 0].Format;
        format.Fill = Fill.Solid(Color(5));
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => format.Fill = Fill.Group);

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(Fill.Solid(Color(5)), format.Fill);
        Assert.AreEqual(version, presentation.Version);
        _ = Assert.ThrowsExactly<ArgumentException>(() => NewFormat().Fill = new GroupFill());
    }

    [TestMethod]
    public void ADeclaredNoFill_IsNotAnAbsentFill()
    {
        CellFormat format = NewFormat();

        format.Fill = Fill.None;

        Assert.IsNotNull(format.Fill);
        Assert.IsFalse(format.IsEmpty);
    }

    // ---- Cell 3D ----

    [TestMethod]
    public void TheCell3D_HoldsBevelLightRigAndMaterial_AsAValue()
    {
        var bevel = new Bevel3D(new Length(76200), new Length(38100), BevelPreset.Circle);
        var rig = new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null);
        var cell3D = new Cell3D(bevel, rig, PresetMaterial.Metal);
        CellFormat format = NewFormat();

        format.Cell3D = cell3D;

        Assert.AreSame(cell3D, format.Cell3D);
        Assert.AreEqual(new Cell3D(bevel with { }, rig with { }, PresetMaterial.Metal), cell3D);
        Assert.AreNotEqual(new Cell3D(bevel, rig, PresetMaterial.Matte), cell3D);
        Assert.AreEqual(new Cell3D(null, null, null), new Cell3D(null, null, null));
        Assert.IsNull(cell3D.RawMaterialToken);
        format.Cell3D = null;
        Assert.IsTrue(format.IsEmpty);
    }

    [TestMethod]
    public void AnEmptyCell3D_IsADeclaredElement_AndAMaterialTokenOfTheFileIsKept()
    {
        CellFormat format = NewFormat();
        var empty = new Cell3D(null, null, null);
        var unknown = new Cell3D(null, null, PresetMaterial.Unknown, "chrome");

        format.Cell3D = empty;
        Assert.IsNotNull(format.Cell3D);
        Assert.IsFalse(format.IsEmpty);
        Assert.IsNull(format.Cell3D.Material);

        format.Cell3D = unknown;
        Assert.AreEqual(PresetMaterial.Unknown, format.Cell3D!.Material);
        Assert.AreEqual("chrome", format.Cell3D.RawMaterialToken);
    }

    // ---- Changes ----

    [TestMethod]
    public void EverySetter_IsOneChange_AndAnEqualValueIsNone()
    {
        using Presentation presentation = NewPresentation();
        CellFormat format = AddTable(presentation, 1, 1)[0, 0].Format;
        var line = LineProperties.Solid(Color(9), new Length(100));

        void AssertOneChange(Action set)
        {
            long version = presentation.Version;
            set();
            Assert.AreEqual(version + 1, presentation.Version);
            set();
            Assert.AreEqual(version + 1, presentation.Version);
        }

        AssertOneChange(() => format.MarginLeft = new Length(1));
        AssertOneChange(() => format.MarginRight = new Length(2));
        AssertOneChange(() => format.MarginTop = new Length(3));
        AssertOneChange(() => format.MarginBottom = new Length(4));
        AssertOneChange(() => format.Anchor = TextAnchor.Center);
        AssertOneChange(() => format.AnchorCenter = true);
        AssertOneChange(() => format.Vertical = VerticalTextKind.Vertical270);
        AssertOneChange(() => format.HorizontalOverflow = TextHorizontalOverflow.Overflow);
        AssertOneChange(() => format.BorderLeft = line);
        AssertOneChange(() => format.BorderRight = line);
        AssertOneChange(() => format.BorderTop = line);
        AssertOneChange(() => format.BorderBottom = line);
        AssertOneChange(() => format.BorderDiagonalDown = line);
        AssertOneChange(() => format.BorderDiagonalUp = line);
        AssertOneChange(() => format.Fill = Fill.Solid(Color(3)));
        AssertOneChange(() => format.Cell3D = new Cell3D(null, null, PresetMaterial.Clear));
        AssertOneChange(() => format.SetAnchorToken("weird"));
    }

    [TestMethod]
    public void ReadingTheFormat_CreatesItWithoutAChange_AndOneInstanceForTheLifeOfTheCell()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 2);
        long version = presentation.Version;
        TableCell cell = table[0, 0];

        Assert.IsNull(cell.FormatOrNull);
        CellFormat format = cell.Format;

        Assert.AreSame(format, cell.Format);
        Assert.AreSame(format, cell.FormatOrNull);
        Assert.AreSame(cell, format.Parent);
        Assert.AreSame(presentation, format.Presentation);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(table[0, 1].FormatOrNull);
        Assert.AreNotSame(format, table[0, 1].Format);
        Assert.AreEqual("the format of TableCell r0c0", format.DiagnosticName);
        Assert.AreEqual("CellFormat", new CellFormat().DiagnosticName);
    }

    [TestMethod]
    public void TheFirstReadFromSeveralThreads_YieldsOneInstance()
    {
        for (int round = 0; round < 20; round++)
        {
            var cell = new TableCell();
            var results = new CellFormat[16];

            _ = Parallel.For(0, results.Length, i => results[i] = cell.Format);

            Assert.IsTrue(results.All(format => ReferenceEquals(format, results[0])));
            Assert.AreSame(cell, results[0].Parent);
        }
    }

    [TestMethod]
    public void CopyDeclaredFrom_CopiesEveryMemberAsOneChange_AndClearDeclaredRemovesThem()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 2);
        CellFormat source = table[0, 0].Format;
        CellFormat target = table[0, 1].Format;
        source.MarginLeft = new Length(1);
        source.MarginRight = new Length(2);
        source.MarginTop = new Length(3);
        source.MarginBottom = new Length(4);
        source.SetAnchorToken("middle");
        source.AnchorCenter = true;
        source.Vertical = VerticalTextKind.EastAsianVertical;
        source.HorizontalOverflow = TextHorizontalOverflow.Overflow;
        source.BorderLeft = LineProperties.Solid(Color(1), new Length(10));
        source.BorderRight = LineProperties.Solid(Color(2), new Length(20));
        source.BorderTop = new LineProperties(width: new Length(30));
        source.BorderBottom = LineProperties.Solid(Color(4), new Length(40));
        source.BorderDiagonalDown = LineProperties.Solid(Color(5), new Length(50));
        source.BorderDiagonalUp = LineProperties.Solid(Color(6), new Length(60));
        source.Fill = Fill.Solid(Color(7));
        source.Cell3D = new Cell3D(null, null, PresetMaterial.Powder);
        target.Fill = Fill.None;
        long version = presentation.Version;

        target.CopyDeclaredFrom(source);

        Assert.AreEqual(version + 1, presentation.Version);
        foreach (PropertyInfo property in typeof(CellFormat).GetProperties().Where(static p => p.CanRead && p.GetIndexParameters().Length == 0 && p.Name != "HasPreserved" && p.Name != "Preserved"
            && p.DeclaringType == typeof(CellFormat)))
        {
            Assert.AreEqual(property.GetValue(source), property.GetValue(target), property.Name);
        }

        target.CopyDeclaredFrom(source);
        target.CopyDeclaredFrom(target);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual("middle", target.AnchorRawToken);

        target.ClearDeclared();
        Assert.AreEqual(version + 2, presentation.Version);
        Assert.IsTrue(target.IsEmpty);
        Assert.IsFalse(source.IsEmpty);
        Assert.AreEqual("source", Assert.ThrowsExactly<ArgumentNullException>(() => target.CopyDeclaredFrom(null!)).ParamName);
    }

    [TestMethod]
    public void ClearDeclared_KeepsPreservedContent()
    {
        CellFormat format = NewFormat();
        format.Fill = Fill.None;
        format.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.AfterChild(0), "urn:test", "x", "<t:x xmlns:t=\"urn:test\"/>", "t"));

        format.ClearDeclared();

        Assert.IsNull(format.Fill);
        Assert.IsTrue(format.HasPreserved);
        Assert.IsFalse(format.IsEmpty);
    }

    // ---- Rollback, undo and redo ----

    [TestMethod]
    public void Rollback_RestoresTheFormat()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 2);
        CellFormat format = table[1, 1].Format;
        format.MarginLeft = new Length(5);
        format.SetAnchorToken("middle");
        format.Fill = Fill.Solid(Color(1));
        _ = table[0, 0].Format;
        _ = table[0, 1].Format; // a border also goes to the neighbors
        _ = table[1, 0].Format;
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            format.MarginLeft = new Length(6);
            format.LoadMargins(new Length(-1), new Length(2), null, null);
            format.Anchor = TextAnchor.Bottom;
            format.AnchorCenter = true;
            format.Vertical = VerticalTextKind.Vertical;
            format.HorizontalOverflow = TextHorizontalOverflow.Overflow;
            format.BorderLeft = LineProperties.Solid(Color(2), new Length(3));
            format.BorderDiagonalUp = new LineProperties(width: new Length(1));
            format.Fill = Fill.None;
            format.Cell3D = new Cell3D(null, null, PresetMaterial.Metal);
            table[0, 0].Format.CopyDeclaredFrom(format);
            format.ClearDeclared();
            format.Fill = Fill.Solid(Color(9));
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.AreEqual(new Length(5), format.MarginLeft);
        Assert.AreEqual("middle", format.AnchorRawToken);
        Assert.AreEqual(Fill.Solid(Color(1)), format.Fill);
    }

    [TestMethod]
    public void UndoAndRedo_KeepTheFormat()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 1, 2);
        CellFormat format = table[0, 0].Format;
        _ = table[0, 1].Format;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        Action[] edits =
        [
            () => format.MarginLeft = new Length(10),
            () => format.Anchor = TextAnchor.Center,
            () => format.SetVerticalToken("sideways"),
            () => format.Fill = Fill.Solid(Color(4)),
            () => format.BorderTop = new LineProperties(width: new Length(7)),
            () => format.Cell3D = new Cell3D(null, null, PresetMaterial.Plastic),
            () => table[0, 1].Format.CopyDeclaredFrom(format),
            () => format.ClearDeclared(),
        ];
        var dump = new ModelStateDump();
        var states = new List<string> { dump.Dump(presentation) };
        foreach (Action edit in edits)
        {
            edit();
            states.Add(dump.Dump(presentation));
        }

        Assert.IsTrue(format.IsEmpty);
        for (int i = edits.Length - 1; i >= 0; i--)
        {
            Assert.IsNotNull(history.Undo());
            ModelStateDump.AssertSame(states[i], dump.Dump(presentation));
        }

        for (int i = 1; i <= edits.Length; i++)
        {
            Assert.IsNotNull(history.Redo());
            ModelStateDump.AssertSame(states[i], dump.Dump(presentation));
        }

        Assert.IsTrue(format.IsEmpty);
    }

    // ---- Images in the fill ----

    // An image that only a cell uses must count as used, or the save would drop it (FR-IMG-047, FR-IMG-048).
    [TestMethod]
    [Requirement("FR-IMG-047")]
    public void AnImageOfACellFill_IsAUseOfTheCell()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddTable(presentation, 2, 2);
        PresentationImage image = presentation.Images.Add(Png(3));
        PresentationImage other = presentation.Images.Add(Png(5));
        PresentationImage unused = presentation.Images.Add(Png(7));
        TableCell cell = table[1, 0];

        // Reading the format of the other cells creates empty formats; they declare no image.
        _ = table[0, 0].Format;
        cell.Format.Fill = Fill.Picture(image.Reference);

        Assert.AreEqual(new ImageUsage(cell, ImageUsageKind.ShapeFill, ImageUsageRole.Image), Assert.ContainsSingle(image.Usages));
        Assert.IsFalse(presentation.Images.Remove(image));
        Assert.IsTrue(presentation.Images.Remove(unused));

        table[1, 1].Format.Fill = Fill.Picture(image.Reference);
        table.Background = Fill.Picture(image.Reference);
        Assert.HasCount(3, image.Usages);
        CollectionAssert.AreEqual(new ModelNode[] { table, cell, table[1, 1] }.OrderBy(static node => node is Table ? 0 : 1).ThenBy(static node => node is TableCell c ? c.ColumnIndex : 0).ToArray(),
            image.Usages.Select(static usage => usage.Node).OrderBy(static node => node is Table ? 0 : 1).ThenBy(static node => node is TableCell c ? c.ColumnIndex : 0).ToArray());

        presentation.Images.ReplaceEverywhere(image, other);

        Assert.IsEmpty(image.Usages);
        Assert.HasCount(3, other.Usages);
        Assert.AreEqual(Fill.Picture(other.Reference), cell.Format.Fill);
        Assert.AreEqual(Fill.Picture(other.Reference), table[1, 1].Format.Fill);
        Assert.AreEqual(Fill.Picture(other.Reference), table.Background);
        Assert.IsNull(table[0, 0].Format.Fill);
        Assert.IsTrue(presentation.Images.Remove(image));

        cell.Format.Fill = Fill.Solid(Color(1));
        table[1, 1].Format.Fill = null;
        table.Background = null;
        Assert.IsEmpty(other.Usages);
    }

    [TestMethod]
    [Requirement("FR-IMG-047")]
    public void APictureFillInACellOfAnotherPage_IsFoundToo()
    {
        using Presentation presentation = NewPresentation();
        Table first = AddTable(presentation, 1, 1);
        Table second = AddTable(presentation, 1, 1);
        PresentationImage image = presentation.Images.Add(Png(3));

        first[0, 0].Format.Fill = Fill.Picture(image.Reference);
        second[0, 0].Format.Fill = Fill.Picture(image.Reference);

        CollectionAssert.AreEqual(new ModelNode[] { first[0, 0], second[0, 0] }, image.Usages.Select(static usage => usage.Node).ToArray());
    }

    // ---- API shape ----

    [TestMethod]
    public void TheFormat_IsASealedModelNode_ThatOnlyTheCellCreates()
    {
        Assert.IsTrue(typeof(CellFormat).IsPublic && typeof(CellFormat).IsSealed);
        Assert.IsTrue(typeof(ModelNode).IsAssignableFrom(typeof(CellFormat)));
        Assert.IsEmpty(typeof(CellFormat).GetConstructors());
        Assert.IsTrue(typeof(Cell3D).IsPublic && typeof(Cell3D).IsSealed);
        Assert.AreEqual(typeof(CellFormat), typeof(TableCell).GetProperty(nameof(TableCell.Format))!.PropertyType);
        Assert.IsNull(typeof(TableCell).GetProperty(nameof(TableCell.Format))!.SetMethod);
    }
}
