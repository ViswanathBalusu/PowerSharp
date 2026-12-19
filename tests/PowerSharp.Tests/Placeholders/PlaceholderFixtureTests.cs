// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// The placeholder fixture set (T07.02.07, TR-DOM-002): the PowerPoint-authored decks of the corpus (<c>team-authored/placeholder-*</c>, tag <c>feature:placeholder-binding</c>), loaded part
/// by part with the readers of chapter 21, and the parent of every placeholder compared with the golden bindings of
/// <c>tests/PowerSharp.Conformance/DocumentModel/placeholder-bindings.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the test is in this project.</b> The part readers are internal and <c>PowerSharp.Conformance</c> must not see internals (FR-TST-010), so the test that drives them lives
/// with the library's own tests; the golden file is linked into the output folder by the project file.
/// <see cref="Presentation.Load(ReadOnlyMemory{byte}, LoadOptions?)"/> still throws <see cref="FeatureNotSupportedException"/>, so there is no whole-file load; <see cref="FixtureLoad"/> calls the
/// stages of the reader in the order a loader will (as <c>RepairLoad</c> does for the repair tests): the package, the presentation part, the masters, the notes master, the layouts,
/// the slides and the notes slides, each with its own part reader.
/// </para>
/// <para>
/// <b>Where the decks are.</b> Corpus files are not in git (FR-TST-040). The golden file names each deck by its corpus id and its SHA-256, and the test selects the decks with
/// <see cref="CorpusApi.Query(string)"/>. It ends inconclusive, with the reason, when the manifests do not list a deck or the cache does not hold it (<c>corpus fetch</c> has not run). A deck
/// whose hash differs from the golden file fails the test, because the golden file would be stale.
/// </para>
/// <para>
/// <b>What is compared.</b> For every placeholder of every page of a deck, the golden file gives the shape, its type token and index as written, the rule of spec 07 section 6.1
/// that binds it, the parent on the counterpart page and the candidates that the rule considered. The golden file is derived from the chapter by
/// <c>New-PlaceholderBindingGoldens.ps1</c> and checked against what PowerPoint does with the geometry of the placeholders; it is not made from the output of PowerSharp. The
/// bindings of layout placeholders and notes-slide placeholders are the ones of <see cref="Shape.ExplainPlaceholderBinding"/> and <see cref="Shape.GetPlaceholderParent"/> as the
/// model wires them; slides are not bound to a layout in the model yet (T07.09.01), so the rule is applied to the layout that the part reader found for the slide.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DOM-002")]
[Requirement("FR-DOM-102")]
[Requirement("FR-DOM-103")]
[Requirement("FR-DOM-104")]
[Requirement("FR-DOM-111")]
public sealed class PlaceholderFixtureTests
{
    private const string GoldenPath = "Fixtures/Placeholders/placeholder-bindings.json";

    /// <summary>The manual tag that every deck of the set has.</summary>
    private const string SetTag = "feature:placeholder-binding";

    private static readonly string[] s_schemaTypeTokens =
    [
        "body", "chart", "clipArt", "ctrTitle", "dgm", "dt", "ftr", "hdr", "media", "obj", "pic", "sldImg", "sldNum", "subTitle", "tbl", "title",
    ];

    private static readonly string[] s_rules = ["None", "Index", "TypeFallback", "TypeClass", "Type"];

    private static readonly string[] s_classMembers = ["title", "ctrTitle", "dt", "ftr", "sldNum"];

    /// <summary>Gets the corpus ids of the decks that the golden file describes.</summary>
    public static IEnumerable<string> DeckIds
    {
        get
        {
            using JsonDocument golden = ReadJson();
            return [.. golden.RootElement.GetProperty("files").EnumerateArray().Select(static file => file.GetProperty("id").GetString()!)];
        }
    }

