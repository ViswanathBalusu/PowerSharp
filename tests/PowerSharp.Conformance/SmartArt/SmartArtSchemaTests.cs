// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// The diagram parts that PowerSharp writes are valid (T18.01.03, SR-SMA-127, TR-SMA-004): data, layout, colors and quick style against the transitional schema of ECMA-376, the drawing
/// against the schema of [MS-ODRAWXML], which the harness takes from the specification itself. The files are those of the corpus, written from the model, and decks made and edited through the API.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("SR-SMA-127")]
[Requirement("TR-SMA-004")]
public sealed partial class SmartArtSchemaTests
{
    private const string Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";

    private static readonly Dictionary<string, Action<SmartArtDiagram>> s_edits = new(StringComparer.Ordinal)
    {
        ["none"] = static _ => { },
        ["layout"] = static diagram =>
        {
            foreach (SmartArtLayoutInfo info in SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable))
            {
                diagram.SetLayout(info.Layout);
            }
        },
        ["styles"] = static diagram =>
        {
            diagram.SetColorStyle(SmartArtColorStyle.DarkFill);
            diagram.SetQuickStyle(SmartArtQuickStyle.IntenseEffect);
        },
        ["nodes"] = static diagram =>
        {
            SmartArtNode added = diagram.AddNode("Delta & more");
            _ = diagram.InsertNode(0, "First");
            _ = added.AddChild("Below");
            diagram.Nodes[1].Text.SetText("Changed");
            diagram.RemoveNode(diagram.Nodes[2]);
        },
        ["all nodes"] = static diagram => diagram.SetNodes([new("One", [new("One a"), new("One b", [new("Deep")])]), new("Two"), new(null)]),
        ["reversed"] = static diagram => diagram.SetReversed(true),
    };

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Each layout of the library that can be created, with each kind of edit.</summary>
    public static IEnumerable<(SmartArtLayout Layout, string Edit)> Built()
    {
        return SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).SelectMany(static info => s_edits.Keys.Select(edit => (info.Layout, edit)));
    }

    [TestMethod]
    [DynamicData(nameof(SmartArtRoundTripTests.Files), typeof(SmartArtRoundTripTests))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void PartsOfTheCorpus_WrittenFromTheModel_AreValid(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using Presentation presentation = FixtureRoundTrip.Load(file.ReadAllBytes());
        IsValid(id, SmartArtRoundTripTests.Save(presentation, forceRewrite: true), diagrams: SmartArtDecks.Frames(presentation).Length);
    }

    [TestMethod]
    [DynamicData(nameof(Built))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void NewDiagram_AfterAnEdit_IsValid(SmartArtLayout layout, string edit)
    {
        IsValid(layout + ", " + edit, SmartArtDecks.Build(layout, frame => s_edits[edit](frame.Diagram)), diagrams: 1);
    }

    [TestMethod]
    [DynamicData(nameof(Built))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void LoadedDiagram_AfterAnEdit_IsValid(SmartArtLayout layout, string edit)
    {
        using Presentation presentation = FixtureRoundTrip.Load(SmartArtDecks.Build(layout));
        s_edits[edit](SmartArtDecks.Frames(presentation).Single().Diagram);

        IsValid(layout + ", " + edit, FixtureRoundTrip.Save(presentation, new SaveOptions { Layout = Rendering.RenderingLayoutServices.Default }), diagrams: 1);
    }

    /// <summary>An error in any of the five parts is found, and the finding names the part and the path.</summary>
    [TestMethod]
    [DataRow("data", "/dgm:dataModel[1]/dgm:ptLst[1]")]
    [DataRow("layout", "/dgm:layoutDef[1]/dgm:layoutNode[1]")]
    [DataRow("colors", "/dgm:colorsDef[1]/dgm:styleLbl[1]")]
    [DataRow("quickStyle", "/dgm:styleDef[1]/dgm:styleLbl[1]")]
    [DataRow("drawing", "/dsp:drawing[1]/dsp:spTree[1]/dsp:sp[1]")]
    public void ErrorInAPart_IsFound(string part, string path)
    {
        var validator = new SchemaValidator(PackageSchemaTests.RequireAllSchemas());
        byte[] changed = SmartArtDecks.Change(SmartArtDecks.Build(), "ppt/diagrams/" + part + "1.xml", root =>
        {
            XElement parent = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(1).Aggregate(root, static (at, step) => at.Elements().First(child => child.Name.LocalName == step[4..^3]));
            parent.Add(new XElement(root.Name.Namespace + "notInTheSchema"));
        });

        SchemaFinding[] findings = [.. validator.Validate(new MemoryStream(changed)).Findings];

        Assert.IsNotEmpty(findings);
        Assert.IsTrue(findings.All(finding => finding.Part == "/ppt/diagrams/" + part + "1.xml" && finding.Path.StartsWith(path, StringComparison.Ordinal)), string.Join('\n', findings.AsEnumerable()));
    }

    private void IsValid(string name, byte[] package, int diagrams)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(package));

        // The drawing has no root in the table of ECMA-376; it is checked by its namespace.
        Assert.IsTrue(sets.ExtensionsFor(result.Conformance)!.Namespaces.Contains(Dsp), "the schema of the drawing part is not in the extension schemas");
        string[] checkedParts = [.. result.ValidatedParts.Where(static part => DefinitionOrData().IsMatch(part))];
        Assert.IsGreaterThanOrEqualTo(diagrams > 0 ? 4 : 0, checkedParts.Length, string.Join(' ', result.ValidatedParts));
        string[] findings = [.. result.Findings.Where(static finding => finding.Part.StartsWith("/ppt/diagrams/", StringComparison.Ordinal)).Select(static finding => finding.ToString())];
        TestContext.WriteLine($"{name}: {diagrams} diagrams, {checkedParts.Length} parts besides the drawings");
        Assert.IsEmpty(findings, name + ":\n" + string.Join('\n', findings.Take(15)));
    }

    [GeneratedRegex(@"^/ppt/diagrams/(data|layout|colors|quickStyle)\d+\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex DefinitionOrData();
}
