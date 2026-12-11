// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.CustomData;

/// <summary>
/// Tests of the tags of an owner: the string and position indexers, names compared ordinally and ignoring case with the spelling kept,
/// order after removal, the rejection of empty, null and over-long names, one recorded change per call, the count limit, and tags read
/// from a file (T07.05.07, FR-DOM-205, INV-DOM-8, SR-DOM-071, spec 07 section 13 question 3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-205")]
[Requirement("SR-DOM-071")]
public sealed class TagCollectionTests
{
    private static readonly Guid s_seed = new("7c0e5a14-3b69-4d2f-8a51-e96b0d7f23c8");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static TagCollection NewTags()
    {
        return NewPresentation().CustomData.Tags;
    }

    private static string[] Names(TagCollection tags)
    {
        return [.. tags.Select(static t => t.Name)];
    }

    private static void AssertNames(TagCollection tags, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Names(tags));
    }

    // ---- The string indexer ----

    [TestMethod]
    public void StringIndexer_Set_AppendsNewTagsInOrderAndGetReturnsTheValues()
    {
        TagCollection tags = NewTags();

        tags["Project"] = "Apollo";
        tags["Owner"] = "Ada";
        tags["Stage"] = "draft";

        Assert.HasCount(3, tags);
        Assert.AreEqual("Apollo", tags["Project"]);
        Assert.AreEqual("Ada", tags["Owner"]);
        Assert.AreEqual("draft", tags["Stage"]);
        AssertNames(tags, "Project", "Owner", "Stage");
        Assert.AreEqual(new Tag("Owner", "Ada"), tags[1]);
    }

    [TestMethod]
    public void StringIndexer_Get_OfAMissingNameThrowsKeyNotFoundAndTryGetValueDoesNot()
    {
        TagCollection tags = NewTags();
        tags["a"] = "1";

        _ = Assert.ThrowsExactly<KeyNotFoundException>(() => tags["b"]);
        Assert.IsFalse(tags.TryGetValue("b", out string? missing));
        Assert.IsNull(missing);
        Assert.IsTrue(tags.TryGetValue("A", out string? found));
        Assert.AreEqual("1", found);
    }

    [TestMethod]
    public void StringIndexer_Set_OfAnExistingNameReplacesTheValueInPlaceAndKeepsTheFirstSpelling()
    {
        TagCollection tags = NewTags();
        tags["Project"] = "Apollo";
        tags["Owner"] = "Ada";

        tags["PROJECT"] = "Gemini";

        Assert.HasCount(2, tags);
        Assert.AreEqual(new Tag("Project", "Gemini"), tags[0]);
        Assert.AreEqual(new Tag("Owner", "Ada"), tags[1]);
        Assert.AreEqual("Gemini", tags["project"]);
    }

    [TestMethod]
    public void StringIndexer_AcceptsAnEmptyValueAndAMaximumLengthName()
    {
        TagCollection tags = NewTags();
        string longest = new('n', TagCollection.MaxNameLength);

        tags["empty"] = string.Empty;
        tags[longest] = "v";

        Assert.AreEqual(string.Empty, tags["empty"]);
        Assert.AreEqual("v", tags[longest]);
        Assert.AreEqual(255, TagCollection.MaxNameLength);
    }

    [TestMethod]
    public void StringIndexer_Set_RejectsAnEmptyNullAndOverLongNameAndANullValueChangingNothing()
    {
        Presentation presentation = NewPresentation();
        TagCollection tags = presentation.CustomData.Tags;
        tags["keep"] = "1";
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => tags[string.Empty] = "x");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags[(string)null!] = "x");
        _ = Assert.ThrowsExactly<ArgumentException>(() => tags[new string('n', 256)] = "x");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags["name"] = null!);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags["keep"] = null!);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags[(string)null!]);

        Assert.HasCount(1, tags);
        Assert.AreEqual("1", tags["keep"]);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Case-insensitive names ----

    [TestMethod]
    public void Names_AreComparedOrdinallyIgnoringCaseForAsciiAndNonAsciiLetters()
    {
        TagCollection tags = NewTags();
        tags["Café"] = "1";
        tags["straße"] = "2";

        Assert.IsTrue(tags.Contains("CAFÉ"));
        Assert.AreEqual(0, tags.IndexOf("café"));
        Assert.AreEqual("1", tags["CAFÉ"]);

        // Ordinal comparison does not expand the sharp s, so "STRASSE" is another name.
        Assert.IsFalse(tags.Contains("STRASSE"));
        Assert.AreEqual(-1, tags.IndexOf("STRASSE"));
    }

    [TestMethod]
    public void Names_AreCultureInvariant_DottedAndDotlessITurkishCasingDoesNotApply()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");
            TagCollection tags = NewTags();
            tags["title"] = "x";

            Assert.IsTrue(tags.Contains("TITLE"));
            Assert.AreEqual("x", tags["Title"]);
            Assert.IsFalse(tags.Contains("TİTLE"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Contains_IndexOfAndRemove_FindTheTagWhateverTheCaseOfTheQuery()
    {
        TagCollection tags = NewTags();
        tags["Alpha"] = "1";
        tags["Beta"] = "2";

        Assert.IsTrue(tags.Contains("bETA"));
        Assert.IsFalse(tags.Contains("gamma"));
        Assert.AreEqual(1, tags.IndexOf("BETA"));
        Assert.AreEqual(-1, tags.IndexOf("gamma"));
        Assert.IsTrue(tags.Remove("ALPHA"));
        Assert.IsFalse(tags.Remove("ALPHA"));
        Assert.AreEqual(0, tags.IndexOf("beta"));
    }

    // ---- Add ----

    [TestMethod]
    public void Add_AppendsTagsAndAddTagIsTheSame()
    {
        TagCollection tags = NewTags();

        tags.Add("one", "1");
        tags.Add(new Tag("Two", "2"));

        Assert.AreEqual(new Tag("one", "1"), tags[0]);
        Assert.AreEqual(new Tag("Two", "2"), tags[1]);
    }

    [TestMethod]
    public void Add_OfAnExistingNameInAnyCaseThrowsAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        TagCollection tags = presentation.CustomData.Tags;
        tags.Add("Name", "old");
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => tags.Add("NAME", "new"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => tags.Add(new Tag("name", "new")));

        StringAssert.Contains(exception.Message, "NAME");
        Assert.HasCount(1, tags);
        Assert.AreEqual(new Tag("Name", "old"), tags[0]);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Add_RejectsEmptyNullAndOverLongNamesAndNullValues()
    {
        TagCollection tags = NewTags();

        _ = Assert.ThrowsExactly<ArgumentException>(() => tags.Add(string.Empty, "x"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags.Add(null!, "x"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => tags.Add(new string('z', 256), "x"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags.Add("name", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => tags.Add(default(Tag)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => tags.Add(new Tag(string.Empty, "x")));

        Assert.IsEmpty(tags);
    }

    // ---- Order, removal and clearing ----

    [TestMethod]
    public void Remove_AndRemoveAt_KeepTheOrderOfTheOthersAndAppendingGoesLast()
    {
        TagCollection tags = NewTags();
        tags.Add("A", "1");
        tags.Add("B", "2");
        tags.Add("C", "3");
        tags.Add("D", "4");

        Assert.IsTrue(tags.Remove("b"));
        AssertNames(tags, "A", "C", "D");
        tags.RemoveAt(0);
        AssertNames(tags, "C", "D");
        tags["B"] = "again";

        AssertNames(tags, "C", "D", "B");
        Assert.AreEqual(new Tag("B", "again"), tags[2]);
        Assert.IsFalse(tags.Contains("A"));
    }

    [TestMethod]
    public void RemoveAt_OutOfRangeThrowsAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        TagCollection tags = presentation.CustomData.Tags;
        tags.Add("A", "1");
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tags.RemoveAt(-1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tags.RemoveAt(1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tags[1]);

        Assert.HasCount(1, tags);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Clear_RemovesEveryTagAndAnEmptyClearChangesNothing()
    {
        Presentation presentation = NewPresentation();
        TagCollection tags = presentation.CustomData.Tags;
        tags.Clear();
        long version = presentation.Version;
        tags.Add("A", "1");
        tags.Add("B", "2");

        tags.Clear();

        Assert.IsEmpty(tags);
        Assert.IsFalse(tags.Contains("A"));
        Assert.AreEqual(version + 3, presentation.Version);
        tags.Add("a", "again");
        Assert.AreEqual(new Tag("a", "again"), tags[0]);
    }

    // ---- Versioning ----

    [TestMethod]
    public void EveryChangingCall_RecordsExactlyOneMutation_AndANoOpRecordsNone()
    {
        Presentation presentation = NewPresentation();
        TagCollection tags = presentation.CustomData.Tags;
        long version = presentation.Version;

        tags["a"] = "1";
        Assert.AreEqual(version + 1, presentation.Version);
        tags["A"] = "1";
        Assert.AreEqual(version + 1, presentation.Version);
        tags["a"] = "2";
        Assert.AreEqual(version + 2, presentation.Version);
        tags.Add("b", "x");
        Assert.AreEqual(version + 3, presentation.Version);
        _ = tags.Remove("zzz");
        Assert.AreEqual(version + 3, presentation.Version);
        _ = tags.Remove("B");
        Assert.AreEqual(version + 4, presentation.Version);
        tags.RemoveAt(0);
        Assert.AreEqual(version + 5, presentation.Version);
    }

    [TestMethod]
    public void Enumerating_WhileTheCollectionChanges_Throws()
    {
        TagCollection tags = NewTags();
        tags.Add("a", "1");
        tags.Add("b", "2");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (Tag tag in tags)
            {
                tags.Add(tag.Name + "x", "v");
            }
        });
    }

    // ---- Ownership ----

    [TestMethod]
    public void Tags_AreTheSameInstanceAndBelongToTheirCustomData()
    {
        Presentation presentation = NewPresentation();

        TagCollection tags = presentation.CustomData.Tags;

        Assert.AreSame(tags, presentation.CustomData.Tags);
        Assert.AreSame(presentation.CustomData, tags.Parent);
        Assert.AreSame(presentation, tags.Presentation);
    }

    // ---- The limit ----

    [TestMethod]
    public void Add_BeyondTheCountLimit_ThrowsAndReportsButReplacingAndRemovingStillWork()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        TagCollection tags = presentation.CustomData.Tags;
        tags.MaxCount = 2;
        tags["a"] = "1";
        tags["b"] = "2";
        long version = presentation.Version;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => tags["c"] = "3");
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => tags.Add("d", "4"));
        tags["A"] = "10";

        Assert.AreEqual(LimitIds.MaxTagsPerOwner, exception.LimitId);
        Assert.AreEqual(2L, exception.ConfiguredValue);
        Assert.AreEqual(3L, exception.ObservedValue);
        Assert.HasCount(1, sink.Diagnostics); // the reporter folds the repeat of the same limit into one diagnostic (FR-DIA-042)
        Assert.HasCount(2, tags);
        Assert.IsFalse(tags.Contains("c"));
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(tags.Remove("a"));
        tags["c"] = "3";
        Assert.HasCount(2, tags);
    }

    [TestMethod]
    public void MaxCount_Defaults_ToTheCatalogLimit()
    {
        Assert.AreEqual(10_000L, NewTags().MaxCount);
        Assert.AreEqual(new ResourceLimits().MaxTagsPerOwner, NewTags().MaxCount);
    }

    // ---- Tags read from a file ----

    [TestMethod]
    public void AddLoaded_KeepsTheFileOrderAndSpellingAndTreatsAMissingValueAsEmpty()
    {
        TagCollection tags = NewTags();

        Assert.IsTrue(tags.AddLoaded("BUILD", "17", null));
        Assert.IsTrue(tags.AddLoaded("Flag", null, null));
        Assert.IsTrue(tags.AddLoaded(new string('n', 300), "long", null));

        Assert.HasCount(3, tags);
        Assert.AreEqual(new Tag("BUILD", "17"), tags[0]);
        Assert.AreEqual(new Tag("Flag", string.Empty), tags[1]);
        Assert.AreEqual("long", tags[new string('n', 300)]);
    }

    [TestMethod]
    public void AddLoaded_DropsEmptyAndDuplicateNamesKeepingTheFirstAndReportsPS0720Once()
    {
        TagCollection tags = NewTags();
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        Assert.IsTrue(tags.AddLoaded("Name", "first", reporter));
        Assert.IsFalse(tags.AddLoaded("NAME", "second", reporter));
        Assert.IsFalse(tags.AddLoaded(string.Empty, "third", reporter));
        Assert.IsFalse(tags.AddLoaded(null, "fourth", reporter));
        Assert.IsTrue(tags.AddLoaded("Other", "fifth", reporter));

        Assert.HasCount(2, tags);
        Assert.AreEqual(new Tag("Name", "first"), tags[0]);
        Assert.AreEqual(new Tag("Other", "fifth"), tags[1]);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0720", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void AddLoaded_WithoutAReporter_StillDropsTheTag()
    {
        TagCollection tags = NewTags();
        Assert.IsTrue(tags.AddLoaded("a", "1", null));

        Assert.IsFalse(tags.AddLoaded("A", "2", null));
        Assert.IsFalse(tags.AddLoaded(string.Empty, "3", null));

        Assert.HasCount(1, tags);
    }

    [TestMethod]
    public void AddLoaded_BeyondTheCountLimit_Throws()
    {
        TagCollection tags = NewTags();
        tags.MaxCount = 1;
        Assert.IsTrue(tags.AddLoaded("a", "1", null));

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => tags.AddLoaded("b", "2", null));
        Assert.HasCount(1, tags);
    }

    // ---- A large collection stays usable ----

    [TestMethod]
    public void ManyTags_AreFoundByNameAndRemovedInAnyOrder()
    {
        TagCollection tags = NewTags();
        for (int i = 0; i < 2000; i++)
        {
            tags.Add("Tag" + i.ToString(CultureInfo.InvariantCulture), i.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual("1999", tags["TAG1999"]);
        Assert.AreEqual(1000, tags.IndexOf("tag1000"));
        for (int i = 0; i < 2000; i += 2)
        {
            Assert.IsTrue(tags.Remove("TAG" + i.ToString(CultureInfo.InvariantCulture)));
        }

        Assert.HasCount(1000, tags);
        Assert.AreEqual(new Tag("Tag1", "1"), tags[0]);
        Assert.AreEqual(new Tag("Tag1999", "1999"), tags[999]);
        Assert.AreEqual(499, tags.IndexOf("Tag999"));
    }
}