    [TestMethod]
    [DynamicData(nameof(DeckIds))]
    public void EveryPlaceholder_BindsToTheParentAndRuleOfTheGoldenFile(string deckId)
    {
        using JsonDocument golden = ReadJson();
        JsonElement expected = golden.RootElement.GetProperty("files").EnumerateArray().Single(file => file.GetProperty("id").GetString() == deckId);
        using var load = FixtureLoad.Open(ReadDeck(deckId, expected.GetProperty("sha256").GetString()!));

        List<string> problems = [];
        int compared = 0;
        foreach (JsonElement page in expected.GetProperty("pages").EnumerateArray())
        {
            string part = page.GetProperty("part").GetString()!;
            if (!load.Pages.TryGetValue(part, out SlideBase? model))
            {
                problems.Add($"{part}: the readers produced no page for this part.");
                continue;
            }

            string kind = page.GetProperty("kind").GetString()!;
            if (!KindMatches(kind, model))
            {
                problems.Add($"{part}: the page is a {model.Kind}, the golden file says {kind}.");
            }

            string? counterpartPart = page.GetProperty("counterpart").GetString();
            SlideBase? counterpart = null;
            if (counterpartPart is not null && !load.Pages.TryGetValue(counterpartPart, out counterpart))
            {
                problems.Add($"{part}: the counterpart {counterpartPart} was not produced.");
            }

            // Every placeholder of the page, and no other, is in the golden file.
            HashSet<uint> goldenIds = [.. page.GetProperty("placeholders").EnumerateArray().Select(static p => p.GetProperty("shapeId").GetUInt32())];
            foreach (Shape shape in model.Shapes.Descendants().Where(static s => s.Placeholder is not null))
            {
                if (!goldenIds.Contains(shape.Id))
                {
                    problems.Add($"{part} shape {shape.Id} '{shape.Name}': a placeholder of the model that the golden file does not have.");
                }
            }

            foreach (JsonElement entry in page.GetProperty("placeholders").EnumerateArray())
            {
                compared++;
                Compare(load, part, kind, model, counterpart, entry, problems);
            }
        }

        Assert.IsGreaterThan(0, compared, "No placeholder was compared.");
        Assert.IsEmpty(problems, deckId + ":\n" + string.Join('\n', problems));
    }

