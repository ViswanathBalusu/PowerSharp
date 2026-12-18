// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Labels;

/// <summary>
/// The sensitivity labels of a presentation (T32.10.01, FR-SEC-184, FR-SEC-185, FR-SEC-189): labels keyed by label ID and site ID with set,
/// mark-removed, delete and clear, GUID validation, one mutation per call, rollback of a transaction, and the guarantee that labels never touch
/// slide content.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-184")]
[Requirement("FR-SEC-185")]
[Requirement("FR-SEC-189")]
public sealed class SensitivityLabelCollectionTests
{
    private static readonly Guid s_seed = new("2d8f41a7-6c03-4b95-8e1a-f4c7d92b0356");
    private static readonly Guid s_idA = new("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23");
    private static readonly Guid s_idB = new("c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24");
    private static readonly Guid s_siteA = new("9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592");
    private static readonly Guid s_siteB = new("e5d03b68-91a7-4c2f-b4e6-0f7a2c9d8153");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static SensitivityLabelCollection Labels(Presentation presentation)
    {
        return presentation.Security.SensitivityLabels;
    }

    private static Guid[] Ids(SensitivityLabelCollection labels)
    {
        return [.. labels.Select(static l => l.Id)];
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static AutoShape AddShape(Slide slide, string name)
    {
        var shape = new AutoShape { Name = name };
        slide.Shapes.Shapes.Add(shape);
        return shape;
    }

    // ---- The collection of a presentation ----

    [TestMethod]
    public void SensitivityLabels_OfANewPresentation_IsEmptyAndTheSameInstanceEachTime()
    {
        Presentation presentation = NewPresentation();

        SensitivityLabelCollection labels = presentation.Security.SensitivityLabels;

        Assert.AreSame(labels, presentation.Security.SensitivityLabels);
        Assert.IsEmpty(labels);
        Assert.IsFalse(labels.Contains(s_idA));
        Assert.IsFalse(labels.TryGet(s_idA, s_siteA, out SensitivityLabel? none));
        Assert.IsNull(none);
    }

    // ---- Set ----

    [TestMethod]
    public void Set_ANewPair_AddsAnEnabledLabelThatIsNotRemovedAndOwnedByTheSettings()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);

