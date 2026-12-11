// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// Tests of <see cref="SafeXml.CreateWriter"/> (T06.06.07): golden bytes, the declaration, character references in attributes,
/// forbidden characters, namespace declarations and identical output across cultures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-446")]
[Requirement("FR-PKG-447")]
[Requirement("FR-PKG-448")]
public sealed class SafeXmlWriterTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static byte[] Write(Action<XmlWriter> body, SafeXmlWriterOptions? options = null)
    {
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, options ?? SafeXmlWriterOptions.Default))
        {
            body(writer);
        }

        return output.ToArray();
    }

    private static string Text(byte[] bytes)
    {
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>A small slide: root namespaces added out of order, an attribute with CR, LF and tab, text with a line feed, a number.</summary>
    private static void WriteSlide(XmlWriter writer)
    {
        var declarations = new NamespaceDeclarations(["a", "r", "p"]);
        Assert.IsTrue(declarations.Add("p", P));
        Assert.IsTrue(declarations.Add("mc", Mc));
        Assert.IsTrue(declarations.Add("r", R));
        Assert.IsTrue(declarations.Add("a", A));

        writer.WriteStartDocument(standalone: true);
        writer.WriteStartElement("p", "sld", P);
        declarations.WriteTo(writer);
        writer.WriteStartElement("p", "cSld", P);
        writer.WriteAttributeString("name", "x\r\ny\tz");
        writer.WriteStartElement("a", "t", A);
        writer.WriteAttributeString("xmlns", "a", null, A);
        writer.WriteString("line1\nline2 <&> \"q\"");
        writer.WriteEndElement();
        writer.WriteStartElement("a", "off", A);
        writer.WriteStartAttribute("x");
        writer.WriteValue(1.5);
        writer.WriteEndAttribute();
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndDocument();
    }

    [TestMethod]
    public void CreateWriter_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateWriter(null!, SafeXmlWriterOptions.Default));
        Assert.ThrowsExactly<ArgumentNullException>(() => SafeXml.CreateWriter(new MemoryStream(), null!));
    }

    [TestMethod]
    public void CreateWriter_ReadOnlyStream_Throws()
    {
        using var readOnly = new MemoryStream([], writable: false);

        Assert.ThrowsExactly<ArgumentException>(() => SafeXml.CreateWriter(readOnly, SafeXmlWriterOptions.Default));
    }

    [TestMethod]
    public void Write_Slide_GivesTheGoldenBytes()
    {
        byte[] bytes = Write(WriteSlide);

        const string Expected =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<p:sld xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\">"
            + "<p:cSld name=\"x&#xD;&#xA;y&#x9;z\">"
            + "<a:t>line1\nline2 &lt;&amp;&gt; \"q\"</a:t>"
            + "<a:off x=\"1.5\" />"
            + "</p:cSld></p:sld>";
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Expected), bytes, Text(bytes));
    }

    [TestMethod]
    public void Write_Output_HasNoByteOrderMarkAndEndsTheDeclarationWithCrLf()
    {
        byte[] bytes = Write(static writer => writer.WriteElementString("a", "t"));

        Assert.AreEqual((byte)'<', bytes[0]);
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<a>t</a>", Text(bytes));
    }

    [TestMethod]
    public void Write_StandaloneOff_LeavesThePseudoAttributeOut()
    {
        byte[] bytes = Write(static writer => writer.WriteElementString("a", "t"), new SafeXmlWriterOptions(Standalone: false));

        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<a>t</a>", Text(bytes));
    }

    [TestMethod]
    public void Write_DeclarationOff_StartsWithTheRootElement()
    {
        byte[] bytes = Write(
            static writer =>
            {
                writer.WriteStartDocument();
                writer.WriteElementString("a", "t");
            },
            new SafeXmlWriterOptions(WriteDeclaration: false));

        Assert.AreEqual("<a>t</a>", Text(bytes));
    }

    [TestMethod]
    public void Write_CarriageReturnInText_IsACharacterReferenceAndTabIsKept()
    {
        byte[] bytes = Write(static writer => writer.WriteElementString("a", "1\r\n2\t3"), new SafeXmlWriterOptions(WriteDeclaration: false));

        Assert.AreEqual("<a>1&#xD;\n2\t3</a>", Text(bytes));
    }

    [TestMethod]
    public void Write_Output_RoundTripsAttributeAndTextWhitespace()
    {
        byte[] bytes = Write(static writer =>
        {
            writer.WriteStartElement("a");
            writer.WriteAttributeString("v", " x\r\ny\tz ");
            writer.WriteString("1\r\n2\r3\n");
            writer.WriteEndElement();
        });

        using var reader = XmlReader.Create(new MemoryStream(bytes));
        Assert.IsTrue(reader.ReadToFollowing("a"));
        Assert.AreEqual(" x\r\ny\tz ", reader.GetAttribute("v"));
        Assert.AreEqual("1\r\n2\r3\n", reader.ReadElementContentAsString());
    }

    [TestMethod]
    [DataRow(0x0001)]
    [DataRow(0x001F)]
    [DataRow(0xFFFE)]
    [DataRow(0xFFFF)]
    [DataRow(0xD800)]
    public void Write_ForbiddenCharacterInText_Throws(int codeUnit)
    {
        using var output = new MemoryStream();
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("a");

        // Code units, not strings, in the data rows: attribute strings are stored as UTF-8, which turns an unpaired surrogate into U+FFFD.
        // The trailing text makes an unpaired high surrogate fail at once instead of waiting for a low surrogate.
        Assert.Throws<ArgumentException>(() =>
        {
            writer.WriteString("ok" + (char)codeUnit + "x");
            writer.Flush();
        });
    }

    [TestMethod]
    public void Write_ForbiddenCharacterInAttribute_Throws()
    {
        using var output = new MemoryStream();
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("a");

        Assert.Throws<ArgumentException>(() => writer.WriteAttributeString("v", "\u0000"));
    }

    [TestMethod]
    public void Write_RedundantNamespaceDeclarationOnADescendant_IsLeftOut()
    {
        byte[] bytes = Write(
            static writer =>
            {
                writer.WriteStartElement("p", "sld", P);
                writer.WriteAttributeString("xmlns", "p", null, P);
                writer.WriteStartElement("p", "cSld", P);
                writer.WriteAttributeString("xmlns", "p", null, P);
                writer.WriteEndElement();
                writer.WriteEndElement();
            },
            new SafeXmlWriterOptions(WriteDeclaration: false));

        Assert.AreEqual("<p:sld xmlns:p=\"" + P + "\"><p:cSld /></p:sld>", Text(bytes));
    }

    [TestMethod]
    public void Write_RootNamespaces_DoNotDependOnTheOrderTheyWereAdded()
    {
        static byte[] WriteWith(string[] order)
        {
            return Write(writer =>
            {
                var declarations = new NamespaceDeclarations(["a", "r", "p"]);
                foreach (string prefix in order)
                {
                    _ = declarations.Add(prefix, "urn:" + prefix);
                }

                writer.WriteStartElement("p", "sld", "urn:p");
                declarations.WriteTo(writer);
                writer.WriteEndElement();
            });
        }

        byte[] first = WriteWith(["p", "x14", "a", "mc", "r", "v"]);
        byte[] second = WriteWith(["v", "r", "mc", "a", "x14", "p"]);

        CollectionAssert.AreEqual(first, second);
        StringAssert.EndsWith(
            Text(first),
            "<p:sld xmlns:a=\"urn:a\" xmlns:r=\"urn:r\" xmlns:p=\"urn:p\" xmlns:mc=\"urn:mc\" xmlns:v=\"urn:v\" xmlns:x14=\"urn:x14\" />");
    }

    [TestMethod]
    public void Write_DefaultNamespace_IsDeclaredOnce()
    {
        byte[] bytes = Write(
            static writer =>
            {
                var declarations = new NamespaceDeclarations();
                _ = declarations.Add("r", R);
                _ = declarations.Add(string.Empty, "urn:default");
                writer.WriteStartElement("Types", "urn:default");
                declarations.WriteTo(writer);
                writer.WriteEndElement();
            },
            new SafeXmlWriterOptions(WriteDeclaration: false));

        Assert.AreEqual("<Types xmlns=\"urn:default\" xmlns:r=\"" + R + "\" />", Text(bytes));
    }

    [TestMethod]
    [DataRow("tr-TR")]
    [DataRow("ar-SA")]
    [DataRow("de-DE")]
    [DataRow("fa-IR")]
    public void Write_Slide_IsIdenticalInEveryCulture(string cultureName)
    {
        TestGlobalization.RequireCultureData();

        AssertSameOutput(CultureInfo.GetCultureInfo(cultureName));
    }

    [TestMethod]
    public void Write_Slide_IsIdenticalUnderACultureWithOtherNumberSymbols()
    {
        // Runs in the invariant-globalization configuration too: a modified clone of the invariant culture needs no culture data.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "\u2212";

        AssertSameOutput(culture);
    }

    private static void AssertSameOutput(CultureInfo culture)
    {
        byte[] invariant;
        byte[] cultured;
        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            invariant = Write(WriteSlide);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            cultured = Write(WriteSlide);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }

        CollectionAssert.AreEqual(invariant, cultured);
    }

    [TestMethod]
    public void Dispose_LeavesTheOutputOpen()
    {
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default))
        {
            writer.WriteElementString("a", "t");
        }

        Assert.IsTrue(output.CanWrite);
    }
}
