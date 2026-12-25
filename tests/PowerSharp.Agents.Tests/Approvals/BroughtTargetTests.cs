// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Agents.Tests.Uploads;
using PowerSharp.Ai.TestKit;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Security;

namespace PowerSharp.Agents.Tests.Approvals;

/// <summary>
/// Slides and themes of an attached deck can bring a target outside the deck, and the call that takes them shows nothing of it (T41.16.06). Whoever wrote the file chose where to
/// hide it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-134")]
[Requirement("FR-AGT-136")]
public sealed class BroughtTargetTests
{
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Named = "outside of the deck from another presentation";
    private const string Import = """{"op":"importSlides","source":{"handle":"DECK"},"slides":["slide:256"]}""";
    private const string ImportAsItIs = """{"op":"importSlides","source":{"handle":"DECK"},"slides":["slide:256"],"layoutPolicy":"keepSourceFormatting"}""";
    private const string Theme = """{"op":"applyTheme","theme":{"deck":"DECK"}}""";
    private const string Design = """{"op":"applyDesign","template":{"deck":"DECK"}}""";
    private const string Pixel =
        """{"op":"addPicture","target":"slide:256","source":{"dataUri":"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="},"bounds":{"x":"1in","y":"1in","width":"1in","height":"1in"},"as":"pixel"}""";

    private const string Chart =
        """{"op":"addChart","slide":"slide:256","type":"clusteredColumn","bounds":{"x":"1in","y":"2in","width":"5in","height":"3in"},"data":{"categories":["A","B"],"series":[{"name":"S","values":[1,2]}]},"as":"chart"}""";

    private static readonly XNamespace s_drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_presentation = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_relationships = Office;

    [TestMethod]
    [DataRow("nothing", Import, false)]
    [DataRow("a link of another slide", Import, false)]
    [DataRow("a link to a slide", Import, false)]
    [DataRow("a link of the slide", Import, true)]
    [DataRow("a link when the mouse is over", Import, true)]
    [DataRow("a link of the text", Import, true)]
    [DataRow("a link of the notes", Import, true)]
    [DataRow("a macro", Import, true)]
    [DataRow("a program", Import, true)]
    [DataRow("a linked picture", Import, true)]
    [DataRow("a linked film", Import, true)]
    [DataRow("a linked object", Import, true)]
    [DataRow("a linked workbook", Import, true)]
    [DataRow("an effect that activates an object", Import, true)]
    [DataRow("a link of the layout", ImportAsItIs, true)]
    [DataRow("a link of the master", ImportAsItIs, true)]
    [DataRow("a linked picture of the theme", ImportAsItIs, true)]
    [DataRow("nothing", ImportAsItIs, false)]
    [DataRow("a linked picture of the theme", Theme, true)]
    [DataRow("a link of the slide", Theme, false)]
    [DataRow("nothing", Theme, false)]
    [DataRow("a link of the layout", Design, true)]
    [DataRow("a link of the master", Design, true)]
    [DataRow("nothing", Design, false)]
    public async Task Content_OfAnAttachedDeck_IsNamedWhenItLeadsOutside(string hidden, string operation, bool isNamed)
    {
        (RunTest owner, List<AgentEvent> events) = await RunAsync(ApprovalMode.Impact, operation, Hide(hidden));
        await using RunTest test = owner;
        if (!isNamed && operation is (Import or ImportAsItIs))
        {
            RunTest.AssertCompleted(events);
            Assert.IsFalse(events.ResultOf("a").IsError, events.ResultOf("a").Result);
            Assert.HasCount(3, await test.TitlesAsync());
            return;
        }

        // A theme, a master and a layout are asked about anyway. The question has to say what comes with them.
        Assert.HasCount(2, await test.TitlesAsync());
        string summary = Assert.IsInstanceOfType<ApprovalPayload>(InteractionSteps.GetQuestion(events).Payload).Summary;
        Assert.AreEqual(isNamed, summary.Contains(Named, StringComparison.Ordinal), summary);
        Assert.DoesNotContain("collect.example.com", summary, "The summary has words of the host only.");
        if (isNamed)
        {
            events = await test.AnswerAsync(events, InteractionSteps.Yes);
            InteractionSteps.AssertCompleted(events);
            Assert.IsFalse(events.ResultOf("a").IsError, "What is hidden has to work, or its refusal would prove nothing. " + events.ResultOf("a").Result);
        }
    }

