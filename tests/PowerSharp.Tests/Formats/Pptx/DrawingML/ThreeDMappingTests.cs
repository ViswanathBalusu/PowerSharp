// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the 3D reader and writer (<see cref="ThreeDReader"/>, <see cref="ThreeDWriter"/>, T10.04.03). The expected records and the golden XML are worked out by hand from
/// <c>CT_Scene3D</c>, <c>CT_Camera</c>, <c>CT_LightRig</c>, <c>CT_SphereCoords</c>, <c>CT_Backdrop</c>, <c>CT_Shape3D</c> and <c>CT_Bevel</c> of ECMA-376 Part 1 section 20.1.5 (attribute
/// names, child order, required attributes and defaults) as spec 10 SR-FMT-100 to SR-FMT-105 list them, and from the units of spec 10 section 3.2 (EMU, 1/60,000 degree,
/// 1/100,000), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-100")]
[Requirement("SR-FMT-101")]
[Requirement("SR-FMT-102")]
[Requirement("SR-FMT-103")]
[Requirement("SR-FMT-104")]
[Requirement("SR-FMT-105")]
[Requirement("SR-FMT-111")]
public sealed class ThreeDMappingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string X = "urn:test:x";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0x00, 0x00, 0x00);

    // Every member away from its default, in schema order.
    private const string FullScene =
        "<a:scene3d>"
        + "<a:camera prst=\"perspectiveFront\" fov=\"2700000\" zoom=\"150000\"><a:rot lat=\"1200000\" lon=\"2400000\" rev=\"3600000\"/></a:camera>"
        + "<a:lightRig rig=\"balanced\" dir=\"tr\"><a:rot lat=\"600000\" lon=\"700000\" rev=\"800000\"/></a:lightRig>"
        + "<a:backdrop><a:anchor x=\"100\" y=\"-200\" z=\"300\"/><a:norm dx=\"1\" dy=\"2\" dz=\"3\"/><a:up dx=\"-4\" dy=\"5\" dz=\"6\"/></a:backdrop>"
        + "</a:scene3d>";

    private const string FullShape =
        "<a:sp3d z=\"12700\" extrusionH=\"76200\" contourW=\"25400\" prstMaterial=\"softEdge\">"
        + "<a:bevelT w=\"50800\" h=\"25400\" prst=\"angle\"/>"
        + "<a:bevelB w=\"1\" h=\"2\" prst=\"cross\"/>"
        + "<a:extrusionClr>" + Red + "</a:extrusionClr>"
        + "<a:contourClr><a:schemeClr val=\"accent1\"/></a:contourClr>"
        + "</a:sp3d>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static Scene3D FullSceneRecord()
    {
        return new Scene3D(
            new Camera3D(
                PresetCamera.PerspectiveFront,
                new Angle(2_700_000),
                new Ratio(150_000),
                new Rotation3D(new Angle(1_200_000), new Angle(2_400_000), new Angle(3_600_000))),
            new LightRig3D(LightRigType.Balanced, LightRigDirection.TopRight, new Rotation3D(new Angle(600_000), new Angle(700_000), new Angle(800_000))),
            new Backdrop3D(
                new Point3D(new Length(100), new Length(-200), new Length(300)),
                new Vector3D(new Length(1), new Length(2), new Length(3)),
                new Vector3D(new Length(-4), new Length(5), new Length(6))));
    }

    private static Shape3D FullShapeRecord()
    {
        return new Shape3D(
            Z: new Length(12_700),
            ExtrusionHeight: new Length(76_200),
            ContourWidth: new Length(25_400),
            Material: PresetMaterial.SoftEdge,
            Top: new Bevel3D(new Length(50_800), new Length(25_400), BevelPreset.Angle),
            Bottom: new Bevel3D(new Length(1), new Length(2), BevelPreset.Cross),
            ExtrusionColor: s_red,
            ContourColor: ColorSpec.FromScheme(SchemeColor.Accent1));
    }

    // A part <p:root ...>INNER</p:root>.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxReadContext _context;

        public Harness(string inner)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _context = new PptxReadContext(_scope);
            string xml = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + inner + "</p:root>";
            Reader = _context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        // Moves to the next a:scene3d or a:sp3d and reads it.
        public ThreeDSceneReadResult ReadScene()
        {
            while (Reader.Read())
            {
                if (ThreeDReader.IsScene3D(Reader))
                {
                    return ThreeDReader.ReadScene(_context, Reader);
                }
            }

            Assert.Fail("The fixture has no a:scene3d.");
            return default;
        }

        public ThreeDShapeReadResult ReadShape()
        {
            while (Reader.Read())
            {
                if (ThreeDReader.IsShape3D(Reader))
                {
                    return ThreeDReader.ReadShape(_context, Reader);
                }
            }

            Assert.Fail("The fixture has no a:sp3d.");
            return default;
        }

        public ThreeDSceneReadResult ReadSceneWithoutMoving()
        {
            return ThreeDReader.ReadScene(_context, Reader);
        }

        public ThreeDShapeReadResult ReadShapeWithoutMoving()
        {
            return ThreeDReader.ReadShape(_context, Reader);
        }

        public string NextElement()
        {
            while (Reader.Read())
            {
                if (Reader.NodeType == XmlNodeType.Element)
                {
                    return Reader.LocalName;
                }
            }

            return "(end)";
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static ThreeDSceneReadResult ReadScene(string xml, out RecordingDiagnosticsSink sink)
    {
        using var h = new Harness(xml);
        ThreeDSceneReadResult result = h.ReadScene();
        sink = h.Sink;
        return result;
    }

    private static ThreeDShapeReadResult ReadShape(string xml, out RecordingDiagnosticsSink sink)
    {
        using var h = new Harness(xml);
        ThreeDShapeReadResult result = h.ReadShape();
        sink = h.Sink;
        return result;
    }

    private static Scene3D ReadSceneClean(string xml)
    {
        ThreeDSceneReadResult result = ReadScene(xml, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return result.Scene;
    }

    private static Shape3D ReadShapeClean(string xml)
    {
        ThreeDShapeReadResult result = ReadShape(xml, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return result.Shape;
    }

    // Writes <p:root ...>BODY</p:root> and returns what is inside the root.
    private static string Write(Action<PptxXmlWriter> body, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("p", P);
            ThreeDWriter.RegisterNamespaces(namespaces);
            writer.StartRoot("root", namespaces);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int start = text.IndexOf("<p:root", StringComparison.Ordinal);
        int open = text.IndexOf('>', start);
        if (text[open - 1] == '/')
        {
            return string.Empty;
        }

        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    private static string WriteScene(Scene3D? scene, ThreeDReadDetails? details = null)
    {
        return Write(writer => ThreeDWriter.WriteScene(writer, scene, details));
    }

    private static string WriteShape(Shape3D? shape, ThreeDReadDetails? details = null)
    {
        return Write(writer => ThreeDWriter.WriteShape(writer, shape, details));
    }

    private static string SceneRoundTrip(string xml)
    {
        ThreeDSceneReadResult result = ReadScene(xml, out _);
        return WriteScene(result.Scene, result.Details);
    }

    private static string ShapeRoundTrip(string xml)
    {
        ThreeDShapeReadResult result = ReadShape(xml, out _);
        return WriteShape(result.Shape, result.Details);
    }

    // Compares hand-written XML with what was written as infosets: elements the reader kept come back as raw XML with their own namespace declarations.
    private static void AssertEquivalent(string expected, string actual, string? message = null)
    {
        Assert.IsTrue(XNode.DeepEquals(Parse(expected), Parse(actual)), (message ?? string.Empty) + "\nExpected: " + expected + "\nActual:   " + actual);
    }

    private static XElement Parse(string inner)
    {
        var root = XElement.Parse("<w xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + inner + "</w>");
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    // The writer's spelling of hand-written XML: a space before "/>".
    private static string Canonical(string xml)
    {
        return xml.Replace("/>", " />", StringComparison.Ordinal).Replace("  />", " />", StringComparison.Ordinal);
    }

    private static string[] Parents(ThreeDReadDetails details)
    {
        return details.PreservedElements.Select(static element => element.Parent).ToArray();
    }

    // ---- recognition and position -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IsScene3D_AndIsShape3D_RecognizeTheDrawingMlElements()
    {
        using var h = new Harness("<a:scene3d/><a:sp3d/><p:scene3d/><p:sp3d/><a:camera/>");
        Assert.AreEqual("root", h.NextElement());
        Assert.IsFalse(ThreeDReader.IsScene3D(h.Reader));
        Assert.AreEqual("scene3d", h.NextElement());
        Assert.IsTrue(ThreeDReader.IsScene3D(h.Reader));
        Assert.IsFalse(ThreeDReader.IsShape3D(h.Reader));
        Assert.AreEqual("sp3d", h.NextElement());
        Assert.IsTrue(ThreeDReader.IsShape3D(h.Reader));
        Assert.IsFalse(ThreeDReader.IsScene3D(h.Reader));
        Assert.AreEqual("scene3d", h.NextElement());
        Assert.IsFalse(ThreeDReader.IsScene3D(h.Reader), "Another namespace.");
        Assert.AreEqual("sp3d", h.NextElement());
        Assert.IsFalse(ThreeDReader.IsShape3D(h.Reader), "Another namespace.");
        Assert.AreEqual("camera", h.NextElement());
        Assert.IsFalse(ThreeDReader.IsScene3D(h.Reader));
        Assert.IsFalse(ThreeDReader.IsShape3D(h.Reader));
    }

    [TestMethod]
    public void Read_NotOnTheElement_Throws()
    {
        using var h = new Harness("<a:camera/><a:scene3d/>");
        Assert.AreEqual("root", h.NextElement());
        Assert.AreEqual("camera", h.NextElement());
        _ = Assert.ThrowsExactly<ArgumentException>(() => h.ReadSceneWithoutMoving());
        _ = Assert.ThrowsExactly<ArgumentException>(() => h.ReadShapeWithoutMoving());
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        using var h = new Harness("<a:scene3d/>");
        Assert.AreEqual("root", h.NextElement());
        Assert.AreEqual("scene3d", h.NextElement());
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDReader.IsScene3D(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDReader.IsShape3D(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDReader.ReadScene(null!, h.Reader));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDReader.ReadShape(null!, h.Reader));
    }

    [TestMethod]
    public void Read_EndsAtTheEndOfTheElement()
    {
        using (var h = new Harness("<a:scene3d>" + "<a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:after/>"))
        {
            _ = h.ReadScene();
            Assert.AreEqual(XmlNodeType.EndElement, h.Reader.NodeType);
            Assert.AreEqual("scene3d", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }

        using (var h = new Harness("<a:scene3d/><a:after/>"))
        {
            _ = h.ReadScene();
            Assert.AreEqual(XmlNodeType.Element, h.Reader.NodeType);
            Assert.AreEqual("scene3d", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }

        using (var h = new Harness("<a:sp3d extrusionH=\"1\"><a:bevelT/></a:sp3d><a:after/>"))
        {
            _ = h.ReadShape();
            Assert.AreEqual(XmlNodeType.EndElement, h.Reader.NodeType);
            Assert.AreEqual("sp3d", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }

        using (var h = new Harness("<a:sp3d/><a:after/>"))
        {
            _ = h.ReadShape();
            Assert.AreEqual(XmlNodeType.Element, h.Reader.NodeType);
            Assert.AreEqual("sp3d", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }
    }

    // ---- scene: reading (SR-FMT-100 to SR-FMT-103) ------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadScene_EveryMemberAwayFromItsDefault_MapsToTheRecords()
    {
        Scene3D scene = ReadSceneClean(FullScene);

        Assert.AreEqual(FullSceneRecord(), scene);
        Assert.AreEqual(Canonical(FullScene), SceneRoundTrip(FullScene));
    }

    [TestMethod]
    public void ReadScene_RequiredChildrenOnly_LeavesTheOptionalMembersAbsent()
    {
        const string Xml = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null), result.Scene);
        Assert.IsNull(result.Scene.Camera.FieldOfView);
        Assert.IsNull(result.Scene.Camera.Zoom);
        Assert.IsNull(result.Scene.Camera.Rotation);
        Assert.IsNull(result.Scene.LightRig.Rotation);
        Assert.IsNull(result.Scene.Backdrop);
        Assert.AreSame(ThreeDReadDetails.Empty, result.Details);
        sink.AssertNone();
        Assert.AreEqual(Canonical(Xml), WriteScene(result.Scene, result.Details), "Nothing that the file left out is written.");
    }

    [TestMethod]
    public void ReadScene_ADeclaredDefault_IsKeptAndWrittenBack()
    {
        // zoom of 100,000 is the default of SR-FMT-101; the file wrote it, so the record holds it and the writer gives it back.
        const string Xml = "<a:scene3d><a:camera prst=\"orthographicFront\" zoom=\"100000\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";

        Scene3D scene = ReadSceneClean(Xml);

        Assert.AreEqual(new Ratio(100_000), scene.Camera.Zoom);
        Assert.AreEqual(Canonical(Xml), SceneRoundTrip(Xml));
    }

    [TestMethod]
    public void ReadScene_OutOfSchemaOrder_ReadsAsInOrder_AndIsWrittenInSchemaOrder()
    {
        const string Shuffled =
            "<a:scene3d>"
            + "<a:backdrop><a:up dx=\"-4\" dy=\"5\" dz=\"6\"/><a:norm dx=\"1\" dy=\"2\" dz=\"3\"/><a:anchor x=\"100\" y=\"-200\" z=\"300\"/></a:backdrop>"
            + "<a:lightRig rig=\"balanced\" dir=\"tr\"><a:rot lat=\"600000\" lon=\"700000\" rev=\"800000\"/></a:lightRig>"
            + "<a:camera prst=\"perspectiveFront\" zoom=\"150000\" fov=\"2700000\"><a:rot rev=\"3600000\" lat=\"1200000\" lon=\"2400000\"/></a:camera>"
            + "</a:scene3d>";

        Scene3D scene = ReadSceneClean(Shuffled);

        Assert.AreEqual(FullSceneRecord(), scene);
        Assert.AreEqual(Canonical(FullScene), SceneRoundTrip(Shuffled));
    }

    [TestMethod]
    public void ReadScene_ASceneWithoutBackdrop_HasNoBackdrop_AndAnEmptyBackdropIsImplied()
    {
        const string Xml = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/><a:backdrop/></a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out RecordingDiagnosticsSink sink);

        // The common backdrop of PowerPoint: the anchor at the origin, the normal along z, the up vector along y.
        var implied = new Backdrop3D(new Point3D(Length.Zero, Length.Zero, Length.Zero), new Vector3D(Length.Zero, Length.Zero, new Length(1)), new Vector3D(Length.Zero, new Length(1), Length.Zero));
        Assert.AreEqual(implied, result.Scene.Backdrop);
        sink.AssertCount("PS0410", 3);
        Assert.AreEqual(Canonical(Xml), WriteScene(result.Scene, result.Details), "The three children that the file left out stay out.");
    }

    [TestMethod]
    public void ReadScene_Backdrop_MapsAnchorNormalAndUp()
    {
        Scene3D scene = ReadSceneClean(
            "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/>"
            + "<a:backdrop><a:anchor x=\"-27273042329600\" y=\"0\" z=\"27273042316900\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/></a:backdrop></a:scene3d>");

        Assert.AreEqual(new Point3D(new Length(-27_273_042_329_600), Length.Zero, new Length(27_273_042_316_900)), scene.Backdrop!.Anchor);
        Assert.AreEqual(new Vector3D(Length.Zero, Length.Zero, new Length(1)), scene.Backdrop.Normal);
        Assert.AreEqual(new Vector3D(Length.Zero, new Length(1), Length.Zero), scene.Backdrop.Up);
    }

    [TestMethod]
    public void ReadScene_EmptyScene_ReadsTheImpliedCameraAndRig_WithPS0410_AndStaysEmptyOnWrite()
    {
        foreach (string xml in new[] { "<a:scene3d/>", "<a:scene3d></a:scene3d>" })
        {
            ThreeDSceneReadResult result = ReadScene(xml, out RecordingDiagnosticsSink sink);

            Assert.AreEqual(new Camera3D(PresetCamera.OrthographicFront, null, null, null), result.Scene.Camera);
            Assert.AreEqual(new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), result.Scene.LightRig);
            Assert.IsNull(result.Scene.Backdrop);
            Assert.IsTrue(result.Details.IsChildAbsent("camera"));
            Assert.IsTrue(result.Details.IsChildAbsent("lightRig"));
            sink.AssertCount("PS0410", 2);
            Assert.AreEqual("<a:scene3d />", WriteScene(result.Scene, result.Details));
        }
    }

    [TestMethod]
    public void ReadScene_OnlyTheCameraMissing_ReportsOnlyIt()
    {
        ThreeDSceneReadResult result = ReadScene("<a:scene3d><a:lightRig rig=\"flood\" dir=\"b\"/></a:scene3d>", out RecordingDiagnosticsSink sink);

        sink.AssertCount("PS0410", 1);
        Assert.IsTrue(result.Details.IsChildAbsent("camera"));
        Assert.IsFalse(result.Details.IsChildAbsent("lightRig"));
        Assert.AreEqual(LightRigType.Flood, result.Scene.LightRig.Rig);
        Assert.AreEqual(LightRigDirection.Bottom, result.Scene.LightRig.Direction);
        Assert.AreEqual("<a:scene3d><a:lightRig rig=\"flood\" dir=\"b\" /></a:scene3d>", WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void WriteScene_ACameraTheFileLackedThatTheCallerSetsToTheImpliedValue_IsStillWritten()
    {
        ThreeDSceneReadResult result = ReadScene("<a:scene3d/>", out _);
        Scene3D edited = result.Scene with { Camera = new Camera3D(PresetCamera.IsometricTopUp, null, null, null) };

        Assert.AreEqual("<a:scene3d><a:camera prst=\"isometricTopUp\" /></a:scene3d>", WriteScene(edited, result.Details));
        Assert.AreEqual(
            "<a:scene3d><a:camera prst=\"orthographicFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /></a:scene3d>",
            WriteScene(result.Scene),
            "A scene that was not read writes its camera and light rig.");
    }

    [TestMethod]
    [DataRow("tl", LightRigDirection.TopLeft)]
    [DataRow("t", LightRigDirection.Top)]
    [DataRow("tr", LightRigDirection.TopRight)]
    [DataRow("l", LightRigDirection.Left)]
    [DataRow("r", LightRigDirection.Right)]
    [DataRow("bl", LightRigDirection.BottomLeft)]
    [DataRow("b", LightRigDirection.Bottom)]
    [DataRow("br", LightRigDirection.BottomRight)]
    public void ReadScene_LightRigDirection_MapsEveryToken(string token, LightRigDirection expected)
    {
        string xml = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"" + token + "\"/></a:scene3d>";

        Scene3D scene = ReadSceneClean(xml);

        Assert.AreEqual(expected, scene.LightRig.Direction);
        Assert.AreEqual(Canonical(xml), SceneRoundTrip(xml));
    }

    [TestMethod]
    public void ReadScene_EveryCameraPreset_RoundTripsItsToken()
    {
        Assert.AreEqual(62, PresetCameraTokens.Count);
        for (int i = 0; i < PresetCameraTokens.Count; i++)
        {
            string token = PresetCameraTokens.GetToken((PresetCamera)i);
            string xml = "<a:scene3d><a:camera prst=\"" + token + "\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";

            Scene3D scene = ReadSceneClean(xml);

            Assert.AreEqual((PresetCamera)i, scene.Camera.Preset, token);
            Assert.IsNull(scene.Camera.RawPresetToken);
            Assert.AreEqual(Canonical(xml), SceneRoundTrip(xml), token);
        }
    }

    [TestMethod]
    public void ReadScene_EveryLightRig_RoundTripsItsToken()
    {
        Assert.AreEqual(27, LightRigTypeTokens.Count);
        for (int i = 0; i < LightRigTypeTokens.Count; i++)
        {
            string token = LightRigTypeTokens.GetToken((LightRigType)i);
            string xml = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"" + token + "\" dir=\"t\"/></a:scene3d>";

            Scene3D scene = ReadSceneClean(xml);

            Assert.AreEqual((LightRigType)i, scene.LightRig.Rig, token);
            Assert.AreEqual(Canonical(xml), SceneRoundTrip(xml), token);
        }
    }

    [TestMethod]
    public void ReadScene_Rotation_MapsLatitudeLongitudeAndRevolution_OfBothOwners()
    {
        Scene3D scene = ReadSceneClean(
            "<a:scene3d><a:camera prst=\"orthographicFront\"><a:rot lat=\"21599999\" lon=\"0\" rev=\"5400000\"/></a:camera>"
            + "<a:lightRig rig=\"threePt\" dir=\"t\"><a:rot lat=\"1\" lon=\"2\" rev=\"3\"/></a:lightRig></a:scene3d>");

        Assert.AreEqual(new Rotation3D(new Angle(21_599_999), Angle.Zero, new Angle(5_400_000)), scene.Camera.Rotation);
        Assert.AreEqual(new Rotation3D(new Angle(1), new Angle(2), new Angle(3)), scene.LightRig.Rotation);
    }

    // ---- scene: faults -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadScene_UnknownTokens_ReadAsUnknown_ReportPS1002_AndAreWrittenBack()
    {
        const string Xml = "<a:scene3d><a:camera prst=\"PerspectiveFront\"/><a:lightRig rig=\"disco\" dir=\"up\"/></a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Camera3D(PresetCamera.Unknown, null, null, null, "PerspectiveFront"), result.Scene.Camera, "Tokens are case-sensitive.");
        Assert.AreEqual(new LightRig3D(LightRigType.Unknown, LightRigDirection.Unknown, null, "disco", "up"), result.Scene.LightRig);
        sink.AssertCount("PS1002", 3);
        Assert.AreEqual(Canonical(Xml), WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void WriteScene_AnEditedValue_ReplacesTheRawToken()
    {
        ThreeDSceneReadResult result = ReadScene("<a:scene3d><a:camera prst=\"bogus\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>", out _);
        Scene3D edited = result.Scene with { Camera = new Camera3D(PresetCamera.LegacyPerspectiveFront, null, null, null) };

        Assert.AreEqual(
            "<a:scene3d><a:camera prst=\"legacyPerspectiveFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /></a:scene3d>",
            WriteScene(edited, result.Details));
    }

    [TestMethod]
    public void ReadScene_MissingRequiredAttributes_ReportPS0410()
    {
        ThreeDSceneReadResult result = ReadScene(
            "<a:scene3d><a:camera><a:rot lat=\"5\"/></a:camera><a:lightRig><a:rot/></a:lightRig></a:scene3d>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(PresetCamera.Unknown, result.Scene.Camera.Preset);
        Assert.IsNull(result.Scene.Camera.RawPresetToken);
        Assert.AreEqual(LightRigType.Unknown, result.Scene.LightRig.Rig);
        Assert.AreEqual(LightRigDirection.Unknown, result.Scene.LightRig.Direction);
        Assert.IsNull(result.Scene.LightRig.RawRigToken);
        Assert.AreEqual(new Rotation3D(new Angle(5), Angle.Zero, Angle.Zero), result.Scene.Camera.Rotation);
        Assert.AreEqual(new Rotation3D(Angle.Zero, Angle.Zero, Angle.Zero), result.Scene.LightRig.Rotation);

        // camera prst, rig, dir, and lon and rev of the first rotation, lat, lon and rev of the second (reported once per attribute name and part).
        Assert.IsTrue(sink.With("PS0410").Count >= 6);

        // The required rotation attributes are written, which repairs the file; a preset that was never named stays without prst.
        Assert.AreEqual(
            "<a:scene3d><a:camera><a:rot lat=\"5\" lon=\"0\" rev=\"0\" /></a:camera><a:lightRig><a:rot lat=\"0\" lon=\"0\" rev=\"0\" /></a:lightRig></a:scene3d>",
            WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void ReadScene_ValuesOutsideTheirTypes_AreClampedWithPS0411()
    {
        ThreeDSceneReadResult result = ReadScene(
            "<a:scene3d><a:camera prst=\"orthographicFront\" fov=\"20000000\" zoom=\"-5\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Angle(10_800_000), result.Scene.Camera.FieldOfView, "ST_FOVAngle ends at 10,800,000.");
        Assert.AreEqual(Ratio.Zero, result.Scene.Camera.Zoom, "ST_PositivePercentage starts at 0.");
        sink.AssertCount("PS0411", 2);
    }

    [TestMethod]
    public void ReadScene_InvalidOptionalValues_ReadAsAbsent()
    {
        ThreeDSceneReadResult result = ReadScene(
            "<a:scene3d><a:camera prst=\"orthographicFront\" fov=\"wide\" zoom=\"big\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>",
            out RecordingDiagnosticsSink sink);

        Assert.IsNull(result.Scene.Camera.FieldOfView);
        Assert.IsNull(result.Scene.Camera.Zoom);
        Assert.IsTrue(sink.Diagnostics.Count >= 2);
        Assert.AreEqual("<a:scene3d><a:camera prst=\"orthographicFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /></a:scene3d>", WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void ReadScene_BackdropWithMissingMembers_ReadsImpliedValues_AndLeavesThemOutOnWrite()
    {
        const string Xml = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/><a:backdrop><a:norm dx=\"7\" dy=\"8\" dz=\"9\"/></a:backdrop></a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Vector3D(new Length(7), new Length(8), new Length(9)), result.Scene.Backdrop!.Normal);
        Assert.AreEqual(new Point3D(Length.Zero, Length.Zero, Length.Zero), result.Scene.Backdrop.Anchor);
        Assert.AreEqual(new Vector3D(Length.Zero, new Length(1), Length.Zero), result.Scene.Backdrop.Up);
        Assert.IsTrue(result.Details.IsChildAbsent("anchor"));
        Assert.IsFalse(result.Details.IsChildAbsent("norm"));
        Assert.IsTrue(result.Details.IsChildAbsent("up"));
        sink.AssertCount("PS0410", 2);
        Assert.AreEqual(Canonical(Xml), WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void ReadScene_BackdropMemberWithMissingAttributes_ReportsPS0410_AndWritesAllThree()
    {
        ThreeDSceneReadResult result = ReadScene(
            "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/><a:backdrop><a:anchor x=\"4\"/><a:norm/><a:up/></a:backdrop></a:scene3d>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Point3D(new Length(4), Length.Zero, Length.Zero), result.Scene.Backdrop!.Anchor);
        Assert.AreEqual(new Vector3D(Length.Zero, Length.Zero, Length.Zero), result.Scene.Backdrop.Normal);
        Assert.IsTrue(sink.With("PS0410").Count >= 5, "y, z, dx, dy and dz are required.");
        Assert.AreEqual(
            "<a:scene3d><a:camera prst=\"orthographicFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /><a:backdrop><a:anchor x=\"4\" y=\"0\" z=\"0\" />"
            + "<a:norm dx=\"0\" dy=\"0\" dz=\"0\" /><a:up dx=\"0\" dy=\"0\" dz=\"0\" /></a:backdrop></a:scene3d>",
            WriteScene(result.Scene, result.Details));
    }

    // ---- scene: what the records cannot hold (SR-FMT-100, SR-FMT-111) --------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_SceneExtensionsAndUnknownElements_GoBackWhereTheyWere()
    {
        const string Xml =
            "<a:scene3d>"
            + "<a:camera prst=\"orthographicFront\"><a:rot lat=\"1\" lon=\"2\" rev=\"3\"/><a:extLst><a:ext uri=\"{C1}\"><x:data v=\"1\"/></a:ext></a:extLst></a:camera>"
            + "<x:extra a=\"2\"/>"
            + "<a:lightRig rig=\"threePt\" dir=\"t\"><a:unknownChild/></a:lightRig>"
            + "<a:backdrop><a:anchor x=\"0\" y=\"0\" z=\"0\"><a:inside/></a:anchor><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/><x:more/></a:backdrop>"
            + "<a:extLst><a:ext uri=\"{C2}\"><x:data v=\"2\"/></a:ext></a:extLst>"
            + "</a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out RecordingDiagnosticsSink sink);

        sink.AssertNone("PS0410");
        string[] parents = ["camera", "scene3d", "lightRig", "anchor", "backdrop", "scene3d"];
        CollectionAssert.AreEqual(parents, Parents(result.Details));
        // The element of another namespace moves behind the typed children, in front of the extension list, which stays last.
        AssertEquivalent(
            "<a:scene3d>"
            + "<a:camera prst=\"orthographicFront\"><a:rot lat=\"1\" lon=\"2\" rev=\"3\"/><a:extLst><a:ext uri=\"{C1}\"><x:data v=\"1\"/></a:ext></a:extLst></a:camera>"
            + "<a:lightRig rig=\"threePt\" dir=\"t\"><a:unknownChild/></a:lightRig>"
            + "<a:backdrop><a:anchor x=\"0\" y=\"0\" z=\"0\"><a:inside/></a:anchor><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/><x:more/></a:backdrop>"
            + "<x:extra a=\"2\"/>"
            + "<a:extLst><a:ext uri=\"{C2}\"><x:data v=\"2\"/></a:ext></a:extLst>"
            + "</a:scene3d>",
            WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void RoundTrip_ARepeatedChild_IsKeptRightBehindTheFirst_SoTheOrderHolds()
    {
        const string Xml =
            "<a:scene3d>"
            + "<a:lightRig rig=\"flood\" dir=\"b\"><a:rot lat=\"1\" lon=\"1\" rev=\"1\"/><a:rot lat=\"2\" lon=\"2\" rev=\"2\"/></a:lightRig>"
            + "<a:camera prst=\"orthographicFront\"/>"
            + "<a:lightRig rig=\"soft\" dir=\"t\"/>"
            + "<a:camera prst=\"isometricTopUp\"/>"
            + "</a:scene3d>";

        ThreeDSceneReadResult result = ReadScene(Xml, out _);

        Assert.AreEqual(PresetCamera.OrthographicFront, result.Scene.Camera.Preset, "The first occurrence maps.");
        Assert.AreEqual(LightRigType.Flood, result.Scene.LightRig.Rig);
        Assert.AreEqual(new Rotation3D(new Angle(1), new Angle(1), new Angle(1)), result.Scene.LightRig.Rotation);
        AssertEquivalent(
            "<a:scene3d>"
            + "<a:camera prst=\"orthographicFront\"/><a:camera prst=\"isometricTopUp\"/>"
            + "<a:lightRig rig=\"flood\" dir=\"b\"><a:rot lat=\"1\" lon=\"1\" rev=\"1\"/><a:rot lat=\"2\" lon=\"2\" rev=\"2\"/></a:lightRig><a:lightRig rig=\"soft\" dir=\"t\"/>"
            + "</a:scene3d>",
            WriteScene(result.Scene, result.Details));
    }

    [TestMethod]
    public void WriteScene_WithoutTheCameraThatHeldAnExtension_LeavesTheExtensionOut()
    {
        ThreeDSceneReadResult result = ReadScene(
            "<a:scene3d><a:camera prst=\"orthographicFront\"><a:extLst/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>",
            out _);

        // The extension list goes back with the details; a scene that is written without them has none.
        AssertEquivalent(
            "<a:scene3d><a:camera prst=\"orthographicFront\"><a:extLst/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>",
            WriteScene(result.Scene, result.Details));
        AssertEquivalent(
            "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>",
            WriteScene(result.Scene));
    }

    // ---- scene: writing ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_Null_WritesNothing_AndReturnsFalse()
    {
        bool scene = true;
        bool shape = true;
        string xml = Write(writer =>
        {
            scene = ThreeDWriter.WriteScene(writer, null);
            shape = ThreeDWriter.WriteShape(writer, null);
        });

        Assert.IsFalse(scene);
        Assert.IsFalse(shape);
        Assert.AreEqual(string.Empty, xml);
    }

    [TestMethod]
    public void Write_NullArguments_Throw()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDWriter.WriteScene(null!, FullSceneRecord()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDWriter.WriteShape(null!, FullShapeRecord()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDWriter.WriteScene(writer, FullSceneRecord(), null, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDWriter.WriteShape(writer, FullShapeRecord(), null, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ThreeDWriter.RegisterNamespaces(null!));
    }

    [TestMethod]
    public void WriteScene_ANewScene_WritesTheOptionalMembersOnlyWhenSet()
    {
        var scene = new Scene3D(
            new Camera3D(PresetCamera.OrthographicFront, null, null, null),
            new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null),
            null);

        Assert.AreEqual("<a:scene3d><a:camera prst=\"orthographicFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /></a:scene3d>", WriteScene(scene));
        Assert.AreEqual(Canonical(FullScene), WriteScene(FullSceneRecord()));
    }

    [TestMethod]
    public void WriteScene_UnknownMembersWithoutARawToken_WriteNoAttribute()
    {
        var scene = new Scene3D(
            new Camera3D(PresetCamera.Unknown, null, null, null),
            new LightRig3D(LightRigType.Unknown, LightRigDirection.Unknown, null),
            null);

        Assert.AreEqual("<a:scene3d><a:camera /><a:lightRig /></a:scene3d>", WriteScene(scene));
    }

    // ---- shape: reading (SR-FMT-104) ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadShape_EveryMemberAwayFromItsDefault_MapsToTheRecord()
    {
        Shape3D shape = ReadShapeClean(FullShape);

        Assert.AreEqual(FullShapeRecord(), shape);
        Assert.AreEqual(Canonical(FullShape), ShapeRoundTrip(FullShape));
    }

    [TestMethod]
    public void ReadShape_EmptyElement_HasNothingDeclared()
    {
        foreach (string xml in new[] { "<a:sp3d/>", "<a:sp3d></a:sp3d>" })
        {
            ThreeDShapeReadResult result = ReadShape(xml, out RecordingDiagnosticsSink sink);

            Assert.AreEqual(new Shape3D(null, null, null, null, null, null, null, null), result.Shape);
            Assert.AreSame(ThreeDReadDetails.Empty, result.Details);
            sink.AssertNone();
            Assert.AreEqual("<a:sp3d />", WriteShape(result.Shape, result.Details));
        }
    }

    [TestMethod]
    public void ReadShape_DeclaredDefaults_AreKeptAndWrittenBack()
    {
        // z, extrusionH and contourW of 0, warmMatte, and a bevel of 76,200 EMU with the circle profile are the defaults of SR-FMT-104; the file wrote them.
        const string Xml = "<a:sp3d z=\"0\" extrusionH=\"0\" contourW=\"0\" prstMaterial=\"warmMatte\"><a:bevelT w=\"76200\" h=\"76200\" prst=\"circle\"/><a:bevelB/></a:sp3d>";

        Shape3D shape = ReadShapeClean(Xml);

        Assert.AreEqual(Length.Zero, shape.Z);
        Assert.AreEqual(Length.Zero, shape.ExtrusionHeight);
        Assert.AreEqual(Length.Zero, shape.ContourWidth);
        Assert.AreEqual(PresetMaterial.WarmMatte, shape.Material);
        Assert.AreEqual(new Bevel3D(new Length(76_200), new Length(76_200), BevelPreset.Circle), shape.Top);
        Assert.AreEqual(new Bevel3D(null, null, null), shape.Bottom, "A bevel without attributes keeps all of them absent.");
        Assert.AreEqual(Canonical(Xml), ShapeRoundTrip(Xml));
    }

    [TestMethod]
    public void ReadShape_OutOfSchemaOrder_ReadsAsInOrder_AndIsWrittenInSchemaOrder()
    {
        const string Shuffled =
            "<a:sp3d prstMaterial=\"softEdge\" contourW=\"25400\" extrusionH=\"76200\" z=\"12700\">"
            + "<a:contourClr><a:schemeClr val=\"accent1\"/></a:contourClr>"
            + "<a:extrusionClr>" + Red + "</a:extrusionClr>"
            + "<a:bevelB prst=\"cross\" h=\"2\" w=\"1\"/>"
            + "<a:bevelT prst=\"angle\" h=\"25400\" w=\"50800\"/>"
            + "</a:sp3d>";

        Shape3D shape = ReadShapeClean(Shuffled);

        Assert.AreEqual(FullShapeRecord(), shape);
        Assert.AreEqual(Canonical(FullShape), ShapeRoundTrip(Shuffled));
    }

    [TestMethod]
    public void ReadShape_BevelsAreIndependent_TopOnlyAndBottomOnly()
    {
        Shape3D top = ReadShapeClean("<a:sp3d><a:bevelT w=\"1\"/></a:sp3d>");
        Shape3D bottom = ReadShapeClean("<a:sp3d><a:bevelB h=\"2\"/></a:sp3d>");

        Assert.AreEqual(new Bevel3D(new Length(1), null, null), top.Top);
        Assert.IsNull(top.Bottom);
        Assert.IsNull(bottom.Top);
        Assert.AreEqual(new Bevel3D(null, new Length(2), null), bottom.Bottom);
    }

    [TestMethod]
    [DataRow("legacyMatte", PresetMaterial.LegacyMatte)]
    [DataRow("legacyPlastic", PresetMaterial.LegacyPlastic)]
    [DataRow("legacyMetal", PresetMaterial.LegacyMetal)]
    [DataRow("legacyWireframe", PresetMaterial.LegacyWireframe)]
    [DataRow("matte", PresetMaterial.Matte)]
    [DataRow("plastic", PresetMaterial.Plastic)]
    [DataRow("metal", PresetMaterial.Metal)]
    [DataRow("warmMatte", PresetMaterial.WarmMatte)]
    [DataRow("translucentPowder", PresetMaterial.TranslucentPowder)]
    [DataRow("powder", PresetMaterial.Powder)]
    [DataRow("dkEdge", PresetMaterial.DarkEdge)]
    [DataRow("softEdge", PresetMaterial.SoftEdge)]
    [DataRow("clear", PresetMaterial.Clear)]
    [DataRow("flat", PresetMaterial.Flat)]
    [DataRow("softmetal", PresetMaterial.SoftMetal)]
    public void ReadShape_Material_MapsEveryToken(string token, PresetMaterial expected)
    {
        string xml = "<a:sp3d prstMaterial=\"" + token + "\"/>";

        Shape3D shape = ReadShapeClean(xml);

        Assert.AreEqual(expected, shape.Material);
        Assert.IsNull(shape.RawMaterialToken);
        Assert.AreEqual(Canonical(xml), ShapeRoundTrip(xml));
    }

    [TestMethod]
    [DataRow("relaxedInset", BevelPreset.RelaxedInset)]
    [DataRow("circle", BevelPreset.Circle)]
    [DataRow("slope", BevelPreset.Slope)]
    [DataRow("cross", BevelPreset.Cross)]
    [DataRow("angle", BevelPreset.Angle)]
    [DataRow("softRound", BevelPreset.SoftRound)]
    [DataRow("convex", BevelPreset.Convex)]
    [DataRow("coolSlant", BevelPreset.CoolSlant)]
    [DataRow("divot", BevelPreset.Divot)]
    [DataRow("riblet", BevelPreset.Riblet)]
    [DataRow("hardEdge", BevelPreset.HardEdge)]
    [DataRow("artDeco", BevelPreset.ArtDeco)]
    public void ReadShape_BevelPreset_MapsEveryToken_OfBothBevels(string token, BevelPreset expected)
    {
        string xml = "<a:sp3d><a:bevelT prst=\"" + token + "\"/><a:bevelB prst=\"" + token + "\"/></a:sp3d>";

        Shape3D shape = ReadShapeClean(xml);

        Assert.AreEqual(expected, shape.Top!.Preset);
        Assert.AreEqual(expected, shape.Bottom!.Preset);
        Assert.IsNull(shape.Top.RawPresetToken);
        Assert.AreEqual(Canonical(xml), ShapeRoundTrip(xml));
    }

    [TestMethod]
    public void ReadShape_Colors_KeepTheirTransforms()
    {
        Shape3D shape = ReadShapeClean("<a:sp3d><a:extrusionClr><a:schemeClr val=\"accent2\"><a:lumMod val=\"75000\"/></a:schemeClr></a:extrusionClr><a:contourClr>" + Blue + "</a:contourClr></a:sp3d>");

        Assert.AreEqual(ColorKind.Scheme, shape.ExtrusionColor!.Kind);
        Assert.AreEqual(SchemeColor.Accent2, shape.ExtrusionColor.Scheme);
        Assert.AreEqual(1, shape.ExtrusionColor.Transforms.Count);
        Assert.AreEqual(s_blue, shape.ContourColor);
        Assert.AreEqual(
            "<a:sp3d><a:extrusionClr><a:schemeClr val=\"accent2\"><a:lumMod val=\"75000\" /></a:schemeClr></a:extrusionClr><a:contourClr><a:srgbClr val=\"0000FF\" /></a:contourClr></a:sp3d>",
            ShapeRoundTrip("<a:sp3d><a:extrusionClr><a:schemeClr val=\"accent2\"><a:lumMod val=\"75000\"/></a:schemeClr></a:extrusionClr><a:contourClr>" + Blue + "</a:contourClr></a:sp3d>"));
    }

    // ---- shape: faults ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadShape_UnknownTokens_ReadAsUnknown_ReportPS1002_AndAreWrittenBack()
    {
        const string Xml = "<a:sp3d prstMaterial=\"chrome\"><a:bevelT prst=\"Circle\"/><a:bevelB w=\"3\" prst=\"melted\"/></a:sp3d>";

        ThreeDShapeReadResult result = ReadShape(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(PresetMaterial.Unknown, result.Shape.Material);
        Assert.AreEqual("chrome", result.Shape.RawMaterialToken);
        Assert.AreEqual(new Bevel3D(null, null, BevelPreset.Unknown, "Circle"), result.Shape.Top, "Tokens are case-sensitive.");
        Assert.AreEqual(new Bevel3D(new Length(3), null, BevelPreset.Unknown, "melted"), result.Shape.Bottom);
        sink.AssertCount("PS1002", 3);
        Assert.AreEqual(Canonical(Xml), WriteShape(result.Shape, result.Details));
    }

    [TestMethod]
    public void WriteShape_AnEditedValue_ReplacesTheRawToken()
    {
        ThreeDShapeReadResult result = ReadShape("<a:sp3d prstMaterial=\"chrome\"><a:bevelT prst=\"melted\"/></a:sp3d>", out _);
        Shape3D edited = result.Shape with { Material = PresetMaterial.Metal, Top = new Bevel3D(null, null, BevelPreset.Slope) };

        Assert.AreEqual("<a:sp3d prstMaterial=\"metal\"><a:bevelT prst=\"slope\" /></a:sp3d>", WriteShape(edited, result.Details));
    }

    [TestMethod]
    public void ReadShape_ValuesOutsideTheirTypes_AreClampedWithPS0411()
    {
        ThreeDShapeReadResult result = ReadShape(
            "<a:sp3d z=\"99999999999999999\" extrusionH=\"-5\" contourW=\"-1\"><a:bevelT w=\"-7\"/></a:sp3d>",
            out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Length(27_273_042_316_900), result.Shape.Z, "ST_Coordinate ends at 27,273,042,316,900.");
        Assert.AreEqual(Length.Zero, result.Shape.ExtrusionHeight, "ST_PositiveCoordinate starts at 0.");
        Assert.AreEqual(Length.Zero, result.Shape.ContourWidth);
        Assert.AreEqual(Length.Zero, result.Shape.Top!.Width);
        sink.AssertCount("PS0411", 4);
    }

    [TestMethod]
    public void ReadShape_InvalidOptionalValue_ReadsAsAbsent()
    {
        ThreeDShapeReadResult result = ReadShape("<a:sp3d z=\"deep\" extrusionH=\"\"/>", out RecordingDiagnosticsSink sink);

        Assert.IsNull(result.Shape.Z);
        Assert.IsNull(result.Shape.ExtrusionHeight);
        Assert.IsTrue(sink.Diagnostics.Count >= 1);
        Assert.AreEqual("<a:sp3d />", WriteShape(result.Shape, result.Details));
    }

    // ---- shape: colors and preserved content (SR-FMT-111) -------------------------------------------------------------------------------

    [TestMethod]
    public void ReadShape_ColorElementsWithoutAColor_ReadAsBlack_AndTheColorStaysOutOnWrite()
    {
        const string Xml = "<a:sp3d><a:extrusionClr/><a:contourClr></a:contourClr></a:sp3d>";

        ThreeDShapeReadResult result = ReadShape(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(s_black, result.Shape.ExtrusionColor);
        Assert.AreEqual(s_black, result.Shape.ContourColor);
        Assert.IsTrue(result.Details.IsColorAbsent("extrusionClr"));
        Assert.IsTrue(result.Details.IsColorAbsent("contourClr"));
        sink.AssertNone();
        Assert.AreEqual("<a:sp3d><a:extrusionClr /><a:contourClr /></a:sp3d>", WriteShape(result.Shape, result.Details));
    }

    [TestMethod]
    public void WriteShape_AColorSetOnAnElementThatHadNone_IsWritten()
    {
        ThreeDShapeReadResult result = ReadShape("<a:sp3d><a:extrusionClr/></a:sp3d>", out _);
        Shape3D edited = result.Shape with { ExtrusionColor = s_red };

        Assert.AreEqual("<a:sp3d><a:extrusionClr><a:srgbClr val=\"FF0000\" /></a:extrusionClr></a:sp3d>", WriteShape(edited, result.Details));
        Assert.AreEqual("<a:sp3d><a:extrusionClr><a:srgbClr val=\"000000\" /></a:extrusionClr></a:sp3d>", WriteShape(result.Shape), "A shape that was not read writes its color.");
    }

    [TestMethod]
    public void RoundTrip_ExtraColorChoices_AreKeptWithPS0406()
    {
        const string Xml = "<a:sp3d><a:extrusionClr>" + Red + Blue + "</a:extrusionClr></a:sp3d>";

        ThreeDShapeReadResult result = ReadShape(Xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(s_red, result.Shape.ExtrusionColor, "The first color is the element's.");
        sink.AssertCount("PS0406", 1);
        string[] parents = ["extrusionClr"];
        CollectionAssert.AreEqual(parents, Parents(result.Details));
        AssertEquivalent(Xml, WriteShape(result.Shape, result.Details));
    }

    [TestMethod]
    public void RoundTrip_ShapeExtensionsAndUnknownElements_GoBackWhereTheyWere()
    {
        const string Xml =
            "<a:sp3d extrusionH=\"1\">"
            + "<a:bevelT w=\"2\"><a:inside/></a:bevelT>"
            + "<x:extra/>"
            + "<a:bevelB/>"
            + "<a:contourClr>" + Red + "<a:odd/></a:contourClr>"
            + "<a:extLst><a:ext uri=\"{C3}\"><x:data v=\"3\"/></a:ext></a:extLst>"
            + "</a:sp3d>";

        ThreeDShapeReadResult result = ReadShape(Xml, out RecordingDiagnosticsSink sink);

        sink.AssertNone("PS0410");
        string[] parents = ["bevelT", "sp3d", "contourClr", "sp3d"];
        CollectionAssert.AreEqual(parents, Parents(result.Details));

        // The element of another namespace moves behind the typed children, in front of the extension list.
        AssertEquivalent(
            "<a:sp3d extrusionH=\"1\"><a:bevelT w=\"2\"><a:inside/></a:bevelT><a:bevelB/><a:contourClr>" + Red + "<a:odd/></a:contourClr><x:extra/>"
            + "<a:extLst><a:ext uri=\"{C3}\"><x:data v=\"3\"/></a:ext></a:extLst></a:sp3d>",
            WriteShape(result.Shape, result.Details));
    }

    [TestMethod]
    public void RoundTrip_ARepeatedShapeChild_IsKeptRightBehindTheFirst()
    {
        const string Xml = "<a:sp3d><a:bevelB w=\"5\"/><a:bevelT w=\"1\"/><a:bevelT w=\"2\"/><a:extrusionClr>" + Red + "</a:extrusionClr><a:extrusionClr>" + Blue + "</a:extrusionClr></a:sp3d>";

        ThreeDShapeReadResult result = ReadShape(Xml, out _);

        Assert.AreEqual(new Length(1), result.Shape.Top!.Width, "The first occurrence maps.");
        Assert.AreEqual(s_red, result.Shape.ExtrusionColor);
        AssertEquivalent(
            "<a:sp3d><a:bevelT w=\"1\"/><a:bevelT w=\"2\"/><a:bevelB w=\"5\"/><a:extrusionClr>" + Red + "</a:extrusionClr><a:extrusionClr>" + Blue + "</a:extrusionClr></a:sp3d>",
            WriteShape(result.Shape, result.Details));
    }

    // ---- shape: writing -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WriteShape_ANewShape_WritesOnlyWhatIsSet_InSchemaOrder()
    {
        Assert.AreEqual(Canonical(FullShape), WriteShape(FullShapeRecord()));
        Assert.AreEqual("<a:sp3d />", WriteShape(new Shape3D(null, null, null, null, null, null, null, null)));
        Assert.AreEqual(
            "<a:sp3d extrusionH=\"12700\" prstMaterial=\"plastic\"><a:bevelB prst=\"divot\" /></a:sp3d>",
            WriteShape(new Shape3D(null, new Length(12_700), null, PresetMaterial.Plastic, null, new Bevel3D(null, null, BevelPreset.Divot), null, null)));
    }

    [TestMethod]
    public void WriteShape_UnknownMembersWithoutARawToken_WriteNoAttribute()
    {
        Assert.AreEqual(
            "<a:sp3d><a:bevelT w=\"4\" /></a:sp3d>",
            WriteShape(new Shape3D(null, null, null, PresetMaterial.Unknown, new Bevel3D(new Length(4), null, BevelPreset.Unknown), null, null, null)));
    }

    // ---- the containers of SR-FMT-105 -----------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("p:spPr", true)]
    [DataRow("p:grpSpPr", false)]
    [DataRow("a:bodyPr", true)]
    [DataRow("a:effectStyle", true)]
    public void Read_InTheContainers_OfShapesGroupsBodiesAndThemeEffectStyles(string container, bool hasShape)
    {
        // The reader of a container calls IsScene3D and IsShape3D on its children, in the order of the schema (effect properties, scene, shape).
        string xml = "<" + container + "><a:xfrm/><a:effectLst/>" + FullScene + (hasShape ? FullShape : string.Empty) + "</" + container + ">";
        using var h = new Harness(xml);

        ThreeDSceneReadResult scene = h.ReadScene();
        Assert.AreEqual(FullSceneRecord(), scene.Scene);
        if (hasShape)
        {
            Assert.AreEqual(FullShapeRecord(), h.ReadShape().Shape);
        }

        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Write_InAContainer_AfterTheEffectList_SceneBeforeShape()
    {
        string xml = Write(writer =>
        {
            writer.StartElement("a", "bodyPr");
            writer.StartElement("a", "effectLst");
            writer.EndElement();
            _ = ThreeDWriter.WriteScene(writer, FullSceneRecord());
            _ = ThreeDWriter.WriteShape(writer, FullShapeRecord());
            writer.EndElement();
        });

        Assert.AreEqual("<a:bodyPr><a:effectLst />" + Canonical(FullScene) + Canonical(FullShape) + "</a:bodyPr>", xml);
    }
}
