// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Media;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Media;

[TestClass]
public sealed class OdfFontReaderTests
{
    private static string Face(string name, string family, string file, string attributes)
    {
        return "<style:font-face style:name=\"" + name + "\" svg:font-family=\"" + family + "\" " + attributes + "><svg:font-face-src><svg:font-face-uri xlink:href=\"" + file
            + "\" xlink:type=\"simple\"><svg:font-face-format svg:string=\"truetype\"/></svg:font-face-uri></svg:font-face-src></style:font-face>";
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-258")]
    public void FourFaces_AreOneFontWithFourStyles()
    {
        using var run = OdfPackageRun.Open(("Fonts/1.ttf", [1], string.Empty), ("Fonts/2.ttf", [2], string.Empty), ("Fonts/3.ttf", [3], string.Empty), ("Fonts/4.ttf", [4], string.Empty));
        string faces = Face("A", "'My Font'", "Fonts/1.ttf", "svg:font-weight=\"400\" svg:font-style=\"normal\"")
            + Face("A1", "'My Font'", "Fonts/2.ttf", "svg:font-weight=\"bold\"")
            + Face("A2", "'My Font'", "Fonts/3.ttf", "svg:font-style=\"italic\"")
            + Face("A3", "'My Font'", "Fonts/4.ttf", "svg:font-weight=\"700\" svg:font-style=\"oblique\"")
            + Face("B", "Gone", "Fonts/5.ttf", string.Empty)
            + "<style:font-face style:name=\"C\" svg:font-family=\"Arial\"/>";
        byte[] part = System.Text.Encoding.UTF8.GetBytes("<office:document-content " + OdfReadRun.Namespaces + "><office:font-face-decls>" + faces + "</office:font-face-decls></office:document-content>");
        using (System.Xml.XmlReader reader = run.Read.Open(part, "content.xml"))
        {
            run.Read.Index.ReadPart(reader, PowerSharp.Formats.Odf.Styles.OdfStyleSource.Content);
        }

        OdfFontReader.Read(run.Read.Document);
        EmbeddedFont font = run.Read.Presentation.Fonts.EmbeddedFonts.Single();
        Assert.AreEqual("My Font", font.Typeface);
        Assert.AreEqual(1, First(font.Regular));
        Assert.AreEqual(2, First(font.Bold));
        Assert.AreEqual(3, First(font.Italic));
        Assert.AreEqual(4, First(font.BoldItalic));
        Assert.AreEqual(1, run.Read.Count("PS2306"));
    }

    private static int First(PowerSharp.Primitives.Blobs.IBlobSource? source)
    {
        using Stream stream = source!.OpenRead();
        return stream.ReadByte();
    }
}
