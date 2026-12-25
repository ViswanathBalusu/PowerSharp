// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>
/// The model of a deck diff (T40.01.01, FR-ENH-001, FR-ENH-010): <see cref="DiffChange"/> validation and equality, <see cref="DeckDiff"/>
/// immutability and equality, and the defaults and validation of <see cref="DiffOptions"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-001")]
[Requirement("FR-ENH-010")]
public sealed class DeckDiffModelTests
{
    private static readonly ElementRef s_before = ElementRef.Parse("slide:257/shape:4");

    private static readonly ElementRef s_after = ElementRef.Parse("slide:258/shape:4");

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static DiffChange ChangedText(string before, string after)
    {
        return DiffChange.Changed(DiffElementKind.Text, s_before, s_after, "text", Json(before), Json(after));
    }

    // ------------------------------------------------------------------ DiffChange: shape of each kind

    [TestMethod]
    public void Added_HasAfterRefOnly()
    {
        var change = DiffChange.Added(DiffElementKind.Shape, s_after);

        Assert.AreEqual(DiffChangeKind.Added, change.Kind);
        Assert.AreEqual(DiffElementKind.Shape, change.ElementKind);
        Assert.IsNull(change.BeforeRef);
        Assert.AreEqual(s_after, change.AfterRef);
        Assert.IsNull(change.PropertyPath);
        Assert.IsNull(change.BeforeValue);
        Assert.IsNull(change.AfterValue);
    }

    [TestMethod]
    public void Removed_HasBeforeRefOnly()
    {
        var change = DiffChange.Removed(DiffElementKind.Slide, ElementRef.Parse("slide:300"), Json("{\"title\":\"Agenda\"}"));

        Assert.AreEqual(DiffChangeKind.Removed, change.Kind);
        Assert.AreEqual("slide:300", change.BeforeRef!.ToString());
        Assert.IsNull(change.AfterRef);
        Assert.AreEqual("Agenda", change.BeforeValue!.Value.GetProperty("title").GetString());
        Assert.IsNull(change.AfterValue);
    }

    [TestMethod]
    public void Moved_HasBothRefsAndNoPropertyPath()
    {
        var change = DiffChange.Moved(DiffElementKind.Slide, ElementRef.Parse("slide:300"), ElementRef.Parse("slide:300"), Json("2"), Json("5"));

        Assert.AreEqual(DiffChangeKind.Moved, change.Kind);
        Assert.AreEqual(change.BeforeRef, change.AfterRef);
        Assert.IsNull(change.PropertyPath);
        Assert.AreEqual(2, change.BeforeValue!.Value.GetInt32());
        Assert.AreEqual(5, change.AfterValue!.Value.GetInt32());
    }

    [TestMethod]
    public void Changed_HasBothRefsPathAndBothValues()
    {
        DiffChange change = ChangedText("\"Hello\"", "\"Hello world\"");

        Assert.AreEqual(DiffChangeKind.Changed, change.Kind);
        Assert.AreEqual(DiffElementKind.Text, change.ElementKind);
        Assert.AreEqual(s_before, change.BeforeRef);
        Assert.AreEqual(s_after, change.AfterRef);
        Assert.AreEqual("text", change.PropertyPath);
        Assert.AreEqual("Hello", change.BeforeValue!.Value.GetString());
        Assert.AreEqual("Hello world", change.AfterValue!.Value.GetString());
    }

    [TestMethod]
    public void Changed_JsonNullIsAValueForNotSet()
    {
        var change = DiffChange.Changed(DiffElementKind.Shape, s_before, s_after, "fill/color", Json("null"), Json("\"FF0000\""));

        Assert.AreEqual(JsonValueKind.Null, change.BeforeValue!.Value.ValueKind);
    }

    [TestMethod]
    public void Constructor_AcceptsRefsWithTextRanges()
    {
        var change = new DiffChange(
            DiffChangeKind.Changed,
            DiffElementKind.Text,
            ElementRef.Parse("slide:257/shape:4/text@10..25"),
            ElementRef.Parse("slide:257/shape:4/text@10..31"),
            "text",
            Json("\"a\""),
            Json("\"b\""));

        Assert.AreEqual("slide:257/shape:4/text@10..31", change.AfterRef!.ToString());
    }

