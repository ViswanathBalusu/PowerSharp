// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// The element ref grammar, parser and formatter (T38.01.01, spec 38 section 4.1): every production parses and formats canonically, malformed
/// input fails at the right position, and parse and format round-trip on generated refs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-001")]
[Requirement("FR-AIX-210")]
public sealed class RefParserTests
{
    // One sample of every step of the grammar, under a parent where the area chapter places it. Indexed by RefStepKind.
    private static readonly string[] s_stepSamples =
    [
        "shape:4", "text", "para:1", "run:0", "math:0", "cell:r0c2", "chart", "series:1", "point:4", "axis:category", "title", "legend",
        "legendEntry:0", "dataLabels", "trendline:0", "errorBars:x", "plotArea", "dataTable", "floor", "backWall", "sideWall", "upBars",
        "downBars", "workbook", "sheet:0", "node:4", "transition", "timing", "main", "interactive:0", "effect:2", "control:5", "caption:0",
        "bookmark:0", "trace:0", "zoomItem:0", "comment:3",
    ];

    private static readonly string[] s_cultures = ["ar-SA", "fa-IR", "hi-IN", "th-TH-u-nu-thai", "tr-TR"];

    private static ElementRef ParseValid(string text)
    {
        Assert.IsTrue(ElementRef.TryParse(text, out ElementRef? value, out RefSyntaxError? error), text + ": " + error);
        Assert.IsNull(error);
        return value;
    }

    private static void AssertRoundTrip(string text)
    {
        ElementRef value = ParseValid(text);

        Assert.AreEqual(text, value.ToString());
        Assert.AreEqual(value, ElementRef.Parse(value.ToString()));
        Assert.AreEqual(value, ElementRef.Parse(text.AsSpan()));
        Assert.AreEqual(value, new ElementRef(value.Scope, [.. value.Steps]).WithRange(value.Range), "Rebuilt from its parts.");
        Assert.AreEqual(text, new ElementRef(value.Scope, [.. value.Steps]).WithRange(value.Range).ToString(), "Formatted from its parts.");
    }

    // ------------------------------------------------------------------ scopes

