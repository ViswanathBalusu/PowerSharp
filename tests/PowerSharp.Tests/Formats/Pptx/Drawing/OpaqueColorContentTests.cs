// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the opaque content of a color element (<see cref="DrawingColorReader"/>, T04.07.03, SR-CORE-010, SR-CORE-021, FR-CORE-136): the element children and the
/// attributes that the reader does not know are kept with the index of the transforms they stand among. The documents are written by hand, and the expected
/// indexes are counted from them: the index of a child is the number of transforms before it, the index of an attribute is that of the transform element it is on
/// or -1 for the color element (spec 04 section 3.4, <see cref="OpaqueChild"/>, <see cref="OpaqueAttribute"/>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-010")]
[Requirement("SR-CORE-021")]
[Requirement("FR-CORE-136")]
public sealed class OpaqueColorContentTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Ext = "urn:example:ext";
    private const string Ignorable = "urn:example:ignorable";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly int[] s_childIndexes = [0, 0, 1, 2, 2];
    private static readonly string[] s_childNames = ["first", "second", "third", "fourth", "fifth"];
    private static readonly int[] s_mixedChildIndexes = [1, 1];
    private static readonly int[] s_bothAtIndexZero = [0, 0];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <a:root>...<a:solidFill>COLOR</a:solidFill></a:root> whose root declares the namespaces of the tests and nothing else, with the reader on a:solidFill.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string color, IMcePreservationSink? sink = null, bool ignorable = false)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope);
            string markup = ignorable ? " xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"y\" xmlns:y=\"" + Ignorable + "\"" : string.Empty;
            string xml = "<a:root xmlns:a=\"" + A + "\" xmlns:x=\"" + Ext + "\"" + markup + "><a:solidFill>" + color + "</a:solidFill></a:root>";
            Reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, sink, ownsStream: true);
            _ = Reader.Read();
            do
            {
                _ = Reader.Read();
            }
            while (Reader.NodeType != XmlNodeType.Element);

            Values = new PptxValueReader(context, Reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        public PptxValueReader Values { get; }

        public ColorSpec Read()
        {
            ColorSpec? spec = DrawingColorReader.ReadChoice(Reader, Values);
            Assert.IsNotNull(spec);
            return spec;
        }

        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    // What the markup-compatibility layer hands to the owner of the color element.
    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<(string Xml, int Index)> Elements { get; } = [];

        public List<(string Namespace, string LocalName, string Value)> Attributes { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Elements.Add((rawXml, childIndex));
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Attributes.Add((namespaceUri, localName, value));
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Assert.Fail("The tests have no mc:AlternateContent.");
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Assert.Fail("The tests have no mc:ProcessContent.");
        }
    }

    private static string Red(string content)
    {
        return "<a:srgbClr val=\"FF0000\">" + content + "</a:srgbClr>";
    }

    // The color of a document; the tests that read it do not look at the diagnostics, which the unknown namespace of the extension elements raises (PS0653).
    private static ColorSpec Read(string color)
    {
        using Harness h = new(color);
        return h.Read();
    }

    // ---- unknown children -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ExtensionChildBetweenTwoTransforms_IsKeptAtTheIndexOfTheSecond()
    {
        // The namespace x is declared on the root of the part only; the raw XML of the child has to stand alone.
        using Harness h = new(Red(
            "<a:lumMod val=\"75000\"/><x:ext uri=\"u1\"><x:inner flag=\"1\">text</x:inner><!-- note --></x:ext><a:lumOff val=\"25000\"/>"));
        ColorSpec spec = h.Read();

        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 25_000) },
            spec.Transforms.ToArray());
        OpaqueChild child = spec.OpaqueChildren.Single();
        Assert.AreEqual(1, child.Index);

        // The text parses on its own, so it declares the namespace; the prefix, attributes, content and comment are as written.
        var kept = XElement.Parse(child.Xml);
        Assert.AreEqual(XName.Get("ext", Ext), kept.Name);
        Assert.AreEqual("x", kept.GetPrefixOfNamespace(Ext));
        Assert.AreEqual("u1", (string?)kept.Attribute("uri"));
        XElement inner = kept.Element(XName.Get("inner", Ext))!;
        Assert.AreEqual("text", inner.Value);
        Assert.AreEqual("1", (string?)inner.Attribute("flag"));
        Assert.AreEqual(1, kept.Nodes().OfType<XComment>().Count());
        Assert.IsTrue(child.Xml.Contains("xmlns:x=\"" + Ext + "\"", StringComparison.Ordinal), child.Xml);

        // The element is in a namespace that nothing understands and that nothing makes ignorable: chapter 06 reports it, once, and the reader adds nothing.
        _ = h.Sink.Only("PS0653");
        Assert.AreEqual(1, h.Sink.Diagnostics.Count);
        Assert.AreEqual(0, spec.OpaqueAttributes.Count);
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void NamespaceDeclaredOnlyOnTheRoot_IsDeclaredByTheRawXmlOfEveryDescendantThatUsesIt()
    {
        // The a prefix of the root is used by the nested element and by the attribute of a descendant, and x by the outer element.
        ColorSpec spec = Read(Red("<x:wrap><a:extLst x:note=\"n\"><a:ext uri=\"u\"/></a:extLst></x:wrap>"));
        var kept = XElement.Parse(spec.OpaqueChildren.Single().Xml);
        Assert.AreEqual(XName.Get("wrap", Ext), kept.Name);
        XElement list = kept.Element(XName.Get("extLst", A))!;
        Assert.AreEqual("n", (string?)list.Attribute(XName.Get("note", Ext)));
        Assert.AreEqual("u", (string?)list.Element(XName.Get("ext", A))!.Attribute("uri"));
    }

    [TestMethod]
    public void UnknownChildren_AreKeptInDocumentOrderWithTheNumberOfTransformsBeforeThem()
    {
        using Harness h = new(Red(
            "<x:first/><x:second/><a:tint val=\"1000\"/><x:third/><a:shade val=\"2000\"/><x:fourth/><x:fifth/>"));
        ColorSpec spec = h.Read();

        Assert.AreEqual(2, spec.Transforms.Count);
        CollectionAssert.AreEqual(s_childIndexes, spec.OpaqueChildren.Select(c => c.Index).ToArray());
        CollectionAssert.AreEqual(
            s_childNames,
            spec.OpaqueChildren.Select(c => XElement.Parse(c.Xml).Name.LocalName).ToArray());
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void ChildThatIsNotATransform_InTheDrawingMlNamespace_IsKept()
    {
        // A wrong case and an element the schema does not allow in a color element are not transforms, and they do not move the index of the transforms.
        ColorSpec spec = Read(Red(
            "<a:tint val=\"1000\"/><a:LumMod val=\"6\"/><a:extLst><a:ext uri=\"u\"><a:lumMod val=\"7\"/></a:ext></a:extLst><a:shade val=\"2000\"/>"));

        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Tint, 1_000), new ColorTransform(ColorTransformKind.Shade, 2_000) },
            spec.Transforms.ToArray());
        Assert.AreEqual(2, spec.OpaqueChildren.Count);
        Assert.AreEqual(1, spec.OpaqueChildren[0].Index);
        Assert.AreEqual(1, spec.OpaqueChildren[1].Index);
        Assert.AreEqual(XName.Get("LumMod", A), XElement.Parse(spec.OpaqueChildren[0].Xml).Name);
        var list = XElement.Parse(spec.OpaqueChildren[1].Xml);
        Assert.AreEqual(XName.Get("extLst", A), list.Name);
        Assert.AreEqual("7", (string?)list.Descendants(XName.Get("lumMod", A)).Single().Attribute("val"));
    }

    [TestMethod]
    public void UnknownChild_AfterTheLastTransform_HasTheTransformCountAsItsIndex()
    {
        ColorSpec spec = Read(Red("<a:alpha val=\"50000\"/><a:gray/><x:tail/>"));
        Assert.AreEqual(2, spec.Transforms.Count);
        Assert.AreEqual(2, spec.OpaqueChildren.Single().Index);
    }

    [TestMethod]
    public void ColorWithOnlyUnknownChildren_KeepsThemAtIndexZero()
    {
        ColorSpec spec = Read(Red("<x:one/><x:two/>"));
        Assert.AreEqual(0, spec.Transforms.Count);
        CollectionAssert.AreEqual(s_bothAtIndexZero, spec.OpaqueChildren.Select(c => c.Index).ToArray());
    }

    [TestMethod]
    public void UnknownChildWithTextAndEmptyElements_AreKeptAsWritten()
    {
        ColorSpec spec = Read(Red("<x:a b=\"1 &amp; 2\">t&lt;u</x:a><x:empty/>"));
        var first = XElement.Parse(spec.OpaqueChildren[0].Xml);
        Assert.AreEqual("1 & 2", (string?)first.Attribute("b"));
        Assert.AreEqual("t<u", first.Value);
        Assert.AreEqual(XName.Get("empty", Ext), XElement.Parse(spec.OpaqueChildren[1].Xml).Name);
    }

    [TestMethod]
    public void ManyUnknownChildren_AreKeptInOrder()
    {
        var xml = new StringBuilder();
        for (int i = 0; i < 300; i++)
        {
            _ = xml.Append("<x:c n=\"").Append(i).Append("\"/>");
            if (i % 100 == 99)
            {
                _ = xml.Append("<a:alpha val=\"1000\"/>");
            }
        }

        ColorSpec spec = Read(Red(xml.ToString()));
        Assert.AreEqual(300, spec.OpaqueChildren.Count);
        Assert.AreEqual(3, spec.Transforms.Count);
        for (int i = 0; i < 300; i++)
        {
            // The children 0 to 99 stand before the first transform, 100 to 199 before the second, and 200 to 299 before the third.
            Assert.AreEqual(i / 100, spec.OpaqueChildren[i].Index, $"child {i}");
            Assert.AreEqual(i.ToString(CultureInfo.InvariantCulture), (string?)XElement.Parse(spec.OpaqueChildren[i].Xml).Attribute("n"));
        }
    }

    [TestMethod]
    public void InvalidTransform_StaysAnOpaqueChildAndOnlyValidTransformsAreCounted()
    {
        using Harness h = new(Red("<a:alpha val=\"1000\"/><x:ext/><a:lumMod val=\"bad\" q=\"1\"/><a:tint val=\"2000\" r=\"2\"/>"));
        ColorSpec spec = h.Read();

        Assert.AreEqual(2, spec.Transforms.Count);
        CollectionAssert.AreEqual(s_mixedChildIndexes, spec.OpaqueChildren.Select(c => c.Index).ToArray());
        Assert.AreEqual(XName.Get("ext", Ext), XElement.Parse(spec.OpaqueChildren[0].Xml).Name);
        var invalid = XElement.Parse(spec.OpaqueChildren[1].Xml);
        Assert.AreEqual(XName.Get("lumMod", A), invalid.Name);

        // The attributes of the invalid transform are in its raw XML; the valid transform after it is the second transform, so its attribute has index 1.
        Assert.AreEqual("1", (string?)invalid.Attribute("q"));
        OpaqueAttribute attribute = spec.OpaqueAttributes.Single();
        Assert.AreEqual(new OpaqueAttribute(1, null, "r", "2"), attribute);
        h.Sink.AssertCount("PS0410", 1);
    }

    // ---- unknown attributes on the transforms -----------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownAttributeOnLumMod_IsKeptWithTheIndexOfItsTransform()
    {
        using Harness h = new(Red("<a:tint val=\"1000\"/><a:lumMod val=\"75000\" note=\"keep\" x:flag=\"1\"/><a:lumOff val=\"2000\"/>"));
        ColorSpec spec = h.Read();

        CollectionAssert.AreEqual(
            new[]
            {
                new ColorTransform(ColorTransformKind.Tint, 1_000),
                new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000),
                new ColorTransform(ColorTransformKind.LuminanceOffset, 2_000),
            },
            spec.Transforms.ToArray());
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(1, null, "note", "keep"), new OpaqueAttribute(1, Ext, "flag", "1") },
            spec.OpaqueAttributes.ToArray());
        Assert.AreEqual(0, spec.OpaqueChildren.Count);

        // x is an unknown namespace on an attribute, which chapter 06 reports once.
        _ = h.Sink.Only("PS0653");
    }

    [TestMethod]
    public void UnknownAttributes_OnSeveralTransforms_KeepTheirOwnIndexes()
    {
        ColorSpec spec = Read(Red("<a:alpha val=\"1000\" a1=\"x\"/><a:alpha val=\"2000\"/><a:alpha val=\"3000\" a3=\"y\" a3b=\"z\"/>"));
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(0, null, "a1", "x"), new OpaqueAttribute(2, null, "a3", "y"), new OpaqueAttribute(2, null, "a3b", "z") },
            spec.OpaqueAttributes.ToArray());
    }

    [TestMethod]
    [DataRow("comp")]
    [DataRow("inv")]
    [DataRow("gray")]
    [DataRow("gamma")]
    [DataRow("invGamma")]
    public void TransformWithoutAValue_KeepsEveryAttribute(string element)
    {
        // Even val, which these elements do not have (SR-CORE-021).
        ColorSpec spec = Read(Red("<a:tint val=\"1000\"/><a:" + element + " val=\"123\" other=\"o\"/>"));
        Assert.AreEqual(2, spec.Transforms.Count);
        Assert.IsFalse(spec.Transforms[1].HasValue);
        Assert.AreEqual(0, spec.Transforms[1].Value);
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(1, null, "val", "123"), new OpaqueAttribute(1, null, "other", "o") },
            spec.OpaqueAttributes.ToArray());
    }

    [TestMethod]
    public void TransformWithoutAValue_WithoutAttributes_KeepsNone()
    {
        ColorSpec spec = Read(Red("<a:comp/><a:inv></a:inv><a:gray/>"));
        Assert.AreEqual(3, spec.Transforms.Count);
        Assert.AreEqual(0, spec.OpaqueAttributes.Count);
    }

    [TestMethod]
    public void ValueOfATransformWithAValue_IsNotKeptButAnAttributeInAnotherNamespaceIs()
    {
        ColorSpec spec = Read(Red("<a:alpha val=\"1000\" x:val=\"2\" xml:lang=\"en\"/>"));
        Assert.AreEqual(1_000, spec.Transforms.Single().Value);
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(0, Ext, "val", "2"), new OpaqueAttribute(0, XmlNamespace, "lang", "en") },
            spec.OpaqueAttributes.ToArray());
    }

    [TestMethod]
    public void NamespaceDeclarationOnATransform_IsNotAnAttribute()
    {
        ColorSpec spec = Read(Red("<a:alpha val=\"1000\" xmlns:q=\"urn:q\" xmlns=\"urn:default\"/>"));
        Assert.AreEqual(1, spec.Transforms.Count);
        Assert.AreEqual(0, spec.OpaqueAttributes.Count);
    }

    // ---- unknown attributes on the color element --------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownAttributeOnTheColorElement_IsKeptWithIndexMinusOne()
    {
        ColorSpec spec = Read("<a:srgbClr val=\"336699\" extra=\"1\" x:flag=\"yes\"><a:tint val=\"1000\"/></a:srgbClr>");
        Assert.AreEqual(ColorKind.Srgb, spec.Kind);
        Assert.AreEqual(1, spec.Transforms.Count);
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "extra", "1"), new OpaqueAttribute(OpaqueAttribute.OnColorElement, Ext, "flag", "yes") },
            spec.OpaqueAttributes.ToArray());
    }

    [TestMethod]
    public void UnknownAttributeOnAnEmptyColorElement_IsKept()
    {
        using Harness h = new("<a:schemeClr val=\"accent1\" extra=\"1\"/>");
        ColorSpec spec = h.Read();
        Assert.AreEqual(SchemeColor.Accent1, spec.Scheme);
        Assert.AreEqual(new OpaqueAttribute(-1, null, "extra", "1"), spec.OpaqueAttributes.Single());
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    [DataRow("<a:srgbClr val=\"336699\"/>")]
    [DataRow("<a:scrgbClr r=\"1000\" g=\"2000\" b=\"3000\"/>")]
    [DataRow("<a:hslClr hue=\"600000\" sat=\"50000\" lum=\"50000\"/>")]
    [DataRow("<a:sysClr val=\"windowText\" lastClr=\"000000\"/>")]
    [DataRow("<a:schemeClr val=\"accent1\"/>")]
    [DataRow("<a:prstClr val=\"red\"/>")]
    public void AttributesOfEachModelThatAreRead_AreNotKept(string color)
    {
        using Harness h = new(color);
        ColorSpec spec = h.Read();
        Assert.AreEqual(0, spec.OpaqueAttributes.Count);
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("<a:srgbClr val=\"336699\" lastClr=\"000000\"/>", "lastClr")]
    [DataRow("<a:srgbClr val=\"336699\" r=\"1\"/>", "r")]
    [DataRow("<a:scrgbClr r=\"1000\" g=\"2000\" b=\"3000\" val=\"1\"/>", "val")]
    [DataRow("<a:hslClr hue=\"600000\" sat=\"50000\" lum=\"50000\" lastClr=\"000000\"/>", "lastClr")]
    [DataRow("<a:schemeClr val=\"accent1\" lastClr=\"000000\"/>", "lastClr")]
    [DataRow("<a:prstClr val=\"red\" hue=\"1\"/>", "hue")]
    public void AttributeOfAnotherModel_IsKept(string color, string name)
    {
        ColorSpec spec = Read(color);
        Assert.AreEqual(name, spec.OpaqueAttributes.Single().LocalName);
        Assert.AreEqual(OpaqueAttribute.OnColorElement, spec.OpaqueAttributes.Single().TransformIndex);
    }

    // ---- markup compatibility ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IgnorableContent_IsLeftToTheSinkOfMarkupCompatibility()
    {
        var sink = new RecordingSink();
        using Harness h = new(
            "<a:srgbClr val=\"FF0000\" y:attr=\"1\"><a:lumMod val=\"50000\"/><y:ext><y:inner/></y:ext><a:lumOff val=\"1000\"/></a:srgbClr>",
            sink,
            ignorable: true);
        ColorSpec spec = h.Read();

        Assert.AreEqual(2, spec.Transforms.Count);
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
        Assert.AreEqual(0, spec.OpaqueAttributes.Count);

        // The sink has the element in front of the child at index 1 of the color element, and the attribute of the color element.
        (string Xml, int Index) element = sink.Elements.Single();
        Assert.AreEqual(1, element.Index);
        Assert.AreEqual(XName.Get("ext", Ignorable), XElement.Parse(element.Xml).Name);
        (string Namespace, string LocalName, string Value) attribute = sink.Attributes.Single();
        Assert.AreEqual((Ignorable, "attr", "1"), attribute);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void UnknownChildNextToIgnorableContent_IsKept()
    {
        var sink = new RecordingSink();
        using Harness h = new("<a:srgbClr val=\"FF0000\"><y:ext/><x:keep/><a:alpha val=\"1000\"/></a:srgbClr>", sink, ignorable: true);
        ColorSpec spec = h.Read();
        Assert.AreEqual(XName.Get("keep", Ext), XElement.Parse(spec.OpaqueChildren.Single().Xml).Name);
        Assert.AreEqual(0, spec.OpaqueChildren.Single().Index);
        Assert.AreEqual(0, sink.Elements.Single().Index);
    }

    // ---- the model --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OpaqueContent_TakesPartInEquality()
    {
        ColorSpec plain = Read(Red("<a:tint val=\"1000\"/>"));
        ColorSpec withChild = Read(Red("<a:tint val=\"1000\"/><x:e/>"));
        ColorSpec withAttribute = Read(Red("<a:tint val=\"1000\" k=\"v\"/>"));
        ColorSpec again = Read(Red("<a:tint val=\"1000\" k=\"v\"/>"));
        Assert.AreNotEqual(plain, withChild);
        Assert.AreNotEqual(plain, withAttribute);
        Assert.AreEqual(withAttribute, again);
    }
}
