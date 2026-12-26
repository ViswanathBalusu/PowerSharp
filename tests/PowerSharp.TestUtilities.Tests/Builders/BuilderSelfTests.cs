// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Tests.Builders;

/// <summary>
/// The output of every builder is read with a reader that shares no code with the builder (TR-TST-010, T36.21.05): packages with
/// <see cref="ZipArchive"/>, XML with <see cref="XmlReader"/> and compound files with <see cref="MinimalCfbReader"/>. A builder that is added
/// without a self-test fails <see cref="Builders_EveryOne_HasASelfTest"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-324")]
[Requirement("TR-TST-010")]
public sealed class BuilderSelfTests
{
    private const string Xml = "<root xmlns=\"urn:test\"><item a=\"1\"/></root>";

    /// <summary>Reads a whole document and gives the number of its elements; a document that is not well formed throws.</summary>
    private static int CountElements(byte[] data)
    {
        using MemoryStream stream = new(data, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        int count = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                count++;
            }
        }

        return count;
    }

    private static Dictionary<string, byte[]> Unzip(byte[] package)
    {
        using ZipArchive archive = new(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        Dictionary<string, byte[]> items = new(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using MemoryStream copy = new();
            stream.CopyTo(copy);
            items.Add(entry.FullName, copy.ToArray());
        }

        return items;
    }

    private static void AssertXmlItemsAreWellFormed(Dictionary<string, byte[]> items)
    {
        KeyValuePair<string, byte[]>[] xml = [.. items.Where(static item => item.Key.EndsWith(".xml", StringComparison.Ordinal) || item.Key.EndsWith(".rels", StringComparison.Ordinal))];
        Assert.IsNotEmpty(xml);
        foreach ((string name, byte[] data) in xml)
        {
            Assert.IsGreaterThan(0, CountElements(data), name);
        }
    }

    private static readonly string[] s_opcItems = ["[Content_Types].xml", "_rels/.rels", "main.xml"];
    private static readonly string[] s_odfItems = ["mimetype", "content.xml", "META-INF/manifest.xml"];

    [TestMethod]
    public void ZipBuilder_Output_IsReadByZipArchive()
    {
        byte[] content = [1, 2, 3, 4, 5];

        Dictionary<string, byte[]> items = Unzip(new ZipBuilder().Add("a/b.bin", content).Add("c.bin", []).Build());

        CollectionAssert.AreEqual(content, items["a/b.bin"]);
        Assert.IsEmpty(items["c.bin"]);
    }

    [TestMethod]
    public void OpcBuilder_Output_IsReadByZipArchiveAndXmlReader()
    {
        OpcBuilder builder = new();
        builder.AddPackageRelationship("urn:test:main", "main.xml");
        builder.AddPart("/main.xml", "application/xml", Xml);

        Dictionary<string, byte[]> items = Unzip(builder.Build());

        CollectionAssert.IsSubsetOf(s_opcItems, items.Keys.ToArray());
        AssertXmlItemsAreWellFormed(items);
    }

    [TestMethod]
    public void FlatOpcBuilder_Output_IsReadByXmlReader()
    {
        FlatOpcBuilder builder = new();
        builder.AddPackageRelationship("urn:test:main", "main.xml");
        builder.AddPart("/main.xml", "application/xml", Xml);

        // The package, its two parts, their wrappers and their content.
        Assert.IsGreaterThan(6, CountElements(builder.Build()));
    }

    [TestMethod]
    public void OdfBuilder_Output_IsReadByZipArchiveAndXmlReader()
    {
        OdfBuilder builder = new();
        builder.AddFile("content.xml", "text/xml", Xml);

        Dictionary<string, byte[]> items = Unzip(builder.Build());

        CollectionAssert.IsSubsetOf(s_odfItems, items.Keys.ToArray());
        AssertXmlItemsAreWellFormed(items);
    }

    [TestMethod]
    [DataRow(CfbVersion.V3)]
    [DataRow(CfbVersion.V4)]
    public void CfbBuilder_Output_IsReadByTheIndependentReader(CfbVersion version)
    {
        byte[] content = [.. Enumerable.Range(0, 5000).Select(static i => (byte)i)];
        CfbBuilder builder = new(version);
        builder.Root.AddStorage("Docs").AddStream("Large", content);

        var reader = MinimalCfbReader.Parse(builder.Build());
        reader.ValidateTrees();

        CfbDirectoryRecord? record = reader.Find("Docs/Large");
        Assert.IsNotNull(record);
        CollectionAssert.AreEqual(content, reader.ReadStream(record.Id));
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void MinimalPptx_Output_IsReadByZipArchiveAndXmlReader(MinimalPptxVariant variant)
    {
        Dictionary<string, byte[]> items = Unzip(MinimalPptx.Build(variant));

        CollectionAssert.IsSubsetOf(MinimalPptx.PartNames.Select(static name => name.TrimStart('/')).ToArray(), items.Keys.ToArray());
        AssertXmlItemsAreWellFormed(items);
    }

    [TestMethod]
    public void TimingSamples_Output_IsReadByXmlReader()
    {
        foreach (string timing in new[] { TimingSamples.Everything, TimingSamples.Unknown })
        {
            // The samples are fragments of a slide: the wrapper declares the prefixes that the slide declares.
            string document = "<s xmlns:p=\"urn:test:p\" xmlns:a=\"urn:test:a\" xmlns:r=\"urn:test:r\">" + timing + "</s>";

            Assert.IsGreaterThan(2, CountElements(System.Text.Encoding.UTF8.GetBytes(document)));
        }
    }

    [TestMethod]
    public void Builders_EveryOne_HasASelfTest()
    {
        string[] builders =
        [
            .. typeof(ZipBuilder).Assembly.GetTypes()
                .Where(static type => type.IsPublic && !type.IsAbstract && type.Namespace?.StartsWith(typeof(ZipBuilder).Namespace!, StringComparison.Ordinal) == true)
                .Where(static type => type.GetMethods().Any(static method => method.Name == "Build" && method.ReturnType == typeof(byte[])))
                .Select(static type => type.Name),
        ];
        string[] tests = [.. typeof(BuilderSelfTests).GetMethods().Select(static method => method.Name)];

        Assert.IsGreaterThanOrEqualTo(5, builders.Length, string.Join(", ", builders));
        foreach (string builder in builders)
        {
            Assert.IsTrue(tests.Any(test => test.StartsWith(builder + "_", StringComparison.Ordinal)), builder);
        }
    }
}
