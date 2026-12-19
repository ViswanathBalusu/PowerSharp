// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.OperationKit;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// The JSON contract of lint findings and reports (T38.04.06, FR-AIX-162): every field the requirement names, always in the same order,
/// numbers without a culture, text escaped like a <c>DeckView</c>, suggested operations in the form of a request, and findings in slide,
/// ref and rule order. Expected texts are written by hand from the contract. The fake rules borrow the codes of the registry; what they
/// report has nothing to do with the meaning of the code. Slide IDs of the fixtures start at 256 and shape IDs at 2.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-162")]
public sealed class LintFindingTests
{
    private const string FontRule = "PSL3824";
    private const string WarningRule = "PSL3801";
    private const string InfoRule = "PSL3803";
    private const string LayoutRule = "PSL3820";

    // The template of PSL3824 in the code registry.
    private const string FontTemplate = "Font size below the configured minimum (default 12 pt); chart text is excluded and checked by the chart rules of 17.";

    private static readonly string[] s_findingMembers = ["ruleId", "severity", "ref", "message", "values", "thresholds", "suggestedOps"];
    private static readonly string[] s_valueNames = ["zebra", "apple", "mango", "count"];
    private static readonly string[] s_thresholdNames = ["slack", "minFontSize"];
    private static readonly string[] s_reportMembers = ["layout", "findings", "notes", "version"];
    private static readonly string[] s_noteMembers = ["kind", "ruleId", "ref", "message"];

    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new LabelModule()).Build();

    // ---- The fields ----

    [TestMethod]
    public void ToJson_OfAFinding_WritesEveryFieldInOrder()
    {
        using Presentation presentation = NewDeck(1);
        LintFinding finding = FontFinding(presentation, 9.5, "Comic Sans MS");

        string json = finding.ToJson(s_registry);

        Assert.AreEqual(
            """{"ruleId":"PSL3824","severity":"info","ref":"slide:256/shape:2","message":"Font size below the configured minimum (default 12 pt); chart text is excluded and checked by the chart rules of 17. The text has 9.5 pt in Comic Sans MS, below 12 pt.","values":{"fontSize":9.5,"family":"Comic Sans MS"},"thresholds":{"minFontSize":12,"slack":0},"suggestedOps":[]}""",
            json);
    }

    [TestMethod]
    public void ToJson_WritesTheMembersOfFr162InTheOrderOfTheRequirement()
    {
        using Presentation presentation = NewDeck(1);

        using var document = JsonDocument.Parse(FontFinding(presentation, 9.5, "Arial").ToJson(s_registry));

        CollectionAssert.AreEqual(
            s_findingMembers,
            document.RootElement.EnumerateObject().Select(static member => member.Name).ToArray());
    }

    [TestMethod]
    public void ToJson_WritesTheSeverityAsItsCamelCaseToken()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule rule = new(WarningRule, LintRuleTarget.Slide, static context => context.Report(ElementRef.Of(context.Slide)));

        foreach ((DiagnosticSeverity severity, string token) in new[] { (DiagnosticSeverity.Info, "info"), (DiagnosticSeverity.Warning, "warning"), (DiagnosticSeverity.Error, "error") })
        {
            LintOptions options = LintOptions.Default.WithRule(WarningRule, new LintRuleSettings { Severity = severity });
            LintFinding finding = NewLinter(rule).Lint(presentation, options).Findings.Single();

            using var document = JsonDocument.Parse(finding.ToJson(s_registry));

            Assert.AreEqual(token, document.RootElement.GetProperty("severity").GetString());
        }
    }

    [TestMethod]
    public void ToJson_WritesValuesAndThresholdsAsObjectsInTheOrderGiven()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule rule = new(
            FontRule,
            LintRuleTarget.Slide,
            static context => context.Report(
                ElementRef.Of(context.Slide),
                values: [new("zebra", 1), new("apple", "a"), new("mango", -0.25), new("count", 3)]),
            thresholds:
            [
                new LintThreshold("slack", 2, 0, 10, "The tolerance, in points."),
                new LintThreshold("minFontSize", 12, 1, 100, "The smallest size, in points."),
            ]);

        LintFinding finding = NewLinter(rule).Lint(presentation).Findings.Single();

        using var document = JsonDocument.Parse(finding.ToJson(s_registry));
        JsonElement root = document.RootElement;
        CollectionAssert.AreEqual(s_valueNames, root.GetProperty("values").EnumerateObject().Select(static member => member.Name).ToArray());
        CollectionAssert.AreEqual(s_thresholdNames, root.GetProperty("thresholds").EnumerateObject().Select(static member => member.Name).ToArray());
        Assert.AreEqual(JsonValueKind.Number, root.GetProperty("values").GetProperty("zebra").ValueKind);
        Assert.AreEqual(JsonValueKind.String, root.GetProperty("values").GetProperty("apple").ValueKind);
        Assert.AreEqual(-0.25, root.GetProperty("values").GetProperty("mango").GetDouble());
        Assert.AreEqual(12, root.GetProperty("thresholds").GetProperty("minFontSize").GetDouble());
        StringAssert.Contains(finding.ToJson(s_registry), "\"values\":{\"zebra\":1,\"apple\":\"a\",\"mango\":-0.25,\"count\":3},\"thresholds\":{\"slack\":2,\"minFontSize\":12}");
    }

    [TestMethod]
    public void ToJson_OfAFindingWithoutValues_WritesEmptyObjectsAndAnEmptyArray()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule rule = new(WarningRule, LintRuleTarget.Slide, static context => context.Report(ElementRef.Of(context.Slide)));

        string json = NewLinter(rule).Lint(presentation).Findings.Single().ToJson(s_registry);

        Assert.EndsWith(""","values":{},"thresholds":{},"suggestedOps":[]}""", json);
    }

    // ---- Suggested operations ----

    [TestMethod]
    public void ToJson_WritesSuggestedOperationsInTheFormOfARequest()
    {
        using Presentation presentation = NewDeck(1);
        DeckOperation[] operations =
        [
            new RenameLabelOperation { Id = "fix1", Target = "slide:256/shape:2", Name = "Body" },
            new MoveLabelOperation { Target = "slide:256/shape:2", Index = 0, As = "moved" },
        ];

        LintFinding finding = FindingWithOperations(presentation, operations);

        using var document = JsonDocument.Parse(finding.ToJson(s_registry));
        JsonElement ops = document.RootElement.GetProperty("suggestedOps");
        Assert.AreEqual(2, ops.GetArrayLength());
        Assert.AreEqual("renameLabel", ops[0].GetProperty("op").GetString());
        Assert.AreEqual("fix1", ops[0].GetProperty("id").GetString());
        Assert.AreEqual("slide:256/shape:2", ops[0].GetProperty("target").GetString());
        Assert.AreEqual("Body", ops[0].GetProperty("name").GetString());
        Assert.AreEqual("moveLabel", ops[1].GetProperty("op").GetString());
        Assert.AreEqual("moved", ops[1].GetProperty("as").GetString());
        Assert.AreEqual(0, ops[1].GetProperty("index").GetInt32());

        // Members that are not set are left out, as in a request.
        Assert.IsFalse(ops[1].TryGetProperty("id", out _));
    }

    [TestMethod]
    public void ToJson_SuggestedOperations_ReadBackAsTheOpsOfARequest()
    {
        using Presentation presentation = NewDeck(1);
        DeckOperation[] operations =
        [
            new RenameLabelOperation { Id = "fix1", Target = "slide:256/shape:2", Name = "Body" },
            new MoveLabelOperation { Target = "slide:256/shape:2", Index = 0, As = "moved" },
            new DeleteLabelOperation { Target = "slide:256/shape:2" },
        ];
        string json = FindingWithOperations(presentation, operations).ToJson(s_registry);
        using var document = JsonDocument.Parse(json);

        // What an agent does: take suggestedOps as it is and send it as ops.
        RequestReadResult result = RequestReader.Read("{\"ops\":" + document.RootElement.GetProperty("suggestedOps").GetRawText() + "}", s_registry);

        Assert.IsTrue(result.Succeeded, string.Join(Environment.NewLine, result.Errors.Select(static error => error.Message)));
        CollectionAssert.AreEqual(operations, result.Request!.Operations.ToArray());
    }

    [TestMethod]
    public void ToJson_WithAnOperationTheRegistryDoesNotKnow_NamesTheType()
    {
        using Presentation presentation = NewDeck(1);
        LintFinding finding = FindingWithOperations(presentation, [new UnknownOperation()]);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => finding.ToJson(s_registry));

        Assert.Contains("UnknownOperation", exception.Message);
        Assert.Contains("'unknownFix'", exception.Message);
        LintReport report = NewLinter(Rule(static context => context.Report(ElementRef.Of(context.Slide), suggestedOps: [new UnknownOperation()]))).Lint(presentation);
        _ = Assert.ThrowsExactly<ArgumentException>(() => report.ToJson(s_registry));
    }

    // ---- Text and numbers ----

    [TestMethod]
    public void ToJson_EscapesDocumentTextLikeADeckView()
    {
        using Presentation presentation = NewDeck(1);
        const string Text = "a<b>&c \u202Efdp \u6F22\u5B57 \U0001F600 end";
        LintFinding finding = NewLinter(
            Rule(static context => context.Report(ElementRef.Of(context.Slide), values: [new LintValue("text", Text)]))).Lint(presentation).Findings.Single();

        string json = finding.ToJson(s_registry);

        // The HTML-sensitive characters, the bidirectional override and the emoji are escapes; the letters of a script stay readable.
        Assert.DoesNotContain("<", json);
        Assert.DoesNotContain(">", json);
        Assert.DoesNotContain("&", json);
        Assert.DoesNotContain("\u202E", json);
        Assert.DoesNotContain("\U0001F600", json);
        Assert.Contains("\\u003C", json);
        Assert.Contains("\\u202E", json);
        Assert.Contains("\u6F22\u5B57", json);
        using var document = JsonDocument.Parse(json);
        Assert.AreEqual(finding.Values[0].Text, document.RootElement.GetProperty("values").GetProperty("text").GetString());
    }

    [TestMethod]
    public void ToJson_WritesNumbersWithoutACulture()
    {
        using Presentation presentation = NewDeck(1);
        LintFinding finding = NewLinter(
            Rule(static context => context.Report(ElementRef.Of(context.Slide), values: [new("a", 1234.5), new("b", 0.000001), new("c", 1e21), new("d", -0.0), new("e", 100)])))
            .Lint(presentation).Findings.Single();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The tests run without ICU, so the cultures are made: a comma as the decimal separator and a real minus sign.
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            comma.NumberFormat.NumberGroupSeparator = ".";
            comma.NumberFormat.NegativeSign = "\u2212";
            comma.NumberFormat.PositiveSign = "\uFF0B";
            comma.NumberFormat.NaNSymbol = "nicht";
            string[] results = [.. new[] { CultureInfo.InvariantCulture, comma }.Select(culture =>
            {
                CultureInfo.CurrentCulture = culture;
                return finding.ToJson(s_registry);
            })];

            Assert.AreEqual(results[0], results[1]);
            Assert.Contains("\"values\":{\"a\":1234.5,\"b\":1E-06,\"c\":1E+21,\"d\":0,\"e\":100}", results[0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
    // ---- Order ----

    [TestMethod]
    public void ToJson_OfAReport_WritesFindingsInSlideRefAndRuleOrderWhateverTheRegistrationOrder()
    {
        using Presentation presentation = NewDeck(0);

        // The slide with the larger ID comes first in the deck; shape:4 comes before shape:10.
        var first = new Slide(presentation);
        presentation.PageIds.AssignNewId(first);
        _ = RefFixtures.AddSlide(presentation);
        presentation.Slides.AttachLast(first);
        Shape[] shapes = [.. Enumerable.Range(0, 10).Select(_ => RefFixtures.AddTextShape(first))];
        FakeRule[] rules =
        [
            Rule(
                static context => context.Report(ElementRef.Of(context.Slide)),
                WarningRule),
            new(
                InfoRule,
                LintRuleTarget.Slide,
                context =>
                {
                    if (context.Slide == first)
                    {
                        context.Report(ElementRef.Of(shapes[8]));
                        context.Report(ElementRef.Of(shapes[0]));
                    }

                    context.Report(ElementRef.Of(context.Slide));
                }),
        ];

        string json = NewLinter(rules).Lint(presentation).ToJson(s_registry);
        string reversed = NewLinter([.. rules.Reverse()]).Lint(presentation).ToJson(s_registry);

        using var document = JsonDocument.Parse(json);
        CollectionAssert.AreEqual(
            new[]
            {
                "PSL3801 slide:257",
                "PSL3803 slide:257",
                "PSL3801 slide:256",
                "PSL3803 slide:256",
                "PSL3803 slide:256/shape:" + RefFixtures.Id(shapes[0].Id),
                "PSL3803 slide:256/shape:" + RefFixtures.Id(shapes[8].Id),
            },
            document.RootElement.GetProperty("findings").EnumerateArray().Select(static item => item.GetProperty("ruleId").GetString() + " " + item.GetProperty("ref").GetString()).ToArray());
        Assert.AreEqual(json, reversed);
    }

    // ---- Reports ----

    [TestMethod]
    public void ToJson_OfAReport_WritesLayoutFindingsNotesAndTheVersionLast()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule layoutRule = new(LayoutRule, LintRuleTarget.Slide, static _ => Assert.Fail("The rule needs layout."), requiresLayout: true);
        FakeRule slideRule = new(WarningRule, LintRuleTarget.Slide, static context => context.Report(ElementRef.Of(context.Slide)));
        LintReport report = NewLinter(layoutRule, slideRule).Lint(presentation);

        string json = report.ToJson(s_registry);

        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        CollectionAssert.AreEqual(s_reportMembers, root.EnumerateObject().Select(static member => member.Name).ToArray());
        Assert.AreEqual("unavailable", root.GetProperty("layout").GetString());
        Assert.AreEqual(presentation.Version, root.GetProperty("version").GetInt64());
        Assert.AreEqual(1, root.GetProperty("findings").GetArrayLength());
        Assert.AreEqual(report.Findings[0].ToJson(s_registry), root.GetProperty("findings")[0].GetRawText());
        JsonElement note = root.GetProperty("notes").EnumerateArray().Single();
        CollectionAssert.AreEqual(s_noteMembers, note.EnumerateObject().Select(static member => member.Name).ToArray());
        Assert.AreEqual("layoutUnavailable", note.GetProperty("kind").GetString());
        Assert.AreEqual(LayoutRule, note.GetProperty("ruleId").GetString());
        Assert.AreEqual(JsonValueKind.Null, note.GetProperty("ref").ValueKind);
        Assert.AreEqual(report.Notes[0].Message, note.GetProperty("message").GetString());
    }

    [TestMethod]
    public void ToJson_OfAReportWithLayout_SaysAvailable()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule layoutRule = new(LayoutRule, LintRuleTarget.Slide, static context => context.Report(ElementRef.Of(context.Slide)), requiresLayout: true);
        LintRuleRegistry registry = new LintRuleRegistryBuilder().Add(new FakeModule("layout", [layoutRule], providesLayout: true)).Build();

        string json = new DeckLinter(registry).Lint(presentation).ToJson(s_registry);

        Assert.StartsWith("{\"layout\":\"available\",\"findings\":[{\"ruleId\":\"PSL3820\",\"severity\":\"error\"", json);
        Assert.EndsWith(",\"notes\":[],\"version\":" + presentation.Version.ToString(CultureInfo.InvariantCulture) + "}", json);
    }

    [TestMethod]
    public void ToJson_OfAReport_WritesNoteKindsAndRefsButNotTheExceptionOfAFailedRule()
    {
        using Presentation presentation = NewDeck(1);
        FakeRule failing = new(WarningRule, LintRuleTarget.Slide, static _ => throw new InvalidOperationException("secret document text"));
        LintOptions options = LintOptions.Default with { Scope = [ElementRef.Parse("slide:999")] };

        string failed = NewLinter(failing).Lint(presentation).ToJson(s_registry);
        string scoped = NewLinter(failing).Lint(presentation, options).ToJson(s_registry);

        Assert.DoesNotContain("secret document text", failed);
        using var failedDocument = JsonDocument.Parse(failed);
        JsonElement failure = failedDocument.RootElement.GetProperty("notes").EnumerateArray().Single();
        Assert.AreEqual("ruleFailed", failure.GetProperty("kind").GetString());
        Assert.AreEqual(WarningRule, failure.GetProperty("ruleId").GetString());
        Assert.AreEqual("slide:256", failure.GetProperty("ref").GetString());
        Assert.Contains("InvalidOperationException", failure.GetProperty("message").GetString()!);
        using var scopedDocument = JsonDocument.Parse(scoped);
        JsonElement missing = scopedDocument.RootElement.GetProperty("notes").EnumerateArray().Single();
        Assert.AreEqual("scopeNotFound", missing.GetProperty("kind").GetString());
        Assert.AreEqual(JsonValueKind.Null, missing.GetProperty("ruleId").ValueKind);
        Assert.AreEqual("slide:999", missing.GetProperty("ref").GetString());
    }

    [TestMethod]
    public void ToJson_OfTheSameReport_GivesTheSameTextOnEveryCall()
    {
        using Presentation presentation = NewDeck(2);
        LintReport report = NewLinter(Rule(static context => context.Report(ElementRef.Of(context.Slide), values: [new("n", 2.5)]))).Lint(presentation);

        string once = report.ToJson(s_registry);

        Assert.AreEqual(once, report.ToJson(s_registry));
        Assert.AreEqual(once, report.ToJson(new OperationRegistryBuilder().Add(new LabelModule()).Build()));
        Assert.AreEqual(once.Length, Encoding.UTF8.GetByteCount(once), "The output is ASCII only here, so every character is one byte.");
    }

    [TestMethod]
    public void ToJson_WithoutARegistry_IsRefused()
    {
        using Presentation presentation = NewDeck(1);
        LintReport report = NewLinter(Rule(static context => context.Report(ElementRef.Of(context.Slide)))).Lint(presentation);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => report.ToJson(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => report.Findings[0].ToJson(null!));
    }

    // ---- Fixtures ----

    private static Presentation NewDeck(int slides)
    {
        Presentation presentation = RefFixtures.NewPresentation();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = RefFixtures.AddSlide(presentation);
            _ = RefFixtures.AddTextShape(slide);
        }

        return presentation;
    }

    private static LintFinding FontFinding(Presentation presentation, double fontSize, string family)
    {
        FakeRule rule = new(
            FontRule,
            LintRuleTarget.Slide,
            context => context.Report(
                ElementRef.Of(context.Slide.Shapes.Shapes[0]),
                "The text has {fontSize} pt in {family}, below {minFontSize} pt.",
                [new("fontSize", fontSize), new("family", family)]),
            thresholds: [new LintThreshold("minFontSize", 12, 1, 100, "The smallest size, in points."), new LintThreshold("slack", 0, 0, 1, "The tolerance, in points.")]);
        LintFinding finding = NewLinter(rule).Lint(presentation).Findings.Single();
        Assert.StartsWith(FontTemplate, finding.Message);
        return finding;
    }

    private static LintFinding FindingWithOperations(Presentation presentation, DeckOperation[] operations)
    {
        return NewLinter(Rule(context => context.Report(ElementRef.Of(context.Slide.Shapes.Shapes[0]), suggestedOps: operations))).Lint(presentation).Findings.Single();
    }

    private static FakeRule Rule(Action<LintContext> check, string id = WarningRule)
    {
        return new FakeRule(id, LintRuleTarget.Slide, check);
    }

    private static DeckLinter NewLinter(params ILintRule[] rules)
    {
        // One module per rule, so that the order of the rules is the registration order of modules too.
        var builder = new LintRuleRegistryBuilder();
        for (int i = 0; i < rules.Length; i++)
        {
            _ = builder.Add(new FakeModule("module" + i.ToString(CultureInfo.InvariantCulture), [rules[i]]));
        }

        return new DeckLinter(builder.Build());
    }

    private sealed class FakeRule(
        string id,
        LintRuleTarget target,
        Action<LintContext> check,
        IReadOnlyList<LintThreshold>? thresholds = null,
        bool requiresLayout = false) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(id, target, thresholds, requiresLayout);

        public void Check(LintContext context)
        {
            check(context);
        }
    }

    private sealed class FakeModule(string name, IReadOnlyList<ILintRule> rules, bool providesLayout = false) : ILintRuleModule
    {
        public string Name { get; } = name;

        public IReadOnlyList<ILintRule> Rules { get; } = rules;

        public bool ProvidesLayout { get; } = providesLayout;
    }

    private sealed record UnknownOperation() : DeckOperation("unknownFix");
}
