// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>
/// Tests of what a load takes from the default theme (T08.02.05, FR-THM-024, FR-THM-044, SR-THM-030), on whole packages: a master without a theme, a theme part that cannot be read and
/// schemes with missing parts, each repaired by default and refused under <see cref="RepairPolicy.Strict"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-024")]
[Requirement("SR-THM-030")]
public sealed class ThemeRepairsTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string MasterRelationships = "/ppt/slideMasters/_rels/slideMaster1.xml.rels";
    private const string ThemePart = "/ppt/theme/theme1.xml";

    [TestMethod]
    public void AMasterWithoutATheme_GetsTheDefaultTheme()
    {
        byte[] package = Edit(MasterRelationships, static xml => RemoveThemeRelationship(xml));

        using Presentation presentation = Load(package, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        AssertDefaultTheme(presentation.Masters[0].Theme);
        AssertReported(sink, "PS0801");
        AssertRefused(package, "PS0801");
    }

    [TestMethod]
    public void AThemePartWithAnotherRoot_IsReplacedByTheDefaultTheme()
    {
        byte[] package = Edit(ThemePart, static _ => "<a:other xmlns:a=\"" + A + "\"/>");

        using Presentation presentation = Load(package, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        AssertDefaultTheme(presentation.Masters[0].Theme);
        AssertReported(sink, "PS0801");
    }

    [TestMethod]
    public void MissingSlots_AreFilledFromTheDefaultTheme_AndTheOthersKept()
    {
        byte[] package = Edit(ThemePart, static _ => ThemeXml("<a:dk1><a:srgbClr val=\"010203\"/></a:dk1><a:accent2><a:srgbClr val=\"040506\"/></a:accent2>"));

        using Presentation presentation = Load(package, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        ColorScheme colors = presentation.Masters[0].Theme.Colors;
        ColorScheme expected = BuiltInThemes.Default.Colors;
        expected.Dark1 = ColorSpec.FromSrgb(1, 2, 3);
        expected.Accent2 = ColorSpec.FromSrgb(4, 5, 6);
        AssertSameColors(expected, colors);
        Assert.AreEqual("Partial", colors.Name);
        AssertReported(sink, "PS0802");
        AssertRefused(package, "PS0802");
    }

    [TestMethod]
    [Requirement("FR-THM-044")]
    public void AThemeWithoutSchemes_GetsTheColorsAndLatinFontsOfTheDefaultTheme()
    {
        byte[] package = Edit(ThemePart, static _ => "<a:theme xmlns:a=\"" + A + "\" name=\"Bare\"><a:themeElements/></a:theme>");

        using Presentation presentation = Load(package, RepairPolicy.Repair, out RecordingDiagnosticsSink sink);

        Theme theme = presentation.Masters[0].Theme;
        Theme expected = BuiltInThemes.Default;
        Assert.AreEqual("Bare", theme.Name);
        AssertSameColors(expected.Colors, theme.Colors);
        Assert.AreEqual(expected.Fonts.Major.Latin, theme.Fonts.Major.Latin);
        Assert.AreEqual(expected.Fonts.Minor.Latin, theme.Fonts.Minor.Latin);
        AssertReported(sink, "PS0802");
        AssertReported(sink, "PS0805");
    }

    private static void AssertDefaultTheme(Theme theme)
    {
        Theme expected = BuiltInThemes.Default;
        Assert.AreEqual(expected.Name, theme.Name);
        AssertSameColors(expected.Colors, theme.Colors);
        Assert.AreEqual(expected.Fonts.Minor.Scripts.Count, theme.Fonts.Minor.Scripts.Count);
        Assert.AreEqual(expected.ExtraColorSchemes.Count, theme.ExtraColorSchemes.Count);
    }

    private static void AssertSameColors(ColorScheme expected, ColorScheme actual)
    {
        foreach (ThemeColorSlot slot in Enum.GetValues<ThemeColorSlot>())
        {
            Assert.AreEqual(expected[slot], actual[slot], slot.ToString());
        }
    }

    private static void AssertReported(RecordingDiagnosticsSink sink, string code)
    {
        Assert.IsTrue(sink.Diagnostics.Any(diagnostic => diagnostic.Code.Value == code), code);
    }

    private static void AssertRefused(byte[] package, string code)
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => Load(package, RepairPolicy.Strict, out _));

        Assert.AreEqual(code, thrown.Code.Value);
    }

    private static Presentation Load(byte[] package, RepairPolicy policy, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx, Repair = policy, Diagnostics = new DiagnosticsOptions { Sink = sink } });
    }

    private static string ThemeXml(string slots)
    {
        return "<a:theme xmlns:a=\"" + A + "\" name=\"T\"><a:themeElements><a:clrScheme name=\"Partial\">" + slots + "</a:clrScheme>"
            + "<a:fontScheme name=\"F\"><a:majorFont><a:latin typeface=\"H\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>"
            + "<a:minorFont><a:latin typeface=\"B\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme></a:themeElements></a:theme>";
    }

    private static string RemoveThemeRelationship(string xml)
    {
        var document = XDocument.Parse(xml);
        document.Root!.Elements().Single(static r => r.Attribute("Type")!.Value.EndsWith("/theme", StringComparison.Ordinal)).Remove();
        return document.ToString();
    }

    private static byte[] Edit(string part, Func<string, string> edit)
    {
        using var stream = new MemoryStream();
        stream.Write(MinimalPptx.Transitional());
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            string name = part[1..];
            ZipArchiveEntry entry = zip.GetEntry(name)!;
            string xml;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                xml = reader.ReadToEnd();
            }

            entry.Delete();
            using Stream target = zip.CreateEntry(name).Open();
            target.Write(Encoding.UTF8.GetBytes(edit(xml)));
        }

        return stream.ToArray();
    }
}
