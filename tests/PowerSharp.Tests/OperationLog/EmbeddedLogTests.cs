// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.OperationLog;

/// <summary>The operation log in the package (T40.30.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-263")]
[Requirement("SR-ENH-002")]
[Requirement("SR-ENH-004")]
public sealed class EmbeddedLogTests
{
    private const string PartName = "powersharp/oplog/log.jsonl";
    private const string RelationshipType = "http://schemas.powersharp.dev/2026/relationships/oplog";

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    public void TheLog_IsAPartOfThePackage_AndComesBack(OoxmlConformance conformance)
    {
        using Presentation deck = Load(Start());
        Apply(deck, "ana");
        Apply(deck, null);

        byte[] file = Save(deck, embed: true, conformance);

        Assert.AreEqual(OperationLogJsonl.ToText(deck.OperationLog), ObjectDecks.Text(file, PartName));
        Assert.Contains("Extension=\"jsonl\" ContentType=\"application/x-ndjson\"", ObjectDecks.Text(file, "[Content_Types].xml"));
        Assert.Contains(RelationshipType, ObjectDecks.Text(file, "_rels/.rels"));
        CollectionAssert.AreEqual(file, Save(deck, embed: true, conformance));

        using Presentation again = Load(file);
        CollectionAssert.AreEqual(deck.OperationLog.ToArray(), again.OperationLog.ToArray());
        Apply(again, "ben");
        Assert.AreSequenceEqual([1L, 2L, 3L], [.. again.OperationLog.Select(static entry => entry.Sequence)]);

        // The part is written anew in its place.
        byte[] second = Save(again, embed: true, conformance);
        CollectionAssert.AreEqual(ObjectDecks.PartNames(file).Append("ppt/slides/slide5.xml").Append("ppt/slides/_rels/slide5.xml.rels").Order(StringComparer.Ordinal).ToArray(), ObjectDecks.PartNames(second));
        using Presentation third = Load(second);
        Assert.HasCount(3, third.OperationLog);
    }

    [TestMethod]
    public void WithoutTheOption_NothingIsWritten()
    {
        using Presentation deck = Load(Start());
        Apply(deck, null);
        Assert.DoesNotContain(PartName, ObjectDecks.PartNames(Save(deck, embed: false)));

        // Nor with it when there is no log.
        using Presentation empty = Load(Start());
        CollectionAssert.AreEqual(Save(empty, embed: false), Save(empty, embed: true));
        using var silent = Presentation.Load(new MemoryStream(Start()));
        Apply(silent, null);
        Assert.DoesNotContain(PartName, ObjectDecks.PartNames(Save(silent, embed: true)));
    }

    // A reader that does not ask for the log keeps the part, byte for byte, as it keeps every part it does not know.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALoadedLog_IsKeptByEverySave(bool rewrite)
    {
        using Presentation deck = Load(Start());
        Apply(deck, null);
        byte[] file = Save(deck, embed: true);

        using var plain = Presentation.Load(new MemoryStream(file));
        Assert.IsEmpty(plain.OperationLog);
        Apply(plain, null);
        using var output = new MemoryStream();
        plain.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = rewrite } });

        CollectionAssert.AreEqual(ObjectDecks.Part(file, PartName), ObjectDecks.Part(output.ToArray(), PartName));
        using Presentation again = Load(output.ToArray());
        Assert.HasCount(1, again.OperationLog);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("no JSON\n")]
    [DataRow("{\"sequence\":1}\n")]
    public void ADamagedLog_IsNoReasonToRefuseTheDeck(string content)
    {
        using Presentation deck = Load(Start());
        Apply(deck, null);
        byte[] damaged = Replace(Save(deck, embed: true), Encoding.UTF8.GetBytes(content));

        using Presentation again = Load(damaged);

        Assert.IsEmpty(again.OperationLog);
        Assert.HasCount(3, again.Slides);
        Assert.AreEqual(content, ObjectDecks.Text(Save(again, embed: true), PartName));
        Apply(again, null);
        Assert.AreEqual(1, again.OperationLog.Single().Sequence);
        Assert.AreEqual(OperationLogJsonl.ToText(again.OperationLog), ObjectDecks.Text(Save(again, embed: true), PartName));
    }

    private static byte[] Start()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        _ = deck.Slides.Add(deck.Layouts[0]);
        return Save(deck, embed: false);
    }

    private static void Apply(Presentation deck, string? actor)
    {
        ApplyResult result = deck.Apply([new AddSlideOperation { Layout = LayoutSelectorJson.FromType("obj") }], ApplyOptions.Default with { Actor = actor });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { EnableOperationLog = true });
    }

    private static byte[] Save(Presentation deck, bool embed, OoxmlConformance conformance = OoxmlConformance.AsLoaded)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { EmbedOperationLog = embed, Conformance = conformance } });
        return output.ToArray();
    }

    private static byte[] Replace(byte[] package, byte[] content)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(PartName)!.Delete();
            using Stream entry = zip.CreateEntry(PartName).Open();
            entry.Write(content);
        }

        return stream.ToArray();
    }
}
