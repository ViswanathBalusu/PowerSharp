// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Writer;

namespace PowerSharp.Tests.Formats.Odf.Masters;

/// <summary>
/// Tests of <see cref="MasterRegrouper"/> (T23.04.05): a deck of two masters with eleven layouts goes through <see cref="MasterPageWriter"/> and comes back with
/// the same structure when the markers are there, and as one master for each page when they are not.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-089")]
[Requirement("FR-ODP-090")]
public sealed class MasterRegrouperTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const uint FirstId = 2_147_483_648;

    private static readonly (string Name, string Token, PlaceholderType[] Types)[] s_layouts =
    [
        ("Title Slide", "title", [PlaceholderType.CenteredTitle, PlaceholderType.Subtitle]),
        ("Title and Content", "obj", [PlaceholderType.Title, PlaceholderType.Body]),
        ("Two Content", "twoObj", [PlaceholderType.Title, PlaceholderType.Body, PlaceholderType.Body]),
        ("Text and Chart", "txAndObj", [PlaceholderType.Title, PlaceholderType.Body, PlaceholderType.Chart]),
        ("Title Only", "titleOnly", [PlaceholderType.Title]),
        ("Blank", "blank", []),
    ];

    [TestMethod]
    public void Build_TwoMastersElevenLayouts_ComeBackAsTheyWere()
    {
        byte[] part = Write(OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
        using var run = new OdfReadRun();
        run.ReadStylesPart(part);

        Assert.HasCount(2, run.Presentation.Masters);
        Assert.AreEqual("Red|Blue", string.Join('|', run.Presentation.Masters.Select(static m => m.Name)));
        uint id = FirstId;
        for (int m = 0; m < 2; m++)
        {
            SlideMaster master = run.Presentation.Masters[m];
            Assert.AreEqual(id++, master.PageId);
            Assert.AreEqual(m == 0 ? "AA0000" : "0000AA", ((SolidFill)master.Background.Properties!.Fill!).Color.Srgb.ToHex());
            Assert.AreEqual("Title|Body 1|DateTime 2|Footer 3|SlideNumber 4", string.Join('|', OdfReadRun.Placeholders(master)));
            Assert.HasCount(m == 0 ? 6 : 5, master.Layouts);
            for (int l = 0; l < master.Layouts.Count; l++)
            {
                SlideLayout layout = master.Layouts[l];
                (string name, string token, PlaceholderType[] types) = s_layouts[l];
                Assert.AreEqual(id++, layout.PageId);
                Assert.AreEqual(name, layout.Name);
                Assert.AreEqual(token, layout.LayoutTypeToken, name);
                Assert.IsNull(layout.Background.Properties, name);
                PlaceholderType[] expected = [.. types, PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber];
                CollectionAssert.AreEqual(expected, layout.Shapes.Shapes.Select(static s => s.Placeholder!.Value.Type).ToArray(), name);
                for (int p = 0; p < types.Length; p++)
                {
                    Rect2D box = Box(p);
                    Assert.AreEqual((box.X.Emu, box.Y.Emu, box.Width.Emu, box.Height.Emu), OdfReadRun.Box(layout.Shapes.Shapes[p]), name);
                }
            }
        }

        Assert.AreEqual(0, run.Count("PS0702"));
        Assert.AreEqual(0, run.Count("PS2310"), "the layouts are the ones of the file");
    }

    [TestMethod]
    public void Build_SlideOnAMarkedPage_UsesItsLayout()
    {
        using var run = new OdfReadRun();
        run.ReadStylesPart(Write(OdfExtensions.PowerSharpRoundTrip));
        string name = run.Masters.Pages[7].Name;
        _ = run.ReadContent("<draw:page draw:name=\"a\" draw:master-page-name=\"" + name + "\"/>");
        Assert.AreSame(run.Presentation.Masters[1].Layouts[1], run.Presentation.Slides[0].Layout);
        Assert.HasCount(5, run.Presentation.Masters[1].Layouts);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Build_WithoutMarkers_EachPageIsAMaster(bool markersInFile)
    {
        using var run = new OdfReadRun(new OdpLoadOptions { UseRoundTripMarkers = !markersInFile });
        run.ReadStylesPart(Write(markersInFile ? OdfExtensions.PowerSharpRoundTrip : OdfExtensions.None));
        Assert.HasCount(11, run.Presentation.Masters);
        run.Pages.Complete();
        foreach (SlideMaster master in run.Presentation.Masters)
        {
            Assert.HasCount(1, master.Layouts, master.Name);
        }
    }

    [TestMethod]
    public void Build_MasterAndLayoutShapes_GoWhereTheyBelong()
    {
        static string Box(string name, string marker)
        {
            return "<draw:frame draw:name=\"" + name + "\" " + marker + " svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame>";
        }

        static string Page(uint layout, string shapes)
        {
            return "<style:master-page style:name=\"M" + layout + "\" style:page-layout-name=\"PM1\" ps:master-id=\"2147483648\" ps:layout-id=\"" + layout + "\" ps:master-name=\"M\" ps:layout-name=\"L" + layout + "\">" + shapes + "</style:master-page>";
        }

        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty,
            Page(2_147_483_649, Box("logo", string.Empty) + Box("line", "ps:layout-shape=\"true\"")) + Page(2_147_483_650, string.Empty) + Page(2_147_483_651, Box("logo", string.Empty)));
        SlideMaster master = run.Presentation.Masters.Single();
        Assert.AreEqual("logo", string.Join('|', master.Shapes.Shapes.Select(static s => s.Name)));
        Assert.AreEqual("line", string.Join('|', master.Layouts[0].Shapes.Shapes.Select(static s => s.Name)));
        Assert.IsTrue(master.Layouts[0].ShowMasterShapes);
        Assert.IsFalse(master.Layouts[1].ShowMasterShapes);
        Assert.IsTrue(master.Layouts[2].ShowMasterShapes);
    }

    [TestMethod]
    [DataRow("ps:master-id=\"5\" ps:layout-id=\"6\"", "the identifiers are below the range of masters")]
    [DataRow("ps:master-id=\"-1\" ps:layout-id=\"99999999999999999999\"", "the identifiers are no numbers of the model")]
    [DataRow("ps:master-id=\"2147483648\"", "one marker is missing")]
    public void Build_DamagedMarkers_StillGiveAMaster(string markers, string why)
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master.Replace("style:page-layout-name", markers + " style:page-layout-name", StringComparison.Ordinal))
            .ReadContent("<draw:page draw:master-page-name=\"Default\"/>");
        Assert.HasCount(1, run.Presentation.Masters, why);
        Assert.IsGreaterThanOrEqualTo(FirstId, run.Presentation.Masters[0].PageId, why);
        Assert.IsNotNull(run.Presentation.Slides[0].Layout, why);
    }

    private static Rect2D Box(int index)
    {
        // Whole centimeters: title on top, then columns.
        return index == 0
            ? new Rect2D(new Length(360_000), new Length(360_000), new Length(9_000_000), new Length(720_000))
            : new Rect2D(new Length(360_000 + ((index - 1) * 5_040_000)), new Length(1_800_000), new Length(4_680_000), new Length(3_600_000));
    }

    private static byte[] Write(OdfExtensions extensions)
    {
        using var run = new WriterRun(extensions);
        uint id = FirstId;
        foreach ((string master, int count, Rgb24 color) in ((string, int, Rgb24)[])[("Red", 6, new Rgb24(0xAA, 0, 0)), ("Blue", 5, new Rgb24(0, 0, 0xAA))])
        {
            uint masterId = id++;
            for (int l = 0; l < count; l++)
            {
                var placeholders = new List<MasterPagePlaceholder>();
                for (int p = 0; p < s_layouts[l].Types.Length; p++)
                {
                    placeholders.Add(new MasterPagePlaceholder(s_layouts[l].Types[p], Box(p), PlaceholderOrientation.Horizontal, null));
                }

                int x = 0;
                foreach (PlaceholderType type in (PlaceholderType[])[PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber])
                {
                    placeholders.Add(new MasterPagePlaceholder(type, new Rect2D(new Length(360_000 + (x++ * 3_600_000)), new Length(5_400_000), new Length(2_880_000), new Length(360_000)), PlaceholderOrientation.Horizontal, null));
                }

                _ = run.Writer.Add(new MasterPageSource(master, s_layouts[l].Name, masterId, id++, new MasterTextStyles(), placeholders, Background: ColorSpec.FromSrgb(color)));
            }
        }

        return run.Part();
    }

    private sealed class FakeTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }

    private sealed class WriterRun : IDisposable
    {
        private readonly OdfReadRun _owner = new();
        private readonly OutlineStyleWriter _outline;
        private readonly AutomaticStyleTable _automatic = new("M");

        public WriterRun(OdfExtensions extensions)
        {
            var theme = new OdfThemeResolver(new FakeTheme(), static _ => null, _owner.Scope.Diagnostics);
            _outline = new OutlineStyleWriter(theme, _owner.Scope);
            Writer = new MasterPageWriter(
                _outline,
                _automatic,
                new OdfTargetProfile(OdfVersion.Odf13, extensions),
                SlideSize.FromPreset(SlideSizePreset.Widescreen),
                new Size2D(new Length(6_858_000), new Length(9_144_000)),
                _owner.Scope);
        }

        public MasterPageWriter Writer { get; }

        public byte[] Part()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Styles,
                OdfVersion.Odf13,
                xml =>
                {
                    xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                    Writer.WritePageLayouts(xml);
                    _automatic.Write(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "styles", OfficeNs);
                    _outline.Write(xml);
                    Writer.WritePresentationLayouts(xml);
                    xml.WriteEndElement();
                    xml.WriteStartElement("office", "master-styles", OfficeNs);
                    Writer.WriteMasterPages(xml);
                    xml.WriteEndElement();
                },
                _owner.Scope);
            return buffer.ToArray();
        }

        public void Dispose()
        {
            _owner.Dispose();
        }
    }
}