    [TestMethod]
    [DataRow("deck", RefScopeKind.Deck, 0u, null)]
    [DataRow("slide:257", RefScopeKind.Slide, 257u, null)]
    [DataRow("layout:2147483649", RefScopeKind.Layout, 2147483649u, null)]
    [DataRow("master:2147483648", RefScopeKind.Master, 2147483648u, null)]
    [DataRow("notes:257", RefScopeKind.Notes, 257u, null)]
    [DataRow("notesMaster", RefScopeKind.NotesMaster, 0u, null)]
    [DataRow("handoutMaster", RefScopeKind.HandoutMaster, 0u, null)]
    [DataRow("section:0", RefScopeKind.Section, 0u, null)]
    [DataRow("image:1a2b3c4d", RefScopeKind.Image, 0u, "1a2b3c4d")]
    [DataRow("image:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", RefScopeKind.Image, 0u, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [DataRow("theme:Office", RefScopeKind.Theme, 0u, "Office")]
    [DataRow("theme:Office_Theme-2.1", RefScopeKind.Theme, 0u, "Office_Theme-2.1")]
    [DataRow("slide:4294967295", RefScopeKind.Slide, uint.MaxValue, null)]
    public void Scope_EveryForm_ParsesAndRoundTrips(string text, RefScopeKind kind, uint id, string? name)
    {
        ElementRef value = ParseValid(text);

        Assert.AreEqual(kind, value.Scope.Kind);
        Assert.AreEqual(id, value.Scope.Id);
        Assert.AreEqual(name, value.Scope.Name);
        Assert.IsEmpty(value.Steps);
        Assert.IsNull(value.Range);
        Assert.AreEqual(text, value.Scope.ToString());
        AssertRoundTrip(text);
    }

    [TestMethod]
    public void Scope_EveryKindHasAFormTest()
    {
        Assert.HasCount(RefGrammar.ScopeKindCount, Enum.GetValues<RefScopeKind>());
    }

    // ------------------------------------------------------------------ steps

    [TestMethod]
    public void Step_EveryKind_ParsesFormatsAndRoundTrips()
    {
        RefStepKind[] kinds = Enum.GetValues<RefStepKind>();
        Assert.HasCount(s_stepSamples.Length, kinds, "Every step kind has a sample.");
        Assert.AreEqual(kinds.Length, RefGrammar.StepKindCount);

        foreach (RefStepKind kind in kinds)
        {
            string sample = s_stepSamples[(int)kind];
            string text = "slide:257/shape:3/" + sample;
            ElementRef value = ParseValid(text);

            RefStep step = value.Steps[^1];
            Assert.AreEqual(kind, step.Kind, sample);
            Assert.AreEqual(sample, step.ToString());
            Assert.StartsWith(step.Name, sample);
            AssertRoundTrip(text);
        }
    }

    [TestMethod]
    [DataRow("shape:4", RefStepKind.Shape, 4u, 0, 0, null)]
    [DataRow("shape:4294967295", RefStepKind.Shape, uint.MaxValue, 0, 0, null)]
    [DataRow("control:0", RefStepKind.Control, 0u, 0, 0, null)]
    [DataRow("comment:12", RefStepKind.Comment, 12u, 0, 0, null)]
    [DataRow("para:2147483647", RefStepKind.Paragraph, 0u, int.MaxValue, 0, null)]
    [DataRow("effect:3", RefStepKind.Effect, 0u, 3, 0, null)]
    [DataRow("cell:r12c3", RefStepKind.Cell, 0u, 12, 3, null)]
    [DataRow("cell:r0c0", RefStepKind.Cell, 0u, 0, 0, null)]
    [DataRow("axis:secondaryValue", RefStepKind.Axis, 0u, 0, 0, "secondaryValue")]
    [DataRow("axis:secondaryCategory", RefStepKind.Axis, 0u, 0, 0, "secondaryCategory")]
    [DataRow("axis:series", RefStepKind.Axis, 0u, 0, 0, "series")]
    [DataRow("axis:value", RefStepKind.Axis, 0u, 0, 0, "value")]
    [DataRow("errorBars:y", RefStepKind.ErrorBars, 0u, 0, 0, "y")]
    [DataRow("node:1203994717", RefStepKind.Node, 0u, 0, 0, "1203994717")]
    [DataRow("node:{5A2E7C1B-03F4-4D8E-9A61-2B7F0C3D4E5F}", RefStepKind.Node, 0u, 0, 0, "{5A2E7C1B-03F4-4D8E-9A61-2B7F0C3D4E5F}")]
    [DataRow("node:007", RefStepKind.Node, 0u, 0, 0, "007")]
    [DataRow("text", RefStepKind.Text, 0u, 0, 0, null)]
    public void Step_Arguments_AreReadIntoTheirProperties(string sample, RefStepKind kind, uint id, int index, int column, string? key)
    {
        RefStep step = ParseValid("slide:257/shape:3/" + sample).Steps[^1];

        Assert.AreEqual(kind, step.Kind);
        Assert.AreEqual(id, step.Id);
        Assert.AreEqual(index, step.Index);
        Assert.AreEqual(column, step.Column);
        Assert.AreEqual(key, step.Key);
    }

    [TestMethod]
    public void Step_FixedVocabulary_IsNotAllocatedPerParse()
    {
        RefStep first = ParseValid("slide:1/shape:2/chart/axis:secondaryValue").Steps[^1];
        RefStep second = ParseValid("slide:9/shape:8/chart/axis:secondaryValue").Steps[^1];

        Assert.AreSame(first.Key, second.Key);
    }

    // ------------------------------------------------------------------ the examples of the chapters

    [TestMethod]
    [DataRow("slide:257/shape:4/text/para:1")]
    [DataRow("slide:257/shape:9/cell:r0c2")]
    [DataRow("slide:258/shape:3/chart/series:1/point:4")]
    [DataRow("slide:257/shape:4/text@10..25")]
    [DataRow("slide:257/shape:4/text/para:1@3..8")]
    [DataRow("slide:257/shape:12")]
    [DataRow("slide:258/shape:3/chart/axis:secondaryValue/title")]
    [DataRow("slide:258/shape:3/chart/workbook/sheet:0/cell:r1c2")]
    [DataRow("slide:257/shape:6/node:4")]
    [DataRow("slide:257/shape:6/node:1203994717/text/para:0/run:1")]
    [DataRow("slide:257/shape:4/text/para:0/math:0")]
    [DataRow("slide:257/timing/main/effect:2")]
    [DataRow("slide:257/timing/interactive:0/effect:1")]
    [DataRow("slide:257/timing/node:12")]
    [DataRow("slide:257/transition")]
    [DataRow("layout:2147483649/transition")]
    [DataRow("notes:257/shape:2/text")]
    [DataRow("slide:257/comment:3")]
    [DataRow("slide:257/shape:5/bookmark:1")]
    [DataRow("slide:257/shape:4/text@0..0")]
    [DataRow("deck@0..2147483647")]
    public void Examples_OfTheChapters_ParseAndRoundTrip(string text)
    {
        AssertRoundTrip(text);
    }

    [TestMethod]
    public void Example_HasScopeStepsAndRange()
    {
        ElementRef value = ParseValid("slide:257/shape:4/text/para:1@3..8");

        Assert.AreEqual(RefScope.Slide(257), value.Scope);
        CollectionAssert.AreEqual(new[] { RefStep.Shape(4), RefStep.Text, RefStep.Paragraph(1) }, value.Steps.ToArray());
        Assert.AreEqual(new RefRange(3, 8), value.Range);
        Assert.AreEqual(5, value.Range!.Value.Length);
    }

    // ------------------------------------------------------------------ malformed input

    [TestMethod]
    [DataRow("", 0, "empty")]
    [DataRow(" deck", 0, "expected a scope")]
    [DataRow("Deck", 0, "unknown scope 'Deck'")]
    [DataRow("page:1", 0, "unknown scope 'page'")]
    [DataRow("slide", 5, "expected ':' and the id after 'slide'")]
    [DataRow("slide:", 6, "expected the slide id as decimal digits, but the ref ends")]
    [DataRow("slide:01", 6, "leading zero")]
    [DataRow("slide:0", -1, null)]
    [DataRow("slide:4294967296", 6, "greater than 4294967295")]
    [DataRow("slide:99999999999999999999", 6, "greater than 4294967295")]
    [DataRow("slide:-1", 6, "found '-'")]
    [DataRow("slide:+1", 6, "found '+'")]
    [DataRow("slide:1.0", 7, "expected '/'")]
    [DataRow("slide: 1", 6, "found ' '")]
    [DataRow("deck:1", 4, "takes no argument")]
    [DataRow("notesMaster:1", 11, "takes no argument")]
    [DataRow("deck/", 5, "expected a step name")]
    [DataRow("slide:1/", 8, "expected a step name after '/', but the ref ends")]
    [DataRow("slide:1//shape:1", 8, "expected a step name")]
    [DataRow("slide:1/shape", 13, "expected ':' and the id after 'shape'")]
    [DataRow("slide:1/Shape:1", 8, "unknown step 'Shape'")]
    [DataRow("slide:1/paragraph:1", 8, "unknown step 'paragraph'")]
    [DataRow("slide:1/shape:4/text:1", 20, "takes no argument")]
    [DataRow("slide:1/shape:4 ", 15, "expected '/'")]
    [DataRow("slide:1/shape:4/", 16, "expected a step name")]
    [DataRow("slide:1/para:2147483648", 13, "greater than 2147483647")]
    [DataRow("slide:1/para:00", 13, "leading zero")]
    [DataRow("slide:1/shape:9/cell:0c2", 21, "expected 'r'")]
    [DataRow("slide:1/shape:9/cell:r0", 23, "expected 'c'")]
    [DataRow("slide:1/shape:9/cell:r0c", 24, "cell column")]
    [DataRow("slide:1/shape:9/cell:R0C2", 21, "expected 'r'")]
    [DataRow("slide:1/shape:9/cell:r01c2", 22, "leading zero")]
    [DataRow("slide:1/shape:3/chart/axis:primary", 27, "unknown axis 'primary'")]
    [DataRow("slide:1/shape:3/chart/axis:", 27, "expected an axis name")]
    [DataRow("slide:1/shape:3/chart/axis:Value", 27, "unknown axis")]
    [DataRow("slide:1/shape:3/chart/series:0/errorBars:z", 41, "x or y")]
    [DataRow("slide:1/shape:3/chart/series:0/errorBars:X", 41, "x or y")]
    [DataRow("slide:1/shape:6/node:", 21, "node key")]
    [DataRow("slide:1/shape:6/node:a b", 22, "expected '/'")]
    [DataRow("slide:1/shape:4/text@", 21, "range start")]
    [DataRow("slide:1/shape:4/text@1", 22, "'..'")]
    [DataRow("slide:1/shape:4/text@1.", 23, "'..'")]
    [DataRow("slide:1/shape:4/text@1...2", 24, "range end")]
    [DataRow("slide:1/shape:4/text@-1..2", 21, "range start")]
    [DataRow("slide:1/shape:4/text@5..4", 24, "before its start")]
    [DataRow("slide:1/shape:4/text@1..2/para:0", 25, "end of the ref after the range")]
    [DataRow("slide:1/shape:4/text@1..2@3..4", 25, "end of the ref after the range")]
    [DataRow("image:1a2b3c4", 6, "has 7 digits")]
    [DataRow("image:1A2B3C4D", 7, "lowercase")]
    [DataRow("image:1a2b3c4g", 13, "has 'g'")]
    [DataRow("image:", 6, "image hash")]
    [DataRow("theme:", 6, "theme name")]
    [DataRow("theme:Office Theme", 12, "expected '/'")]
    [DataRow("slide#3", 5, "expected ':'")]
    [DataRow("slide:257/shape#2", 15, "expected ':'")]
    [DataRow("slide:257/shape[name=\"Title 1\"]", 15, "expected ':'")]
    [DataRow("slide:１", 6, "decimal digits")]
    [DataRow("slide:1/para:٣", 13, "decimal digits")]
    [DataRow("slide:1\u0000", 7, "\\u0000")]
    [DataRow("slide:1‮", 7, "\\u202E")]
    [DataRow("slide:1/shape:4😀", 15, "found '😀'")]
    public void Malformed_FailsAtThePositionWithAReason(string text, int position, string? reason)
    {
        bool parsed = ElementRef.TryParse(text, out ElementRef? value, out RefSyntaxError? error);

        if (reason is null)
        {
            Assert.IsTrue(parsed, "The control case parses.");
            return;
        }

        Assert.IsFalse(parsed, text);
        Assert.IsNull(value);
        Assert.IsNotNull(error);
        Assert.AreEqual(position, error.Position, error.Message);
        Assert.Contains(reason, error.Message);
        Assert.IsFalse(ElementRef.TryParse(text.AsSpan(), out _), "The span overload agrees.");
        Assert.IsFalse(ElementRef.TryParse(text, out _), "The overload without the error agrees.");
    }

    [TestMethod]
    public void Parse_Malformed_ThrowsFormatExceptionWithThePosition()
    {
        FormatException exception = Assert.Throws<FormatException>(() => ElementRef.Parse("slide:1/shape:x"));
        FormatException spanException = Assert.Throws<FormatException>(() => ElementRef.Parse("slide:1/shape:x".AsSpan()));

        Assert.Contains("position 14", exception.Message);
        Assert.Contains("'slide:1/shape:x'", exception.Message);
        Assert.AreEqual(exception.Message, spanException.Message);
    }

    [TestMethod]
    public void Parse_Null_Throws_AndTryParseFails()
    {
        Assert.Throws<ArgumentNullException>(() => ElementRef.Parse(null!));
        Assert.IsFalse(ElementRef.TryParse((string?)null, out ElementRef? value, out RefSyntaxError? error));
        Assert.IsNull(value);
        Assert.AreEqual(0, error!.Position);
    }

    [TestMethod]
    public void Error_Message_SanitizesHostileText()
    {
        string hostile = "‮slide:1";
        Assert.IsFalse(ElementRef.TryParse(hostile, out _, out RefSyntaxError? error));

        Assert.AreEqual(0, error.Position);
        Assert.DoesNotContain("‮", error.Message);
        Assert.AreEqual("position 0: " + error.Message, error.ToString());

        FormatException exception = Assert.Throws<FormatException>(() => ElementRef.Parse(hostile + new string('x', 500)));
        Assert.DoesNotContain("‮", exception.Message);
        Assert.IsLessThan(400, exception.Message.Length, "The quoted text is truncated.");
    }

    // ------------------------------------------------------------------ canonical text

    [TestMethod]
    public void Parse_KeepsTheInputAsTheCanonicalText()
    {
        string text = "slide:257/shape:4/text/para:1";

        Assert.AreSame(text, ElementRef.Parse(text).ToString());
    }

    [TestMethod]
    public void Format_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in s_cultures)
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                var value = new ElementRef(RefScope.Slide(1234567), RefStep.Shape(890), RefStep.Cell(10, 2));

                Assert.AreEqual("slide:1234567/shape:890/cell:r10c2@1000..2000", value.WithRange(new RefRange(1000, 2000)).ToString(), name);
                Assert.AreEqual(value, ElementRef.Parse("slide:1234567/shape:890/cell:r10c2"), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ------------------------------------------------------------------ properties

    [TestMethod]
    public void RoundTrip_GeneratedRefs_FormatThenParseIsIdentity()
    {
        var random = new Random(3801);
        for (int i = 0; i < 5000; i++)
        {
            ElementRef value = RandomRef(random);
            string text = value.ToString();

            Assert.IsTrue(ElementRef.TryParse(text, out ElementRef? parsed, out RefSyntaxError? error), text + ": " + error);
            Assert.AreEqual(value, parsed, text);
            Assert.AreEqual(value.GetHashCode(), parsed.GetHashCode(), text);
            Assert.AreEqual(value.Scope, parsed.Scope, text);
            CollectionAssert.AreEqual(value.Steps.ToArray(), parsed.Steps.ToArray(), text);
            Assert.AreEqual(value.Range, parsed.Range, text);
            Assert.AreEqual(text, parsed.ToString());
        }
    }

    [TestMethod]
    public void RoundTrip_MutatedText_EitherFailsInsideTheTextOrIsCanonical()
    {
        const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCRSTXY0123456789:/@.-{}_#[]\" é٣";
        var random = new Random(3802);
        int accepted = 0;
        for (int i = 0; i < 20000; i++)
        {
            string text = RandomRef(random).ToString();
            var builder = new System.Text.StringBuilder(text);
            int edits = random.Next(1, 3);
            for (int e = 0; e < edits; e++)
            {
                int at = random.Next(builder.Length + 1);
                switch (random.Next(3))
                {
                    case 0:
                        builder.Insert(at, Alphabet[random.Next(Alphabet.Length)]);
                        break;
                    case 1 when at < builder.Length:
                        builder.Remove(at, 1);
                        break;
                    default:
                        if (at < builder.Length)
                        {
                            builder[at] = Alphabet[random.Next(Alphabet.Length)];
                        }

                        break;
                }
            }

            string mutated = builder.ToString();
            if (ElementRef.TryParse(mutated, out ElementRef? value, out RefSyntaxError? error))
            {
                accepted++;
                Assert.AreEqual(mutated, value.ToString(), "Every accepted text is canonical.");
                Assert.AreEqual(value, ElementRef.Parse(value.ToString()));
            }
            else
            {
                Assert.IsTrue(error.Position >= 0 && error.Position <= mutated.Length, mutated + ": " + error);
                Assert.IsFalse(string.IsNullOrWhiteSpace(error.Message));
            }
        }

        Assert.IsGreaterThan(100, accepted, "The mutations also produce valid refs, so both branches are exercised.");
    }

    private static ElementRef RandomRef(Random random)
    {
        RefScope scope = (RefScopeKind)random.Next(RefGrammar.ScopeKindCount) switch
        {
            RefScopeKind.Deck => RefScope.Deck,
            RefScopeKind.Slide => RefScope.Slide(RandomId(random)),
            RefScopeKind.Layout => RefScope.Layout(RandomId(random)),
            RefScopeKind.Master => RefScope.Master(RandomId(random)),
            RefScopeKind.Notes => RefScope.Notes(RandomId(random)),
            RefScopeKind.NotesMaster => RefScope.NotesMaster,
            RefScopeKind.HandoutMaster => RefScope.HandoutMaster,
            RefScopeKind.Section => RefScope.Section(RandomId(random)),
            RefScopeKind.Image => RefScope.Image(RandomText(random, "0123456789abcdef", random.Next(8, 65))),
            _ => RefScope.Theme(RandomText(random, "abcXYZ019-_.", random.Next(1, 12))),
        };

        var steps = new RefStep[random.Next(0, 7)];
        for (int i = 0; i < steps.Length; i++)
        {
            var kind = (RefStepKind)random.Next(RefGrammar.StepKindCount);
            steps[i] = RefGrammar.FormOf(kind) switch
            {
                RefArgumentForm.None => RefStep.Create(kind),
                RefArgumentForm.Id => RefStep.WithId(kind, RandomId(random)),
                RefArgumentForm.Index => RefStep.WithIndex(kind, RandomIndex(random)),
                RefArgumentForm.Cell => RefStep.Cell(RandomIndex(random), RandomIndex(random)),
                RefArgumentForm.Key => RefStep.WithKey(kind, RandomText(random, "0123456789ABCDEFabcdef-{}", random.Next(1, 40))),
                RefArgumentForm.Axis => RefStep.WithKey(kind, RefGrammar.AxisNames[random.Next(RefGrammar.AxisNames.Length)]),
                _ => RefStep.WithKey(kind, random.Next(2) == 0 ? "x" : "y"),
            };
        }

        var value = new ElementRef(scope, steps);
        if (random.Next(4) == 0)
        {
            int start = RandomIndex(random);
            value = value.WithRange(new RefRange(start, start + random.Next(0, int.MaxValue - start)));
        }

        return value;
    }

    private static uint RandomId(Random random)
    {
        return random.Next(4) switch
        {
            0 => (uint)random.Next(0, 10),
            1 => uint.MaxValue - (uint)random.Next(0, 3),
            _ => (uint)random.NextInt64(0, (long)uint.MaxValue + 1),
        };
    }

    private static int RandomIndex(Random random)
    {
        return random.Next(4) switch
        {
            0 => random.Next(0, 10),
            1 => int.MaxValue - random.Next(0, 3),
            _ => random.Next(),
        };
    }

    private static string RandomText(Random random, string alphabet, int length)
    {
        return string.Create(length, (random, alphabet), static (span, state) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = state.alphabet[state.random.Next(state.alphabet.Length)];
            }
        });
    }
}
