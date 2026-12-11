using System.Text.Json;
using PowerSharp.Binding.Expressions;

namespace PowerSharp.Tests.Binding;

/// <summary>Tests of path resolution and scopes (T40.06.02, FR-ENH-042).</summary>
[TestClass]
public sealed class PathResolverTests
{
    private const string Data = """
        {
          "title": "Report",
          "name": "root-name",
          "nothing": null,
          "customer": { "name": "Ada", "address": { "city": "London" }, "tags": ["a", "b"] },
          "x y": 7,
          "dup": 1,
          "matrix": [[1, 2], [3, 4, 5]],
          "items": [
            { "name": "one", "parts": [ { "id": "p1" }, { "id": "p2" } ] },
            { "title": "two", "parts": [] },
            { "name": "three", "parts": [ { "id": "p3" } ] }
          ],
          "dotted.key": "dk",
          "": "empty-key"
        }
        """;

    // ---- Plain paths ----

    [TestMethod]
    public void Resolve_SimpleKey_ReturnsValue()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual("Report", ResolveString("title", scope));
    }

    [TestMethod]
    public void Resolve_NestedKeysAndIndexes_ReturnValue()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual("London", ResolveString("customer.address.city", scope));
        Assert.AreEqual("b", ResolveString("customer.tags[1]", scope));
        Assert.AreEqual("p2", ResolveString("items[0].parts[1].id", scope));
    }

    [TestMethod]
    public void Resolve_NestedArrays_ReturnInnerValue()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual(5, Resolve("matrix[1][2]", scope).Element.GetInt32());
        Assert.AreEqual(1, Resolve("matrix[0][0]", scope).Element.GetInt32());
        Assert.AreEqual(JsonValueKind.Array, Resolve("matrix[1]", scope).Element.ValueKind);
    }

    [TestMethod]
    public void Resolve_QuotedSegments_ReturnValue()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual(7, Resolve("[\"x y\"]", scope).Element.GetInt32());
        Assert.AreEqual("dk", ResolveString("['dotted.key']", scope));
        Assert.AreEqual("empty-key", ResolveString("[\"\"]", scope));
        Assert.AreEqual("Ada", ResolveString("customer[\"name\"]", scope));
    }

    [TestMethod]
    public void Resolve_JsonNull_IsResolvedNotUnresolved()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        BindingValue value = Resolve("nothing", scope);

        Assert.IsTrue(value.IsResolved);
        Assert.AreEqual(BindingValueKind.Json, value.Kind);
        Assert.AreEqual(JsonValueKind.Null, value.Element.ValueKind);
    }

    [TestMethod]
    public void Resolve_WholeObject_ReturnsElement()
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual(JsonValueKind.Object, Resolve("customer", scope).Element.ValueKind);
    }

    // ---- Missing paths ----

    [TestMethod]
    [DataRow("missing")]
    [DataRow("customer.missing")]
    [DataRow("customer.address.city.deeper")]
    [DataRow("customer.tags[2]")]
    [DataRow("customer.tags[99999]")]
    [DataRow("customer[0]")]
    [DataRow("customer.tags.length")]
    [DataRow("title.length")]
    [DataRow("title[0]")]
    [DataRow("nothing.child")]
    [DataRow("nothing[0]")]
    [DataRow("items[3].name")]
    [DataRow("matrix[1][3]")]
    [DataRow("matrix.a")]
    [DataRow("[\"MISSING\"]")]
    [DataRow("[\"Title\"]")]
    public void Resolve_MissingPath_IsUnresolvedWithoutThrowing(string path)
    {
        using var document = JsonDocument.Parse(Data);
        var scope = BindingScope.CreateRoot(document.RootElement);

        BindingValue value = Resolve(path, scope);

        Assert.IsFalse(value.IsResolved);
        Assert.AreEqual(BindingValueKind.Unresolved, value.Kind);
    }

    [TestMethod]
    [DataRow("42")]
    [DataRow("\"text\"")]
    [DataRow("null")]
    [DataRow("true")]
    [DataRow("[]")]
    public void Resolve_NonObjectRoot_IsUnresolvedForKeys(string json)
    {
        using var document = JsonDocument.Parse(json);
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.IsFalse(Resolve("a", scope).IsResolved);
        Assert.IsFalse(Resolve("a.b", scope).IsResolved);
        Assert.IsFalse(Resolve("[0]", scope).IsResolved);
    }

    [TestMethod]
    public void Resolve_ArrayRoot_ResolvesIndex()
    {
        using var document = JsonDocument.Parse("[10, 20]");
        var scope = BindingScope.CreateRoot(document.RootElement);

        Assert.AreEqual(20, Resolve("[1]", scope).Element.GetInt32());
        Assert.IsFalse(Resolve("[2]", scope).IsResolved);
    }

    [TestMethod]
    public void Resolve_DefaultRootElement_IsUnresolvedWithoutThrowing()
    {
        var scope = BindingScope.CreateRoot(default);

        Assert.IsFalse(Resolve("a", scope).IsResolved);
        Assert.IsFalse(Resolve("[0]", scope).IsResolved);
        Assert.IsFalse(Resolve("../a", scope).IsResolved);
        Assert.IsFalse(Resolve("@index", scope).IsResolved);
    }

    // ---- Loop scopes and shadowing ----

    [TestMethod]
    public void Resolve_InsideEach_ItemIsSearchedFirst()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "items", 0);

        Assert.AreEqual("one", ResolveString("name", item));
        Assert.AreEqual("p1", ResolveString("parts[0].id", item));
    }

    [TestMethod]
    public void Resolve_InsideEach_FallsBackToParentScopes()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "items", 1);

        // Item 1 has "title" and "parts" but no "name": "name" comes from the root.
        Assert.AreEqual("two", ResolveString("title", item));
        Assert.AreEqual("root-name", ResolveString("name", item));
        Assert.AreEqual("London", ResolveString("customer.address.city", item));
    }

    [TestMethod]
    public void Resolve_NearerKeyShadowsParentCompletely()
    {
        using var document = JsonDocument.Parse("""{ "a": { "b": "root-b" }, "item": [ { "a": { "c": "item-c" } } ] }""");
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "item", 0);

        Assert.AreEqual("item-c", ResolveString("a.c", item));

        // "a" exists in the item, so the root's "a.b" is hidden: unresolved rather than found in the parent.
        Assert.IsFalse(Resolve("a.b", item).IsResolved);
        Assert.AreEqual("root-b", ResolveString("../a.b", item));
    }

    [TestMethod]
    public void Resolve_NullInItem_ShadowsParentValue()
    {
        using var document = JsonDocument.Parse("""{ "v": "root", "list": [ { "v": null } ] }""");
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "list", 0);

        BindingValue value = Resolve("v", item);

        Assert.IsTrue(value.IsResolved);
        Assert.AreEqual(JsonValueKind.Null, value.Element.ValueKind);
    }

    [TestMethod]
    public void Resolve_ScalarItem_ResolvesParentKeysOnly()
    {
        using var document = JsonDocument.Parse("""{ "title": "T", "tags": ["x", "y"] }""");
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "tags", 1);

        Assert.AreEqual("T", ResolveString("title", item));
        Assert.AreEqual("y", item.Item.GetString());
    }

    [TestMethod]
    public void Resolve_NestedEach_SearchesInnerThenOuterThenRoot()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope outer = ItemScope(root, "items", 0);
        BindingScope inner = outer.CreateItemScope(outer.Item.GetProperty("parts")[1], 1, 2);

        Assert.AreEqual("p2", ResolveString("id", inner));
        Assert.AreEqual("one", ResolveString("name", inner));
        Assert.AreEqual("Report", ResolveString("title", inner));
        Assert.AreEqual(2, inner.Depth);
    }

    // ---- ../ ----

    [TestMethod]
    public void Resolve_ParentStep_StartsInParentScope()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "items", 0);

        Assert.AreEqual("one", ResolveString("name", item));
        Assert.AreEqual("root-name", ResolveString("../name", item));
        Assert.AreEqual("Report", ResolveString("../title", item));
    }

    [TestMethod]
    public void Resolve_TwoParentSteps_WalkTwoScopes()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope outer = ItemScope(root, "items", 0);
        BindingScope inner = outer.CreateItemScope(outer.Item.GetProperty("parts")[0], 0, 2);

        Assert.AreEqual("one", ResolveString("../name", inner));
        Assert.AreEqual("root-name", ResolveString("../../name", inner));
        Assert.AreEqual("p1", ResolveString("id", inner));
    }

    [TestMethod]
    public void Resolve_ParentStepStartsThenFallsBackUpwards()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope outer = ItemScope(root, "items", 1);
        using var other = JsonDocument.Parse("{ \"k\": 1 }");
        BindingScope inner = outer.CreateItemScope(other.RootElement, 0, 1);

        // Item 1 of "items" has no "name": starting one scope up still falls back to the root.
        Assert.AreEqual("root-name", ResolveString("../name", inner));
    }

    [TestMethod]
    public void Resolve_ParentStepAboveRoot_IsUnresolved()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope item = ItemScope(root, "items", 0);

        Assert.IsFalse(Resolve("../../name", item).IsResolved);
        Assert.IsFalse(Resolve("../name", root).IsResolved);
        Assert.IsFalse(Resolve("../../../@index", item).IsResolved);
    }

    // ---- Loop variables ----

    [TestMethod]
    public void Resolve_LoopVariables_ReflectPosition()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);

        BindingScope first = ItemScope(root, "items", 0);
        BindingScope middle = ItemScope(root, "items", 1);
        BindingScope last = ItemScope(root, "items", 2);

        Assert.AreEqual(0, Resolve("@index", first).IndexValue);
        Assert.IsTrue(Resolve("@first", first).BooleanValue);
        Assert.IsFalse(Resolve("@last", first).BooleanValue);

        Assert.AreEqual(1, Resolve("@index", middle).IndexValue);
        Assert.IsFalse(Resolve("@first", middle).BooleanValue);
        Assert.IsFalse(Resolve("@last", middle).BooleanValue);

        Assert.AreEqual(2, Resolve("@index", last).IndexValue);
        Assert.IsFalse(Resolve("@first", last).BooleanValue);
        Assert.IsTrue(Resolve("@last", last).BooleanValue);
    }

    [TestMethod]
    public void Resolve_LoopVariableKinds_AreIndexAndBoolean()
    {
        using var document = JsonDocument.Parse(Data);
        BindingScope item = ItemScope(BindingScope.CreateRoot(document.RootElement), "items", 2);

        Assert.AreEqual(BindingValueKind.Index, Resolve("@index", item).Kind);
        Assert.AreEqual(BindingValueKind.Boolean, Resolve("@first", item).Kind);
        Assert.AreEqual(BindingValueKind.Boolean, Resolve("@last", item).Kind);
        Assert.Throws<InvalidOperationException>(() => Resolve("@index", item).Element);
        Assert.Throws<InvalidOperationException>(() => Resolve("@first", item).IndexValue);
        Assert.Throws<InvalidOperationException>(() => Resolve("title", item).BooleanValue);
    }

    [TestMethod]
    public void Resolve_SingleItemLoop_IsFirstAndLast()
    {
        using var document = JsonDocument.Parse(Data);
        BindingScope item = ItemScope(BindingScope.CreateRoot(document.RootElement), "customer.tags", 0, count: 1);

        Assert.IsTrue(Resolve("@first", item).BooleanValue);
        Assert.IsTrue(Resolve("@last", item).BooleanValue);
    }

    [TestMethod]
    public void Resolve_LoopVariablesOutsideEach_AreUnresolved()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);

        Assert.IsFalse(Resolve("@index", root).IsResolved);
        Assert.IsFalse(Resolve("@first", root).IsResolved);
        Assert.IsFalse(Resolve("@last", root).IsResolved);
    }

    [TestMethod]
    public void Resolve_LoopVariablesWithParentSteps_UseTheOuterLoop()
    {
        using var document = JsonDocument.Parse(Data);
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingScope outer = ItemScope(root, "items", 2);
        BindingScope inner = outer.CreateItemScope(outer.Item.GetProperty("parts")[0], 0, 1);

        Assert.AreEqual(0, Resolve("@index", inner).IndexValue);
        Assert.AreEqual(2, Resolve("../@index", inner).IndexValue);
        Assert.IsTrue(Resolve("../@last", inner).BooleanValue);
        Assert.IsFalse(Resolve("../@first", inner).BooleanValue);

        // One more step reaches the root scope, which is not a loop.
        Assert.IsFalse(Resolve("../../@index", inner).IsResolved);
    }

    [TestMethod]
    public void Resolve_DataKeyCannotShadowLoopVariable()
    {
        using var document = JsonDocument.Parse("""{ "index": 99, "@index": 98, "list": [ { "index": 97 } ] }""");
        BindingScope item = ItemScope(BindingScope.CreateRoot(document.RootElement), "list", 0);

        Assert.AreEqual(0, Resolve("@index", item).IndexValue);
        Assert.AreEqual(97, Resolve("index", item).Element.GetInt32());
        Assert.AreEqual(98, Resolve("[\"@index\"]", item).Element.GetInt32());
    }

    // ---- Scope API ----

    [TestMethod]
    public void BindingScope_Root_HasNoLoopState()
    {
        using var document = JsonDocument.Parse("{}");
        var root = BindingScope.CreateRoot(document.RootElement);

        Assert.IsNull(root.Parent);
        Assert.IsFalse(root.IsLoop);
        Assert.IsFalse(root.IsFirst);
        Assert.IsFalse(root.IsLast);
        Assert.AreEqual(0, root.Depth);
        Assert.AreEqual(-1, root.Index);
        Assert.AreSame(root, root.Ancestor(0));
        Assert.IsNull(root.Ancestor(1));
    }

    [TestMethod]
    public void BindingScope_CreateItemScope_RejectsInvalidPositions()
    {
        using var document = JsonDocument.Parse("{}");
        var root = BindingScope.CreateRoot(document.RootElement);

        Assert.Throws<ArgumentOutOfRangeException>(() => root.CreateItemScope(document.RootElement, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => root.CreateItemScope(document.RootElement, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => root.CreateItemScope(document.RootElement, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => root.Ancestor(-1));
    }

    [TestMethod]
    public void Resolve_NullArguments_Throw()
    {
        using var document = JsonDocument.Parse("{}");
        var root = BindingScope.CreateRoot(document.RootElement);
        BindingPath path = ParsePath("a");

        Assert.Throws<ArgumentNullException>(() => PathResolver.Resolve(null!, root));
        Assert.Throws<ArgumentNullException>(() => PathResolver.Resolve(path, null!));
    }

    [TestMethod]
    public void Resolve_Repeated_ProducesSameResult()
    {
        using var document = JsonDocument.Parse(Data);
        BindingScope item = ItemScope(BindingScope.CreateRoot(document.RootElement), "items", 2);
        BindingPath path = ParsePath("../name");

        string? first = PathResolver.Resolve(path, item).Element.GetString();
        string? second = PathResolver.Resolve(path, item).Element.GetString();

        Assert.AreEqual("root-name", first);
        Assert.AreEqual(first, second);
    }

    // ---- Helpers ----

    private static BindingPath ParsePath(string path)
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{" + path + "}}");
        Assert.HasCount(1, nodes);
        return ((BindingValueNode)nodes[0]).Path;
    }

    private static BindingValue Resolve(string path, BindingScope scope)
    {
        return PathResolver.Resolve(ParsePath(path), scope);
    }

    private static string? ResolveString(string path, BindingScope scope)
    {
        BindingValue value = Resolve(path, scope);
        Assert.IsTrue(value.IsResolved, "Path '" + path + "' did not resolve.");
        return value.Element.GetString();
    }

    private static BindingScope ItemScope(BindingScope parent, string arrayPath, int index, int? count = null)
    {
        BindingValue array = PathResolver.Resolve(ParsePath(arrayPath), parent);
        Assert.IsTrue(array.IsResolved);
        return parent.CreateItemScope(array.Element[index], index, count ?? array.Element.GetArrayLength());
    }
}
