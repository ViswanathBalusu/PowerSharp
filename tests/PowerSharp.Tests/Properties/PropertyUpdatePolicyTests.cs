// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Properties;

/// <summary>
/// Tests of the timestamp and revision policy: <c>Create</c> sets <c>Created</c> from the time provider, and saving applies
/// <c>UpdateModifiedTime</c>, <c>IncrementRevision</c> and <c>removePersonalInfoOnSave</c> to a copy of the properties, each alone
/// and combined, without changing the model (T07.05.04, FR-DOM-188, FR-DOM-189, IR-ARC-009).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-188")]
[Requirement("FR-DOM-189")]
[Requirement("IR-ARC-009")]
public sealed class PropertyUpdatePolicyTests
{
    private static readonly Guid s_seed = new("9d4e7a21-35bc-4f08-a6d1-2e8b0c5f7143");

    private static readonly DateTimeOffset s_created = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static readonly DateTimeOffset s_saved = new(2026, 11, 12, 13, 14, 15, TimeSpan.Zero);

    private static readonly DateTimeOffset s_loadedModified = new(2025, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));

    private static Presentation NewPresentation(DateTimeOffset? now = null)
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = new TestClock(now ?? s_created) });
    }

    // A presentation as a reader would leave it: the properties of a file, modified a year ago, by someone else.
    private static Presentation LoadedLike()
    {
        Presentation presentation = NewPresentation();
        CoreProperties core = presentation.Properties.Core;
        core.Creator = "Ada";
        core.LastModifiedBy = "Grace";
        core.Revision = "6";
        core.Modified = s_loadedModified;
        core.Title = "Quarterly";
        presentation.Properties.Extended.Manager = "Alan";
        presentation.MarkLoaded();
        return presentation;
    }

    private static SaveOptions SaveAt(DateTimeOffset when)
    {
        return new SaveOptions { TimeProvider = new TestClock(when) };
    }

    // ---- Create ----

    [TestMethod]
    public void Create_SetsCreatedFromTheTimeProviderAndLeavesTheOtherTimestampsAbsent()
    {
        Presentation presentation = NewPresentation();

        CoreProperties core = presentation.Properties.Core;
        Assert.AreEqual(s_created, core.Created);
        Assert.AreEqual(TimeSpan.Zero, core.Created!.Value.Offset);
        Assert.IsNull(core.Modified);
        Assert.IsNull(core.LastPrinted);
        Assert.IsNull(core.Revision);
        Assert.IsNull(core.LastModifiedBy);
        Assert.AreEqual("Widescreen", presentation.Properties.Extended.PresentationFormat);
    }

    [TestMethod]
    public void Create_DoesNotCountTheInitialPropertiesAsAMutation()
    {
        Presentation presentation = NewPresentation();

        Assert.AreEqual(0L, presentation.Version);
        _ = presentation.Properties;
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void Create_TwiceWithTheSameClock_GivesTheSameCreatedAndAnotherClockAnotherOne()
    {
        DateTimeOffset a = NewPresentation(s_created).Properties.Core.Created!.Value;
        DateTimeOffset b = NewPresentation(s_created).Properties.Core.Created!.Value;
        DateTimeOffset c = NewPresentation(s_saved).Properties.Core.Created!.Value;

        Assert.AreEqual(a, b);
        Assert.AreEqual(s_saved, c);
    }

    // ---- each flag alone ----

    [TestMethod]
    public void Prepare_WithDefaultOptions_ChangesNothingEvenWithAnotherClock()
    {
        Presentation presentation = LoadedLike();

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, SaveAt(s_saved));

        Assert.AreEqual(s_loadedModified, copy.Core.Modified);
        Assert.AreEqual("Grace", copy.Core.LastModifiedBy);
        Assert.AreEqual("6", copy.Core.Revision);
        Assert.AreEqual("Ada", copy.Core.Creator);
        Assert.AreEqual(s_created, copy.Core.Created);
    }

    [TestMethod]
    public void Prepare_WithUpdateModifiedTime_SetsModifiedFromTheClockInUtcAndLeavesTheRest()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual(s_saved, copy.Core.Modified);
        Assert.AreEqual(TimeSpan.Zero, copy.Core.Modified!.Value.Offset);
        Assert.AreEqual("Grace", copy.Core.LastModifiedBy, "No name was given, so the last-modified-by stays.");
        Assert.AreEqual("6", copy.Core.Revision);
        Assert.AreEqual("Ada", copy.Core.Creator);
        Assert.AreEqual(s_created, copy.Core.Created);
    }

    [TestMethod]
    public void Prepare_WithUpdateModifiedTimeAndAName_SetsLastModifiedBy()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, LastModifiedBy = "Edsger" };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual("Edsger", copy.Core.LastModifiedBy);
        Assert.AreEqual(s_saved, copy.Core.Modified);
    }

    [TestMethod]
    public void Prepare_WithANameButWithoutUpdateModifiedTime_ChangesNothing()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { LastModifiedBy = "Edsger" };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual("Grace", copy.Core.LastModifiedBy);
        Assert.AreEqual(s_loadedModified, copy.Core.Modified);
    }

    [TestMethod]
    public void Prepare_WithIncrementRevision_AddsOneAndLeavesTheTimestamps()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { IncrementRevision = true };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual("7", copy.Core.Revision);
        Assert.AreEqual(s_loadedModified, copy.Core.Modified);
        Assert.AreEqual("Grace", copy.Core.LastModifiedBy);
    }

    [TestMethod]
    [DataRow(null, "1")]
    [DataRow("", "1")]
    [DataRow("0", "1")]
    [DataRow("41", "42")]
    [DataRow("007", "8")]
    [DataRow("draft", "1")]
    [DataRow("-3", "1")]
    [DataRow("1.5", "1")]
    [DataRow("99999999999999999999", "1")]
    [DataRow("9223372036854775807", "9223372036854775807")]
    public void Prepare_WithIncrementRevision_TreatsAMissingOrNonNumericRevisionAsZero(string? before, string after)
    {
        Presentation presentation = NewPresentation();
        presentation.Properties.Core.Revision = before;

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { IncrementRevision = true });

        Assert.AreEqual(after, copy.Core.Revision);
    }

    [TestMethod]
    public void Prepare_WithRemovePersonalInfoOnSave_ClearsCreatorAndLastModifiedByOnly()
    {
        Presentation presentation = LoadedLike();
        presentation.Settings.RemovePersonalInfoOnSave = true;

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, SaveAt(s_saved));

        Assert.IsNull(copy.Core.Creator);
        Assert.IsNull(copy.Core.LastModifiedBy);
        Assert.AreEqual("Quarterly", copy.Core.Title);
        Assert.AreEqual(s_loadedModified, copy.Core.Modified);
        Assert.AreEqual("6", copy.Core.Revision);
        Assert.AreEqual(s_created, copy.Core.Created);
        Assert.AreEqual("Alan", copy.Extended.Manager);
        Assert.IsTrue(PropertyUpdatePolicy.RemovesPersonalInfo(presentation));
    }

    [TestMethod]
    public void Prepare_WithRemovePersonalInfoOnSaveFalseOrUndeclared_KeepsTheNames()
    {
        Presentation presentation = LoadedLike();

        Assert.AreEqual("Ada", PropertyUpdatePolicy.Prepare(presentation, new SaveOptions()).Core.Creator);
        Assert.IsFalse(PropertyUpdatePolicy.RemovesPersonalInfo(presentation));

        presentation.Settings.RemovePersonalInfoOnSave = false;
        Assert.AreEqual("Ada", PropertyUpdatePolicy.Prepare(presentation, new SaveOptions()).Core.Creator);
    }

    // ---- combined ----

    [TestMethod]
    public void Prepare_WithAllThree_AppliesTheTimeAndTheRevisionAndTheRemovalWins()
    {
        Presentation presentation = LoadedLike();
        presentation.Settings.RemovePersonalInfoOnSave = true;
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, IncrementRevision = true, LastModifiedBy = "Edsger" };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual(s_saved, copy.Core.Modified);
        Assert.AreEqual("7", copy.Core.Revision);
        Assert.IsNull(copy.Core.LastModifiedBy, "Removing personal information also removes the name that was just given.");
        Assert.IsNull(copy.Core.Creator);
        Assert.AreEqual("Quarterly", copy.Core.Title);
    }

    [TestMethod]
    public void Prepare_WithTimeAndRevision_AppliesBothAndKeepsTheNames()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, IncrementRevision = true, LastModifiedBy = "Edsger" };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual(s_saved, copy.Core.Modified);
        Assert.AreEqual("7", copy.Core.Revision);
        Assert.AreEqual("Edsger", copy.Core.LastModifiedBy);
        Assert.AreEqual("Ada", copy.Core.Creator);
    }

    [TestMethod]
    public void Prepare_WithRevisionAndRemoval_IncrementsAndClears()
    {
        Presentation presentation = LoadedLike();
        presentation.Settings.RemovePersonalInfoOnSave = true;

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { IncrementRevision = true });

        Assert.AreEqual("7", copy.Core.Revision);
        Assert.IsNull(copy.Core.Creator);
        Assert.AreEqual(s_loadedModified, copy.Core.Modified);
    }

    [TestMethod]
    public void Apply_IsTheStepTheCopyGoesThrough_InTheOrderTimeRevisionRemoval()
    {
        var properties = new DocumentProperties();
        properties.Core.Creator = "Ada";
        properties.Core.Revision = "1";
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, IncrementRevision = true, LastModifiedBy = "Edsger" };

        PropertyUpdatePolicy.Apply(properties, options, removePersonalInfo: false);

        Assert.AreEqual(s_saved, properties.Core.Modified);
        Assert.AreEqual("2", properties.Core.Revision);
        Assert.AreEqual("Edsger", properties.Core.LastModifiedBy);
        Assert.AreEqual("Ada", properties.Core.Creator);

        PropertyUpdatePolicy.Apply(properties, new SaveOptions(), removePersonalInfo: true);

        Assert.IsNull(properties.Core.Creator);
        Assert.IsNull(properties.Core.LastModifiedBy);
        Assert.AreEqual("2", properties.Core.Revision);
    }

    // ---- the model is not mutated; saving is deterministic ----

    [TestMethod]
    public void Prepare_DoesNotChangeThePresentationOrItsProperties()
    {
        Presentation presentation = LoadedLike();
        presentation.Settings.RemovePersonalInfoOnSave = true;
        _ = presentation.Properties.Custom.Set("Project", PropertyValue.From("Atlas"));
        long version = presentation.Version;
        SaveOptions options = SaveAt(s_saved) with
        {
            UpdateModifiedTime = true,
            IncrementRevision = true,
            LastModifiedBy = "Edsger",
            Statistics = StatisticsPolicy.Always,
        };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual(version, presentation.Version);
        CoreProperties core = presentation.Properties.Core;
        Assert.AreEqual(s_loadedModified, core.Modified);
        Assert.AreEqual("6", core.Revision);
        Assert.AreEqual("Ada", core.Creator);
        Assert.AreEqual("Grace", core.LastModifiedBy);
        Assert.IsNull(presentation.Properties.Extended.Slides);
        Assert.AreNotSame(presentation.Properties, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreEqual(0, copy.Extended.Slides);
        Assert.AreEqual("Atlas", ReadString(copy.Custom["project"]));
    }

    [TestMethod]
    public void Prepare_ForAPresentationWithoutPropertiesYet_CreatesNoneInTheModel()
    {
        var presentation = new Presentation();
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, IncrementRevision = true };

        DocumentProperties copy = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.IsNull(presentation.ExistingProperties);
        Assert.AreEqual(s_saved, copy.Core.Modified);
        Assert.AreEqual("1", copy.Core.Revision);
        Assert.IsNull(copy.Core.Created);
    }

    [TestMethod]
    public void Prepare_TwiceWithTheSameClockAndOptions_GivesTheSameValues()
    {
        Presentation presentation = LoadedLike();
        SaveOptions options = SaveAt(s_saved) with { UpdateModifiedTime = true, IncrementRevision = true };

        DocumentProperties first = PropertyUpdatePolicy.Prepare(presentation, options);
        DocumentProperties second = PropertyUpdatePolicy.Prepare(presentation, options);

        Assert.AreEqual(first.Core.Modified, second.Core.Modified);
        Assert.AreEqual("7", first.Core.Revision);
        Assert.AreEqual("7", second.Core.Revision, "The revision of the model did not move, so a second save gives the same one.");
    }

    [TestMethod]
    public void Prepare_ArgumentsAreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyUpdatePolicy.Prepare(null!, new SaveOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyUpdatePolicy.Prepare(new Presentation(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyUpdatePolicy.Apply(null!, new SaveOptions(), false));
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyUpdatePolicy.Apply(new DocumentProperties(), null!, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => PropertyUpdatePolicy.RemovesPersonalInfo(null!));
    }

    // ---- the options ----

    [TestMethod]
    public void SaveOptions_Defaults_ChangeNothing()
    {
        var options = new SaveOptions();

        Assert.IsFalse(options.UpdateModifiedTime);
        Assert.IsFalse(options.IncrementRevision);
        Assert.IsNull(options.LastModifiedBy);
        Assert.AreEqual(StatisticsPolicy.UpdateIfModified, options.Statistics);
        options.Validate();
    }

    [TestMethod]
    public void SaveOptions_Validate_RejectsAnUndefinedStatisticsPolicy()
    {
        var options = new SaveOptions { Statistics = (StatisticsPolicy)99 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        StringAssert.Contains(exception.Message, "Statistics");
    }

    private static string ReadString(CustomProperty property)
    {
        Assert.IsTrue(property.Value.TryGet(out string? text));
        return text;
    }
}
