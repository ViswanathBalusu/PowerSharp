// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of removePreservedContent (T21.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-302")]
public sealed class RemovePreservedContentTests
{
    private const string ExtensionUri = "{5C6D7E8F-1111-4222-8333-944455556666}";
    private const string Unknown = "urn:test:x";

    private static readonly string[] s_all = ["extension", "element", "attribute", "alternateContent", "part"];
    private static readonly string[] s_parts = ["/ppt/custom/blob1.bin", "/ppt/custom/blob2.bin"];

    [TestMethod]
    public void Deck_AllKinds_RemovesAndListsEverything()
    {
        using Presentation deck = Load();
        CollectionAssert.AreEquivalent(s_parts, deck.PreservedContent.Parts.Select(static part => part.PartName).ToArray());
        Assert.IsTrue(deck.PreservedContent.Items.Any(static item => item.Kind == PreservedKind.Extension));

        ApplyResult result = deck.Apply([Remove(s_all)]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Assert.IsTrue(deck.PreservedContent.IsEmpty);
        string listed = string.Join('\n', result.Operations[0].Diagnostics.Where(static d => d.Code == "PSA2104").Select(static d => d.Message));
        StringAssert.Contains(listed, ExtensionUri);
        StringAssert.Contains(listed, s_parts[0]);
        StringAssert.Contains(listed, s_parts[1]);
        Dictionary<string, string> saved = Save(deck);
        Assert.IsFalse(saved.Keys.Any(static name => name.StartsWith("ppt/custom/", StringComparison.Ordinal)));
        Assert.IsFalse(saved["ppt/slides/slide1.xml"].Contains(ExtensionUri, StringComparison.Ordinal), saved["ppt/slides/slide1.xml"]);
        Assert.IsFalse(saved["ppt/slides/slide1.xml"].Contains("flag=", StringComparison.Ordinal), saved["ppt/slides/slide1.xml"]);
        Assert.IsFalse(saved["ppt/slides/_rels/slide1.xml.rels"].Contains("blob1", StringComparison.Ordinal));
        using var again = Presentation.Load(new MemoryStream(Bytes(deck), writable: false));
        Assert.IsTrue(again.PreservedContent.IsEmpty);
    }

    [TestMethod]
    public void KindsAndOwners_NarrowTheRemoval()
    {
        using Presentation deck = Load();

        _ = deck.Apply([Remove(["extension"], owners: ["urn:test:other"])]);
        int before = deck.PreservedContent.Items.Count;
        _ = deck.Apply([Remove(["extension"], owners: [ExtensionUri.ToLowerInvariant()])]);

        Assert.AreEqual(before - 1, deck.PreservedContent.Items.Count);
        Assert.IsFalse(deck.PreservedContent.Items.Any(static item => item.Kind == PreservedKind.Extension));
        Assert.AreEqual(2, deck.PreservedContent.Parts.Count);
        Dictionary<string, string> saved = Save(deck);
        Assert.IsFalse(saved["ppt/slides/slide1.xml"].Contains(ExtensionUri, StringComparison.Ordinal));
        StringAssert.Contains(saved["ppt/slides/slide1.xml"], "flag=");
        Assert.IsTrue(saved.ContainsKey("ppt/custom/blob1.bin"));
    }

    [TestMethod]
    public void RefScope_TakesOnlyWhatIsUnderTheRefs()
    {
        using Presentation deck = Load();
        string shape = "slide:256/shape:2";

        ApplyResult result = deck.Apply([Remove(s_all, refs: [shape])]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Assert.AreEqual(2, deck.PreservedContent.Parts.Count, "A shape leads to no part.");
        Assert.IsTrue(deck.PreservedContent.Items.Any(static item => item.Kind == PreservedKind.Extension), "The extension of the slide is outside the shape.");

        _ = deck.Apply([Remove(["part"], refs: ["slide:256"])]);

        Assert.AreEqual(0, deck.PreservedContent.Parts.Count);
    }

    [TestMethod]
    public void DryRun_ReportsAndChangesNothing()
    {
        using Presentation deck = Load();
        int items = deck.PreservedContent.Items.Count;

        ApplyResult result = deck.Apply([Remove(s_all)], new ApplyOptions(DryRun: true));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Assert.IsTrue(result.Operations[0].Diagnostics.Count > 0);
        Assert.AreEqual(items, deck.PreservedContent.Items.Count);
        Assert.AreEqual(2, deck.PreservedContent.Parts.Count);
        AssertStillSaved(deck);
    }

    [TestMethod]
    public void Rollback_OfALaterFailure_RestoresContentAndParts()
    {
        using Presentation deck = Load();
        int items = deck.PreservedContent.Items.Count;

        ApplyResult result = deck.Apply([Remove(s_all), Remove(["bogus"])]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(items, deck.PreservedContent.Items.Count);
        Assert.AreEqual(2, deck.PreservedContent.Parts.Count);
        AssertStillSaved(deck);
    }

    [TestMethod]
    [Requirement("FR-PPTX-301")]
    public void UnknownKind_IsPsa2103()
    {
        using Presentation deck = Load();

        ApplyResult result = deck.Apply([Remove(["part", "comment"])]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA2103", result.Errors.Single().Code);
        Assert.AreEqual("/ops/0/kinds/1", result.Errors.Single().JsonPointer);
        Assert.AreEqual(2, deck.PreservedContent.Parts.Count);
    }

    private static void AssertStillSaved(Presentation deck)
    {
        Dictionary<string, string> saved = Save(deck);
        StringAssert.Contains(saved["ppt/slides/slide1.xml"], ExtensionUri);
        StringAssert.Contains(saved["ppt/slides/slide1.xml"], "flag=");
        Assert.IsTrue(saved.ContainsKey("ppt/custom/blob1.bin") && saved.ContainsKey("ppt/custom/blob2.bin"));
        StringAssert.Contains(saved["ppt/slides/_rels/slide1.xml.rels"], "blob1");
    }

    private static RemovePreservedContentOperation Remove(string[] kinds, string[]? refs = null, string[]? owners = null)
    {
        return new RemovePreservedContentOperation { Scope = new PreservedContentScopeJson { Refs = refs }, Kinds = kinds, Owners = owners };
    }

    // The minimal deck with an unknown attribute on a shape, an extension of the slide and a part that only an unknown relationship leads to, which leads to a second one.
    private static Presentation Load()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        // The template relates docProps/app.xml with a type that only Strict has, which would make it a preserved part here.
        OpcRelationship properties = builder.PackageRelationships.Single(static relationship => relationship.Type.EndsWith("/extendedProperties", StringComparison.Ordinal));
        properties.Type = properties.Type.Replace("/extendedProperties", "/extended-properties", StringComparison.Ordinal);
        OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        string xml = Encoding.UTF8.GetString(slide.Data)
            .Replace("<p:sld ", "<p:sld xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:x=\"" + Unknown + "\" mc:Ignorable=\"x\" ", StringComparison.Ordinal)
            .Replace("<p:cNvPr id=\"2\" name=\"Title 1\"/>", "<p:cNvPr id=\"2\" name=\"Title 1\" x:flag=\"1\"/>", StringComparison.Ordinal)
            .Replace("</p:sld>", "<p:extLst><p:ext uri=\"" + ExtensionUri + "\"><x:data value=\"7\"/></p:ext></p:extLst></p:sld>", StringComparison.Ordinal);
        var replaced = new OpcPart(MinimalPptx.SlidePartName, slide.ContentType, xml);
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            replaced.Relationships.Add(relationship);
        }

        _ = replaced.AddRelationship("urn:test:relationship", "../custom/blob1.bin", id: "rId81");
        builder.Parts[builder.Parts.IndexOf(slide)] = replaced;
        var first = new OpcPart(s_parts[0], "application/x-test", new byte[] { 1, 2, 3 });
        _ = first.AddRelationship("urn:test:relationship", "blob2.bin", id: "rId1");
        _ = builder.AddPart(first);
        _ = builder.AddPart(s_parts[1], "application/x-test", new byte[] { 4, 5 });
        return Presentation.Load(new MemoryStream(builder.Build(), writable: false));
    }

    private static byte[] Bytes(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Dictionary<string, string> Save(Presentation presentation)
    {
        using var zip = new ZipArchive(new MemoryStream(Bytes(presentation), writable: false), ZipArchiveMode.Read);
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            parts.Add(entry.FullName, reader.ReadToEnd());
        }

        return parts;
    }
}
