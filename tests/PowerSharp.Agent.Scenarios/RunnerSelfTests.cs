// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agent.Scenarios;

/// <summary>Tests of the scenario format and runner themselves (T38.15.01): what they accept, and that a failure names its step, its operation and the difference.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
public sealed class RunnerSelfTests
{
    private const string AddSlide = """{ "do": "apply", "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "First" } } ], "bind": { "slide": { "at": "/operations/0/created/0" } } }""";

    [TestMethod]
    [Requirement("TR-AIX-005")]
    public void Run_EveryKindOfStep_Passes()
    {
        ScenarioReport report = Run(
            AddSlide,
            """{ "do": "describe", "expect": [ { "at": "/deck/slides/0/title", "equals": "First" } ], "bind": { "title": { "at": "/deck/slides/0/shapes/0/ref" } } }""",
            """{ "do": "checkpoint", "name": "one" }""",
            """{ "do": "apply", "ops": [ { "op": "setText", "target": "${title}", "text": "Second" } ] }""",
            """{ "do": "lint", "rules": [ "PSL3801" ], "expect": [ { "at": "/findings", "count": 0 } ] }""",
            """{ "do": "render", "slide": "${slide}", "expect": [ { "at": "/marks/entries", "contains": { "ref": "${title}" } } ] }""",
            """{ "do": "undo", "to": "one", "expect": [ { "at": "/batches", "equals": 1 } ] }""",
            """{ "do": "redo" }""",
            """{ "do": "apply", "ops": [ { "op": "setText", "target": "${title}", "text": " " } ] }""",
            """{ "do": "undo" }""",
            """{ "do": "reopen" }""",
            """{ "do": "describe", "expect": [ { "ref": "${title}/text", "at": "/paragraphs/0/text", "equals": "Second" } ] }""");

        Assert.IsTrue(report.Succeeded, report.ToString());
        Assert.AreEqual(13, report.PassedSteps);
    }

    [TestMethod]
    public void Run_AssertionFails_ReportsTheStepTheOperationAndTheDifference()
    {
        ScenarioReport report = Run(
            AddSlide,
            """{ "do": "apply", "ops": [ { "op": "setText", "target": "${slide}/shape:2", "text": "Second" } ] }""",
            """{ "do": "describe", "note": "The title is new", "expect": [ { "at": "/deck/slides/0/title", "equals": "Third" }, { "at": "/deck/slides", "count": 1 }, { "at": "/deck/slides", "count": 2 } ] }""",
            """{ "do": "undo" }""");

        Assert.IsFalse(report.Succeeded);
        Assert.AreEqual(3, report.PassedSteps, "The start and two steps passed, and the last step did not run.");
        Assert.AreEqual(2, report.Failure!.Step.Index);
        CollectionAssert.AreEqual((string[])["0 setText Applied"], report.Failure.Operations.ToArray());
        Assert.HasCount(2, report.Failure.Messages, "Every assertion of the step is checked.");
        string text = report.ToString();
        Assert.Contains("step 3 (describe, The title is new) failed", text);
        Assert.Contains("/steps/2/expect/0", text);
        Assert.Contains("-\"Third\"", text);
        Assert.Contains("+\"Second\"", text);
        Assert.Contains("The last batch changed", text);
        Assert.Contains("\"First\"", text, "The change of the batch shows the text before.");
    }

    [TestMethod]
    [Requirement("FR-TST-415")]
    [DataRow("""{ "op": "setText", "target": "${slide}/shape:2", "words": "Second" }""", "setText", "/ops/0/words", DisplayName = "member that the schema does not have")]
    [DataRow("""{ "op": "writeText", "target": "${slide}/shape:2" }""", "writeText", "/ops/0/op", DisplayName = "operation that does not exist")]
    [DataRow("""{ "op": "setText", "target": "${slide}/shape:99", "text": "Second" }""", "PSA3803", "/ops/0/target", DisplayName = "target that does not exist")]
    public void Run_BatchIsRejected_ReportsTheOperationAndThePlace(string operation, string name, string place)
    {
        ScenarioReport report = Run(AddSlide, """{ "do": "apply", "ops": [ """ + operation + " ] }");

        Assert.AreEqual(1, report.Failure?.Step.Index);
        string text = report.ToString();
        Assert.Contains("The batch was rejected, but applied was expected.", text);
        Assert.Contains(name, text);
        Assert.Contains(place, text);
    }