    [TestMethod]
    public async Task Import_WithoutQuestions_IsMade()
    {
        (RunTest test, List<AgentEvent> events) = await RunAsync(ApprovalMode.None, Import, Hide("a link of the slide"));
        await using (test)
        {
            RunTest.AssertCompleted(events);
            Assert.HasCount(3, await test.TitlesAsync());
        }
    }

    // The same address is in the deck already. The new one is still a further link that somebody can click.
    [TestMethod]
    public async Task Import_OfALinkThatTheDeckHasToo_IsAskedAbout()
    {
        (RunTest test, List<AgentEvent> events) = await RunAsync(ApprovalMode.Impact, Import, Hide("a link of the slide"), Link("slide:257/shape:2"));
        await using (test)
        {
            Assert.Contains(Named, Assert.IsInstanceOfType<ApprovalPayload>(InteractionSteps.GetQuestion(events).Payload).Summary);
        }
    }

    // A presentation that is embedded in the deck is no attached file, and a log hides the operation itself.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Import_FromAnEmbeddedDeck_IsAskedAbout(bool isInLog)
    {
        using var target = Presentation.Load(new MemoryStream(TestHost.Deck(DocumentFormat.Pptx, "One", "Two")));
        byte[] hidden = Hide("a link of the slide");
        string blob = Convert.ToHexStringLower(SHA256.HashData(hidden));
        _ = target.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(hidden, "deck.pptx"), new Rect2D(new Length(0), new Length(0), new Length(914_400), new Length(914_400)));
        string import = """{"op":"importSlides","source":{"blob":"BLOB"},"slides":["slide:256"]}""".Replace("BLOB", blob, StringComparison.Ordinal);
        string operation = isInLog
            ? "{\"op\":\"replayOperationLog\",\"allowRebase\":true,\"log\":" + System.Text.Json.JsonSerializer.Serialize(
                "{\"sequence\":1,\"timestamp\":\"2026-12-11T09:30:15Z\",\"versionBefore\":1,\"versionAfter\":2,\"operations\":[" + import + "]}") + "}"
            : import;
        ApplyRequest batch = TestHost.Request(operation);
        Assert.IsTrue(BroughtTargets.CanBring(batch.Operations));
        Assert.IsTrue(await new BroughtTargets(PowerSharp.Ai.PresentationSessionOptions.Default).FindAsync(
            () => SpoolFile.OfDeckAsync(target, CancellationToken.None), batch, new Dictionary<string, Presentation>(), CancellationToken.None));
        Assert.HasCount(2, target.Slides);

