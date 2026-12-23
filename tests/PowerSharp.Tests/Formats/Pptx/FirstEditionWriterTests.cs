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