        SensitivityLabel label = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark);

        Assert.HasCount(1, labels);
        Assert.AreSame(label, labels[0]);
        Assert.AreEqual(s_idA, label.Id);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.IsTrue(label.Enabled);
        Assert.IsFalse(label.Removed);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
        Assert.AreEqual(ContentMarkings.Header | ContentMarkings.Watermark, label.ContentMarkings);
        Assert.AreEqual(5, (int)label.ContentMarkings, "Header is bit 0 and Watermark is bit 2 of contentBits.");
        Assert.IsNull(label.Name);
        Assert.IsNull(label.SetDate);
        Assert.IsNull(label.ActionId);
        Assert.AreSame(presentation.Security, label.Parent);
        Assert.AreSame(presentation, label.Presentation);
        Assert.IsTrue(labels.Contains(s_idA));
        Assert.IsTrue(labels.TryGet(s_idA, s_siteA, out SensitivityLabel? found));
        Assert.AreSame(label, found);
    }

    [TestMethod]
    public void Set_WithoutMarkings_UsesNone()
    {
        SensitivityLabel label = Labels(NewPresentation()).Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);

        Assert.AreEqual(ContentMarkings.None, label.ContentMarkings);
        Assert.AreEqual(LabelAssignmentMethod.Standard, label.Method);
    }

    [TestMethod]
    public void Set_NewPairs_AppendInOrder()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());

        _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);

        CollectionAssert.AreEqual(new[] { s_idB, s_idA }, Ids(labels));
    }

    [TestMethod]
    public void Set_AnExistingPair_UpdatesInPlaceAndKeepsPositionAndLegacyData()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel first = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);
        _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);
        var setDate = new DateTimeOffset(2025, 3, 14, 9, 26, 53, TimeSpan.Zero);
        var action = new Guid("a1b2c3d4-e5f6-4789-8abc-def012345678");
        first.Name = "Confidential";
        first.SetDate = setDate;
        first.ActionId = action;

        SensitivityLabel again = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Footer | ContentMarkings.Encryption);

        Assert.AreSame(first, again);
        Assert.HasCount(2, labels);
        Assert.AreSame(first, labels[0], "The label keeps its position.");
        Assert.AreEqual(LabelAssignmentMethod.Privileged, again.Method);
        Assert.AreEqual(ContentMarkings.Footer | ContentMarkings.Encryption, again.ContentMarkings, "The markings are replaced, not merged.");
        Assert.AreEqual("Confidential", again.Name);
        Assert.AreEqual(setDate, again.SetDate);
        Assert.AreEqual(action, again.ActionId);
    }

    [TestMethod]
    public void Set_ThePairOfALabelThatIsKeyedByBothIds_IsDistinctFromTheSameIdOfAnotherSite()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());

        SensitivityLabel inA = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);
        SensitivityLabel inB = labels.Set(s_idA, s_siteB, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);

        Assert.AreNotSame(inA, inB);
        Assert.HasCount(2, labels);
        Assert.IsTrue(labels.TryGet(s_idA, s_siteA, out SensitivityLabel? foundA));
        Assert.IsTrue(labels.TryGet(s_idA, s_siteB, out SensitivityLabel? foundB));
        Assert.AreSame(inA, foundA);
        Assert.AreSame(inB, foundB);
        Assert.IsFalse(labels.TryGet(s_idB, s_siteA, out _));
        Assert.AreEqual(ContentMarkings.Header, inA.ContentMarkings, "Updating one pair leaves the other alone.");
    }

    [TestMethod]
    public void Set_ALabelThatWasMarkedRemovedOrDisabled_PutsItBackInForce()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel label = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Remove(s_idA);
        label.Enabled = false;

        SensitivityLabel again = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);

        Assert.AreSame(label, again);
        Assert.IsTrue(again.Enabled);
        Assert.IsFalse(again.Removed);
    }

    // ---- Remove: mark removed ----

    [TestMethod]
    public void Remove_ByDefault_MarksTheLabelRemovedAndKeepsIt()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel label = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);
        _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);

        bool result = labels.Remove(s_idA);

        Assert.IsTrue(result);
        Assert.HasCount(2, labels);
        Assert.AreSame(label, labels[0]);
        Assert.IsTrue(label.Removed);
        Assert.IsTrue(label.Enabled, "Only the removed flag changes.");
        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
        Assert.AreEqual(ContentMarkings.Footer, label.ContentMarkings);
        Assert.IsFalse(labels[1].Removed, "Other labels are not touched.");
        Assert.AreSame(label.Parent, labels[1].Parent);
        Assert.IsTrue(labels.Contains(s_idA), "A label that is marked removed is still in the collection.");
        Assert.IsTrue(labels.TryGet(s_idA, s_siteA, out _));
    }

    [TestMethod]
    public void Remove_MarkRemovedExplicitly_IsTheDefaultBehaviour()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel label = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);

        Assert.IsTrue(labels.Remove(s_idA, LabelRemoval.MarkRemoved));

        Assert.IsTrue(label.Removed);
        Assert.HasCount(1, labels);
    }

    [TestMethod]
    public void Remove_ALabelThatIsMarkedRemovedAlready_AnswersTrueAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Remove(s_idA);
        long version = presentation.Version;

        Assert.IsTrue(labels.Remove(s_idA));

        Assert.AreEqual(version, presentation.Version);
        Assert.IsTrue(labels[0].Removed);
    }

    [TestMethod]
    public void Remove_AnIdThatTheCollectionDoesNotHave_AnswersFalseAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        long version = presentation.Version;

        Assert.IsFalse(labels.Remove(s_idB));
        Assert.IsFalse(labels.Remove(s_idB, LabelRemoval.Delete));
        Assert.IsFalse(labels.Remove(Guid.Empty));

        Assert.AreEqual(version, presentation.Version);
        Assert.HasCount(1, labels);
        Assert.IsFalse(labels[0].Removed);
    }

    // ---- Remove: delete ----

    [TestMethod]
    public void Remove_Delete_TakesTheLabelOutAndDetachesIt()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel doomed = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        SensitivityLabel kept = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);

        bool result = labels.Remove(s_idA, LabelRemoval.Delete);

        Assert.IsTrue(result);
        Assert.HasCount(1, labels);
        Assert.AreSame(kept, labels[0]);
        Assert.IsNull(doomed.Parent);
        Assert.IsNull(doomed.Presentation);
        Assert.IsFalse(labels.Contains(s_idA));
        Assert.IsFalse(labels.TryGet(s_idA, s_siteA, out _));
        Assert.IsFalse(doomed.Removed, "A deleted label is not marked; it just leaves.");
    }

    [TestMethod]
    public void Remove_DeleteThenSetAgain_AddsAFreshLabel()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel first = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);
        _ = labels.Remove(s_idA, LabelRemoval.Delete);

        SensitivityLabel second = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged);

        Assert.AreNotSame(first, second);
        Assert.HasCount(1, labels);
        Assert.AreEqual(ContentMarkings.None, second.ContentMarkings);
    }

    [TestMethod]
    public void Remove_AnIdOfSeveralSites_TakesAwayEveryLabelWithTheId()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Set(s_idA, s_siteB, LabelAssignmentMethod.Standard);

        Assert.IsTrue(labels.Remove(s_idA));

        Assert.IsTrue(labels.Single(static l => l.Id == s_idA && l.SiteId == s_siteA).Removed);
        Assert.IsTrue(labels.Single(static l => l.Id == s_idA && l.SiteId == s_siteB).Removed);
        Assert.IsFalse(labels.Single(static l => l.Id == s_idB).Removed);

        Assert.IsTrue(labels.Remove(s_idA, LabelRemoval.Delete));

        CollectionAssert.AreEqual(new[] { s_idB }, Ids(labels));
    }

    [TestMethod]
    public void Remove_WithAnUndefinedMode_IsRejectedAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        long version = presentation.Version;

        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => labels.Remove(s_idA, (LabelRemoval)7));

        Assert.AreEqual("mode", exception.ParamName);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(labels[0].Removed);
    }

    // ---- Clear ----

    [TestMethod]
    public void Clear_DeletesEveryLabelIncludingThoseMarkedRemoved()
    {
        SensitivityLabelCollection labels = Labels(NewPresentation());
        SensitivityLabel a = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        SensitivityLabel b = labels.Set(s_idB, s_siteB, LabelAssignmentMethod.Privileged);
        _ = labels.Remove(s_idB);

        labels.Clear();

        Assert.IsEmpty(labels);
        Assert.IsNull(a.Parent);
        Assert.IsNull(b.Parent);
        Assert.IsFalse(labels.Contains(s_idA));
        Assert.IsFalse(labels.TryGet(s_idB, s_siteB, out _));
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        Assert.HasCount(1, labels);
    }

    [TestMethod]
    public void Clear_OfAnEmptyCollection_ChangesNothing()
    {
        Presentation presentation = NewPresentation();
        long version = presentation.Version;

        Labels(presentation).Clear();

        Assert.AreEqual(version, presentation.Version);
    }

    // ---- One mutation per call ----

    [TestMethod]
    public void EachCallThatChangesSomething_RecordsExactlyOneMutation()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        long version = presentation.Version;

        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);
        Assert.AreEqual(version + 1, presentation.Version, "Set adds a label.");

        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Footer | ContentMarkings.Watermark);
        Assert.AreEqual(version + 2, presentation.Version, "Set updates several properties in one mutation.");

        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Footer | ContentMarkings.Watermark);
        Assert.AreEqual(version + 2, presentation.Version, "Setting what the label has already changes nothing.");

        _ = labels.Remove(s_idA);
        Assert.AreEqual(version + 3, presentation.Version, "Marking removed.");

        _ = labels.Remove(s_idA, LabelRemoval.Delete);
        Assert.AreEqual(version + 4, presentation.Version, "Deleting.");

        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);
        long before = presentation.Version;
        labels.Clear();
        Assert.AreEqual(before + 1, presentation.Version, "Clearing two labels is one mutation.");
    }

    [TestMethod]
    public void LabelProperties_Setters_RecordOneMutationEachAndIgnoreTheSameValue()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabel label = Labels(presentation).Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        long version = presentation.Version;

        label.Enabled = false;
        label.Removed = true;
        label.Method = LabelAssignmentMethod.Privileged;
        label.ContentMarkings = ContentMarkings.Encryption;
        label.Name = "Internal";
        label.SetDate = new DateTimeOffset(2024, 12, 1, 0, 0, 0, TimeSpan.FromHours(2));
        label.ActionId = s_idB;
        Assert.AreEqual(version + 7, presentation.Version);

        label.Enabled = false;
        label.Removed = true;
        label.Method = LabelAssignmentMethod.Privileged;
        label.ContentMarkings = ContentMarkings.Encryption;
        label.Name = "Internal";
        label.ActionId = s_idB;
        Assert.AreEqual(version + 7, presentation.Version, "Assigning the value a property has changes nothing.");
        Assert.IsFalse(label.Enabled);
        Assert.IsTrue(label.Removed);
        Assert.AreEqual("Internal", label.Name);
    }

    // ---- Validation (FR-SEC-189) ----

    [TestMethod]
    public void Set_WithAnEmptyLabelId_IsRejectedAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        long version = presentation.Version;

        ArgumentException exception = Assert.Throws<ArgumentException>(() => labels.Set(Guid.Empty, s_siteA, LabelAssignmentMethod.Standard));

        Assert.AreEqual("id", exception.ParamName);
        Assert.IsEmpty(labels);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Set_WithAnEmptySiteId_IsRejectedAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        long version = presentation.Version;

        ArgumentException exception = Assert.Throws<ArgumentException>(() => labels.Set(s_idA, Guid.Empty, LabelAssignmentMethod.Standard));

        Assert.AreEqual("siteId", exception.ParamName);
        Assert.IsEmpty(labels);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Set_WithAnUndefinedMethodOrAnUndefinedMarkingBit_IsRejectedAndLeavesTheLabelAsItWas()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        SensitivityLabel label = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);
        long version = presentation.Version;

        ArgumentOutOfRangeException method = Assert.Throws<ArgumentOutOfRangeException>(
            () => labels.Set(s_idB, s_siteA, (LabelAssignmentMethod)2));
        ArgumentOutOfRangeException markings = Assert.Throws<ArgumentOutOfRangeException>(
            () => labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, (ContentMarkings)16));
        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(
            () => labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, (ContentMarkings)(-1)));

        Assert.AreEqual("method", method.ParamName);
        Assert.AreEqual("markings", markings.ParamName);
        Assert.AreEqual("markings", negative.ParamName);
        Assert.HasCount(1, labels);
        Assert.AreEqual(LabelAssignmentMethod.Standard, label.Method);
        Assert.AreEqual(ContentMarkings.Header, label.ContentMarkings);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void LabelSetters_RefuseValuesThatAreNotMembers_AndKeepTheOldValue()
    {
        SensitivityLabel label = Labels(NewPresentation()).Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);

        Assert.Throws<ArgumentOutOfRangeException>(() => label.Method = (LabelAssignmentMethod)9);
        Assert.Throws<ArgumentOutOfRangeException>(() => label.ContentMarkings = (ContentMarkings)0x10);

        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
        Assert.AreEqual(ContentMarkings.Footer, label.ContentMarkings);
    }

    [TestMethod]
    public void ContentMarkings_HaveTheBitValuesOfContentBits()
    {
        Assert.AreEqual(0, (int)ContentMarkings.None);
        Assert.AreEqual(1, (int)ContentMarkings.Header);
        Assert.AreEqual(2, (int)ContentMarkings.Footer);
        Assert.AreEqual(4, (int)ContentMarkings.Watermark);
        Assert.AreEqual(8, (int)ContentMarkings.Encryption);
        Assert.AreEqual(0, (int)LabelAssignmentMethod.Standard);
        Assert.AreEqual(1, (int)LabelAssignmentMethod.Privileged);
        Assert.AreEqual(0, (int)LabelRemoval.MarkRemoved);
        Assert.AreEqual(1, (int)LabelRemoval.Delete);

        SensitivityLabel label = Labels(NewPresentation()).Set(
            s_idA,
            s_siteA,
            LabelAssignmentMethod.Standard,
            ContentMarkings.Header | ContentMarkings.Footer | ContentMarkings.Watermark | ContentMarkings.Encryption);
        Assert.AreEqual(15, (int)label.ContentMarkings);
    }

    [TestMethod]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23")]
    [DataRow("3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23")]
    [DataRow("{3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23}")]
    [DataRow("{3F2c8A14-7b51-4E9D-a6C0-1d8E5f7B9a23}")]
    public void TryParseIdentifier_ACanonicalGuid_IsAccepted(string text)
    {
        Assert.IsTrue(SensitivityLabel.TryParseIdentifier(text, out Guid value));
        Assert.AreEqual(new Guid(0x3f2c8a14, 0x7b51, 0x4e9d, 0xa6, 0xc0, 0x1d, 0x8e, 0x5f, 0x7b, 0x9a, 0x23), value);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("not a guid")]
    [DataRow("00000000-0000-0000-0000-000000000000")]
    [DataRow("{00000000-0000-0000-0000-000000000000}")]
    [DataRow("3f2c8a147b514e9da6c01d8e5f7b9a23")]
    [DataRow("(3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23)")]
    [DataRow(" 3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23")]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23 ")]
    [DataRow("{3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23")]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23}")]
    [DataRow("{{3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23}}")]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a2")]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a233")]
    [DataRow("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a2g")]
    [DataRow("{0x3f2c8a14,0x7b51,0x4e9d,{0xa6,0xc0,0x1d,0x8e,0x5f,0x7b,0x9a,0x23}}")]
    [DataRow("urn:uuid:3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23")]
    public void TryParseIdentifier_AnythingElse_IsRejected(string text)
    {
        Assert.IsFalse(SensitivityLabel.TryParseIdentifier(text, out Guid value));
        Assert.AreEqual(Guid.Empty, value);
    }

    [TestMethod]
    public void TryParseIdentifier_Null_IsRejected()
    {
        Assert.IsFalse(SensitivityLabel.TryParseIdentifier(null, out Guid value));
        Assert.AreEqual(Guid.Empty, value);
    }

    // ---- The limit of FR-SEC-230 ----

    [TestMethod]
    public void Set_BeyondTheLimitOf256Labels_ThrowsAndChangesNothing_YetUpdatesStillWork()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        for (int i = 1; i <= 256; i++)
        {
            _ = labels.Set(new Guid(i, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8), s_siteA, LabelAssignmentMethod.Standard);
        }

        long version = presentation.Version;

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => labels.Set(new Guid(257, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8), s_siteA, LabelAssignmentMethod.Standard));

        Assert.AreEqual("MaxLabelsPerDocument", exception.LimitId.Name);
        Assert.AreEqual(256L, exception.ConfiguredValue);
        Assert.AreEqual(257L, exception.ObservedValue);
        Assert.HasCount(256, labels);
        Assert.AreEqual(version, presentation.Version);

        SensitivityLabel existing = labels.Set(new Guid(7, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8), s_siteA, LabelAssignmentMethod.Privileged);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, existing.Method);
        Assert.HasCount(256, labels);
    }

    // ---- Labels are metadata only (FR-SEC-185) ----

    [TestMethod]
    public void Labels_WithEveryMarking_NeverTouchSlideContentOrEncryptTheDocument()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape title = AddShape(first, "Title");
        AutoShape body = AddShape(first, "Body");
        AutoShape other = AddShape(second, "Other");
        string[] before = SlideContent(presentation);
        long version = presentation.Version;
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;

        SensitivityLabelCollection labels = Labels(presentation);
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Footer | ContentMarkings.Watermark | ContentMarkings.Encryption);
        _ = labels.Set(s_idB, s_siteB, LabelAssignmentMethod.Standard, ContentMarkings.Encryption);
        labels[1].Name = "Highly Confidential";
        _ = labels.Remove(s_idB);
        _ = labels.Set(s_idB, s_siteB, LabelAssignmentMethod.Standard, ContentMarkings.Watermark);
        _ = labels.Remove(s_idA, LabelRemoval.Delete);
        labels.Clear();
        _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Encryption);

        CollectionAssert.AreEqual(before, SlideContent(presentation));
        Assert.HasCount(2, presentation.Slides);
        Assert.AreSame(first, presentation.Slides[0]);
        Assert.HasCount(2, first.Shapes.Shapes);
        Assert.AreSame(title, first.Shapes.Shapes[0]);
        Assert.AreSame(body, first.Shapes.Shapes[1]);
        Assert.AreSame(other, second.Shapes.Shapes[0]);
        Assert.IsNull(presentation.Security.Encryption, "An Encryption marking does not encrypt the document.");
        Assert.IsFalse(presentation.Security.HasPassword);
        Assert.IsGreaterThan(version, presentation.Version);
        Assert.IsNotEmpty(changes);
        foreach (PresentationChange change in changes)
        {
            Assert.IsTrue(
                change.Scope is SecuritySettings or SensitivityLabel,
                "A label operation changed " + change.Scope.GetType().Name + " instead of the security settings or a label.");
            Assert.IsNull(((ModelNode)change.Scope).FindAncestor<SlideBase>());
        }
    }

    private static string[] SlideContent(Presentation presentation)
    {
        var lines = new List<string>();
        foreach (Slide slide in presentation.Slides)
        {
            lines.Add("slide " + slide.Shapes.Shapes.Count);
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                lines.Add(shape.GetType().Name + "|" + shape.Id + "|" + shape.Name + "|" + shape.IsHidden);
            }
        }

        return [.. lines];
    }

    // ---- Transactions (the model is journaled) ----

    [TestMethod]
    public void ARolledBackTransaction_RestoresTheLabelsAndTheirIndex()
    {
        Presentation presentation = NewPresentation();
        SensitivityLabelCollection labels = Labels(presentation);
        SensitivityLabel original = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            _ = labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Encryption);
            _ = labels.Set(s_idB, s_siteA, LabelAssignmentMethod.Standard);
            _ = labels.Remove(s_idA);
            _ = labels.Remove(s_idB, LabelRemoval.Delete);
            labels.Clear();
            Assert.IsEmpty(labels);

            transaction.Rollback();
        }

        Assert.HasCount(1, labels);
        Assert.AreSame(original, labels[0]);
        Assert.AreEqual(LabelAssignmentMethod.Standard, original.Method);
        Assert.AreEqual(ContentMarkings.Header, original.ContentMarkings);
        Assert.IsFalse(original.Removed);
        Assert.IsTrue(labels.TryGet(s_idA, s_siteA, out SensitivityLabel? found));
        Assert.AreSame(original, found);
        Assert.IsFalse(labels.Contains(s_idB));
        Assert.AreSame(original, labels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard, ContentMarkings.Header), "The index still finds the label after the rollback.");
        Assert.HasCount(1, labels);
    }
}