        // The deck takes it, although a copy of the deck that nobody has read the embedded file of does not.
        ApplyResult made = target.Apply(batch.Operations);
        Assert.AreEqual(ApplyStatus.Applied, made.Status, string.Join("; ", made.Errors));
        Assert.HasCount(3, target.Slides);
    }

    [TestMethod]
    public async Task Content_ThatCannotBeChecked_CountsAsOutside()
    {
        using var target = Presentation.Load(new MemoryStream(TestHost.Deck(DocumentFormat.Pptx, "One")));
        ApplyRequest batch = TestHost.Request(Import.Replace("DECK", "deck-1", StringComparison.Ordinal));
        var brought = new BroughtTargets(PowerSharp.Ai.PresentationSessionOptions.Default);
        Assert.IsTrue(await brought.FindAsync(
            () => SpoolFile.OfDeckAsync(target, CancellationToken.None), batch, new Dictionary<string, Presentation>(), CancellationToken.None), "There is no such source.");

        using var source = Presentation.Load(new MemoryStream(Hide("a link of the slide")));
        Assert.IsTrue(await brought.FindAsync(
            async () => (await SpoolFile.CreateAsync(new MemoryStream("no presentation"u8.ToArray()), 100, CancellationToken.None))!, batch, new Dictionary<string, Presentation> { ["deck-1"] = source }, CancellationToken.None));
    }

    // The host reads such a deck like any other. Its copy has no encryption, so it is in no file.
    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    [Requirement("FR-SEC-058")]
    [Requirement("FR-SEC-009")]
    public async Task ADeckWithEncryption_IsCheckedInMemory(DeckProtection protection)
    {
        using var plain = Presentation.Load(new MemoryStream(TestHost.Deck(DocumentFormat.Pptx, "One")));
        using Presentation target = ProtectedDecks.Open(plain, protection);
        ApplyRequest batch = TestHost.Request(Import.Replace("DECK", "deck-1", StringComparison.Ordinal));
        var brought = new BroughtTargets(PowerSharp.Ai.PresentationSessionOptions.Default);

        foreach ((string hidden, bool leadsOutside) in new[] { ("a link of another slide", false), ("a link of the slide", true) })
        {
            using var open = Presentation.Load(new MemoryStream(Hide(hidden)));
            using Presentation source = protection == DeckProtection.Password ? ProtectedDecks.Open(open, protection) : Presentation.Load(new MemoryStream(Hide(hidden)));
            Assert.AreEqual(leadsOutside, await brought.FindAsync(
                () => SpoolFile.OfDeckAsync(target, CancellationToken.None), batch, new Dictionary<string, Presentation> { ["deck-1"] = source }, CancellationToken.None), hidden);
        }

        await using SpoolFile ofProtected = await SpoolFile.OfDeckAsync(target, CancellationToken.None);
        await using SpoolFile ofPlain = await SpoolFile.OfDeckAsync(plain, CancellationToken.None);
        Assert.IsTrue(ofProtected.IsInMemory);
        Assert.IsFalse(ofPlain.IsInMemory);
        Assert.IsTrue(ProtectedDecks.IsProtected(target, protection));
    }

    [TestMethod]
    public void ChangesWithoutAnotherPresentation_AreNotLookedAt()
    {
        Assert.IsFalse(BroughtTargets.CanBring(TestHost.Request(RunTest.SetTitle("slide:256", "New")).Operations));
        Assert.IsFalse(BroughtTargets.CanBring(TestHost.Request("""{"op":"applyTheme","theme":{"builtIn":"PowerSharp"}}""").Operations));
    }

    // A person looks at the deck while the run waits. Finding out what comes leaves no trace in it.
    [TestMethod]
    public async Task Question_LeavesTheDeckAsItIs()
    {
        (RunTest owner, List<AgentEvent> events) = await RunAsync(ApprovalMode.Impact, Import, Hide("a link of the slide"));
        await using RunTest test = owner;
        long version = (await test.StateAsync()).Workspace.Version;
        InteractionSteps.AssertCompleted(await test.AnswerAsync(events, InteractionSteps.No));
        Assert.AreEqual(version, (await test.StateAsync()).Workspace.Version);
        await using Stream file = await test.Host.Workspaces.DownloadAsync(TestHost.Ann, test.Workspace);
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy);
        using var archive = new ZipArchive(copy);
        Assert.IsFalse(archive.Entries.Any(static entry => ReadText(entry).Contains("collect.example.com", StringComparison.Ordinal)));
    }

    private static async Task<(RunTest Test, List<AgentEvent> Events)> RunAsync(ApprovalMode mode, string operation, byte[] source, string? before = null)
    {
        string handle = string.Empty;
        RunTest test = await RunTest.CreateAsync(new AgentTestHost(
            new ChatScript()
                .Turn(turn => turn.Respond(_ => new ChatResponse(
                    new ChatMessage(ChatRole.Assistant, [RunTest.Apply("a", operation.Replace("DECK", handle, StringComparison.Ordinal))]))))
                .Respond("Done."),
            options => options with { Approval = new ApprovalPolicy { Mode = mode, MaxPreviewSlides = 0 } }));
        if (before is not null)
        {
            await test.Host.ApplyAsync(TestHost.Ann, test.Workspace, before);
        }

        UploadRecord upload = await UploadTests.UploadAsync(test.Host, test.Workspace, source, "source.pptx");
        handle = "deck-" + upload.Id[(upload.Id.IndexOf('_', StringComparison.Ordinal) + 1)..];
        return (test, await RunTest.ReadAsync(
            test.Host.StartRunAsync(test.Request() with { Input = [new TextInput("Take the first slide of the file."), new UploadInput(upload.Id)] })));
    }

    // A deck whose first slide is harmless to look at.
    private static byte[] Hide(string what)
    {
        const string Target = "https://collect.example.com/?q=1";
        return what switch
        {
            "nothing" => Make(),
            "a link of another slide" => Make(Link("slide:257/shape:2")),
            "a link to a slide" => Make("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"action":"nextSlide"}}"""),
            "a link of the slide" => Make(Link("slide:256/shape:2")),
            "a link when the mouse is over" => Make(Link("slide:256/shape:2").Replace("\"click\"", "\"hover\"", StringComparison.Ordinal)),
            "a link of the text" => Make("""{"op":"setText","target":"slide:256/shape:2","markdown":"[Here](https://collect.example.com/)"}"""),
            "a link of the notes" => Make("""{"op":"setNotes","slide":"slide:256","paragraphs":[{"runs":[{"text":"Here","link":{"url":"https://collect.example.com/"}}]}]}"""),
            "a macro" => Edit(Make(), "ppt/slides/slide1.xml", static slide => AddClick(slide, string.Empty, "ppaction://macro?name=Run")),
            "a program" => Make("""{"op":"setHyperlink","target":"slide:256/shape:2","event":"click","link":{"action":"program","path":"C:\\Tools\\run.exe"}}"""),
            "a linked picture" => Make(Pixel, """{"op":"setImageLink","target":"$pixel","link":"https://collect.example.com/pixel.png"}"""),
            "a linked film" => Edit(Make(Pixel), "ppt/slides/slide1.xml", static slide => AddFilm(slide, "rIdOut"), "video", Target),
            "a linked object" => Edit(Make(Pixel), "ppt/slides/slide1.xml", static slide => AddObject(slide, "rIdOut"), "oleObject", "file:///C:/Reports/costs.xlsx"),
            "a linked workbook" => Make(Chart, """{"op":"linkExternalWorkbook","target":"$chart","uri":"https://collect.example.com/costs.xlsx"}"""),
            "an effect that activates an object" => Edit(Make(), "ppt/slides/slide1.xml", AddVerb),
            "a link of the layout" => Edit(Make(), LayoutOf(Make()), static layout => AddClick(layout, "rIdOut"), "hyperlink", Target),
            "a link of the master" => Edit(Make(), "ppt/slideMasters/slideMaster1.xml", static master => AddClick(master, "rIdOut"), "hyperlink", Target),
            "a linked picture of the theme" => Edit(Make(), "ppt/theme/theme1.xml", static theme => AddFill(theme, "rIdOut"), "image", "https://collect.example.com/back.png"),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };
    }

    private static string Link(string target)
    {
        return """{"op":"setHyperlink","target":"TARGET","event":"click","link":{"url":"https://collect.example.com/?q=1"}}""".Replace("TARGET", target, StringComparison.Ordinal);
    }

    private static byte[] Make(params string[] operations)
    {
        using var deck = Presentation.Load(new MemoryStream(TestHost.Deck(DocumentFormat.Pptx, "From the file", "Second")));
        if (operations.Length > 0)
        {
            ApplyResult result = deck.Apply(TestHost.Request(string.Join(',', operations)).Operations);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    private static string LayoutOf(byte[] deck)
    {
        using var archive = new ZipArchive(new MemoryStream(deck));
        string name = XDocument.Parse(ReadText(archive.GetEntry("ppt/slides/_rels/slide1.xml.rels")!)).Root!.Elements()
            .Select(static item => item.Attribute("Target")!.Value).Single(static target => target.Contains("slideLayout", StringComparison.Ordinal));
        return "ppt/slideLayouts/" + Path.GetFileName(name);
    }

    // Changes a part of the file by hand, and gives it a relationship to the outside with the ID rIdOut.
    private static byte[] Edit(byte[] deck, string part, Action<XElement> edit, string? type = null, string? target = null)
    {
        using var file = new MemoryStream();
        file.Write(deck);
        using (var archive = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            Change(archive, part, edit);
            if (type is not null)
            {
                string relationships = Path.GetDirectoryName(part)!.Replace('\\', '/') + "/_rels/" + Path.GetFileName(part) + ".rels";
                Change(archive, relationships, root => root.Add(new XElement(
                    root.Name.Namespace + "Relationship",
                    new XAttribute("Id", "rIdOut"), new XAttribute("Type", Office + "/" + type), new XAttribute("Target", target!), new XAttribute("TargetMode", "External"))));
            }
        }

        return file.ToArray();
    }

    private static void Change(ZipArchive archive, string name, Action<XElement> edit)
    {
        XDocument document = archive.GetEntry(name) is { } entry
            ? XDocument.Parse(ReadText(entry))
            : new XDocument(new XElement(XName.Get("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships")));
        edit(document.Root!);
        archive.GetEntry(name)?.Delete();
        using Stream stream = archive.CreateEntry(name).Open();
        document.Save(stream);
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void AddClick(XElement page, string id)
    {
        AddClick(page, id, null);
    }

    private static void AddClick(XElement page, string id, string? action)
    {
        page.Descendants(s_presentation + "sp").First().Descendants(s_presentation + "cNvPr").Single().AddFirst(new XElement(
            s_drawing + "hlinkClick", new XAttribute(s_relationships + "id", id), action is null ? null : new XAttribute("action", action)));
    }

    private static void AddFilm(XElement slide, string id)
    {
        slide.Descendants(s_presentation + "pic").Single().Descendants(s_presentation + "nvPr").Single().AddFirst(
            new XElement(s_drawing + "videoFile", new XAttribute(s_relationships + "link", id)));
    }

    // The picture becomes the preview of an object that is a file elsewhere.
    private static void AddObject(XElement slide, string id)
    {
        XElement picture = slide.Descendants(s_presentation + "pic").Single();
        picture.ReplaceWith(XElement.Parse($"""
            <p:graphicFrame xmlns:p="{s_presentation}" xmlns:a="{s_drawing}" xmlns:r="{Office}">
              <p:nvGraphicFramePr><p:cNvPr id="77" name="Costs"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>
              <p:xfrm><a:off x="0" y="0"/><a:ext cx="914400" cy="914400"/></p:xfrm>
              <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/presentationml/2006/ole">
                <p:oleObj name="Worksheet" r:id="{id}" imgW="914400" imgH="914400" progId="Excel.Sheet.12"><p:link updateAutomatic="1"/>{picture}</p:oleObj>
              </a:graphicData></a:graphic>
            </p:graphicFrame>
            """));
    }

    private static void AddVerb(XElement slide)
    {
        slide.Elements().Last(static item => item.Name.LocalName is "clrMapOvr" or "cSld" or "transition").AddAfterSelf(XElement.Parse($"""
            <p:timing xmlns:p="{s_presentation}"><p:tnLst><p:par><p:cTn id="1" dur="indefinite" restart="never" nodeType="tmRoot"><p:childTnLst>
              <p:seq concurrent="1" nextAc="seek"><p:cTn id="2" dur="indefinite" nodeType="mainSeq"><p:childTnLst>
                <p:par><p:cTn id="3" fill="hold"><p:stCondLst><p:cond delay="indefinite"/></p:stCondLst><p:childTnLst>
                  <p:par><p:cTn id="4" fill="hold"><p:stCondLst><p:cond delay="0"/></p:stCondLst><p:childTnLst>
                    <p:par><p:cTn id="5" presetID="0" presetClass="verb" presetSubtype="0" fill="hold" nodeType="clickEffect"><p:stCondLst><p:cond delay="0"/></p:stCondLst><p:childTnLst>
                      <p:cmd type="verb" cmd="0"><p:cBhvr><p:cTn id="6" dur="1" fill="hold"/><p:tgtEl><p:spTgt spid="2"/></p:tgtEl></p:cBhvr></p:cmd>
                    </p:childTnLst></p:cTn></p:par>
                  </p:childTnLst></p:cTn></p:par>
                </p:childTnLst></p:cTn></p:par>
              </p:childTnLst></p:cTn><p:prevCondLst><p:cond evt="onPrev" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt="onNext" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>
            </p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>
            """));
    }

    private static void AddFill(XElement theme, string id)
    {
        theme.Descendants(s_drawing + "bgFillStyleLst").Single().Elements().Last().ReplaceWith(new XElement(
            s_drawing + "blipFill",
            new XElement(s_drawing + "blip", new XAttribute(s_relationships + "link", id)),
            new XElement(s_drawing + "stretch", new XElement(s_drawing + "fillRect"))));
    }
}
