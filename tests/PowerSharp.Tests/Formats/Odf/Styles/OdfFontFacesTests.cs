// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="OdfFontFaces"/> (T23.03.01, FR-ODP-057): <c>style:font-face</c> declarations resolve the <c>style:font-name</c>,
/// <c>style:font-name-asian</c> and <c>style:font-name-complex</c> references of a text-properties element to typefaces with a generic family and
/// a pitch. The expected pitch-and-family bytes are those that PowerPoint writes for the same faces (<c>pitchFamily="34"</c> for Arial, 18 for
/// Times New Roman, 49 for Courier New) and the Windows character set numbers of the <c>LOGFONT</c> documentation; the declarations are written by
/// hand in the shape LibreOffice writes them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-057")]
public sealed class OdfFontFacesTests
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" "
        + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" "
        + "xmlns:xlink=\"http://www.w3.org/1999/xlink\"";

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Index = new OdfStyleIndex(Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfStyleIndex Index { get; }

        public OdfFontFaces Faces => Index.FontFaces;

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        // Reads one part with the declarations and, when given, the automatic styles that use them.
        public void Read(OdfStyleSource source, string declarations, string automaticStyles = "")
        {
            string root = source == OdfStyleSource.Styles ? "document-styles" : "document-content";
            string xml = "<office:" + root + " " + Namespaces + " office:version=\"1.3\"><office:font-face-decls>" + declarations
                + "</office:font-face-decls><office:automatic-styles>" + automaticStyles + "</office:automatic-styles></office:" + root + ">";
            using XmlReader reader = OdfXmlReaderFactory.Create(
                new MemoryStream(new UTF8Encoding(false).GetBytes(xml)),
                Scope,
                source == OdfStyleSource.Styles ? "styles.xml" : "content.xml");
            Index.ReadPart(reader, source);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static void AssertItems<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string Decl(string name, string attributes)
    {
        return "<style:font-face style:name=\"" + name + "\" " + attributes + "/>";
    }

    private static OdfFontFace Face(Run run, string name, OdfStyleSource scope = OdfStyleSource.Styles)
    {
        Assert.IsTrue(run.Faces.TryGetFace(name, scope, out OdfFontFace? face), "face " + name + " not found");
        return face;
    }

    [TestMethod]
    public void LibreOfficeDeclarations_ResolveToTypefacesWithGenericFamilyAndPitch()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            Decl("Liberation Sans", "svg:font-family=\"'Liberation Sans'\" style:font-family-generic=\"swiss\" style:font-pitch=\"variable\"")
            + Decl("Liberation Serif", "svg:font-family=\"'Liberation Serif'\" style:font-family-generic=\"roman\" style:font-pitch=\"variable\"")
            + Decl("Liberation Mono", "svg:font-family=\"'Liberation Mono'\" style:font-family-generic=\"modern\" style:font-pitch=\"fixed\"")
            + Decl("Symbol", "svg:font-family=\"Symbol\" style:font-family-generic=\"roman\" style:font-pitch=\"variable\" style:font-charset=\"x-symbol\""));

        OdfTypeface? sans = run.Faces.Resolve("Liberation Sans", OdfStyleSource.Styles);
        OdfTypeface? serif = run.Faces.Resolve("Liberation Serif", OdfStyleSource.Styles);
        OdfTypeface? mono = run.Faces.Resolve("Liberation Mono", OdfStyleSource.Styles);
        OdfTypeface? symbol = run.Faces.Resolve("Symbol", OdfStyleSource.Styles);

        Assert.IsNotNull(sans);
        Assert.AreEqual("Liberation Sans", sans.Name);
        Assert.AreEqual(OdfFontGenericFamily.Swiss, sans.GenericFamily);
        Assert.AreEqual(OdfFontPitch.Variable, sans.Pitch);
        Assert.IsTrue(sans.IsDeclared);
        Assert.AreEqual((byte?)34, sans.PitchFamily);
        Assert.AreEqual(new TextFont("Liberation Sans", null, 34, null), sans.ToTextFont());

        Assert.IsNotNull(serif);
        Assert.AreEqual(OdfFontGenericFamily.Roman, serif.GenericFamily);
        Assert.AreEqual((byte?)18, serif.PitchFamily);

        Assert.IsNotNull(mono);
        Assert.AreEqual(OdfFontGenericFamily.Modern, mono.GenericFamily);
        Assert.AreEqual(OdfFontPitch.Fixed, mono.Pitch);
        Assert.AreEqual((byte?)49, mono.PitchFamily);

        Assert.IsNotNull(symbol);
        Assert.AreEqual("x-symbol", symbol.Charset);
        Assert.AreEqual(new TextFont("Symbol", null, 18, 2), symbol.ToTextFont());
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void ToTextFont_MatchesWhatPowerPointWritesForArial()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            Decl(
                "Arial",
                "svg:font-family=\"Arial\" style:font-family-generic=\"swiss\" style:font-pitch=\"variable\" style:font-charset=\"windows-1252\" "
                + "svg:panose-1=\"2 11 6 4 2 2 2 2 2 4\""));

        var font = Face(run, "Arial").ToTypeface().ToTextFont();

        // <a:latin typeface="Arial" panose="020B0604020202020204" pitchFamily="34" charset="0"/>
        Assert.AreEqual(new TextFont("Arial", "020B0604020202020204", 34, 0), font);
    }

    [TestMethod]
    [DataRow("roman", null, 16)]
    [DataRow("swiss", "fixed", 33)]
    [DataRow("modern", "variable", 50)]
    [DataRow("decorative", null, 80)]
    [DataRow("script", "variable", 66)]
    [DataRow("system", "fixed", 1)]
    [DataRow("system", null, 0)]
    [DataRow(null, "variable", 2)]
    [DataRow(null, "fixed", 1)]
    public void PitchFamily_IsThePitchInTheLowBitsAndTheFamilyInTheHighNibble(string? generic, string? pitch, int expected)
    {
        using var run = new Run();
        string attributes = (generic is null ? string.Empty : "style:font-family-generic=\"" + generic + "\" ") + (pitch is null ? string.Empty : "style:font-pitch=\"" + pitch + "\"");
        run.Read(OdfStyleSource.Styles, Decl("F", attributes));

        Assert.AreEqual((byte?)expected, Face(run, "F").ToTypeface().PitchFamily);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void PitchFamily_WithoutAnyHint_IsNotDeclared()
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "svg:font-family=\"F\""));

        OdfTypeface typeface = Face(run, "F").ToTypeface();

        Assert.IsNull(typeface.PitchFamily);
        Assert.AreEqual(new TextFont("F"), typeface.ToTextFont());
    }

    [TestMethod]
    [DataRow("x-symbol", 2)]
    [DataRow("windows-1252", 0)]
    [DataRow("iso-8859-1", 0)]
    [DataRow("windows-1250", 238)]
    [DataRow("Windows-1251", 204)]
    [DataRow("windows-1253", 161)]
    [DataRow("windows-1255", 177)]
    [DataRow("shift_jis", 128)]
    [DataRow("gb2312", 134)]
    [DataRow("big5", 136)]
    [DataRow("windows-874", 222)]
    [DataRow("utf-8", -1)]
    [DataRow("klingon", -1)]
    public void Charset_MapsToTheWindowsCharacterSetNumber(string name, int expected)
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "style:font-charset=\"" + name + "\""));

        OdfTypeface typeface = Face(run, "F").ToTypeface();

        Assert.AreEqual(name, typeface.Charset, "the declared name is kept as written");
        Assert.AreEqual(expected < 0 ? null : (byte?)expected, typeface.WindowsCharset, "a negative number stands for none");
    }

    [TestMethod]
    public void Panose_IsTenNumbersWrittenAsTwentyHexadecimalDigits_UnderAnyCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // German separators and minus sign on whatever culture data the runtime has (the test host may run in invariant-globalization mode).
            var german = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            german.NumberFormat.NumberDecimalSeparator = ",";
            german.NumberFormat.NegativeSign = "\u2212";
            CultureInfo.CurrentCulture = german;
            using var run = new Run();
            run.Read(OdfStyleSource.Styles, Decl("F", "svg:panose-1=\"2 15 5 2 2 2 4 3 2 4\""));

            Assert.AreEqual("020F0502020204030204", Face(run, "F").Panose);
            Assert.IsEmpty(run.Codes);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [DataRow("2 11 6")]
    [DataRow("2 11 6 4 2 2 2 2 2 4 1")]
    [DataRow("2 11 6 4 2 2 2 2 2 256")]
    [DataRow("2 11 6 4 2 2 2 2 2 -1")]
    [DataRow("a b c d e f g h i j")]
    public void InvalidPanose_IsIgnoredWithPS2308(string panose)
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "svg:panose-1=\"" + panose + "\""));

        Assert.IsNull(Face(run, "F").Panose);
        AssertItems(run.Codes, "PS2308");
    }

    [TestMethod]
    public void InvalidGenericFamilyAndPitch_AreIgnoredWithPS2308()
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "style:font-family-generic=\"fancy\" style:font-pitch=\"narrow\""));

        OdfTypeface typeface = Face(run, "F").ToTypeface();

        Assert.AreEqual(OdfFontGenericFamily.None, typeface.GenericFamily);
        Assert.AreEqual(OdfFontPitch.None, typeface.Pitch);
        Assert.AreEqual(2, run.Codes.Length);
        Assert.IsTrue(run.Codes.All(static c => c == "PS2308"));
    }

    // ---- svg:font-family ----

    [TestMethod]
    [DataRow("'Liberation Sans'", "Liberation Sans")]
    [DataRow("Arial", "Arial")]
    [DataRow("\"Segoe UI\"", "Segoe UI")]
    [DataRow("'Noto Sans', \"Segoe UI\", sans-serif", "Noto Sans|Segoe UI|sans-serif")]
    [DataRow("'A, B'", "A, B")]
    [DataRow(" Arial ,  ,Times New Roman", "Arial|Times New Roman")]
    [DataRow("'Open Sans' , 'Noto Sans'", "Open Sans|Noto Sans")]
    [DataRow("", "")]
    [DataRow("  ", "")]
    public void ParseFamilyList_SplitsTheCssListAndUnquotesTheNames(string value, string expected)
    {
        IReadOnlyList<string> families = OdfFontFace.ParseFamilyList(value);

        Assert.AreEqual(expected, string.Join('|', families));
    }

    [TestMethod]
    public void ParseFamilyList_NullAndALongList_AreBounded()
    {
        Assert.IsEmpty(OdfFontFace.ParseFamilyList(null));

        string longList = string.Join(',', Enumerable.Range(0, 100).Select(static i => "F" + i.ToString(CultureInfo.InvariantCulture)));
        IReadOnlyList<string> families = OdfFontFace.ParseFamilyList(longList);

        Assert.AreEqual(32, families.Count);
        Assert.AreEqual("F0", families[0]);
        Assert.AreEqual("F31", families[31]);
    }

    [TestMethod]
    public void Typeface_IsTheFirstFamilyThatIsNotAGenericKeyword()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            Decl("A", "svg:font-family=\"sans-serif, 'Noto Sans'\"")
            + Decl("B", "svg:font-family=\"monospace\"")
            + Decl("C", string.Empty));

        Assert.AreEqual("Noto Sans", Face(run, "A").Typeface);
        Assert.AreEqual("monospace", Face(run, "B").Typeface, "only a keyword: it is all there is");
        Assert.AreEqual("C", Face(run, "C").Typeface, "no family: the face name");
        AssertItems(Face(run, "A").Families.ToArray(), "sans-serif", "Noto Sans");
    }

    [TestMethod]
    [DataRow("'Noto Serif', serif", "roman")]
    [DataRow("'Noto Sans', sans-serif", "swiss")]
    [DataRow("'Noto Mono', monospace", "modern")]
    [DataRow("'Pacifico', cursive", "script")]
    [DataRow("'Bungee', fantasy", "decorative")]
    [DataRow("'Noto Sans'", "none")]
    public void GenericFamily_FallsBackToTheCssKeywordWhenTheAttributeIsMissing(string family, string expectedName)
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "svg:font-family=\"" + family + "\""));

        Assert.AreEqual(Enum.Parse<OdfFontGenericFamily>(expectedName, ignoreCase: true), Face(run, "F").GenericFamily);
    }

    [TestMethod]
    public void GenericFamilyAttribute_WinsOverTheCssKeyword()
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("F", "svg:font-family=\"'X', serif\" style:font-family-generic=\"swiss\""));

        Assert.AreEqual(OdfFontGenericFamily.Swiss, Face(run, "F").GenericFamily);
    }

    // ---- References ----

    [TestMethod]
    public void ResolveReferences_ResolvesTheThreeScriptsOfATextPropertiesElement()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Content,
            Decl("Liberation Sans", "svg:font-family=\"'Liberation Sans'\" style:font-family-generic=\"swiss\" style:font-pitch=\"variable\"")
            + Decl("Noto Sans CJK SC", "svg:font-family=\"'Noto Sans CJK SC'\" style:font-family-generic=\"system\" style:font-pitch=\"variable\""),
            "<style:style style:name=\"T1\" style:family=\"text\">"
            + "<style:text-properties style:font-name=\"Liberation Sans\" style:font-name-asian=\"Noto Sans CJK SC\" style:font-name-complex=\"Mangal\"/>"
            + "</style:style>");
        OdfStyle style = run.Index.Styles.Single();

        OdfFontReferences references = run.Faces.ResolveReferences(style.PropertySets[0].Element, OdfStyleSource.Content);

        Assert.AreEqual("Liberation Sans", references.Latin?.Name);
        Assert.AreEqual(OdfFontGenericFamily.Swiss, references.Latin?.GenericFamily);
        Assert.AreEqual("Noto Sans CJK SC", references.EastAsian?.Name);
        Assert.AreEqual(OdfFontGenericFamily.System, references.EastAsian?.GenericFamily);
        Assert.AreEqual((byte?)2, references.EastAsian?.PitchFamily);
        Assert.IsNotNull(references.Complex);
        Assert.AreEqual("Mangal", references.Complex.Name, "an undeclared face name is the family itself");
        Assert.IsFalse(references.Complex.IsDeclared);
        Assert.AreEqual(OdfFontGenericFamily.None, references.Complex.GenericFamily);
        Assert.AreEqual(OdfFontPitch.None, references.Complex.Pitch);
        Assert.IsNull(references.Complex.PitchFamily);
        Assert.IsEmpty(run.Codes, "an undeclared face is not an error");
    }

    [TestMethod]
    public void ResolveReferences_WithoutReferences_AreNull()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            string.Empty,
            "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-size=\"12pt\" style:font-name=\"\"/></style:style>");
        OdfStyle style = run.Index.Styles.Single();

        OdfFontReferences references = run.Faces.ResolveReferences(style.PropertySets[0].Element, OdfStyleSource.Styles);

        Assert.IsNull(references.Latin);
        Assert.IsNull(references.EastAsian);
        Assert.IsNull(references.Complex);
        Assert.AreEqual(default, run.Faces.ResolveReferences(null, OdfStyleSource.Styles));
        Assert.IsNull(run.Faces.Resolve(null, OdfStyleSource.Styles));
        Assert.IsNull(run.Faces.Resolve(string.Empty, OdfStyleSource.Content));
    }

    [TestMethod]
    public void Declarations_AreScopedToTheirFile_WithAFallbackToTheOtherOne()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            Decl("F", "svg:font-family=\"Arial\"") + Decl("OnlyStyles", "svg:font-family=\"Georgia\""));
        run.Read(
            OdfStyleSource.Content,
            Decl("F", "svg:font-family=\"Verdana\"") + Decl("OnlyContent", "svg:font-family=\"Tahoma\""));

        Assert.AreEqual("Arial", run.Faces.Resolve("F", OdfStyleSource.Styles)?.Name);
        Assert.AreEqual("Verdana", run.Faces.Resolve("F", OdfStyleSource.Content)?.Name);
        Assert.AreEqual("Georgia", run.Faces.Resolve("OnlyStyles", OdfStyleSource.Content)?.Name);
        Assert.IsTrue(run.Faces.Resolve("OnlyStyles", OdfStyleSource.Content)?.IsDeclared);
        Assert.AreEqual("Tahoma", run.Faces.Resolve("OnlyContent", OdfStyleSource.Styles)?.Name);
        Assert.IsEmpty(run.Codes, "the same face in two files is not a duplicate");
    }

    [TestMethod]
    public void RepeatedDeclaration_KeepsTheFirstAndReportsPS2306()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            Decl("F", "svg:font-family=\"First\"") + Decl("F", "svg:font-family=\"Second\"") + Decl("F", "svg:font-family=\"Third\""));

        Assert.AreEqual("First", run.Faces.Resolve("F", OdfStyleSource.Styles)?.Name);
        Assert.AreEqual(3, run.Faces.Faces.Count);
        AssertItems(run.Codes, "PS2306");
    }

    [TestMethod]
    public void DeclarationWithoutAName_IsIgnoredWithPS2308()
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, "<style:font-face svg:font-family=\"Orphan\"/><style:font-face style:name=\"\" svg:font-family=\"Empty\"/>");

        Assert.AreEqual(0, run.Faces.Faces.Count);
        AssertItems(run.Codes, "PS2308");
    }

    [TestMethod]
    public void FaceNames_AreComparedAsGiven()
    {
        using var run = new Run();
        run.Read(OdfStyleSource.Styles, Decl("Liberation Sans", "svg:font-family=\"Liberation Sans\""));

        Assert.IsFalse(run.Faces.TryGetFace("liberation sans", OdfStyleSource.Styles, out _));
        Assert.IsFalse(run.Faces.TryGetFace(null, OdfStyleSource.Styles, out _));
        Assert.IsFalse(run.Faces.TryGetFace(string.Empty, OdfStyleSource.Styles, out _));
        Assert.IsTrue(run.Faces.TryGetFace("Liberation Sans", OdfStyleSource.Content, out _));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Faces.TryGetFace("Liberation Sans", (OdfStyleSource)5, out _));
    }

    // ---- Embedded fonts (FR-ODP-258 reads these) ----

    [TestMethod]
    public void FontFaceSources_ListTheEmbeddedFilesAndTheNamedInstalledFonts()
    {
        using var run = new Run();
        run.Read(
            OdfStyleSource.Styles,
            "<style:font-face style:name=\"Open Sans\" svg:font-family=\"'Open Sans'\" style:font-style-name=\"Bold Italic\" "
            + "svg:font-weight=\"bold\" svg:font-style=\"italic\" svg:font-stretch=\"condensed\">"
            + "<svg:font-face-src>"
            + "<svg:font-face-uri xlink:href=\"Fonts/OpenSans-BoldItalic.ttf\" xlink:type=\"simple\"><svg:font-face-format svg:string=\"truetype\"/></svg:font-face-uri>"
            + "<svg:font-face-uri xlink:href=\"Fonts/OpenSans-BoldItalic.woff\"/>"
            + "<svg:font-face-name svg:name=\"Open Sans Bold Italic\"/>"
            + "</svg:font-face-src>"
            + "</style:font-face>"
            + Decl("Plain", "svg:font-family=\"Plain\""));

        OdfFontFace face = Face(run, "Open Sans");

        Assert.AreEqual("Bold Italic", face.StyleName);
        Assert.AreEqual("bold", face.Weight);
        Assert.AreEqual("italic", face.FontStyle);
        Assert.AreEqual("condensed", face.Stretch);
        Assert.AreEqual(3, face.Sources.Count);
        Assert.AreEqual(new OdfFontFaceSource("Fonts/OpenSans-BoldItalic.ttf", "truetype", null), face.Sources[0]);
        Assert.AreEqual(new OdfFontFaceSource("Fonts/OpenSans-BoldItalic.woff", null, null), face.Sources[1]);
        Assert.AreEqual(new OdfFontFaceSource(null, null, "Open Sans Bold Italic"), face.Sources[2]);
        Assert.IsEmpty(Face(run, "Plain").Sources);
        Assert.IsNull(Face(run, "Plain").Weight);
        Assert.AreEqual("Open Sans", face.Element.GetAttribute(OdfNamespace.Style, "name"));
    }
}