    [TestMethod]
    [DataRow("""{ "do": "fix", "rule": "PSL3801" }""", "finds nothing", DisplayName = "fix without a finding")]
    [DataRow("""{ "do": "fix", "rule": "PSL4001", "brandKit": {} }""", "finds nothing", DisplayName = "fix with a brand kit that the deck keeps")]
    [DataRow("""{ "do": "fix", "rule": "PSL4001", "brandKit": { "palette": [ 1 ] } }""", null, DisplayName = "fix with an invalid brand kit")]
    [DataRow("""{ "do": "fix", "rule": "PSL4001", "brandKit": {}, "scope": [ "slide:256" ] }""", null, DisplayName = "fix with a brand kit and a scope")]
    [DataRow("""{ "do": "fix", "rule": "PSL4001", "brandKit": {}, "targetFormats": [ "odp" ] }""", null, DisplayName = "fix with a brand kit and a target format")]
    [DataRow("""{ "do": "lint", "targetFormats": [ "odt" ] }""", null, DisplayName = "lint for an unknown target format")]
    [DataRow("""{ "do": "undo", "to": "none" }""", null, DisplayName = "undo to an unknown checkpoint")]
    [DataRow("""{ "do": "redo" }""", "nothing to redo", DisplayName = "redo without an undo")]
    [DataRow("""{ "do": "render", "slide": "slide:999" }""", "slide:999", DisplayName = "render of an unknown slide")]
    public void Run_StepCannotDoItsWork_FailsAtThatStep(string step, string? message)
    {
        if (message is null)
        {
            Assert.Throws<ScenarioFormatException>(() => Run(AddSlide, step));
            return;
        }

        ScenarioReport report = Run(AddSlide, step);

        Assert.AreEqual(1, report.Failure?.Step.Index);
        Assert.Contains(message, report.ToString());
    }

    [TestMethod]
    public void Run_FindingWithoutSuggestion_FailsTheFix()
    {
        ScenarioReport report = Run(
            """{ "do": "apply", "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" } } ] }""",
            """{ "do": "fix", "rule": "PSL3801" }""");

        Assert.AreEqual(1, report.Failure?.Step.Index);
        Assert.Contains("suggests no operation", report.ToString());
    }

    [TestMethod]
    [DataRow("""{ "at": "/deck/slides", "where": { "title": "First" }, "count": 1 }""", true)]
    [DataRow("""{ "at": "/deck/slides", "where": { "title": "First" }, "get": "/index", "equals": 0 }""", true)]
    [DataRow("""{ "at": "/deck/slides", "where": { "title": "Second" }, "exists": false }""", true)]
    [DataRow("""{ "at": "/deck/slides", "where": { "title": "Second" }, "exists": true }""", false)]
    [DataRow("""{ "at": "/deck/slides", "where": { "title": "Second" }, "get": "/index", "equals": 0 }""", false)]
    [DataRow("""{ "at": "/deck/slides", "contains": { "title": "First", "layout": { "type": "titleOnly" } } }""", true)]
    [DataRow("""{ "at": "/deck/slides/0/title", "contains": "irs" }""", true)]
    [DataRow("""{ "at": "/deck/slides/0/title", "contains": "irst " }""", false)]
    [DataRow("""{ "at": "/deck/slideCount", "atLeast": 1 }""", true)]
    [DataRow("""{ "at": "/deck/slideCount", "atMost": 0 }""", false)]
    [DataRow("""{ "at": "/deck/slides/0/title", "atMost": 5 }""", false)]
    [DataRow("""{ "at": "/deck/slides/7", "exists": false }""", true)]
    [DataRow("""{ "at": "/deck/slides/7", "equals": null }""", false)]
    [DataRow("""{ "at": "/deck/slideCount", "count": 1 }""", false)]
    [DataRow("""{ "ref": "${slide}", "at": "/title", "equals": "First" }""", true)]
    [DataRow("""{ "ref": "slide:999", "exists": false }""", true)]
    public void Check_Assertion_HoldsOrFails(string assertion, bool holds)
    {
        ScenarioReport report = Run(AddSlide, """{ "do": "describe", "expect": [ """ + assertion + " ] }");

        Assert.AreEqual(holds, report.Succeeded, report.ToString());
    }

