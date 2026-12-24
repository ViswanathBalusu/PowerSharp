// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// The JSON of the recipes of the agent skill (T40.32.03): every block is valid against the published schemas, and the blocks of a recipe are sent one after another to a deck, which is the one of the
/// first recipe unless the recipe makes its own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-302")]
public sealed partial class SkillRecipeTests
{
    private static readonly string s_folder = Path.Combine(Testing.Corpus.Corpus.Default.RepositoryRoot, "agents", "skills", "powersharp", "recipes");

    public static IEnumerable<object[]> Recipes()
    {
        return Directory.EnumerateFiles(s_folder, "*.md").Select(static file => new object[] { Path.GetFileNameWithoutExtension(file) }).OrderBy(static row => (string)row[0], StringComparer.Ordinal);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Recipes))]
    public void EveryRequest_IsValidAndIsDone(string recipe)
    {
        JsonElement[] blocks = Blocks(recipe);
        Assert.IsNotEmpty(blocks, "A recipe shows what to send.");
        Presentation deck = Build(Blocks("create-from-outline")[0]);
        try
        {
            foreach (JsonElement block in blocks)
            {
                if (block.TryGetProperty("outline", out _))
                {
                    deck.Dispose();
                    deck = Build(block);
                }
                else if (block.TryGetProperty("ops", out _))
                {
                    Apply(deck, block);
                }
                else
                {
                    CheckExport(block);
                }
            }
        }
        finally
        {
            deck.Dispose();
        }
    }

    [TestMethod]
    public void Recipes_CoverWhatTheSkillPromises()
    {
        CollectionAssert.AreEqual((string[])["create-from-outline", "edit-with-operations", "export", "fix-lint-findings", "translate"], Recipes().Select(static row => (string)row[0]).ToArray());
    }

    private static JsonElement[] Blocks(string recipe)
    {
        string text = File.ReadAllText(Path.Combine(s_folder, recipe + ".md")).ReplaceLineEndings("\n");
        return [.. JsonBlock().Matches(text).Select(static block => JsonElement.Parse(block.Groups[1].Value))];
    }

    private static Presentation Build(JsonElement request)
    {
        JsonElement outline = request.GetProperty("outline");
        AssertValid("deck-outline", outline);
        DeckBuildResult built = DeckBuilder.Build(DeckOutline.FromJson(outline.ToString()), new BuildOptions { Layout = LayoutServices.None });
        Assert.IsNotNull(built.Presentation, string.Join("; ", built.Report.Errors));
        return built.Presentation;
    }

    private static void Apply(Presentation deck, JsonElement request)
    {
        foreach (JsonElement operation in request.GetProperty("ops").EnumerateArray())
        {
            string name = operation.GetProperty("op").GetString()!;
            Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor(name, out OperationDescriptor? descriptor), name);
            Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(descriptor.GetSchema()).Validate(operation).Violations), name);
        }

        string json = request.ToString();
        if (json.Contains("TRANSLATED_FILE", StringComparison.Ordinal))
        {
            json = json.Replace("\"TRANSLATED_FILE\"", JsonSerializer.Serialize(Translate(deck)), StringComparison.Ordinal);
        }

        long before = deck.Version;
        bool isDryRun = request.TryGetProperty("dryRun", out JsonElement dryRun) && dryRun.GetBoolean();
        RequestReadResult read = RequestReader.Read(json, OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
        ApplyResult result = deck.Apply(read.Request.Operations, read.Request.Options with { Layout = new LayoutServices { TextFit = new TooLongText() } });
        Assert.IsEmpty(result.Errors, result.ToJson(OperationRegistry.Core));
        Assert.AreEqual(isDryRun, deck.Version == before, "A batch changes the deck, and a dry run does not: " + json);
    }

    private static void CheckExport(JsonElement request)
    {
        // output and dryRun belong to the tool; the rest is the published request of an export.
        var members = request.EnumerateObject().Where(static member => member.Name is not ("output" or "dryRun")).ToDictionary(static member => member.Name, static member => member.Value);
        AssertValid("export-request", JsonSerializer.SerializeToElement(members));
        bool hasTarget = request.TryGetProperty("output", out JsonElement output) && output.GetProperty("target").GetString()!.Length > 0;
        Assert.IsTrue(hasTarget || request.GetProperty("dryRun").GetBoolean(), "A real export needs a target.");
    }

    private static void AssertValid(string schema, JsonElement value)
    {
        Assert.IsTrue(AgentSchemas.TryGetText(schema, out string? text), schema);
        Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(JsonElement.Parse(text)).Validate(value).Violations), schema);
    }

    // What a translator does: a target after each source.
    private static string Translate(Presentation deck)
    {
        using var file = new MemoryStream();
        deck.ExportXliff(file, new XliffOptions { TargetLanguage = "de-DE", IncludeNotes = true });
        var document = XDocument.Parse(Encoding.UTF8.GetString(file.ToArray()), System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XNamespace space = document.Root!.Name.Namespace;
        foreach (XElement source in document.Descendants(space + "source").ToArray())
        {
            source.Parent!.Elements(space + "target").Remove();
            var target = new XElement(space + "target", source.Nodes());
            foreach (XText text in target.DescendantNodes().OfType<XText>())
            {
                text.Value = text.Value.ToUpperInvariant();
            }

            source.AddAfterSelf(target);
        }

        return document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Stands for the text measurement of PowerSharp.Rendering, which this project does not reference: every text is too long and fits at the smallest size that is allowed. The real one is
    /// tested in PowerSharp.Rendering.Tests (FitTextOperationTests).
    /// </summary>
    private sealed class TooLongText : ITextFitService, ITextFitter
    {
        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            return new TextFitReport(0, 0);
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("No recipe asks for a measurement.");
        }

        public TextFitOutcome FitByAutofit(TextBody body, CancellationToken cancellationToken)
        {
            return new TextFitOutcome(Length.Zero, Ratio.FromPercent(90), Ratio.Zero, Length.Zero);
        }

        public TextFitOutcome FitBySize(TextBody body, Length minimum, Length maximum, CancellationToken cancellationToken)
        {
            return new TextFitOutcome(minimum, Ratio.One, Ratio.Zero, Length.Zero);
        }

        public bool FitsAsDeclared(TextBody body, CancellationToken cancellationToken)
        {
            return false;
        }
    }

    [GeneratedRegex("^```json\n(.*?)\n```", RegexOptions.Singleline | RegexOptions.Multiline, 1000)]
    private static partial Regex JsonBlock();
}
