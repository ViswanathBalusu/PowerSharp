// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.AgentInterface.Views;
using PowerSharp.DeckAsCode;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Inspection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Privacy;
using PowerSharp.Sanitization;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Privacy;

/// <summary>
/// The operation log in inspection, sanitizing and redaction (T40.30.07). The log of the deck has an address, a phone number and the name of an actor that no slide shows any more; the tests search
/// all bytes of all parts of what is saved for them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-263")]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-082")]
[Requirement("FR-ENH-084")]
public sealed class OperationLogPrivacyTests
{
    private const string Address = "former.owner@pii.example.com";
    private const string Phone = "+49 30 901820";
    private const string Actor = "quentin-q-quill";
    private const string LogPart = "powersharp/oplog/log.jsonl";

    private static readonly string[] s_secrets = [Address, "former.owner", Phone, "901820", Actor];

    private static readonly SaveOptions s_embed = new() { Pptx = new PptxSaveOptions { EmbedOperationLog = true } };

    // The file with the log, opened with the log in memory and without.
    public static IEnumerable<object[]> Cases => [[true, true], [true, false], [false, true]];

    [TestMethod]
    public void TheFixture_HasTheOldTextsInTheLogOnly()
    {
        byte[] file = Recorded();

        CollectionAssert.AreEquivalent(new[] { LogPart }, Hits(file).Select(static hit => hit.Part).Distinct().ToArray());
        CollectionAssert.IsSubsetOf(new[] { Address, Actor, "901820" }, Hits(file).Select(static hit => hit.Secret).ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Inspect_NamesTheLogWithItsSize_AndNothingOfIt(bool isEmbedded, bool isRecording)
    {
        byte[] file = Recorded();
        using Presentation deck = isEmbedded ? Load(file, isRecording) : Record();

        // The times in the log can have a digit more or less, so the size is that of the log of this deck.
        long size = ObjectDecks.Part(isEmbedded ? file : Save(deck, DocumentFormat.Pptx, s_embed), LogPart).Length;

        InspectionReport report = deck.Inspect();

        InspectionFinding[] findings = [.. report.Findings.Where(static finding => finding.Category == InspectionCategory.OperationLog)];
        Assert.HasCount((isEmbedded ? 1 : 0) + (isRecording ? 1 : 0), findings);
        Assert.IsTrue(findings.All(static finding => finding.SanitizeCategory == SanitizeCategory.OperationLog));
        if (isEmbedded)
        {
            InspectionFinding part = findings.Single(static finding => finding.PartNames.Count > 0);
            Assert.AreEqual("/" + LogPart, part.PartNames.Single());
            Assert.AreEqual((1L, (long?)size), (part.Count, part.Bytes));
        }

        if (isRecording)
        {
            InspectionFinding memory = findings.Single(static finding => finding.PartNames.Count == 0);
            Assert.AreEqual((3L, (long?)size), (memory.Count, memory.Bytes));
        }

        AssertNoSecret(InspectionReportContract.ToJson(report));
        AssertNoSecret(InspectDocumentTool.Run(deck, ["operationLog"]).Report!);
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Sanitize_RemovesTheLog_FromEveryKindOfSave(bool isEmbedded, bool isRecording)
    {
        using Presentation deck = Open(isEmbedded, isRecording);

        SanitizeResult result = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.OperationLog] });

        Assert.IsTrue(result.Removals.All(static removal => removal.Category == SanitizeCategory.OperationLog));
        Assert.HasCount((isEmbedded ? 1 : 0) + (isRecording ? 1 : 0), result.Removals);
        Assert.IsEmpty(result.NotRemoved);
        AssertClean(deck);
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void Redact_RemovesTheLog_FromEveryKindOfSave(bool isEmbedded, bool isRecording)
    {
        using Presentation deck = Open(isEmbedded, isRecording);

        // The search tells of the matches in the log, once each, although the file and the memory have them.
        PiiReport found = Redactor.Find(deck);
        Assert.IsTrue(found.HasOperationLog);
        PiiFindingSummary address = found.Findings.Single(static finding => finding.Category == PiiCategories.EmailAddress);
        Assert.AreEqual((PiiPlace.OperationLog, 1), (address.Place, address.Count));
        PiiFindingSummary phone = found.Findings.Single(static finding => finding.Category == PiiCategories.PhoneNumber);
        Assert.AreEqual(PiiPlace.OperationLog, phone.Place);

        PiiReport report = Redactor.Redact(deck);

        Assert.IsTrue(report.HasOperationLog);
        Assert.IsTrue(report.IsVerified);
        Assert.IsTrue(report.IsClean, string.Join("; ", report.NotCovered));
        Assert.AreEqual(2, report.Count);
        AssertNoSecret(report + string.Join(";", report.Findings) + string.Join(";", report.NotCovered));
        AssertClean(deck);
        Assert.IsFalse(Redactor.Find(deck).HasOperationLog);
    }

    // The names of the actors are no pattern that a detector knows.
    [TestMethod]
    public void Redact_RemovesTheNamesOfActors_AlsoWhenNothingMatches()
    {
        using Presentation deck = Open(isEmbedded: true, isRecording: true);

        PiiReport report = Redactor.Redact(deck, new RedactionOptions { Kinds = [PiiKind.Iban] });

        Assert.AreEqual((0, true, true), (report.Count, report.HasOperationLog, report.IsClean));
        AssertClean(deck);
    }

    [TestMethod]
    [DataRow("""["operationLog"]""")]
    [DataRow("""["piiRedaction"]""")]
    public void TheOperation_IsNotInTheNewLog_WithWhatCameBeforeIt(string categories)
    {
        using Presentation deck = Open(isEmbedded: true, isRecording: true);
        string target = ElementRef.Of(deck.Slides[0].Shapes.Shapes[^1]).ToString();
        long next = deck.OperationLog[^1].Sequence + 2;

        // The batch itself has an old text, a pattern that is a name, and an actor.
        ApplyResult result = deck.Apply(
            [
                new SetTextOperation { Target = target, Text = Address },
                new SetTextOperation { Target = target, Text = "Nobody" },
                new SanitizeDocumentOperation { Categories = System.Text.Json.JsonSerializer.Deserialize<string[]>(categories)!, PiiPatterns = [Actor] },
            ],
            ApplyOptions.Default with { Actor = Actor });

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        AssertClean(deck);

        // The recording goes on, and the number that is missing shows that something was removed.
        ApplyResult later = deck.Apply([new SetTextOperation { Target = target, Text = "Later" }], ApplyOptions.Default with { Actor = "ben" });
        OperationLogEntry entry = deck.OperationLog.Single();
        Assert.AreEqual((next, "ben", later.VersionAfter), (entry.Sequence, entry.Actor, entry.VersionAfter));
        byte[] file = Save(deck, DocumentFormat.Pptx, s_embed);
        Assert.AreEqual(OperationLogJsonl.ToText(deck.OperationLog), ObjectDecks.Text(file, LogPart));
        AssertNoHit(file, "after a new entry");
    }

    [TestMethod]
    public void ADryRunOrAFailedBatch_LeavesTheLog()
    {
        using Presentation deck = Open(isEmbedded: true, isRecording: true);
        byte[] before = Save(deck, DocumentFormat.Pptx, s_embed);
        var sanitize = new SanitizeDocumentOperation { Categories = ["operationLog", "piiRedaction"] };

        ApplyResult dry = deck.Apply([sanitize], new ApplyOptions(DryRun: true));
        ApplyResult failed = deck.Apply([sanitize, new SetTextOperation { Target = "slide:999/shape:1", Text = "x" }]);

        Assert.AreEqual((ApplyStatus.Applied, ApplyStatus.Rejected), (dry.Status, failed.Status));
        Assert.HasCount(3, deck.OperationLog);
        CollectionAssert.AreEqual(before, Save(deck, DocumentFormat.Pptx, s_embed));

        // A later operation of a batch that is not atomic takes only itself back.
        ApplyResult partial = deck.Apply([new SetTextOperation { Target = "slide:999/shape:1", Text = "x" }, sanitize], new ApplyOptions(Atomic: false));
        Assert.AreEqual(ApplyStatus.Partial, partial.Status);
        AssertClean(deck);
    }

    [TestMethod]
    [Requirement("SR-ENH-004")]
    public void ADamagedLog_IsRemovedToo()
    {
        byte[] file = PiiDeck.EditEntry(Recorded(), LogPart, static text => "{ broken " + text);
        using Presentation deck = Load(file, isRecording: true);
        Assert.IsEmpty(deck.OperationLog);

        Assert.IsGreaterThan(0, Redactor.Find(deck).Findings.Count(static finding => finding.Place == PiiPlace.OperationLog));
        _ = Redactor.Redact(deck);

        AssertClean(deck);
    }

    // The log tells of the slides that are left out.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASaveOfSomeSlides_HasNoLog_AlsoWithoutSanitizing(bool isRecording)
    {
        using Presentation deck = Open(isEmbedded: true, isRecording);

        byte[] file = Save(deck, DocumentFormat.Pptx, s_embed with { Slides = [deck.Slides[1]] });

        AssertNoHit(file, "a part of the slides");
        Assert.DoesNotContain("oplog", ObjectDecks.Text(file, "_rels/.rels") + ObjectDecks.Text(file, "[Content_Types].xml"));

        // The deck still has it.
        Assert.Contains(LogPart, ObjectDecks.PartNames(Save(deck, DocumentFormat.Pptx, s_embed)));
    }

    // Without the option the log stays in memory, and formats without packages parts for it never hold it.
    [TestMethod]
    public void TheLogInMemory_IsInNoFile_UntilASaveAsksForIt()
    {
        using Presentation deck = Open(isEmbedded: false, isRecording: true);

        foreach (DocumentFormat format in new[] { DocumentFormat.Pptx, DocumentFormat.Potx, DocumentFormat.Odp, DocumentFormat.Ppt })
        {
            AssertNoHit(Save(deck, format, new SaveOptions()), format.ToString());
        }

        AssertNoSecret(DeckAsCodeExporter.ToSingleFile(deck).Json);
        AssertNoSecret(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
    }

    // What the scan and the view for an agent say: the name of the part, never the content.
    [TestMethod]
    public void TheScanAndTheDeckView_ShowNothingOfTheLog()
    {
        using Presentation deck = Open(isEmbedded: true, isRecording: true);

        string view = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        string scan = ScanSecurityTool.Run(deck).Report!;

        Assert.Contains(LogPart, view);
        AssertNoSecret(view);
        AssertNoSecret(scan);
    }

    // An embedded presentation has a log of its own, which nobody can judge from outside.
    [TestMethod]
    public void TheLogOfAnEmbeddedPresentation_IsNamedAsNotCovered()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddOleObject(new PowerSharp.Objects.OleEmbeddingRequest(Recorded(), "inner.pptx"), Box());

        PiiReport report = Redactor.Redact(deck);

        Assert.IsFalse(report.IsClean);
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.OperationLog, Reason: PiiNotCoveredReason.NotExamined }));
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.OperationLog, Reason: PiiNotCoveredReason.StillInSavedFile }));
    }

    private static void AssertClean(Presentation deck)
    {
        AssertNoSecret(OperationLogJsonl.ToText(deck.OperationLog));
        Assert.IsFalse(deck.Inspect().Findings.Any(static finding => finding.Category == InspectionCategory.OperationLog));

        foreach (DocumentFormat format in new[] { DocumentFormat.Pptx, DocumentFormat.Potx, DocumentFormat.Ppsx })
        {
            byte[] file = Save(deck, format, s_embed);
            AssertNoHit(file, format.ToString());
            Assert.DoesNotContain("oplog", ObjectDecks.Text(file, "_rels/.rels") + ObjectDecks.Text(file, "[Content_Types].xml"));
            AssertNoHit(Save(deck, format, new SaveOptions()), format.ToString());
        }

        AssertNoHit(Save(deck, DocumentFormat.Pptx, s_embed with { Pptx = s_embed.Pptx with { ForceRewrite = true } }), "a complete rewrite");
        AssertNoHit(Save(deck, DocumentFormat.Pptx, s_embed with { Slides = [deck.Slides[0]] }), "a part of the slides");
        AssertNoHit(Save(deck, DocumentFormat.Odp, new SaveOptions()), "ODP");
        AssertNoHit(Save(deck, DocumentFormat.Ppt, new SaveOptions()), "PPT");
        AssertNoSecret(DeckAsCodeExporter.ToSingleFile(deck).Json);
        AssertNoSecret(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());

        // An encrypted file shows nothing, so it is opened again.
        using Presentation copy = Load(Save(deck, DocumentFormat.Pptx, s_embed), isRecording: true);
        using var password = SecretValue.FromChars("open sesame");
        copy.Security.SetPassword(password);
        using var opened = Presentation.Load(new MemoryStream(Save(copy, DocumentFormat.Pptx, s_embed)), new LoadOptions { Password = password, EnableOperationLog = true });
        Assert.IsEmpty(opened.OperationLog);
        opened.Security.RemovePassword();
        AssertNoHit(Save(opened, DocumentFormat.Pptx, s_embed), "an encrypted file");
    }

    // A deck of two slides whose log has an address, a phone number and an actor that the slides do not show any more.
    private static Presentation Record()
    {
        using var start = Presentation.Create();
        _ = start.Slides.Add(start.Layouts[^1]).Shapes.Shapes.AddTextBox(Box(), "Start");
        _ = start.Slides.Add(start.Layouts[^1]).Shapes.Shapes.AddTextBox(Box(), "Second");
        Presentation deck = Load(ObjectDecks.Save(start), isRecording: true);
        string target = ElementRef.Of(deck.Slides[0].Shapes.Shapes[^1]).ToString();
        foreach (string text in new[] { "Write to " + Address, "Call " + Phone, "Nothing" })
        {
            ApplyResult result = deck.Apply([new SetTextOperation { Target = target, Text = text }], ApplyOptions.Default with { Actor = Actor });
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        return deck;
    }

    private static byte[] Recorded()
    {
        using Presentation deck = Record();
        return Save(deck, DocumentFormat.Pptx, s_embed);
    }

    private static Presentation Open(bool isEmbedded, bool isRecording)
    {
        return isEmbedded ? Load(Recorded(), isRecording) : Record();
    }

    private static Presentation Load(byte[] file, bool isRecording)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { EnableOperationLog = isRecording });
    }

    private static byte[] Save(Presentation deck, DocumentFormat format, SaveOptions options)
    {
        using var output = new MemoryStream();
        deck.Save(output, format, options);
        return output.ToArray();
    }

    private static Rect2D Box()
    {
        return new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(300), Length.FromPoints(60));
    }

    private static void AssertNoSecret(string text)
    {
        foreach (string secret in s_secrets)
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void AssertNoHit(byte[] file, string what)
    {
        Assert.AreEqual(string.Empty, string.Join("; ", Hits(file).Select(static hit => hit.Part + " has " + hit.Secret)), what);
    }

    // Every byte of every part and of the file around them, as UTF-8 and as UTF-16. It shares no code with the library.
    private static List<(string Part, string Secret)> Hits(byte[] file)
    {
        var hits = new List<(string Part, string Secret)>();
        Search("(file)", file);
        if (file.AsSpan().StartsWith("PK"u8))
        {
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                using Stream stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                Search(entry.FullName, copy.ToArray());
            }
        }

        return hits;

        void Search(string part, byte[] content)
        {
            foreach (string secret in s_secrets)
            {
                foreach (Encoding encoding in new[] { Encoding.UTF8, Encoding.Unicode })
                {
                    if (content.AsSpan().IndexOf(encoding.GetBytes(secret)) >= 0)
                    {
                        hits.Add((part, secret));
                    }
                }
            }
        }
    }
}