    // ------------------------------------------------------------------ DiffChange: validation

    [TestMethod]
    public void Constructor_UndefinedKinds_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiffChange((DiffChangeKind)99, DiffElementKind.Shape, null, s_after));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiffChange(DiffChangeKind.Added, (DiffElementKind)99, null, s_after));
    }

    [TestMethod]
    public void Added_RejectsTheMembersOfOtherKinds()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Added, DiffElementKind.Shape, null, null));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Added, DiffElementKind.Shape, s_before, s_after));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Added, DiffElementKind.Shape, null, s_after, null, Json("1"), null));
    }

    [TestMethod]
    public void Removed_RejectsTheMembersOfOtherKinds()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Removed, DiffElementKind.Shape, null, null));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Removed, DiffElementKind.Shape, s_before, s_after));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Removed, DiffElementKind.Shape, s_before, null, null, null, Json("1")));
    }

    [TestMethod]
    public void Moved_NeedsBothRefsAndAllowsNoPropertyPath()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Moved, DiffElementKind.Shape, s_before, null));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Moved, DiffElementKind.Shape, null, s_after));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Moved, DiffElementKind.Shape, s_before, s_after, "zOrder"));
    }

    [TestMethod]
    public void Changed_NeedsRefsPathAndValues()
    {
        JsonElement one = Json("1");
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Changed, DiffElementKind.Shape, null, s_after, "x", one, one));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Changed, DiffElementKind.Shape, s_before, null, "x", one, one));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Changed, DiffElementKind.Shape, s_before, s_after, null, one, one));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Changed, DiffElementKind.Shape, s_before, s_after, "x", null, one));
        Assert.ThrowsExactly<ArgumentException>(() => new DiffChange(DiffChangeKind.Changed, DiffElementKind.Shape, s_before, s_after, "x", one, null));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void PropertyPath_EmptyOrWhitespace_Throws(string path)
    {
        JsonElement one = Json("1");

        Assert.ThrowsExactly<ArgumentException>(() => DiffChange.Changed(DiffElementKind.Shape, s_before, s_after, path, one, one));
    }

    [TestMethod]
    public void Values_DefaultJsonElement_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => DiffChange.Added(DiffElementKind.Shape, s_after, default(JsonElement)));
        Assert.ThrowsExactly<ArgumentException>(() => DiffChange.Changed(DiffElementKind.Shape, s_before, s_after, "x", default, Json("1")));
    }

    [TestMethod]
    public void Values_SurviveDisposalOfTheirDocument()
    {
        JsonElement value;
        using (var document = JsonDocument.Parse("{\"items\":[1,2,3]}"))
        {
            value = document.RootElement;
            var change = DiffChange.Added(DiffElementKind.Table, s_after, value);

            document.Dispose();

            Assert.AreEqual(3, change.AfterValue!.Value.GetProperty("items").GetArrayLength());
        }
    }

    // ------------------------------------------------------------------ DiffChange: equality

    [TestMethod]
    public void Equality_SameMembers_Equal()
    {
        DiffChange left = ChangedText("\"a\"", "\"b\"");
        DiffChange right = ChangedText("\"a\"", "\"b\"");

        Assert.AreEqual(left, right);
        Assert.IsTrue(left == right);
        Assert.IsFalse(left != right);
        Assert.IsTrue(left.Equals((object)right));
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
    }

    [TestMethod]
    public void Equality_ObjectMemberOrderAndNumberFormatDoNotMatter()
    {
        var left = DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"x\":1,\"y\":[1,2.5],\"z\":{\"a\":true}}"));
        var right = DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"z\":{\"a\":true},\"y\":[1.0,2.50],\"x\":1e0}"));

        Assert.AreEqual(left, right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
    }

    [TestMethod]
    public void Equality_DifferentJsonValues_NotEqual()
    {
        var baseline = DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"x\":1,\"y\":[1,2]}"));

        Assert.AreNotEqual(baseline, DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"x\":1,\"y\":[2,1]}")));
        Assert.AreNotEqual(baseline, DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"x\":1,\"y\":[1,2],\"w\":0}")));
        Assert.AreNotEqual(baseline, DiffChange.Added(DiffElementKind.Shape, s_after, Json("{\"x\":2,\"y\":[1,2]}")));
        Assert.AreNotEqual(baseline, DiffChange.Added(DiffElementKind.Shape, s_after, Json("[1]")));
        Assert.AreNotEqual(baseline, DiffChange.Added(DiffElementKind.Shape, s_after));
        Assert.AreNotEqual(
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("\"1\"")),
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("1")));
        Assert.AreNotEqual(
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("true")),
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("false")));
    }

    [TestMethod]
    public void Equality_JsonNullIsNotTheSameAsNoValue()
    {
        Assert.AreNotEqual(
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("null")),
            DiffChange.Added(DiffElementKind.Shape, s_after));
    }

    [TestMethod]
    public void Equality_StringsCompareOrdinally()
    {
        Assert.AreNotEqual(ChangedText("\"Hello\"", "\"b\""), ChangedText("\"hello\"", "\"b\""));
        Assert.AreEqual(ChangedText("\"caf\\u00e9\"", "\"b\""), ChangedText("\"café\"", "\"b\""));
    }

    [TestMethod]
    public void Equality_VeryLargeNumbers_CompareByText()
    {
        Assert.AreEqual(
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("1e400")),
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("1e400")));
        Assert.AreNotEqual(
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("1e400")),
            DiffChange.Added(DiffElementKind.Shape, s_after, Json("2e400")));
    }

    [TestMethod]
    public void Equality_DeeplyNestedValue_DoesNotOverflowTheStack()
    {
        const int Depth = 5_000;
        string text = new string('[', Depth) + new string(']', Depth);
        var options = new JsonDocumentOptions { MaxDepth = Depth + 1 };
        using var first = JsonDocument.Parse(text, options);
        using var second = JsonDocument.Parse(text, options);

        var left = DiffChange.Added(DiffElementKind.Shape, s_after, first.RootElement);
        var right = DiffChange.Added(DiffElementKind.Shape, s_after, second.RootElement);

        Assert.AreEqual(left, right);
    }

    [TestMethod]
    public void Equality_OtherMembersDiffer_NotEqual()
    {
        DiffChange baseline = ChangedText("\"a\"", "\"b\"");

        Assert.AreNotEqual(baseline, DiffChange.Changed(DiffElementKind.Shape, s_before, s_after, "text", Json("\"a\""), Json("\"b\"")));
        Assert.AreNotEqual(baseline, DiffChange.Changed(DiffElementKind.Text, s_after, s_after, "text", Json("\"a\""), Json("\"b\"")));
        Assert.AreNotEqual(baseline, DiffChange.Changed(DiffElementKind.Text, s_before, s_before, "text", Json("\"a\""), Json("\"b\"")));
        Assert.AreNotEqual(baseline, DiffChange.Changed(DiffElementKind.Text, s_before, s_after, "Text", Json("\"a\""), Json("\"b\"")));
        Assert.AreNotEqual(baseline, DiffChange.Moved(DiffElementKind.Text, s_before, s_after));
        Assert.IsFalse(baseline.Equals(null));
        Assert.IsFalse(baseline.Equals("text"));
        Assert.IsFalse(baseline == null);
        Assert.IsTrue((DiffChange?)null == null);
    }

    [TestMethod]
    public void ToString_NamesKindElementRefsAndPath()
    {
        Assert.AreEqual("Added Shape slide:258/shape:4", DiffChange.Added(DiffElementKind.Shape, s_after).ToString());
        Assert.AreEqual("Removed Shape slide:257/shape:4", DiffChange.Removed(DiffElementKind.Shape, s_before).ToString());
        Assert.AreEqual("Moved Shape slide:257/shape:4 -> slide:258/shape:4", DiffChange.Moved(DiffElementKind.Shape, s_before, s_after).ToString());
        Assert.AreEqual("Moved Slide slide:300", DiffChange.Moved(DiffElementKind.Slide, ElementRef.Parse("slide:300"), ElementRef.Parse("slide:300")).ToString());
        Assert.AreEqual("Changed Text slide:257/shape:4 -> slide:258/shape:4 text", ChangedText("\"a\"", "\"b\"").ToString());
    }

    // ------------------------------------------------------------------ DeckDiff

    [TestMethod]
    public void DeckDiff_KeepsTheOrderOfTheChanges()
    {
        var first = DiffChange.Added(DiffElementKind.Slide, ElementRef.Parse("slide:300"));
        var second = DiffChange.Removed(DiffElementKind.Slide, ElementRef.Parse("slide:256"));
        DiffChange third = ChangedText("\"a\"", "\"b\"");

        var diff = new DeckDiff([first, second, third]);

        Assert.AreEqual(3, diff.Count);
        Assert.IsFalse(diff.IsEmpty);
        Assert.AreSame(first, diff.Changes[0]);
        Assert.AreSame(second, diff.Changes[1]);
        Assert.AreSame(third, diff.Changes[2]);
    }

    [TestMethod]
    public void DeckDiff_CopiesItsInput()
    {
        var source = new List<DiffChange> { DiffChange.Added(DiffElementKind.Slide, ElementRef.Parse("slide:300")) };
        var diff = new DeckDiff(source);

        source.Add(DiffChange.Added(DiffElementKind.Slide, ElementRef.Parse("slide:301")));
        source.Clear();

        Assert.AreEqual(1, diff.Count);
    }

    [TestMethod]
    public void DeckDiff_ChangesAreReadOnly()
    {
        var diff = new DeckDiff([ChangedText("\"a\"", "\"b\"")]);

        var list = (IList<DiffChange>)diff.Changes;

        Assert.IsTrue(list.IsReadOnly);
        Assert.ThrowsExactly<NotSupportedException>(() => list.Add(ChangedText("\"a\"", "\"b\"")));
    }

    [TestMethod]
    public void DeckDiff_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeckDiff(null!));
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => new DeckDiff([ChangedText("\"a\"", "\"b\""), null!]));
        Assert.Contains("index 1", error.Message);
    }

    [TestMethod]
    public void DeckDiff_Empty_HasNoChanges()
    {
        Assert.IsTrue(DeckDiff.Empty.IsEmpty);
        Assert.AreEqual(0, DeckDiff.Empty.Count);
        Assert.AreEqual(DeckDiff.Empty, new DeckDiff([]));
        Assert.AreEqual("DeckDiff: 0 changes", DeckDiff.Empty.ToString());
    }

    [TestMethod]
    public void DeckDiff_Equality_SameChangesInTheSameOrder()
    {
        var added = DiffChange.Added(DiffElementKind.Slide, ElementRef.Parse("slide:300"));
        DiffChange changed = ChangedText("\"a\"", "\"b\"");

        var left = new DeckDiff([added, changed]);
        var right = new DeckDiff([DiffChange.Added(DiffElementKind.Slide, ElementRef.Parse("slide:300")), ChangedText("\"a\"", "\"b\"")]);

        Assert.AreEqual(left, right);
        Assert.IsTrue(left == right);
        Assert.IsTrue(left.Equals((object)right));
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.AreNotEqual(left, new DeckDiff([changed, added]));
        Assert.AreNotEqual(left, new DeckDiff([added]));
        Assert.IsTrue(left != new DeckDiff([added]));
        Assert.IsFalse(left.Equals(null));
        Assert.IsFalse(left == null);
        Assert.AreEqual("DeckDiff: 2 changes", left.ToString());
        Assert.AreEqual("DeckDiff: 1 change", new DeckDiff([added]).ToString());
    }

    // ------------------------------------------------------------------ DiffOptions

    [TestMethod]
    public void DiffOptions_Defaults()
    {
        DiffOptions options = DiffOptions.Default;

        Assert.AreEqual(DiffScopes.All, options.Scopes);
        Assert.AreEqual(0.8, options.SimilarityThreshold);
        Assert.AreEqual(0.8, DiffOptions.DefaultSimilarityThreshold);
        Assert.IsTrue(options.CaseSensitive);
        Assert.IsTrue(options.WhitespaceSensitive);
        Assert.IsTrue(options.IncludeFormatting);
        Assert.AreEqual(new DiffOptions(), options);
    }

    [TestMethod]
    public void DiffScopes_AllIsEverySingleScope()
    {
        // FR-ENH-010 names seven scopes; each is one bit, and All is their union.
        DiffScopes[] single = [.. Enum.GetValues<DiffScopes>().Where(static scope => scope is not DiffScopes.None and not DiffScopes.All)];
        DiffScopes union = DiffScopes.None;
        foreach (DiffScopes scope in single)
        {
            Assert.AreEqual(1, int.PopCount((int)scope), scope.ToString());
            union |= scope;
        }

        Assert.HasCount(7, single);
        Assert.AreEqual(DiffScopes.All, union);
        Assert.AreEqual(0, (int)DiffScopes.None);
    }

    [TestMethod]
    public void DiffOptions_WithExpression_ChangesACopy()
    {
        DiffOptions changed = DiffOptions.Default with
        {
            Scopes = DiffScopes.Slides | DiffScopes.Notes,
            SimilarityThreshold = 0.5,
            CaseSensitive = false,
            WhitespaceSensitive = false,
            IncludeFormatting = false,
        };

        Assert.AreEqual(DiffScopes.Slides | DiffScopes.Notes, changed.Scopes);
        Assert.AreEqual(0.5, changed.SimilarityThreshold);
        Assert.IsFalse(changed.CaseSensitive);
        Assert.IsFalse(changed.WhitespaceSensitive);
        Assert.IsFalse(changed.IncludeFormatting);
        Assert.AreNotEqual(DiffOptions.Default, changed);

        Assert.AreEqual(DiffScopes.All, DiffOptions.Default.Scopes);
        Assert.AreEqual(0.8, DiffOptions.Default.SimilarityThreshold);
        Assert.IsTrue(DiffOptions.Default.IncludeFormatting);
    }

    [TestMethod]
    public void DiffOptions_Equality_ComparesEveryValue()
    {
        var left = new DiffOptions { SimilarityThreshold = 0.9, Scopes = DiffScopes.Theme };
        var right = new DiffOptions { SimilarityThreshold = 0.9, Scopes = DiffScopes.Theme };

        Assert.AreEqual(left, right);
        Assert.AreEqual(left.GetHashCode(), right.GetHashCode());
        Assert.AreNotEqual(left, right with { CaseSensitive = false });
        Assert.AreNotEqual(left, right with { WhitespaceSensitive = false });
        Assert.AreNotEqual(left, right with { IncludeFormatting = false });
        Assert.AreNotEqual(left, right with { SimilarityThreshold = 0.91 });
        Assert.AreNotEqual(left, right with { Scopes = DiffScopes.Media });
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.8)]
    [DataRow(1.0)]
    public void DiffOptions_SimilarityThreshold_AcceptsZeroToOne(double value)
    {
        Assert.AreEqual(value, new DiffOptions { SimilarityThreshold = value }.SimilarityThreshold);
    }

    [TestMethod]
    [DataRow(-0.0001)]
    [DataRow(1.0001)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void DiffOptions_SimilarityThreshold_OutsideZeroToOne_Throws(double value)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiffOptions { SimilarityThreshold = value });

        Assert.AreEqual("SimilarityThreshold", error.ParamName);
    }

    [TestMethod]
    public void DiffOptions_Scopes_AcceptsAnyCombinationOfScopes()
    {
        Assert.AreEqual(DiffScopes.All, new DiffOptions { Scopes = DiffScopes.All }.Scopes);
        Assert.AreEqual(DiffScopes.Comments | DiffScopes.Media, new DiffOptions { Scopes = DiffScopes.Comments | DiffScopes.Media }.Scopes);
        Assert.AreEqual(DiffScopes.MastersAndLayouts, new DiffOptions { Scopes = DiffScopes.MastersAndLayouts }.Scopes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    [DataRow(-1)]
    [DataRow(1 | 256)]
    public void DiffOptions_Scopes_NoneOrUnknownBits_Throws(int value)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DiffOptions { Scopes = (DiffScopes)value });

        Assert.AreEqual("Scopes", error.ParamName);
    }
}