    [TestMethod]
    [DataRow("""{ "do": "describe", "expects": [] }""", "/steps/0/expects", DisplayName = "misspelt member")]
    [DataRow("""{ "do": "delete" }""", "/steps/0/do", DisplayName = "unknown step")]
    [DataRow("""{ "do": "start" }""", "/steps/0/do", DisplayName = "start as a step")]
    [DataRow("""{ "do": "describe", "expect": [ { "at": "/deck" } ] }""", "/steps/0/expect/0", DisplayName = "assertion without a test")]
    [DataRow("""{ "do": "describe", "expect": [ { "at": "/deck", "exists": true, "count": 1 } ] }""", "/steps/0/expect/0", DisplayName = "assertion with two tests")]
    [DataRow("""{ "do": "describe", "detail": "${level}" }""", "/steps/0/detail", DisplayName = "name that nothing binds")]
    [DataRow("""{ "do": "describe", "detail": "everything" }""", "/steps/0/detail", DisplayName = "unknown detail")]
    [DataRow("""{ "do": "describe", "do": "lint" }""", "/", DisplayName = "member given twice")]
    public void Run_ScriptIsNotWellFormed_ThrowsWithThePlace(string step, string place)
    {
        ScenarioFormatException exception = Assert.Throws<ScenarioFormatException>(() => Run(step));

        Assert.StartsWith(place + ": ", exception.Message);
    }

    [TestMethod]
    [DataRow("""{ "schemaVersion": 2, "id": "x", "goal": "g", "start": { "empty": {} }, "steps": [ { "do": "redo" } ] }""", "/schemaVersion")]
    [DataRow("""{ "schemaVersion": 1, "goal": "g", "start": { "empty": {} }, "steps": [ { "do": "redo" } ] }""", "/id")]
    [DataRow("""{ "schemaVersion": 1, "id": "x", "goal": "g", "steps": [ { "do": "redo" } ] }""", "/start")]
    [DataRow("""{ "schemaVersion": 1, "id": "x", "goal": "g", "start": { "empty": {} }, "steps": [] }""", "/steps")]
    [DataRow("""[]""", "/")]
    [DataRow("""{""", "/")]
    public void Parse_FileIsNotAScenario_ThrowsWithThePlace(string json, string place)
    {
        ScenarioFormatException exception = Assert.Throws<ScenarioFormatException>(() => Scenario.Parse(json));

        Assert.StartsWith(place + ": ", exception.Message);
    }

    [TestMethod]
    [DataRow("""{ "empty": {}, "deck": "x" }""")]
    [DataRow("""{ }""")]
    [DataRow("""{ "deck": "no such deck" }""")]
    [DataRow("""{ "outline": { "slides": [ { "kind": "nothing" } ] } }""")]
    public void Run_StartIsNotWellFormed_Throws(string start)
    {
        Assert.Throws<ScenarioFormatException>(() => ScenarioRunner.Run(Scenario.Parse(Text(start, """{ "do": "redo" }"""))));
    }

    [TestMethod]
    public void Run_SameScenarioTwice_GivesTheSameReport()
    {
        // The assertion fails with the whole view, so that the texts hold everything that the run read, the version tag included.
        string everything = """{ "do": "describe", "detail": "full", "expect": [ { "equals": null } ] }""";

        Assert.AreEqual(Run(AddSlide, everything).ToString(), Run(AddSlide, everything).ToString());
    }

    private static ScenarioReport Run(params string[] steps)
    {
        return ScenarioRunner.Run(Scenario.Parse(Text("""{ "empty": {} }""", steps)));
    }

    private static string Text(string start, params string[] steps)
    {
        return """{ "schemaVersion": 1, "id": "self-test", "goal": "Test the runner.", "start": """ + start + """, "steps": [ """ + string.Join(", ", steps) + " ] }";
    }
}
