using System.Text.Json;
using PowerSharp.Binding.Expressions;

namespace PowerSharp.Tests.Binding;

/// <summary>Tests of truthiness and <c>#if</c>/<c>else</c> evaluation (T40.06.04, FR-ENH-043).</summary>
[TestClass]
public sealed class TruthinessTests
{
    // ---- Table of JSON values ----

    [TestMethod]
    [DataRow("null")]
    [DataRow("false")]
    [DataRow("0")]
    [DataRow("0.0")]
    [DataRow("0.000")]
    [DataRow("-0")]
    [DataRow("-0.0")]
    [DataRow("0e5")]
    [DataRow("0E-3")]
    [DataRow("\"\"")]
    [DataRow("[]")]
    [DataRow("[ ]")]
    public void IsTrue_FalsyJson_IsFalse(string json)
    {
        using var document = JsonDocument.Parse(json);

        Assert.IsFalse(Truthiness.IsTrue(document.RootElement), json);
        Assert.IsFalse(Truthiness.IsTrue(BindingValue.FromElement(document.RootElement)), json);
    }

    [TestMethod]
    [DataRow("true")]
    [DataRow("1")]
    [DataRow("-1")]
    [DataRow("0.1")]
    [DataRow("-0.001")]
    [DataRow("10")]
    [DataRow("1e-400")]
    [DataRow("1e400")]
    [DataRow("0.0000000000000000000000000000001")]
    [DataRow("\"a\"")]
    [DataRow("\" \"")]
    [DataRow("\"0\"")]
    [DataRow("\"false\"")]
    [DataRow("\"null\"")]
    [DataRow("\"\\u0000\"")]
    [DataRow("[0]")]
    [DataRow("[null]")]
    [DataRow("[[]]")]
    [DataRow("{}")]
    [DataRow("{\"a\":null}")]
    [DataRow("{\"a\":false}")]
    public void IsTrue_TruthyJson_IsTrue(string json)
    {
        using var document = JsonDocument.Parse(json);

        Assert.IsTrue(Truthiness.IsTrue(document.RootElement), json);
        Assert.IsTrue(Truthiness.IsTrue(BindingValue.FromElement(document.RootElement)), json);
    }

    [TestMethod]
    public void IsTrue_Unresolved_IsFalse()
    {
        Assert.IsFalse(Truthiness.IsTrue(BindingValue.Unresolved));
        Assert.IsFalse(Truthiness.IsTrue(default(JsonElement)));
    }

    [TestMethod]
    public void IsTrue_LoopVariables_FollowTheRule()
    {
        Assert.IsFalse(Truthiness.IsTrue(BindingValue.FromIndex(0)));
        Assert.IsTrue(Truthiness.IsTrue(BindingValue.FromIndex(1)));
        Assert.IsTrue(Truthiness.IsTrue(BindingValue.FromIndex(41)));
        Assert.IsTrue(Truthiness.IsTrue(BindingValue.FromBoolean(true)));
        Assert.IsFalse(Truthiness.IsTrue(BindingValue.FromBoolean(false)));
    }

    // ---- Paths ----

    [TestMethod]
    public void Evaluate_Paths_UseResolution()
    {
        using var document = JsonDocument.Parse("""
            { "yes": true, "no": false, "n": null, "zero": 0, "empty": "", "list": [], "full": [1], "obj": {}, "c": { "d": "x" } }
            """);
        var root = BindingScope.CreateRoot(document.RootElement);

        Assert.IsTrue(Evaluate("yes", root));
        Assert.IsTrue(Evaluate("full", root));
        Assert.IsTrue(Evaluate("obj", root));
        Assert.IsTrue(Evaluate("c.d", root));
        Assert.IsTrue(Evaluate("full[0]", root));
        Assert.IsFalse(Evaluate("no", root));
        Assert.IsFalse(Evaluate("n", root));
        Assert.IsFalse(Evaluate("zero", root));
        Assert.IsFalse(Evaluate("empty", root));
        Assert.IsFalse(Evaluate("list", root));
        Assert.IsFalse(Evaluate("missing", root));
        Assert.IsFalse(Evaluate("c.missing", root));
        Assert.IsFalse(Evaluate("full[5]", root));
        Assert.IsFalse(Evaluate("../yes", root));
    }

