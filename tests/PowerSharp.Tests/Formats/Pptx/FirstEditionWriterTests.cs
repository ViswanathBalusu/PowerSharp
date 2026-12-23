// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests of <c>Ecma376First</c> output (T21.07.04, FR-PPTX-185).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-185")]
public sealed partial class FirstEditionWriterTests
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    public void Output_HasNoConformanceAttribute_AndNoPercentStrings()
    {
        byte[] saved = Save(Deck(out _), OoxmlConformance.Ecma376First);

        using var archive = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open());
            string xml = reader.ReadToEnd();
            Assert.IsFalse(xml.Contains("conformance=", StringComparison.Ordinal), entry.FullName);
            Assert.IsFalse(PercentValue().IsMatch(xml), entry.FullName);
        }
    }

    [TestMethod]
    public void ModifyVerifier_IsWrittenInTheFormOfTheFirstEdition_AndKeepsThePassword()
    {
        using var password = SecretValue.FromChars("password to modify");
        using var wrong = SecretValue.FromChars("password to modifY");
        Presentation deck = Deck(out XElement iso);

        byte[] saved = Save(deck, OoxmlConformance.Ecma376First);

        XElement legacy = Verifier(saved);
        Assert.AreEqual(
            "cryptAlgorithmClass cryptAlgorithmSid cryptAlgorithmType cryptProviderType hashData saltData spinCount",
            string.Join(" ", legacy.Attributes().Where(static a => !a.IsNamespaceDeclaration).Select(static a => a.Name.LocalName).Order(StringComparer.Ordinal)));
        Assert.AreEqual("14", legacy.Attribute("cryptAlgorithmSid")!.Value);
        Assert.AreEqual("rsaAES", legacy.Attribute("cryptProviderType")!.Value);
        Assert.AreEqual(iso.Attribute("hashValue")!.Value, legacy.Attribute("hashData")!.Value);
        Assert.AreEqual(iso.Attribute("saltValue")!.Value, legacy.Attribute("saltData")!.Value);
        Assert.AreEqual(iso.Attribute("spinValue")!.Value, legacy.Attribute("spinCount")!.Value);

        using var loaded = Presentation.Load(new MemoryStream(saved), new LoadOptions { Format = DocumentFormat.Pptx });
        Assert.IsTrue(loaded.Security.VerifyWriteProtectionPassword(password));
        Assert.IsFalse(loaded.Security.VerifyWriteProtectionPassword(wrong));
    }

    // The sections are those of [MS-OE376] with the note; without an expected text the construct stays.
    [TestMethod]
    [DataRow("4.3.1.4", "<p:clrMru><a:srgbClr val='FF0000'/><a:schemeClr val='accent1'/></p:clrMru>", "<p:clrMru><a:srgbClr val='FF0000'/></p:clrMru>")]
    [DataRow("4.3.1.13", "<p:htmlPubPr title='t' r='1'/>", "<p:htmlPubPr r='1'/>")]
    [DataRow("4.4.1.2", "<p:bgPr><a:grpFill/><a:effectLst/></p:bgPr>", "<p:bgPr><a:noFill/><a:effectLst/></p:bgPr>")]
    [DataRow("4.4.1.15", "<p:notes><p:cSld><p:spTree/><p:controls><p:control/></p:controls></p:cSld></p:notes>", "<p:notes><p:cSld><p:spTree/></p:cSld></p:notes>")]
    [DataRow("4.4.1.15", "<p:sld><p:cSld><p:spTree/><p:controls><p:control/></p:controls></p:cSld></p:sld>", null)]
    [DataRow("4.4.1.30", "<p:nvGrpSpPr><p:nvPr isPhoto='1' userDrawn='1'><p:ph/></p:nvPr></p:nvGrpSpPr>", "<p:nvGrpSpPr><p:nvPr userDrawn='1'/></p:nvGrpSpPr>")]
    [DataRow("4.4.1.30", "<p:nvCxnSpPr><p:nvPr isPhoto='1'><p:ph/></p:nvPr></p:nvCxnSpPr>", "<p:nvCxnSpPr><p:nvPr isPhoto='1'/></p:nvCxnSpPr>")]
    [DataRow("4.4.1.30", "<p:nvPicPr><p:nvPr isPhoto='1'><p:ph/></p:nvPr></p:nvPicPr>", null)]
    [DataRow("4.6.6", "<p:animScale zoomContents='1'><p:by x='1' y='2'/></p:animScale>", "<p:animScale><p:by x='1' y='2'/></p:animScale>")]
    [DataRow("4.6.15", "<p:bldOleChart spid='2' grpId='0' animBg='0'/>", "<p:bldOleChart spid='2' grpId='0'/>")]
    [DataRow("4.6.16, kept: PowerPoint writes it", "<p:bldP spid='2' grpId='0' autoUpdateAnimBg='0'/>", null)]
    [DataRow("4.6.31", "<p:cond delay='0'><p:tn val='1'/></p:cond>", "<p:cond delay='0'/>")]
    [DataRow("4.6.31", "<p:cond evt='none'><p:rtn val='all'/></p:cond>", "<p:cond evt='none'/>")]
    [DataRow("4.6.31", "<p:cond evt='onBegin' delay='0'><p:tn val='1'/></p:cond>", null)]
    [DataRow("4.6.33", "<p:cTn id='1' syncBehavior='locked' fill='hold'/>", "<p:cTn id='1' fill='hold'/>")]
    [DataRow("4.8.32", "<p:cBhvr additive='mult'/><p:cBhvr additive='none'/><p:cBhvr additive='repl'/>", "<p:cBhvr/><p:cBhvr/><p:cBhvr additive='repl'/>")]
    [DataRow("4.8.32, kept: PowerPoint writes it", "<p:cBhvr additive='base'/>", null)]
    [DataRow("4.8.47", "<p:cTn id='1' masterRel='lastClick'/><p:cTn id='2' masterRel='sameClick'/>", "<p:cTn id='1'/><p:cTn id='2' masterRel='sameClick'/>")]
    [DataRow("5.1.2.1.19", "<a:graphicFrameLocks noGrp='1' noMove='1' noResize='1'/>", "<a:graphicFrameLocks noGrp='1'/>")]
    [DataRow("5.1.2.1.19, of a picture", "<a:picLocks noMove='1' noResize='1'/>", null)]
    [DataRow("5.1.2.2.21, kept: PowerPoint writes it", "<a:schemeClr val='tx1'><a:lumMod val='65000'/><a:lumOff val='35000'/></a:schemeClr>", null)]
    [DataRow("5.1.12.12", "<a:blip cstate='hqprint'/><a:blip cstate='print'/>", "<a:blip/><a:blip cstate='print'/>")]
    [DataRow("5.1.12.82", "<a:rPr u='words'/><a:defRPr u='wavy'/>", "<a:rPr u='sng'/><a:defRPr u='wavy'/>")]
    [DataRow("5.7.2.20", "<c:bubbleChart><c:ser><c:bubble3D val='0'/></c:ser><c:bubble3D val='1'/></c:bubbleChart>", "<c:bubbleChart><c:ser><c:bubble3D val='0'/></c:ser></c:bubbleChart>")]
    [DataRow("5.7.2.49", "<c:pieChart><c:dLbls><c:numFmt formatCode='0'/><c:spPr/><c:txPr/><c:showVal val='1'/><c:showLeaderLines val='1'/><c:leaderLines/></c:dLbls></c:pieChart>", "<c:pieChart><c:dLbls><c:showVal val='1'/><c:showLeaderLines val='1'/></c:dLbls></c:pieChart>")]
    [DataRow("5.7.2.49, of a series", "<c:ser><c:dLbls><c:dLbl/><c:numFmt formatCode='0'/><c:spPr/><c:txPr/><c:showVal val='1'/></c:dLbls></c:ser>", null)]
    [DataRow("5.7.2.106", "<c:line3DChart><c:ser><c:marker/><c:val/></c:ser></c:line3DChart><c:lineChart><c:ser><c:marker/></c:ser><c:marker val='1'/></c:lineChart>", "<c:line3DChart><c:ser><c:val/></c:ser></c:line3DChart><c:lineChart><c:ser><c:marker/></c:ser><c:marker val='1'/></c:lineChart>")]
    [DataRow("5.7.2.143", "<c:pivotFmt><c:idx val='0'/><c:txPr/></c:pivotFmt>", "<c:pivotFmt><c:idx val='0'/></c:pivotFmt>")]
    [DataRow("5.7.2.198", "<c:spPr><a:grpFill/><a:ln/></c:spPr><p:spPr><a:grpFill/></p:spPr>", "<c:spPr><a:ln/></c:spPr><p:spPr><a:grpFill/></p:spPr>")]
    [DataRow("5.7.3.40", "<c:scatterStyle val='none'/><c:scatterStyle val='smooth'/>", "<c:scatterStyle val='lineMarker'/><c:scatterStyle val='smooth'/>")]
    [DataRow("5.7.3.45", "<c:splitType val='auto'/><c:splitType/><c:splitType val='pos'/>", "<c:splitType val='pos'/>")]
    [DataRow("5.8.2.2", "<cdr:blipFill dpi='96' rotWithShape='1'/>", "<cdr:blipFill rotWithShape='1'/>")]
    [DataRow("5.8.2.7", "<cdr:cNvPr id='2' name='n'><a:hlinkClick/><a:hlinkHover/><a:extLst/></cdr:cNvPr>", "<cdr:cNvPr id='2' name='n'><a:extLst/></cdr:cNvPr>")]
    [DataRow("5.8.2.22", "<cdr:sp macro='' fLocksText='1'/>", "<cdr:sp macro=''/>")]
    [DataRow("5.8.2.28", "<cdr:xfrm rot='5' flipH='1' flipV='1'><a:off x='1' y='1'/></cdr:xfrm><a:xfrm rot='5'/>", "<cdr:xfrm><a:off x='1' y='1'/></cdr:xfrm><a:xfrm rot='5'/>")]
    [DataRow("a branch", "<p:bgPr><mc:AlternateContent><mc:Choice Requires='a'><a:grpFill/></mc:Choice></mc:AlternateContent></p:bgPr>", "<p:bgPr><mc:AlternateContent><mc:Choice Requires='a'><a:noFill/></mc:Choice></mc:AlternateContent></p:bgPr>")]
    public void ConstructThatOfficeDoesNotRead_IsNotWritten(string section, string source, string? expected)
    {
        Assert.AreEqual(Part(expected ?? source), Translate(Part(source), OoxmlConformance.Ecma376First), section);
        Assert.AreEqual(Part(source), Translate(Part(source), OoxmlConformance.Transitional), section);
    }

    private static string Part(string content)
    {
        return "<?xml version='1.0' encoding='UTF-8' standalone='yes'?>\r\n<x:part xmlns:x='urn:test' xmlns:p='http://schemas.openxmlformats.org/presentationml/2006/main' xmlns:a='http://schemas.openxmlformats.org/drawingml/2006/main'"
            + " xmlns:c='http://schemas.openxmlformats.org/drawingml/2006/chart' xmlns:cdr='http://schemas.openxmlformats.org/drawingml/2006/chartDrawing' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006'>"
            + content + "</x:part>";
    }

    private static string Translate(string xml, OoxmlConformance target)
    {
        return StrictWriterTests.Translate(xml, target).Replace('"', '\'');
    }

    // A deck with a password to modify; iso is the element as Transitional output writes it.
    private static Presentation Deck(out XElement iso)
    {
        using var password = SecretValue.FromChars("password to modify");
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[0]);
        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 200 });
        iso = Verifier(Save(presentation, OoxmlConformance.Transitional));
        return presentation;
    }

    private static byte[] Save(Presentation presentation, OoxmlConformance conformance)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance } });
        return output.ToArray();
    }

    private static XElement Verifier(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry("ppt/presentation.xml")!.Open();
        return XDocument.Load(stream).Root!.Element(s_p + "modifyVerifier")!;
    }

    [GeneratedRegex("=\"-?[0-9]+(\\.[0-9]+)?%\"")]
    private static partial Regex PercentValue();
}
