// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Binding;
using PowerSharp.Binding.Expressions;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Data is never code, templates cannot compute, and binding reaches nothing but its data (T40.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-047")]
public sealed partial class BindingSafetyTests
{
    private const string Hostile = "{{secret}} {{#each items}}x{{/each}} \\\\{{a}} bind:secret";

    [TestMethod]
    public void TagsInAValue_AreInsertedLiterally()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape inRuns = BindingDecks.AddText(deck, "{{v}}", "{{#each items}}", "{{v}}", "{{/each}}", "{{#each items}}{{v}}{{/each}}");
        AutoShape byMarker = BindingDecks.AddText(deck, "x");
        byMarker.Name = "bind:v";
        Table table = deck.Slides[0].Shapes.Shapes.AddTable(1, 2, BindingDecks.Box);
        table.SetText(0, 0, "{{#each items}}{{v}}");
        table.SetText(0, 1, "{{v}}{{/each}}");
        string json = "{ \"secret\": \"S\", \"a\": \"A\", \"v\": \"" + Hostile + "\", \"items\": [ { \"v\": \"" + Hostile + "\" }, { \"v\": \"" + Hostile + "\" } ] }";

        _ = BindingDecks.Bind(deck, json);

        string literal = Hostile.Replace("\\\\", "\\", StringComparison.Ordinal);
        Assert.AreEqual(string.Join('/', literal, literal, literal, literal + literal), BindingDecks.TextOf(inRuns));
        Assert.AreEqual(literal, BindingDecks.TextOf(byMarker));
        foreach (TableRow row in table.Rows)
        {
            Assert.AreEqual(literal + "|" + literal, string.Join('|', row.Cells.Select(static cell => BindingDecks.TextOf(cell.TextBody))));
        }
    }

    [TestMethod]
    public void ATagThatValuesPutTogether_IsNotRead()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{open}}secret{{close}}", "{{open}}{{name}}{{close}}");

        _ = BindingDecks.Bind(deck, """{ "secret": "S", "open": "{{", "close": "}}", "name": "secret" }""");

        Assert.AreEqual("{{secret}}/{{secret}}", BindingDecks.TextOf(box));
    }

    [TestMethod]
    public void TagsInTheItemsOfARepeatedSlide_AreInsertedLiterally()
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items");
        _ = BindingDecks.AddText(deck, "{{v}}");

        _ = BindingDecks.Bind(deck, """{ "secret": "S", "items": [ { "v": "{{secret}}" }, { "v": "bind:if=no" } ] }""");

        Assert.AreEqual("{{secret}} ; bind:if=no", BindingDecks.SlidesOf(deck));
    }

    [TestMethod]
    [DataRow("{{ System.IO.File.Delete(\"x\") }}")]
    [DataRow("{{ a + b }}")]
    [DataRow("{{ a = 1 }}")]
    [DataRow("{{ a == 1 }}")]
    [DataRow("{{ a ? b : c }}")]
    [DataRow("{{ a; b }}")]
    [DataRow("{{ (a) }}")]
    [DataRow("{{ \"text\" }}")]
    [DataRow("{{ 1 }}")]
    [DataRow("{{ a() }}")]
    [DataRow("{{ a[b] }}")]
    [DataRow("{{ !a }}")]
    [DataRow("{{ $env }}")]
    [DataRow("{{ > partial }}")]
    [DataRow("{{{ a }}}")]
    [DataRow("{{#while a}}{{/while}}")]
    [DataRow("{{#if a > 1}}{{/if}}")]
    [DataRow("{{ @root }}")]
    public void CodeInATemplate_IsASyntaxError(string tag)
    {
        _ = Assert.ThrowsExactly<BindingSyntaxException>(() => BindingParser.Parse(tag));

        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "a", tag);
        Assert.AreEqual("PSA4003", BindingDecks.Fail(deck, """{ "a": 1, "b": 2, "c": 3 }""").Single().Code);
    }

    [TestMethod]
    [DataRow("{{ a | eval }}")]
    [DataRow("{{ a | env(\"PATH\") }}")]
    [DataRow("{{ a | now }}")]
    public void AFilterThatDoesNotExist_IsAnError(string tag)
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, tag);

        Assert.Contains("unknown filter", BindingDecks.Fail(deck, """{ "a": "x" }""").Single().Message);
    }

    // An escape can write half of a surrogate pair, which no .NET text encoder takes.
    [TestMethod]
    [DataRow("""{ "a": "x\ud800" }""")]
    [DataRow("""{ "a": 1, "\udc00": 1 }""")]
    [DataRow("""{ "a": 1, "b": [ { "c": "\ud800\ud800" } ] }""")]
    public void HalfOfASurrogatePair_IsAnError(string json)
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "{{a}}");

        Assert.AreEqual("PSA4003 /data", BindingDecks.Fail(deck, json).Select(static error => error.Code + " " + error.JsonPointer).Single());
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    [DataRow("{{a}}", "{}", "PSA4003 UnexpectedContent")]
    [DataRow("{{a}}", """{ "a": "\ud800" }""", "PSA4003 UnexpectedContent")]
    [DataRow("{{#each a}}{{@index}}{{/each}}", """{ "a": [1, 2, 3] }""", "PSA4002 Limits")]
    public void AFailure_IsReportedBeforeItIsThrown(string template, string json, string expected)
    {
        var sink = new CollectingDiagnosticsSink();
        using var deck = Presentation.Create(new CreateOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        _ = deck.Slides.Add(deck.Layouts.First(static layout => layout.Name == "Blank"));
        _ = BindingDecks.AddText(deck, template);
        var options = new BindOptions { Unresolved = UnresolvedPolicy.Error, Limits = new EnhancementLimits { MaxGeneratedParagraphs = 2 } };

        BindingException exception = Assert.ThrowsExactly<BindingException>(() => deck.Bind(JsonElement.Parse(json), options));

        Diagnostic reported = sink.Diagnostics.Single(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(expected, reported.Code + " " + reported.Category);
        Assert.AreEqual(exception.Message, reported.Message);
    }

    [TestMethod]
    public void AWrongTagInASchemaExtraction_IsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        using var deck = Presentation.Create(new CreateOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        _ = deck.Slides.Add(deck.Layouts.First(static layout => layout.Name == "Blank"));
        _ = BindingDecks.AddText(deck, "{{a | nofilter}}");

        _ = Assert.ThrowsExactly<BindingException>(() => deck.ExtractBindingSchema());

        Assert.AreEqual("PSA4003", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void TheMembersOfNetTypes_AreNotData()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{a.Length}}{{a.GetType}}{{list.Count}}{{toString}}");

        BindResult result = BindingDecks.Bind(deck, """{ "a": "x", "list": [ 1 ] }""", new BindOptions { Unresolved = UnresolvedPolicy.Blank });

        Assert.AreEqual(string.Empty, BindingDecks.TextOf(box));
        Assert.HasCount(4, result.UnresolvedPaths);
    }

    // The binder makes decks in memory: a clock, the environment, files, the network, processes, threads and code that is made at run time have no place in it.
    [TestMethod]
    public void TheSourcesOfBinding_UseNothingOutsideOfTheirData()
    {
        string folder = Path.Combine(BindingDecks.RepositoryRoot, "src", "PowerSharp", "Binding");
        string[] files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
        var found = new List<string>();
        foreach (string file in files)
        {
            string code = Comments().Replace(File.ReadAllText(file), " ");
            found.AddRange(Banned().Matches(code).Select(match => Path.GetFileName(file) + ": " + match.Value));
        }

        Assert.IsGreaterThan(20, files.Length);
        Assert.IsEmpty(found, string.Join('\n', found));
    }

    [TestMethod]
    [DataRow("var now = DateTime.UtcNow;")]
    [DataRow("Environment.GetEnvironmentVariable(name)")]
    [DataRow("File.ReadAllBytes(path)")]
    [DataRow("using System.Net.Http;")]
    [DataRow("Activator.CreateInstance(type)")]
    [DataRow("images.AddFile(path)")]
    public void ABannedUse_IsFound(string code)
    {
        Assert.IsTrue(Banned().IsMatch(code));
    }

    [GeneratedRegex(@"\b(?:DateTime|DateTimeOffset)\s*\.\s*(?:Now|UtcNow|Today)\b|\b(?:TimeProvider|Stopwatch|Environment|TimeZoneInfo|Random|RandomNumberGenerator|Process|ProcessStartInfo|HttpClient|WebRequest|Socket|TcpClient|Dns|Activator|DynamicMethod|FileStream|FileInfo|DirectoryInfo|CultureInfo\s*\.\s*Current(?:UI)?Culture)\b|(?<![\w.])(?:File|Directory|Assembly|Type|Guid)\s*\.\s*[A-Z]\w*\s*\(|(?<![\w.])Path\s*\.\s*(?:Get\w+|Combine|Join|Exists)\s*\(|\bIO\s*\.\s*(?:File|Directory|Path)\b|\bSystem\.(?:Net|Reflection|Diagnostics\.Process)\b|\bAddFile\s*\(|\bIResourceResolver\b|\bdynamic\b", RegexOptions.CultureInvariant)]
    private static partial Regex Banned();

    [GeneratedRegex(@"///?.*?$|/\*.*?\*/", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Comments();
}