    [TestMethod]
    public void Golden_CoversEveryRuleOfSection61_EveryTypeAndTheCameoExtension()
    {
        using JsonDocument golden = ReadJson();
        HashSet<string> rules = new(StringComparer.Ordinal);
        HashSet<string> types = new(StringComparer.Ordinal);
        HashSet<string> kindsAndRules = new(StringComparer.Ordinal);
        bool declaredOrphan = false;
        bool noParentWithoutIndexDeclaration = false;
        foreach (JsonElement file in golden.RootElement.GetProperty("files").EnumerateArray())
        {
            foreach (JsonElement page in file.GetProperty("pages").EnumerateArray())
            {
                string kind = page.GetProperty("kind").GetString()!;
                foreach (JsonElement ph in page.GetProperty("placeholders").EnumerateArray())
                {
                    string rule = ph.GetProperty("rule").GetString()!;
                    string type = ph.GetProperty("type").GetString()!;
                    _ = rules.Add(rule);
                    _ = types.Add(type);
                    _ = kindsAndRules.Add(kind + ":" + rule + ":" + type);
                    JsonElement idx = ph.GetProperty("idx");
                    declaredOrphan |= kind == "slide" && rule == "None" && idx.ValueKind == JsonValueKind.Number && idx.GetUInt32() == uint.MaxValue;
                    noParentWithoutIndexDeclaration |= kind == "slide" && rule == "None" && !(idx.ValueKind == JsonValueKind.Number && idx.GetUInt32() == uint.MaxValue);
                }
            }
        }

        CollectionAssert.IsSubsetOf(s_rules, rules.ToArray(), "A rule of section 6.1 has no placeholder.");
        CollectionAssert.IsSubsetOf(s_schemaTypeTokens, types.ToArray(), "A type token of the schema is missing from the placeholders.");
        Assert.Contains("cameo", types, "The cameo extension has no placeholder.");
        Assert.IsTrue(declaredOrphan, "No slide placeholder has the index 4294967295 (step 1).");
        Assert.IsTrue(noParentWithoutIndexDeclaration, "No slide placeholder has no parent without the index 4294967295 (step 4).");

        // The classes of section 6.1: every member of the title class and of the body class binds a layout placeholder to the master, as does each singleton that the master has;
        // the header and the slide image do not.
        string[] bodyClass = ["body", "subTitle", "obj", "chart", "tbl", "clipArt", "dgm", "media", "pic", "cameo"];
        foreach (string type in s_classMembers.Concat(bodyClass))
        {
            Assert.Contains("layout:TypeClass:" + type, kindsAndRules, "No layout placeholder of type " + type + " binds to the master by its class.");
        }

        Assert.Contains("layout:None:hdr", kindsAndRules, "No layout header has no parent on the master.");
        Assert.Contains("layout:None:sldImg", kindsAndRules, "No layout slide image has no parent on the master.");
        foreach (string type in new[] { "sldImg", "body", "sldNum", "hdr", "dt", "ftr" })
        {
            Assert.Contains("notesSlide:Type:" + type, kindsAndRules, "No notes-slide placeholder of type " + type + " binds to the notes master.");
        }

        Assert.Contains("notesSlide:None:hdr", kindsAndRules, "No notes-slide placeholder lacks a notes-master counterpart.");
        Assert.Contains("slide:TypeFallback:title", kindsAndRules, "No slide title falls back by type.");
        foreach (string type in new[] { "dt", "ftr", "sldNum", "ctrTitle" })
        {
            Assert.Contains("slide:TypeFallback:" + type, kindsAndRules, "No slide placeholder of type " + type + " falls back by type.");
        }

        Assert.Contains("slide:Index:cameo", kindsAndRules, "A cameo placeholder of a slide does not bind by index.");
        Assert.Contains("slide:None:cameo", kindsAndRules, "A cameo placeholder without a matching index does not stay unbound.");
    }

    [TestMethod]
    public void Corpus_ListsEveryDeckOfTheGoldenFileWithItsHashAndOrigin()
    {
        using JsonDocument golden = ReadJson();
        IReadOnlyList<CorpusFile> set = CorpusApi.Query(SetTag);
        foreach (JsonElement entry in golden.RootElement.GetProperty("files").EnumerateArray())
        {
            string id = entry.GetProperty("id").GetString()!;
            CorpusFile? file = set.FirstOrDefault(f => f.Id == id);
            if (file is null)
            {
                Assert.Inconclusive(MissingDeck(id));
                return;
            }

            Assert.AreEqual(entry.GetProperty("sha256").GetString(), file.Sha256, id + ": the hash of the corpus entry is not the one of the golden file");
            Assert.AreEqual("pptx", file.Format, id + ": format");
            Assert.AreEqual("team-authored", file.Group, id + ": source group");
            Assert.AreEqual(id.Contains("-patched-", StringComparison.Ordinal), file.HasTag("patched"), id + ": the name says whether the deck is patched, and so does the tag");
        }

        CollectionAssert.AreEquivalent(DeckIds.ToArray(), set.Select(static f => f.Id).ToArray(), "The corpus has decks of the set that the golden file does not describe, or the reverse.");
    }