    [TestMethod]
    public void Evaluate_NullShadowsParentValue()
    {
        using var document = JsonDocument.Parse("""{ "flag": true, "items": [ { "flag": null }, { "other": 1 } ] }""");
        var root = BindingScope.CreateRoot(document.RootElement);
        JsonElement items = document.RootElement.GetProperty("items");

        // The nearer null hides the parent's true (resolution rule 6): the condition is false.
        Assert.IsFalse(Evaluate("flag", root.CreateItemScope(items[0], 0, 2)));

        // The second item has no "flag", so the parent's value is found.
        Assert.IsTrue(Evaluate("flag", root.CreateItemScope(items[1], 1, 2)));
        Assert.IsFalse(Evaluate("../missing", root.CreateItemScope(items[1], 1, 2)));
    }

    [TestMethod]
    public void Evaluate_LoopVariables_ReflectTheIteration()
    {
        using var document = JsonDocument.Parse("""{ "items": [ 1, 2, 3 ] }""");
        var root = BindingScope.CreateRoot(document.RootElement);
        JsonElement items = document.RootElement.GetProperty("items");
        BindingScope first = root.CreateItemScope(items[0], 0, 3);
        BindingScope middle = root.CreateItemScope(items[1], 1, 3);
        BindingScope last = root.CreateItemScope(items[2], 2, 3);

        Assert.IsFalse(Evaluate("@index", first));
        Assert.IsTrue(Evaluate("@index", middle));
        Assert.IsTrue(Evaluate("@first", first));
        Assert.IsFalse(Evaluate("@first", middle));
        Assert.IsTrue(Evaluate("@last", last));
        Assert.IsFalse(Evaluate("@last", middle));

        // Outside #each the loop variables are unresolved, hence false.
        Assert.IsFalse(Evaluate("@first", root));
        Assert.IsFalse(Evaluate("@index", root));

        // ../ reaches the enclosing loop: the outer scope is the first of three, the inner one is the only item.
        BindingScope inner = first.CreateItemScope(items[0], 0, 1);
        Assert.IsTrue(Evaluate("../@first", inner));
        Assert.IsTrue(Evaluate("@last", inner));
    }

    [TestMethod]
    public void Evaluate_Nodes_RejectEachAndNull()
    {
        using var document = JsonDocument.Parse("{}");
        var root = BindingScope.CreateRoot(document.RootElement);
        var each = (BindingBlockOpenNode)BindingParser.ParseFragment("{{#each a}}")[0];

        Assert.Throws<ArgumentException>(() => Truthiness.Evaluate(each, root));
        Assert.Throws<ArgumentNullException>(() => Truthiness.Evaluate((BindingBlockOpenNode)null!, root));
        Assert.Throws<ArgumentNullException>(() => Truthiness.Evaluate((BindingPath)null!, root));
        Assert.Throws<ArgumentNullException>(() => Truthiness.Evaluate(each.Path, null!));
    }

    // ---- else ----

