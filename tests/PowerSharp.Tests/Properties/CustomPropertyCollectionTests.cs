// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Properties;

/// <summary>
/// Tests of the custom properties of a presentation: setting, replacing, removing and finding by name with names compared
/// ordinally and ignoring case, the limits of a name and of the count, the order and identifiers, duplicates read from a file,
/// and cloning (T07.05.03, FR-DOM-183, FR-DOM-184, FR-DOM-190, SR-DOM-064).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-183")]
[Requirement("FR-DOM-190")]
public sealed class CustomPropertyCollectionTests
{
    private static readonly Guid s_seed = new("5b1c3e07-92a4-4d68-b3f1-0c7a9d2e4f86");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static PreservedPayload Entry(string name)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            "urn:test:x",
            "property",
            "<x:property xmlns:x=\"urn:test:x\" name=\"" + name + "\"/>",
            "x");
    }

    private static string[] Names(CustomPropertyCollection collection)
    {
        return [.. collection.Select(static p => p.Name)];
    }

    private static int[] Pids(CustomPropertyCollection collection)
    {
        return [.. collection.Select(static p => p.Pid)];
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- set, replace, find ----

    [TestMethod]
    public void Custom_OfANewPresentation_IsEmptyAndTheSameInstanceEachTime()
    {
        Presentation presentation = NewPresentation();

        CustomPropertyCollection custom = presentation.Properties.Custom;
        Assert.AreSame(custom, presentation.Properties.Custom);
        Assert.AreEqual(0, custom.Count);
        Assert.IsEmpty(new DocumentProperties().Custom);
    }

    [TestMethod]
    public void Set_NewNames_AppendInOrderWithIdentifiersFromTwo()
    {
        Presentation presentation = NewPresentation();
        CustomPropertyCollection custom = presentation.Properties.Custom;

        CustomProperty first = custom.Set("Project", PropertyValue.From("Atlas"));
        CustomProperty second = custom.Set("Budget", PropertyValue.From(1250.5));
        CustomProperty third = custom.Set("Approved", PropertyValue.From(true));

        AssertSequence(Names(custom), "Project", "Budget", "Approved");
        AssertSequence(Pids(custom), 2, 3, 4);
        Assert.AreSame(first, custom[0]);
        Assert.AreSame(second, custom[1]);
        Assert.AreSame(third, custom[2]);
        Assert.AreSame(presentation.Properties, first.Parent);
        Assert.IsNull(first.LinkTarget);
    }

    [TestMethod]
    public void Set_AnExistingNameInAnotherCase_ReplacesTheValueKeepingPlaceNameAndIdentifier()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        CustomProperty project = custom.Set("Project", PropertyValue.From("Atlas"));
        _ = custom.Set("Budget", PropertyValue.From(1));

        CustomProperty again = custom.Set("PROJECT", PropertyValue.From(42));

        Assert.AreSame(project, again);
        Assert.HasCount(2, custom);
        Assert.AreEqual("Project", again.Name);
        Assert.AreEqual(2, again.Pid);
        Assert.AreEqual(PropertyValueKind.Int32, again.Value.Kind);
        AssertSequence(Names(custom), "Project", "Budget");
    }

    [TestMethod]
    public void Lookup_IsOrdinalAndIgnoresCaseOnly()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        CustomProperty title = custom.Set("title", PropertyValue.From("a"));
        CustomProperty accent = custom.Set("\u00C4rger", PropertyValue.From("b"));

        Assert.IsTrue(custom.Contains("TITLE"));
        Assert.IsTrue(custom.TryGet("TiTlE", out CustomProperty? found));
        Assert.AreSame(title, found);
        Assert.AreSame(title, custom["Title"]);
        Assert.AreSame(accent, custom["\u00E4RGER"]);

        // Ordinal comparison does not fold the dotted capital I (U+0130) to i, and does not equate the sharp s with ss.
        Assert.IsFalse(custom.Contains("T\u0130TLE"));
        _ = custom.Set("Stra\u00DFe", PropertyValue.From("c"));
        Assert.IsFalse(custom.Contains("STRASSE"));
        Assert.HasCount(3, custom);
    }
    [TestMethod]
    public void Lookup_InTheCultureMatrix_DoesNotDependOnTheCurrentCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "en-US", "tr-TR", "az-Latn-AZ", "de-DE", "ja-JP" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                CustomPropertyCollection custom = NewPresentation().Properties.Custom;
                CustomProperty info = custom.Set("info", PropertyValue.From(1));
                _ = custom.Set("TITLE", PropertyValue.From(2));

                Assert.AreSame(info, custom["INFO"], name);
                Assert.IsTrue(custom.Contains("title"), name);
                Assert.IsFalse(custom.Contains("\u0130NFO"), name);
                Assert.IsFalse(custom.Contains("\u0131nfo"), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void TryGetContainsAndIndexer_ForAMissingName_AnswerNoAndTheIndexerThrows()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        _ = custom.Set("a", PropertyValue.From(1));

        Assert.IsFalse(custom.TryGet("b", out CustomProperty? found));
        Assert.IsNull(found);
        Assert.IsFalse(custom.Contains("b"));
        Assert.ThrowsExactly<KeyNotFoundException>(() => custom["b"]);
        Assert.ThrowsExactly<ArgumentNullException>(() => custom.Contains(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => custom.TryGet(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => custom.Remove(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => custom[null!]);
    }

    [TestMethod]
    public void Set_HoldsEveryKindOfValueAndReadsItBack()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        var date = new DateTimeOffset(2024, 6, 30, 12, 0, 0, TimeSpan.FromHours(2));
        var guid = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");
        PropertyValue[] values =
        [
            PropertyValue.From("text"),
            PropertyValue.From(-7),
            PropertyValue.From(-8L),
            PropertyValue.From(9u),
            PropertyValue.From(10UL),
            PropertyValue.From(1.5),
            PropertyValue.From(2.5f),
            PropertyValue.From(3.25m),
            PropertyValue.FromCurrency(4.5m),
            PropertyValue.From(true),
            PropertyValue.From(date),
            PropertyValue.From(guid),
            PropertyValue.From(new byte[] { 1, 2, 3 }),
            PropertyValue.FromError(0x80020009),
            PropertyValue.FromRaw("<vt:vector xmlns:vt=\"urn:x\" size=\"0\" baseType=\"i4\"/>"),
        ];

        for (int i = 0; i < values.Length; i++)
        {
            _ = custom.Set("p" + i.ToString(CultureInfo.InvariantCulture), values[i]);
        }

        Assert.HasCount(15, custom);
        for (int i = 0; i < values.Length; i++)
        {
            PropertyValue stored = custom["P" + i.ToString(CultureInfo.InvariantCulture)].Value;
            Assert.AreEqual(values[i], stored);
            Assert.AreEqual(values[i].Kind, stored.Kind);
        }

        Assert.AreEqual(15, custom.Select(static p => p.Value.Kind).Distinct().Count());
    }

    // ---- names ----

    [TestMethod]
    public void Set_AnInvalidName_ThrowsAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        long version = presentation.Version;

        ArgumentException empty = Assert.ThrowsExactly<ArgumentException>(() => custom.Set(string.Empty, PropertyValue.From(1)));
        ArgumentException tooLong = Assert.ThrowsExactly<ArgumentException>(
            () => custom.Set(new string('x', CustomPropertyCollection.MaxNameLength + 1), PropertyValue.From(1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => custom.Set(null!, PropertyValue.From(1)));

        Assert.AreEqual("name", empty.ParamName);
        Assert.AreEqual("name", tooLong.ParamName);
        Assert.IsEmpty(custom);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Set_NamesAtTheLimitAndWhiteSpaceNames_AreAccepted()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        string longest = new('x', 255);

        _ = custom.Set(longest, PropertyValue.From(1));
        _ = custom.Set(" ", PropertyValue.From(2));
        _ = custom.Set("\u00A0", PropertyValue.From(3));

        Assert.AreEqual(255, CustomPropertyCollection.MaxNameLength);
        Assert.HasCount(3, custom);
        Assert.IsTrue(custom.Contains(new string('X', 255)));
    }

    [TestMethod]
    public void Set_TheLengthOfAName_IsCountedInUtf16CodeUnits()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        string pairs = string.Concat(Enumerable.Repeat("\U0001F600", 127));

        _ = custom.Set(pairs + "a", PropertyValue.From(1));

        Assert.AreEqual(255, pairs.Length + 1);
        Assert.ThrowsExactly<ArgumentException>(() => custom.Set(pairs + "ab", PropertyValue.From(1)));
        Assert.ThrowsExactly<ArgumentException>(() => custom.Set(string.Concat(Enumerable.Repeat("\U0001F600", 128)), PropertyValue.From(1)));
        Assert.HasCount(1, custom);
    }

    // ---- remove, clear, order, identifiers ----

    [TestMethod]
    public void Remove_ByNameInAnotherCase_RemovesAndDetachesTheProperty()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        _ = custom.Set("a", PropertyValue.From(1));
        CustomProperty b = custom.Set("b", PropertyValue.From(2));
        _ = custom.Set("c", PropertyValue.From(3));

        Assert.IsTrue(custom.Remove("B"));
        Assert.IsFalse(custom.Remove("B"));

        AssertSequence(Names(custom), "a", "c");
        Assert.IsNull(b.Parent);
        Assert.IsFalse(custom.Contains("b"));
    }

    [TestMethod]
    public void Set_AfterARemoval_TakesOneMoreThanTheLargestIdentifierThatIsLeft()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        _ = custom.Set("a", PropertyValue.From(1));
        _ = custom.Set("b", PropertyValue.From(2));
        _ = custom.Set("c", PropertyValue.From(3));

        _ = custom.Remove("b");
        CustomProperty d = custom.Set("d", PropertyValue.From(4));
        _ = custom.Remove("d");
        _ = custom.Remove("c");
        CustomProperty e = custom.Set("e", PropertyValue.From(5));

        Assert.AreEqual(5, d.Pid);
        Assert.AreEqual(3, e.Pid);
        AssertSequence(Pids(custom), 2, 3);
        AssertSequence(Names(custom), "a", "e");
    }

    [TestMethod]
    public void Clear_RemovesEverythingAndRestartsTheIdentifiersAtTwo()
    {
        Presentation presentation = NewPresentation();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set("a", PropertyValue.From(1));
        _ = custom.Set("b", PropertyValue.From(2));
        long version = presentation.Version;

        custom.Clear();
        long afterClear = presentation.Version;
        custom.Clear();

        Assert.IsEmpty(custom);
        Assert.AreEqual(version + 1, afterClear);
        Assert.AreEqual(afterClear, presentation.Version);
        Assert.AreEqual(2, custom.Set("c", PropertyValue.From(3)).Pid);
    }

    [TestMethod]
    public void Mutations_RecordOneChangeEachAndAnEqualValueRecordsNone()
    {
        Presentation presentation = NewPresentation();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        long version = presentation.Version;

        CustomProperty a = custom.Set("a", PropertyValue.From(1));
        Assert.AreEqual(version + 1, presentation.Version);

        _ = custom.Set("A", PropertyValue.From(1));
        Assert.AreEqual(version + 1, presentation.Version, "An equal value records nothing.");

        _ = custom.Set("a", PropertyValue.From(2));
        Assert.AreEqual(version + 2, presentation.Version);

        a.LinkTarget = "bookmark";
        Assert.AreEqual(version + 3, presentation.Version);
        a.LinkTarget = "bookmark";
        Assert.AreEqual(version + 3, presentation.Version);

        Assert.IsFalse(custom.Remove("missing"));
        Assert.AreEqual(version + 3, presentation.Version);

        Assert.IsTrue(custom.Remove("a"));
        Assert.AreEqual(version + 4, presentation.Version);
    }

    [TestMethod]
    public void Mutations_OfTheCustomProperties_DoNotMoveTheAnchorsOfPreservedContent()
    {
        var properties = new DocumentProperties();
        properties.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:test:x",
            "kept",
            "<x:kept xmlns:x=\"urn:test:x\"/>",
            "x"));

        _ = properties.Custom.Set("a", PropertyValue.From(1));
        _ = properties.Custom.Set("b", PropertyValue.From(2));
        _ = properties.Custom.Remove("a");

        Assert.AreEqual(PreservedAnchor.BeforeChild(0), properties.Preserved[0].Anchor);
    }

    // ---- the count limit ----

    [TestMethod]
    public void Set_BeyondTheCountLimit_ThrowsAndReportsButReplacingStillWorks()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        CustomPropertyCollection custom = presentation.Properties.Custom;
        custom.MaxCount = 2;
        _ = custom.Set("a", PropertyValue.From(1));
        _ = custom.Set("b", PropertyValue.From(2));
        long version = presentation.Version;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => custom.Set("c", PropertyValue.From(3)));
        _ = custom.Set("A", PropertyValue.From(10));

        Assert.AreEqual(LimitIds.MaxCustomProperties, exception.LimitId);
        Assert.AreEqual(2L, exception.ConfiguredValue);
        Assert.AreEqual(3L, exception.ObservedValue);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.HasCount(2, custom);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(custom.Remove("a"));
        _ = custom.Set("c", PropertyValue.From(3));
        Assert.HasCount(2, custom);
    }

    [TestMethod]
    public void Set_OnAPresentationWithoutAReporter_StillThrowsTheLimitException()
    {
        var properties = new DocumentProperties();
        properties.Custom.MaxCount = 1;
        _ = properties.Custom.Set("a", PropertyValue.From(1));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => properties.Custom.Set("b", PropertyValue.From(2)));
    }

    [TestMethod]
    public void MaxCount_Defaults_ToTheCatalogLimit()
    {
        Assert.AreEqual(10_000L, new DocumentProperties().Custom.MaxCount);
        Assert.AreEqual(new ResourceLimits().MaxCustomProperties, new DocumentProperties().Custom.MaxCount);
    }

    // ---- properties read from a file ----

    [TestMethod]
    public void AddLoaded_KeepsTheIdentifiersOfTheFileAndNewOnesFollowTheLargest()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;

        CustomProperty seven = custom.AddLoaded("Seven", PropertyValue.From(7), 7, "mark");
        CustomProperty three = custom.AddLoaded("Three", PropertyValue.From(3), 3, null);
        CustomProperty none = custom.AddLoaded("NoPid", PropertyValue.From(0), null, null);
        CustomProperty next = custom.Set("Next", PropertyValue.From(9));

        Assert.AreEqual(7, seven.Pid);
        Assert.AreEqual("mark", seven.LinkTarget);
        Assert.AreEqual(3, three.Pid);
        Assert.AreEqual(8, none.Pid);
        Assert.AreEqual(9, next.Pid);
        AssertSequence(Names(custom), "Seven", "Three", "NoPid", "Next");
    }

    [TestMethod]
    public void AddLoaded_ADuplicateOrAnInvalidName_Throws()
    {
        CustomPropertyCollection custom = NewPresentation().Properties.Custom;
        _ = custom.AddLoaded("Name", PropertyValue.From(1), 2, null);

        Assert.ThrowsExactly<ArgumentException>(() => custom.AddLoaded("NAME", PropertyValue.From(2), 3, null));
        Assert.ThrowsExactly<ArgumentException>(() => custom.AddLoaded(string.Empty, PropertyValue.From(2), 3, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => custom.AddLoaded(null!, PropertyValue.From(2), 3, null));
        Assert.HasCount(1, custom);
    }

    [TestMethod]
    public void PreserveDuplicate_KeepsTheFirstPropertyPreservesTheLaterOnesAndReportsOnce()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        CustomPropertyCollection custom = presentation.Properties.Custom;
        CustomProperty first = custom.AddLoaded("Owner", PropertyValue.From("first"), 2, null);
        PreservedPayload second = Entry("Owner");
        PreservedPayload third = Entry("OWNER");

        custom.PreserveDuplicate(second, reporter);
        custom.PreserveDuplicate(third, reporter);

        Assert.HasCount(1, custom);
        Assert.AreSame(first, custom["owner"]);
        Assert.IsTrue(first.Value.TryGet(out string? text));
        Assert.AreEqual("first", text);
        AssertSequence(presentation.Properties.Preserved.ToArray(), second, third);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0714", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void PreserveDuplicate_WithoutAReporter_StillKeepsTheEntry()
    {
        var properties = new DocumentProperties();
        PreservedPayload entry = Entry("a");

        properties.Custom.PreserveDuplicate(entry, null);

        Assert.AreSame(entry, properties.Preserved[0]);
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.Custom.PreserveDuplicate(null!, null));
    }

    // ---- clone and clear ----

    [TestMethod]
    public void Clone_CopiesTheCustomPropertiesDeeplyWithOrderIdentifiersAndLinks()
    {
        var original = new DocumentProperties();
        _ = original.Custom.AddLoaded("B", PropertyValue.From("b"), 9, "link");
        _ = original.Custom.AddLoaded("A", PropertyValue.From(2), 4, null);
        original.Custom.MaxCount = 77;
        original.Custom["A"].Preserved.Add(Entry("kept"));

        DocumentProperties copy = original.Clone();

        AssertSequence(Names(copy.Custom), "B", "A");
        AssertSequence(Pids(copy.Custom), 9, 4);
        Assert.AreEqual("link", copy.Custom["b"].LinkTarget);
        Assert.AreEqual(77L, copy.Custom.MaxCount);
        Assert.HasCount(1, copy.Custom["A"].Preserved);
        Assert.AreNotSame(original.Custom["A"], copy.Custom["A"]);

        copy.Custom["A"].Value = PropertyValue.From(99);
        _ = copy.Custom.Set("C", PropertyValue.From(3));
        _ = copy.Custom.Remove("B");

        Assert.HasCount(2, original.Custom);
        Assert.IsTrue(original.Custom["A"].Value.TryGet(out int number));
        Assert.AreEqual(2, number);
        Assert.IsTrue(original.Custom.Contains("B"));
        Assert.IsNull(copy.Parent);
        Assert.AreSame(copy, copy.Custom[0].Parent);
    }

    [TestMethod]
    public void ClearBuiltIn_LeavesTheCustomProperties()
    {
        var properties = new DocumentProperties();
        properties.Core.Title = "Title";
        _ = properties.Custom.Set("keep", PropertyValue.From(1));

        properties.ClearBuiltIn();

        Assert.IsNull(properties.Core.Title);
        Assert.HasCount(1, properties.Custom);
    }
}