    [TestMethod]
    public void Decks_CarryNoPersonalInformation()
    {
        using JsonDocument golden = ReadJson();
        foreach (JsonElement entry in golden.RootElement.GetProperty("files").EnumerateArray())
        {
            string id = entry.GetProperty("id").GetString()!;
            using ZipArchive archive = new(new MemoryStream(ReadDeck(id, entry.GetProperty("sha256").GetString()!)), ZipArchiveMode.Read);
            string core = ReadText(archive, "docProps/core.xml");
            Assert.Contains("<dc:creator></dc:creator>", core, id + ": the creator is not empty");
            Assert.Contains("<cp:lastModifiedBy></cp:lastModifiedBy>", core, id + ": lastModifiedBy is not empty");
            string app = ReadText(archive, "docProps/app.xml");
            Assert.DoesNotContain("<Manager>", app, id + ": app.xml has a manager");
            Assert.IsTrue(!app.Contains("<Company>", StringComparison.Ordinal) || app.Contains("<Company></Company>", StringComparison.Ordinal), id + ": app.xml has a company");
            foreach (ZipArchiveEntry part in archive.Entries.Where(static e => e.FullName.EndsWith(".xml", StringComparison.Ordinal) || e.FullName.EndsWith(".rels", StringComparison.Ordinal)))
            {
                string text = ReadText(archive, part.FullName);
                Assert.DoesNotContain(":\\Users\\", text, id + " " + part.FullName + ": a local path");
                Assert.DoesNotContain("file:///", text, id + " " + part.FullName + ": a local file reference");
            }
        }
    }

    private static void Compare(FixtureLoad load, string part, string kind, SlideBase model, SlideBase? counterpart, JsonElement entry, List<string> problems)
    {
        uint id = entry.GetProperty("shapeId").GetUInt32();
        string where = $"{part} shape {id} '{entry.GetProperty("name").GetString()}'";
        Shape? shape = model.Shapes.Descendants().FirstOrDefault(s => s.Id == id);
        if (shape is null)
        {
            problems.Add(where + ": the readers produced no shape with this id.");
            return;
        }

        if (shape.Name != entry.GetProperty("name").GetString())
        {
            problems.Add($"{where}: the name read is '{shape.Name}'.");
        }

        if (shape.Placeholder is not { } marker)
        {
            problems.Add(where + ": the shape read is not a placeholder.");
            return;
        }

        // The marker as written: the type token (obj when absent) and the index (absent is not 0).
        string wantedToken = entry.GetProperty("type").GetString()!;
        string token = marker.TypeToken;
        if (token != wantedToken)
        {
            problems.Add($"{where}: the type token read is '{token}', the golden file says '{wantedToken}'.");
        }

        if (wantedToken == "cameo" != (marker.Type == PlaceholderType.Unknown))
        {
            problems.Add($"{where}: a type outside the schema must read as Unknown (read {marker.Type}).");
        }

        JsonElement idx = entry.GetProperty("idx");
        uint? wantedIndex = idx.ValueKind == JsonValueKind.Null ? null : idx.GetUInt32();
        if (marker.Index != wantedIndex)
        {
            problems.Add($"{where}: the index read is {marker.Index?.ToString(CultureInfo.InvariantCulture) ?? "absent"}, the golden file says {wantedIndex?.ToString(CultureInfo.InvariantCulture) ?? "absent"}.");
        }

        // The binding: a slide is matched against the layout that its part reader found; the other pages through the model, as it is wired.
        PlaceholderBinding binding;
        if (kind == "slide")
        {
            binding = PlaceholderMatcher.Match(shape, counterpart);
        }
        else
        {
            binding = shape.ExplainPlaceholderBinding();
            Shape? parent = shape.GetPlaceholderParent();
            if (!ReferenceEquals(parent, binding.Parent))
            {
                problems.Add($"{where}: GetPlaceholderParent and ExplainPlaceholderBinding differ.");
            }
        }

        string wantedRule = entry.GetProperty("rule").GetString()!;
        if (binding.Rule.ToString() != wantedRule)
        {
            problems.Add($"{where}: the rule is {binding.Rule}, the golden file says {wantedRule}.");
        }

        JsonElement wantedParent = entry.GetProperty("parent");
        uint? parentId = binding.Parent?.Id;
        uint? wantedParentId = wantedParent.ValueKind == JsonValueKind.Null ? null : wantedParent.GetUInt32();
        if (parentId != wantedParentId)
        {
            problems.Add($"{where}: the parent is shape {parentId?.ToString(CultureInfo.InvariantCulture) ?? "none"}, the golden file says {wantedParentId?.ToString(CultureInfo.InvariantCulture) ?? "none"}.");
        }
        else if (binding.Parent is not null && !ReferenceEquals(binding.Parent.FindAncestor<SlideBase>(), counterpart))
        {
            problems.Add($"{where}: the parent is on another page than {entry.GetProperty("name").GetString()}'s counterpart.");
        }

        uint[] wantedCandidates = [.. entry.GetProperty("candidates").EnumerateArray().Select(static c => c.GetUInt32())];
        uint[] candidates = [.. binding.Candidates.Select(static c => c.Id)];
        if (!wantedCandidates.SequenceEqual(candidates))
        {
            problems.Add($"{where}: the candidates are [{string.Join(',', candidates)}], the golden file says [{string.Join(',', wantedCandidates)}].");
        }

        // A page with no counterpart (masters) reports none; every other page reports the page it searched.
        bool noPage = kind is "master" or "notesMaster";
        if (kind != "slide" && noPage != (binding.Counterpart is null))
        {
            problems.Add($"{where}: the counterpart page of the binding is {(binding.Counterpart is null ? "none" : "set")}.");
        }

        if (kind != "slide" && !noPage && !ReferenceEquals(binding.Counterpart, counterpart))
        {
            problems.Add($"{where}: the binding searched another page than the golden counterpart.");
        }
    }

