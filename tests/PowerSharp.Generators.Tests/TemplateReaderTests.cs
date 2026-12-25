// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Generators.Reading;
using PowerSharp.Testing;

namespace PowerSharp.Generators.Tests;

/// <summary>What the generator reads of a template, and that no file makes it throw (T40.29.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-240")]
public sealed class TemplateReaderTests
{
    private const string Layout = "ppt/slideLayouts/slideLayout1.xml";

    [TestMethod]
    public void ATemplateThatPowerSharpWrites_IsReadAsTheLibraryReadsIt()
    {
        using var deck = Presentation.Create();

        TemplateInfo info = TemplateReader.Read(TemplateFiles.Save(deck));

        Assert.AreEqual(TemplateError.None, info.Error);
        string[] expected = [.. deck.Layouts.Select(static layout => layout.Name + "/" + layout.LayoutTypeToken + ": " + string.Join(", ", layout.Shapes.Descendants()
            .Where(static shape => shape.Placeholder is { TypeToken: not ("dt" or "ftr" or "sldNum") })
            .Select(static shape => shape.Name + "/" + shape.Placeholder!.Value.TypeToken + "/" + shape.Placeholder.Value.EffectiveIndex)))];
        string[] actual = [.. info.Layouts.Items.Select(static layout => layout.Name + "/" + layout.Type + ": " + string.Join(", ", layout.Placeholders.Items.Select(static item => item.Name + "/" + item.Type + "/" + item.Index)))];
        Assert.IsGreaterThan(5, expected.Length);
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void SeveralMasters_GiveTheirLayoutsInOrder()
    {
        byte[] file = TemplateFiles.Zip(TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank"), TemplateFiles.Layout("B", "blank")], [TemplateFiles.Layout("C", "obj")]]));

        TemplateInfo info = TemplateReader.Read(file);

        CollectionAssert.AreEqual((string[])["A", "B", "C"], info.Layouts.Items.Select(static layout => layout.Name).ToArray());
        Assert.AreEqual("obj", info.Layouts.Items[2].Type);
    }

    [TestMethod]
    public void DateFooterAndNumber_AreLeftOut()
    {
        byte[] file = TemplateFiles.Package(TemplateFiles.Layout("A", "obj", new("Date", "dt", 10), new("Body", "body", 1), new("Footer", "ftr", 11), new("Number", "sldNum", 12)));

        Assert.AreEqual("Body", Assert.ContainsSingle(TemplateReader.Read(file).Layouts.Items[0].Placeholders.Items).Name);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("no package")]
    [DataRow("PK\u0003\u0004 and nothing else")]
    public void AFileThatIsNoPackage_IsUnreadable(string content)
    {
        Assert.AreEqual(TemplateError.Unreadable, TemplateReader.Read(System.Text.Encoding.Latin1.GetBytes(content)).Error);
    }

    [TestMethod]
    [DataRow("ppt/slideLayouts/slideLayout1.xml", null)]
    [DataRow("ppt/presentation.xml", null)]
    [DataRow("_rels/.rels", null)]
    [DataRow("ppt/slideLayouts/slideLayout1.xml", "<p:sldLayout")]
    [DataRow("ppt/slideLayouts/slideLayout1.xml", "<other/>")]
    [DataRow("ppt/slideLayouts/slideLayout1.xml", "<!DOCTYPE p [<!ENTITY a 'b'>]><p>&a;</p>")]
    [DataRow("ppt/presentation.xml", "<!DOCTYPE p SYSTEM 'file:///etc/hosts'><p/>")]
    [DataRow("_rels/.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'/>")]
    public void ADamagedPart_OrOneWithADtd_IsUnreadable(string part, string? content)
    {
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank")]]);
        _ = parts.Remove(part);
        if (content is not null)
        {
            parts[part] = content;
        }

        TemplateInfo info = TemplateReader.Read(TemplateFiles.Zip(parts));

        Assert.AreEqual(TemplateError.Unreadable, info.Error);
        Assert.IsEmpty(info.Layouts.Items);
    }

    [TestMethod]
    [DataRow(0, TemplateError.None)]
    [DataRow(1, TemplateError.Unreadable)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-NFR-172")]
    public void TheNumberOfEntries_IsBounded(int more, object expected)
    {
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank")]]);
        while (parts.Count < TemplateLimits.Default.Entries + more)
        {
            parts["x/" + parts.Count] = "";
        }

        Assert.AreEqual(expected, TemplateReader.Read(TemplateFiles.Zip(parts)).Error);
    }

    [TestMethod]
    [DataRow(0, TemplateError.None)]
    [DataRow(1, TemplateError.Unreadable)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-NFR-172")]
    public void TheBytesOfAPart_AreBounded(int more, object expected)
    {
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank")]]);
        int length = (int)TemplateLimits.Default.PartBytes + more - parts[Layout].Length;

        // Digits do not shrink much, so the ratio is not what refuses them.
        parts[Layout] += "<!--" + Digits(length - 7) + "-->";

        Assert.AreEqual(expected, TemplateReader.Read(TemplateFiles.Zip(parts)).Error);
    }

    [TestMethod]
    [DataRow(0, TemplateError.None)]
    [DataRow(-1, TemplateError.Unreadable)]
    [Requirement("NFR-NFR-172")]
    public void TheBytesInAll_AreBounded(int more, object expected)
    {
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank"), TemplateFiles.Layout("B", "blank")]]);
        long total = parts.Values.Sum(static text => (long)text.Length);

        Assert.AreEqual(expected, TemplateReader.Read(TemplateFiles.Zip(parts), TemplateLimits.Default with { TotalBytes = total + more }).Error);
    }

    // Spaces shrink to nothing in the file.
    [TestMethod]
    [Requirement("NFR-NFR-172")]
    public void TheCompressionRatio_IsBounded()
    {
        byte[] file = WithSpaces(TemplateLimits.RatioGraceBytes + 1, out double ratio);

        Assert.AreEqual(TemplateError.None, TemplateReader.Read(file, TemplateLimits.Default with { CompressionRatio = ratio }).Error);
        Assert.AreEqual(TemplateError.Unreadable, TemplateReader.Read(file, TemplateLimits.Default with { CompressionRatio = ratio - 0.01 }).Error);
        Assert.AreEqual(1_000, TemplateLimits.Default.CompressionRatio);
    }

    [TestMethod]
    [Requirement("NFR-NFR-172")]
    public void TheCompressionRatio_CountsAfterTheFirstMebibyte()
    {
        TemplateLimits strict = TemplateLimits.Default with { CompressionRatio = 2 };

        Assert.AreEqual(TemplateError.None, TemplateReader.Read(WithSpaces(TemplateLimits.RatioGraceBytes, out _), strict).Error);
        Assert.AreEqual(TemplateError.Unreadable, TemplateReader.Read(WithSpaces(TemplateLimits.RatioGraceBytes + 1, out _), strict).Error);
    }

    // The directory says that the part is one byte long.
    [TestMethod]
    [Requirement("NFR-NFR-172")]
    public void TheLengthsInTheDirectory_AreNotBelieved()
    {
        byte[] file = WithSpaces(TemplateLimits.RatioGraceBytes * 2, out _);
        int entry = file.AsSpan().LastIndexOf(System.Text.Encoding.ASCII.GetBytes(Layout)) - 46;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(entry + 24), 1);

        Assert.AreEqual(TemplateError.Unreadable, TemplateReader.Read(file, TemplateLimits.Default with { CompressionRatio = 100 }).Error);
    }

    [TestMethod]
    [Requirement("NFR-NFR-172")]
    public void TheNameOfAPart_IsNoPathOfAFile()
    {
        using var folder = new TestTempDirectory();
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank")]]);
        string outside = folder.GetPath("layout.xml");
        File.WriteAllText(outside, parts[Layout]);
        const string Relationships = "ppt/slideMasters/_rels/slideMaster1.xml.rels";
        string target = outside.Replace('\\', '/').TrimStart('/');
        foreach (string path in (string[])["/" + target, "../../../../../../../../../../" + target, "file:///" + target])
        {
            var changed = new Dictionary<string, string>(parts) { [Relationships] = parts[Relationships].Replace("../slideLayouts/slideLayout1.xml", path, StringComparison.Ordinal) };

            Assert.AreNotEqual(parts[Relationships], changed[Relationships]);
            Assert.AreEqual(TemplateError.Unreadable, TemplateReader.Read(TemplateFiles.Zip(changed)).Error, path);
        }
    }

    private static byte[] WithSpaces(long length, out double ratio)
    {
        Dictionary<string, string> parts = TemplateFiles.Parts([[TemplateFiles.Layout("A", "blank")]]);
        parts[Layout] = parts[Layout].PadRight((int)length);
        byte[] file = TemplateFiles.Zip(parts);
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(file));
        ratio = length / (double)archive.GetEntry(Layout)!.CompressedLength;
        return file;
    }

    private static string Digits(int length)
    {
        return string.Create(length, new Random(1), static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = (char)('0' + source.Next(10));
            }
        });
    }
}