    [TestMethod]
    public void SelectBranch_TrueCondition_SelectsThenPart()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}X{{else}}Y{{/if}}");
        BindingBranch branch = Select(nodes, 0, """{ "a": true }""");

        Assert.IsTrue(branch.Condition);
        Assert.AreEqual("X", TextOf(nodes, branch));
        Assert.AreEqual(4, branch.CloseIndex);
    }

    [TestMethod]
    public void SelectBranch_FalseCondition_SelectsElsePart()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}X{{else}}Y{{/if}}");

        foreach (string data in new[] { """{ "a": false }""", """{ "a": 0 }""", """{ "a": "" }""", """{ "a": [] }""", """{ "a": null }""", "{}" })
        {
            BindingBranch branch = Select(nodes, 0, data);

            Assert.IsFalse(branch.Condition, data);
            Assert.AreEqual("Y", TextOf(nodes, branch), data);
        }
    }

    [TestMethod]
    public void SelectBranch_WithoutElse_SelectsNothingWhenFalse()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}X{{/if}}tail");

        BindingBranch whenTrue = Select(nodes, 0, """{ "a": 1 }""");
        BindingBranch whenFalse = Select(nodes, 0, """{ "a": 0 }""");

        Assert.AreEqual("X", TextOf(nodes, whenTrue));
        Assert.AreEqual(string.Empty, TextOf(nodes, whenFalse));
        Assert.AreEqual(whenFalse.Start, whenFalse.End);
        Assert.AreEqual(2, whenFalse.CloseIndex);
        Assert.AreEqual("tail", ((BindingTextNode)nodes[whenFalse.CloseIndex + 1]).Text);
    }

    [TestMethod]
    public void SelectBranch_EmptyBranches_AreEmptyRanges()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}{{else}}{{/if}}");

        BindingBranch whenTrue = Select(nodes, 0, """{ "a": true }""");
        BindingBranch whenFalse = Select(nodes, 0, """{ "a": false }""");

        Assert.AreEqual(whenTrue.Start, whenTrue.End);
        Assert.AreEqual(whenFalse.Start, whenFalse.End);
    }

    [TestMethod]
    public void SelectBranch_NestedBlocks_KeepTheirOwnElse()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}1{{#if b}}2{{else}}3{{/if}}4{{else}}5{{#each c}}6{{/each}}{{/if}}!");

        BindingBranch outerTrue = Select(nodes, 0, """{ "a": true, "b": false }""");
        Assert.AreEqual("1{{#if b}}2{{else}}3{{/if}}4", TextOf(nodes, outerTrue));

        BindingBranch outerFalse = Select(nodes, 0, """{ "a": false }""");
        Assert.AreEqual("5{{#each c}}6{{/each}}", TextOf(nodes, outerFalse));
        Assert.AreEqual("!", ((BindingTextNode)nodes[outerFalse.CloseIndex + 1]).Text);

        int innerIndex = IndexOf(nodes, "{{#if b}}");
        Assert.AreEqual("3", TextOf(nodes, Select(nodes, innerIndex, """{ "a": true, "b": 0 }""")));
        Assert.AreEqual("2", TextOf(nodes, Select(nodes, innerIndex, """{ "a": true, "b": 1 }""")));
    }

    [TestMethod]
    public void SelectBranch_InsideEach_UsesTheItemScope()
    {
        using var document = JsonDocument.Parse("""{ "items": [ { "ok": true }, { "ok": false } ] }""");
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if ok}}yes{{else}}no{{/if}}");
        var root = BindingScope.CreateRoot(document.RootElement);
        JsonElement items = document.RootElement.GetProperty("items");

        Assert.AreEqual("yes", TextOf(nodes, Truthiness.SelectBranch(nodes, 0, root.CreateItemScope(items[0], 0, 2))));
        Assert.AreEqual("no", TextOf(nodes, Truthiness.SelectBranch(nodes, 0, root.CreateItemScope(items[1], 1, 2))));
    }

    [TestMethod]
    public void SelectBranch_InvalidArguments_Throw()
    {
        using var document = JsonDocument.Parse("{}");
        var root = BindingScope.CreateRoot(document.RootElement);
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("x{{#if a}}y{{/if}}");

        Assert.Throws<ArgumentException>(() => Truthiness.SelectBranch(nodes, 0, root));
        Assert.Throws<ArgumentOutOfRangeException>(() => Truthiness.SelectBranch(nodes, -1, root));
        Assert.Throws<ArgumentOutOfRangeException>(() => Truthiness.SelectBranch(nodes, nodes.Count, root));
        Assert.Throws<ArgumentNullException>(() => Truthiness.SelectBranch(null!, 0, root));
        Assert.Throws<ArgumentNullException>(() => Truthiness.SelectBranch(nodes, 1, null!));

        // Fragments need not be balanced; the block must still close inside the list handed in.
        IReadOnlyList<BindingNode> open = BindingParser.ParseFragment("{{#if a}}x{{else}}y");
        Assert.Throws<ArgumentException>(() => Truthiness.SelectBranch(open, 0, root));
        IReadOnlyList<BindingNode> doubleElse = BindingParser.ParseFragment("{{#if a}}x{{else}}y{{else}}z{{/if}}");
        Assert.Throws<ArgumentException>(() => Truthiness.SelectBranch(doubleElse, 0, root));
        IReadOnlyList<BindingNode> wrongClose = BindingParser.ParseFragment("{{#if a}}x{{/each}}");
        Assert.Throws<ArgumentException>(() => Truthiness.SelectBranch(wrongClose, 0, root));
    }

    // ---- Helpers ----

    private static bool Evaluate(string path, BindingScope scope)
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{" + path + "}}");
        return Truthiness.Evaluate(((BindingValueNode)nodes[0]).Path, scope);
    }

    private static BindingBranch Select(IReadOnlyList<BindingNode> nodes, int ifIndex, string data)
    {
        using var document = JsonDocument.Parse(data);
        return Truthiness.SelectBranch(nodes, ifIndex, BindingScope.CreateRoot(document.RootElement.Clone()));
    }

    private static string TextOf(IReadOnlyList<BindingNode> nodes, BindingBranch branch)
    {
        var parts = new List<BindingNode>();
        for (int i = branch.Start; i < branch.End; i++)
        {
            parts.Add(nodes[i]);
        }

        return BindingParser.Format(parts);
    }

    private static int IndexOf(IReadOnlyList<BindingNode> nodes, string canonical)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].ToString() == canonical)
            {
                return i;
            }
        }

        Assert.Fail("Node '" + canonical + "' not found.");
        return -1;
    }
}