    private static bool KindMatches(string kind, SlideBase page)
    {
        return kind switch
        {
            "master" => page.Kind == PageKind.Master,
            "notesMaster" => page.Kind == PageKind.NotesMaster,
            "layout" => page.Kind == PageKind.Layout,
            "slide" => page.Kind == PageKind.Slide,
            "notesSlide" => page.Kind == PageKind.NotesSlide,
            _ => false,
        };
    }

    private static string MissingDeck(string id)
    {
        return $"The corpus has no deck '{id}' (tag {SetTag}): the manifest corpus/manifest/team-authored.json lacks the entry, or the cache lacks the file. "
            + $"Add the decks of the handoff of T07.02.07 with 'corpus add' (add.txt) and run '{CorpusApi.FetchCommand}'.";
    }

    /// <summary>Reads a deck from the corpus: inconclusive when the corpus does not have it, failed when its hash is not the one of the golden file.</summary>
    private static byte[] ReadDeck(string id, string goldenSha256)
    {
        CorpusFile? file = CorpusApi.Query(SetTag).FirstOrDefault(f => f.Id == id);
        if (file is null)
        {
            Assert.Inconclusive(MissingDeck(id));
        }

        Assert.AreEqual(goldenSha256, file.Sha256, id + ": the corpus entry has another hash than the golden file");
        using Stream stream = file.OpenRead();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static JsonDocument ReadJson()
    {
        return JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, GoldenPath)));
    }

    private static string ReadText(ZipArchive archive, string name)
    {
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new AssertFailedException("No entry " + name);
        using StreamReader reader = new(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// One deck loaded through the stages of the PPTX reader, in the order that the loader of S21.04 will call them, with the pages by part name. Nothing is repaired but what the
    /// readers repair by themselves; the decks are PowerPoint's, so the load is expected to report no warning.
    /// </summary>
    private sealed class FixtureLoad : IDisposable
    {
        private const string MainPart = "/ppt/presentation.xml";

        private readonly MemoryStream _source;
        private readonly Dictionary<PartGraphNode, SlideLayout> _layoutsByPart = new(ReferenceEqualityComparer.Instance);

        private FixtureLoad(byte[] bytes)
        {
            Sink = new RecordingDiagnosticsSink();
            DiagnosticsOptions options = PackageRepairObserver.Observe(DiagnosticsOptions.Default with { Sink = Sink }, out PackageRepairObserver observer);
            Guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Repair, Diagnostics = options });
            Scope = new OperationScope(ResourceLimits.Server, Guard.Reporter);
            _source = new MemoryStream(bytes);
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Context = new PptxReadContext(Scope);
            Observer = observer;
        }

        public RecordingDiagnosticsSink Sink { get; }

        public RepairingDiagnosticsSink Guard { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PptxReadContext Context { get; }

        public PackageRepairObserver Observer { get; }

        public Presentation Presentation { get; } = new();

        /// <summary>Gets the pages that were read, by the name of their part.</summary>
        public Dictionary<string, SlideBase> Pages { get; } = new(StringComparer.Ordinal);

        public static FixtureLoad Open(byte[] bytes)
        {
            var load = new FixtureLoad(bytes);
            try
            {
                _ = load.Guard.Run(() =>
                {
                    load.Stages();
                    return 0;
                });
                return load;
            }
            catch
            {
                load.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }

        // The non-visual properties of a shape (its name and its placeholder marker) are read by the reader that a page registers with the shape-tree read; one reader serves one part.
        private static PageReadOptions PageOptions()
        {
            var seams = new ShapeTreeSeams();
            new NonVisualPropertiesReader().Register(seams);
            return PageReadOptions.Default with { ShapeSeams = seams };
        }

        private static T ReadPart<T>(PptxReadContext context, PartGraphNode part, Func<PptxPartReader, T> read)
        {
            using PptxPartReader reader = context.OpenPart(part.Part);
            T result = read(reader);
            while (reader.Read())
            {
                // The rest of the part is read, as the loader does, so that XML that is not well-formed after the content is found too.
            }

            return result;
        }

        private void Stages()
        {
            PackageRepairResult parts = PackageRepairs.Run(Package, Scope, null, Observer);
            Assert.IsTrue(parts.TryGetPart(PartName.Parse(MainPart), out DispatchedPart? mainPart), "The deck has no presentation part.");
            PresentationPartReadResult? main = null;
            PptxReader.ReadMainPart(Context, mainPart.Node.Part, reader => main = new PresentationPartReader(Context, Presentation, mainPart.Node).Read(reader));
            Assert.IsNotNull(main);

            var masters = new List<SlideMasterPartReadResult>();
            var claimed = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
            foreach (PresentationPagePart<SlideMaster> page in main.Masters)
            {
                masters.Add(ReadPart(Context, page.Part, r => SlideMasterPartMapper.Read(Context, r, page.Page, page.Part, PageOptions(), claimed)));
                Pages[page.Part.Name.Value] = page.Page;
            }

            SlideMasterPartMapper.AttachLayouts(Context, masters);
            if (main.NotesMaster is { } notesMaster)
            {
                _ = ReadPart(Context, notesMaster.Part, r => NotesMasterPartMapper.Read(Context, r, notesMaster.Page, notesMaster.Part, PageOptions()));
                Pages[notesMaster.Part.Name.Value] = notesMaster.Page;
            }

            PartGraphNode? fallback = null;
            foreach (SlideMasterPartReadResult master in masters)
            {
                foreach (MasterLayoutPart entry in master.Layouts)
                {
                    _ = ReadPart(Context, entry.Part, r => SlideLayoutPartMapper.Read(Context, r, entry.Layout, entry.Part, PageOptions()));
                    _layoutsByPart[entry.Part] = entry.Layout;
                    Pages[entry.Part.Name.Value] = entry.Layout;
                    fallback ??= entry.Part;
                }
            }

            foreach (PresentationPagePart<Slide> page in main.Slides)
            {
                SlidePartReadResult slide = ReadPart(Context, page.Part, r => SlidePartMapper.Read(Context, r, page.Page, page.Part, fallback, PageOptions()));
                Pages[page.Part.Name.Value] = page.Page;
                Assert.IsFalse(slide.LayoutRepaired, page.Part.Name.Value + ": the slide has no layout.");
                if (slide.NotesPart is { } notesPart)
                {
                    var notes = new NotesSlide(Presentation);
                    _ = ReadPart(Context, notesPart, r => NotesSlidePartMapper.Read(Context, r, notes, notesPart, PageOptions()));
                    Pages[notesPart.Name.Value] = notes;
                }
            }

            Scope.Diagnostics.ThrowIfAborted();
        }
    }
}
