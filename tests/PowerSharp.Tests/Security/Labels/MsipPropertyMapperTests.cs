// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Security.Labels;

/// <summary>
/// The legacy label properties (T32.10.03, FR-SEC-182, FR-SEC-183, FR-SEC-189, SR-SEC-013, spec 32 section 6.5): <c>MSIP_Label_&lt;id&gt;_*</c> custom properties read into labels when the document has
/// no label metadata part, merged into the labels of the part when it has one (the part wins), and written back as strings only when <see cref="LabelOptions.WriteLegacyCustomProperties"/> is set.
/// </summary>
/// <remarks>
/// Names, strings and dates are literals written out by hand from the property names and value forms of the spec (SR-SEC-013), not produced by the code under test. There are no files that
/// Microsoft 365 produced in the repository (see the report of T32.10.02), so "legacy-only", "mixed" and "conflicting" files are the property sets and label lists that such files hold.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-182")]
[Requirement("FR-SEC-183")]
[Requirement("SR-SEC-013")]
public sealed class MsipPropertyMapperTests
{
    private const string IdA = "3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23";
    private const string IdB = "c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24";
    private const string SiteA = "9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592";
    private const string SiteB = "74a0c5e3-91d2-4b68-a3f7-0e2d8c6b1f49";
    private const string Action = "5e1d0c7a-2b94-4f36-8a71-c6d3e9f04b58";
    private const string Prefix = "MSIP_Label_";

    private static readonly Guid s_idA = new(IdA);
    private static readonly Guid s_idB = new(IdB);
    private static readonly Guid s_siteA = new(SiteA);
    private static readonly Guid s_siteB = new(SiteB);
    private static readonly Guid s_action = new(Action);
    private static readonly DateTimeOffset s_setDate = new(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static readonly LabelOptions s_write = new() { WriteLegacyCustomProperties = true };
    private static readonly string[] s_sevenNames =
    [
        Prefix + IdA + "_Enabled",
        Prefix + IdA + "_SetDate",
        Prefix + IdA + "_Method",
        Prefix + IdA + "_Name",
        Prefix + IdA + "_SiteId",
        Prefix + IdA + "_ActionId",
        Prefix + IdA + "_ContentBits",
    ];

    private static readonly string[] s_sevenValues = ["true", "2021-03-04T05:06:07Z", "Privileged", "Confidential", SiteA, Action, "5"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static void SetGroup(Presentation presentation, string id, string[] values, string site = SiteA, string? idInNames = null)
    {
        string name = idInNames ?? id;
        string[] suffixes = ["Enabled", "SetDate", "Method", "Name", "SiteId", "ActionId", "ContentBits"];
        for (int i = 0; i < suffixes.Length; i++)
        {
            string value = i == 4 && values[i] == SiteA ? site : values[i];
            _ = presentation.Properties.Custom.Set(Prefix + name + "_" + suffixes[i], PropertyValue.From(value));
        }
    }

    private static string Text(Presentation presentation, string name)
    {
        Assert.IsTrue(presentation.Properties.Custom.TryGet(name, out CustomProperty? property), name);
        Assert.IsTrue(property.Value.TryGet(out string? text), name + " is a string.");
        return text;
    }

    private static string[] Names(Presentation presentation)
    {
        return [.. presentation.Properties.Custom.Select(static property => property.Name)];
    }

    private static MsipReadResult Read(Presentation presentation, bool labelInfoPartExists, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        return MsipPropertyMapper.Read(presentation.Security, presentation.Properties.Custom, labelInfoPartExists, scope.Diagnostics);
    }

    // ---- reading: legacy only ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LegacyOnly_CreatesTheLabelFromAllSevenProperties()
    {
        using var presentation = Presentation.Create();
        SetGroup(presentation, IdA, s_sevenValues);
        var sink = new RecordingDiagnosticsSink();

        MsipReadResult result = Read(presentation, labelInfoPartExists: false, sink);

        Assert.AreEqual(new MsipReadResult(1, 1, 0), result);
        Assert.AreEqual(1, presentation.Security.SensitivityLabels.Count);
        SensitivityLabel label = presentation.Security.SensitivityLabels[0];
        Assert.AreEqual(s_idA, label.Id);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.IsTrue(label.Enabled);
        Assert.IsFalse(label.Removed);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
        Assert.AreEqual(ContentMarkings.Header | ContentMarkings.Watermark, label.ContentMarkings, "ContentBits 5 is Header (1) and Watermark (4).");
        Assert.AreEqual("Confidential", label.Name);
        Assert.AreEqual(s_setDate, label.SetDate);
        Assert.AreEqual(s_action, label.ActionId);
        sink.AssertNone();
        CollectionAssert.AreEqual(s_sevenNames, Names(presentation), "Reading changes no property.");
        for (int i = 0; i < s_sevenNames.Length; i++)
        {
            Assert.AreEqual(s_sevenValues[i], Text(presentation, s_sevenNames[i]));
        }
    }

    [TestMethod]
    public void Read_LegacyOnly_WithBracesUpperCaseAndMixedCaseSuffixes_ReadsTheSameLabel()
    {
        using var presentation = Presentation.Create();
        string braced = "{" + IdA.ToUpperInvariant() + "}";
        _ = presentation.Properties.Custom.Set(Prefix + braced + "_ENABLED", PropertyValue.From("TRUE"));
        _ = presentation.Properties.Custom.Set(Prefix + braced + "_siteid", PropertyValue.From("{" + SiteA.ToUpperInvariant() + "}"));
        _ = presentation.Properties.Custom.Set(Prefix + braced + "_method", PropertyValue.From("privileged"));

        MsipReadResult result = Read(presentation, labelInfoPartExists: false);

        Assert.AreEqual(1, result.Created);
        SensitivityLabel label = presentation.Security.SensitivityLabels.Single();
        Assert.AreEqual(s_idA, label.Id);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.IsTrue(label.Enabled);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, label.Method);
    }

    [TestMethod]
    public void Read_LegacyOnly_MissingOptionalProperties_TakeTheDocumentedDefaults()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(SiteA));

        MsipReadResult result = Read(presentation, labelInfoPartExists: false);

        Assert.AreEqual(1, result.Created);
        SensitivityLabel label = presentation.Security.SensitivityLabels.Single();
        Assert.IsFalse(label.Enabled, "Without _Enabled the label is not marked as in force.");
        Assert.AreEqual(LabelAssignmentMethod.Standard, label.Method);
        Assert.AreEqual(ContentMarkings.None, label.ContentMarkings);
        Assert.IsNull(label.Name);
        Assert.IsNull(label.SetDate);
        Assert.IsNull(label.ActionId);
    }

    [TestMethod]
    public void Read_LegacyOnly_ValuesOfOtherTypes_AreReadByTheirMeaning()
    {
        using var presentation = Presentation.Create();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set(Prefix + IdA + "_Enabled", PropertyValue.From(true));
        _ = custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(s_siteA));
        _ = custom.Set(Prefix + IdA + "_ContentBits", PropertyValue.From(10));
        _ = custom.Set(Prefix + IdA + "_SetDate", PropertyValue.From(s_setDate.ToOffset(TimeSpan.FromHours(2))));

        _ = Read(presentation, labelInfoPartExists: false);

        SensitivityLabel label = presentation.Security.SensitivityLabels.Single();
        Assert.IsTrue(label.Enabled);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.AreEqual(ContentMarkings.Footer | ContentMarkings.Encryption, label.ContentMarkings, "10 is Footer (2) and Encryption (8).");
        Assert.AreEqual(s_setDate, label.SetDate, "The same instant.");
    }

    [TestMethod]
    public void Read_LegacyOnly_ContentBitsBeyondTheKnownMarkings_AreDropped()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(SiteA));
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_ContentBits", PropertyValue.From("21"));

        _ = Read(presentation, labelInfoPartExists: false);

        Assert.AreEqual(ContentMarkings.Header | ContentMarkings.Watermark, presentation.Security.SensitivityLabels.Single().ContentMarkings, "21 is 16 + 4 + 1; 16 is no marking.");
    }

    [TestMethod]
    public void Read_TwoGroups_CreateTwoLabelsInOrderOfTheirFirstProperty()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_SiteId", PropertyValue.From(SiteB));
        _ = presentation.Properties.Custom.Set("Author", PropertyValue.From("someone"));
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(SiteA));
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_Enabled", PropertyValue.From("true"));

        MsipReadResult result = Read(presentation, labelInfoPartExists: false);

        Assert.AreEqual(2, result.Created);
        CollectionAssert.AreEqual(new[] { s_idB, s_idA }, presentation.Security.SensitivityLabels.Select(static label => label.Id).ToArray());
        Assert.IsTrue(presentation.Security.SensitivityLabels[0].Enabled);
        Assert.AreEqual(s_siteB, presentation.Security.SensitivityLabels[0].SiteId);
    }

    [TestMethod]
    public void Read_PropertiesThatAreNoLabelProperties_AreIgnored()
    {
        using var presentation = Presentation.Create();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set("MSIP_Label_" + IdA + "_Unknown", PropertyValue.From("x"));
        _ = custom.Set("MSIP_Label_Enabled", PropertyValue.From("true"));
        _ = custom.Set("MSIP_" + IdA + "_Enabled", PropertyValue.From("true"));
        _ = custom.Set("Label_" + IdA + "_Enabled", PropertyValue.From("true"));
        var sink = new RecordingDiagnosticsSink();

        MsipReadResult result = Read(presentation, labelInfoPartExists: false, sink);

        Assert.AreEqual(default, result);
        Assert.AreEqual(0, presentation.Security.SensitivityLabels.Count);
        sink.AssertNone();
    }

    // ---- reading: mixed and conflicting files -----------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MixedFile_AttachesNameDateAndActionToTheLabelOfThePart()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.Header)!;
        SetGroup(presentation, IdA, ["true", "2021-03-04T05:06:07Z", "Standard", "Confidential", SiteA, Action, "1"]);

        MsipReadResult result = Read(presentation, labelInfoPartExists: true);

        Assert.AreEqual(new MsipReadResult(0, 1, 0), result);
        Assert.AreEqual(1, presentation.Security.SensitivityLabels.Count);
        Assert.AreSame(label, presentation.Security.SensitivityLabels[0]);
        Assert.AreEqual("Confidential", label.Name);
        Assert.AreEqual(s_setDate, label.SetDate);
        Assert.AreEqual(s_action, label.ActionId);
    }

    [TestMethod]
    public void Read_ConflictingFile_TheLabelOfThePartWins()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.Header)!;
        SetGroup(presentation, IdA, ["false", "2021-03-04T05:06:07Z", "Privileged", "Secret", SiteA, Action, "8"]);

        _ = Read(presentation, labelInfoPartExists: true);

        Assert.IsTrue(label.Enabled, "The part says enabled; the legacy property says false.");
        Assert.AreEqual(LabelAssignmentMethod.Standard, label.Method);
        Assert.AreEqual(ContentMarkings.Header, label.ContentMarkings);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.AreEqual("Secret", label.Name, "What only the legacy properties carry is taken over.");
        Assert.AreEqual("false", Text(presentation, Prefix + IdA + "_Enabled"), "The property itself stays as it was loaded.");
    }

    [TestMethod]
    public void Read_ConflictingFile_AGroupOfAnotherTenantDoesNotAttach()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.None)!;
        SetGroup(presentation, IdA, ["true", "2021-03-04T05:06:07Z", "Standard", "Other tenant", SiteB, Action, "0"], site: SiteB);

        MsipReadResult result = Read(presentation, labelInfoPartExists: true);

        Assert.AreEqual(default, result);
        Assert.IsNull(label.Name);
        Assert.IsNull(label.SetDate);
        Assert.IsNull(label.ActionId);
        Assert.AreEqual(1, presentation.Security.SensitivityLabels.Count, "A group without an entry in the part creates no label when the part exists.");
    }

    [TestMethod]
    public void Read_AGroupWithoutSite_AttachesToEveryLabelWithTheId()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel first = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.None)!;
        SensitivityLabel second = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteB, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.None)!;
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_Name", PropertyValue.From("Shared"));

        MsipReadResult result = Read(presentation, labelInfoPartExists: true);

        Assert.AreEqual(1, result.Merged);
        Assert.AreEqual("Shared", first.Name);
        Assert.AreEqual("Shared", second.Name);
    }

    [TestMethod]
    public void Read_AGroupWithASite_AttachesOnlyToTheLabelOfThatTenant()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel first = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteA, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.None)!;
        SensitivityLabel second = presentation.Security.SensitivityLabels.AddLoaded(s_idA, s_siteB, enabled: true, removed: false, LabelAssignmentMethod.Standard, ContentMarkings.None)!;
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_Name", PropertyValue.From("Tenant B"));
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(SiteB));

        _ = Read(presentation, labelInfoPartExists: true);

        Assert.IsNull(first.Name);
        Assert.AreEqual("Tenant B", second.Name);
    }

    [TestMethod]
    public void Read_APartWithNoLabels_StillMeansThatNoLabelIsCreated()
    {
        using var presentation = Presentation.Create();
        SetGroup(presentation, IdA, s_sevenValues);

        MsipReadResult withPart = Read(presentation, labelInfoPartExists: true);

        Assert.AreEqual(default, withPart);
        Assert.AreEqual(0, presentation.Security.SensitivityLabels.Count);
    }

    // ---- reading: malformed groups (FR-SEC-189) ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_AnIdThatIsNoGuid_IsReportedOnceAndLeftInTheProperties()
    {
        using var presentation = Presentation.Create();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set(Prefix + "not-a-guid_Enabled", PropertyValue.From("true"));
        _ = custom.Set(Prefix + "not-a-guid_SiteId", PropertyValue.From(SiteA));
        _ = custom.Set(Prefix + "00000000-0000-0000-0000-000000000000_Enabled", PropertyValue.From("true"));
        var sink = new RecordingDiagnosticsSink();

        MsipReadResult result = Read(presentation, labelInfoPartExists: false, sink);

        Assert.AreEqual(new MsipReadResult(0, 0, 2), result);
        Assert.AreEqual(0, presentation.Security.SensitivityLabels.Count);
        sink.AssertCodes("PS3212", "PS3212");
        Assert.AreEqual(3, custom.Count, "The properties stay as they were read.");
    }

    [TestMethod]
    public void Read_ValuesThatAreNoValuesOfTheirField_LeaveTheGroupUnmapped()
    {
        using var presentation = Presentation.Create();
        SetGroup(presentation, IdA, ["maybe", "2021-03-04T05:06:07Z", "Standard", "x", SiteA, Action, "1"]);
        SetGroup(presentation, IdB, ["true", "2021-03-04T05:06:07Z", "Manual", "x", SiteB, Action, "1"], site: SiteB);
        var sink = new RecordingDiagnosticsSink();

        MsipReadResult result = Read(presentation, labelInfoPartExists: false, sink);

        Assert.AreEqual(new MsipReadResult(0, 0, 2), result);
        Assert.AreEqual(0, presentation.Security.SensitivityLabels.Count);
        sink.AssertCodes("PS3212", "PS3212");
    }

    [TestMethod]
    public void Read_AGroupWithoutAUsableSite_IsReportedAndCreatesNoLabel()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_Enabled", PropertyValue.From("true"));
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_Enabled", PropertyValue.From("true"));
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_SiteId", PropertyValue.From("{not a guid}"));
        var sink = new RecordingDiagnosticsSink();

        MsipReadResult result = Read(presentation, labelInfoPartExists: false, sink);

        Assert.AreEqual(2, result.Malformed);
        Assert.AreEqual(0, presentation.Security.SensitivityLabels.Count);
        sink.AssertCodes("PS3212", "PS3212");
    }

    [TestMethod]
    public void Read_TheLabelLimit_Applies()
    {
        using var presentation = Presentation.Create();
        presentation.Security.SensitivityLabels.MaxCount = 1;
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_SiteId", PropertyValue.From(SiteA));
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_SiteId", PropertyValue.From(SiteB));

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(presentation, labelInfoPartExists: false));
    }

    [TestMethod]
    public void Read_ValidatesItsArguments()
    {
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MsipPropertyMapper.Read(null!, presentation.Properties.Custom, false));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MsipPropertyMapper.Read(presentation.Security, null!, false));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MsipPropertyMapper.Write(null!, presentation.Properties.Custom, s_write));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => MsipPropertyMapper.Write(presentation.Security, null!, s_write));
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_WithoutTheOption_LeavesTheProperties()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header);
        _ = presentation.Properties.Custom.Set(Prefix + IdB + "_Enabled", PropertyValue.From("true"));

        Assert.IsFalse(MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, null));
        Assert.IsFalse(MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, new LabelOptions()));
        Assert.IsFalse(MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, new LabelOptions { WriteLegacyCustomProperties = false }));

        CollectionAssert.AreEqual(new[] { Prefix + IdB + "_Enabled" }, Names(presentation), "Left exactly as loaded: nothing added, nothing removed.");
    }

    [TestMethod]
    public void Write_Enabled_WritesTheSevenPropertiesAsStringsInOrder()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark);
        label.Name = "Confidential";
        label.SetDate = new DateTimeOffset(2021, 3, 4, 7, 6, 7, TimeSpan.FromHours(2));
        label.ActionId = s_action;

        bool changed = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.IsTrue(changed);
        CollectionAssert.AreEqual(s_sevenNames, Names(presentation));
        for (int i = 0; i < s_sevenNames.Length; i++)
        {
            Assert.AreEqual(s_sevenValues[i], Text(presentation, s_sevenNames[i]), s_sevenNames[i]);
        }
    }

    [TestMethod]
    public void Write_Enabled_WritesDisabledAndStandardLabelsAsFalseAndStandard()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        label.Enabled = false;

        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.AreEqual("false", Text(presentation, s_sevenNames[0]));
        Assert.AreEqual("Standard", Text(presentation, s_sevenNames[2]));
        Assert.AreEqual("0", Text(presentation, s_sevenNames[6]));
    }

    [TestMethod]
    public void Write_Enabled_LeavesOutWhatTheLabelDoesNotHave()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);

        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        CollectionAssert.AreEqual(new[] { s_sevenNames[0], s_sevenNames[2], s_sevenNames[4], s_sevenNames[6] }, Names(presentation), "No SetDate, Name or ActionId.");
    }

    [TestMethod]
    public void Write_Enabled_ADateWithAFraction_KeepsItInUtc()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        label.SetDate = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero).AddTicks(5_000_000);

        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.AreEqual("2021-03-04T05:06:07.5Z", Text(presentation, s_sevenNames[1]));
    }

    [TestMethod]
    public void Write_Enabled_UpdatesTheValueOfAnExistingPropertyAndKeepsItsPlace()
    {
        using var presentation = Presentation.Create();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        _ = custom.Set("First", PropertyValue.From("1"));
        _ = custom.Set(Prefix + IdA + "_Enabled", PropertyValue.From("true"));
        _ = custom.Set("Last", PropertyValue.From("2"));
        int pid = custom[Prefix + IdA + "_Enabled"].Pid;
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        label.Enabled = false;

        _ = MsipPropertyMapper.Write(presentation.Security, custom, s_write);

        Assert.AreEqual("false", Text(presentation, Prefix + IdA + "_Enabled"));
        Assert.AreEqual(pid, custom[Prefix + IdA + "_Enabled"].Pid);
        CollectionAssert.AreEqual(new[] { "First", Prefix + IdA + "_Enabled", "Last" }, Names(presentation).Take(3).ToArray());
        Assert.AreEqual("1", Text(presentation, "First"));
    }

    [TestMethod]
    public void Write_Enabled_APropertyThatAlreadySaysTheSame_IsNotRewritten()
    {
        using var presentation = Presentation.Create();
        CustomPropertyCollection custom = presentation.Properties.Custom;
        string braced = "{" + IdA.ToUpperInvariant() + "}";
        _ = custom.Set(Prefix + braced + "_Enabled", PropertyValue.From(true));
        _ = custom.Set(Prefix + braced + "_Method", PropertyValue.From("privileged"));
        _ = custom.Set(Prefix + braced + "_SiteId", PropertyValue.From("{" + SiteA.ToUpperInvariant() + "}"));
        _ = custom.Set(Prefix + braced + "_ContentBits", PropertyValue.From(1));
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header);

        bool changed = MsipPropertyMapper.Write(presentation.Security, custom, s_write);

        Assert.IsFalse(changed, "Same meaning, other text: nothing is touched.");
        Assert.AreEqual(4, custom.Count);
        Assert.IsTrue(custom[Prefix + braced + "_Enabled"].Value.TryGet(out bool _), "The Boolean stays a Boolean.");
        Assert.IsNotNull(label);
    }

    [TestMethod]
    public void Write_Enabled_Twice_ChangesNothingTheSecondTime()
    {
        using var presentation = Presentation.Create();
        SensitivityLabel label = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Privileged, ContentMarkings.Header);
        label.Name = "Confidential";
        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);
        string[] after = Names(presentation);

        bool changed = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.IsFalse(changed);
        CollectionAssert.AreEqual(after, Names(presentation));
    }

    [TestMethod]
    public void Write_Enabled_AMarkedRemovedLabelLosesItsProperties_AndOthersStay()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = presentation.Security.SensitivityLabels.Set(s_idB, s_siteB, LabelAssignmentMethod.Standard);
        _ = presentation.Properties.Custom.Set("Keep", PropertyValue.From("me"));
        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);
        Assert.AreEqual(1 + 4 + 4, presentation.Properties.Custom.Count);

        _ = presentation.Security.SensitivityLabels.Remove(s_idA);
        bool changed = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.IsTrue(changed);
        Assert.IsTrue(presentation.Properties.Custom.Contains("Keep"));
        Assert.IsFalse(Names(presentation).Any(static name => name.Contains(IdA, StringComparison.Ordinal)));
        Assert.AreEqual("true", Text(presentation, Prefix + IdB + "_Enabled"));
    }

    [TestMethod]
    public void Write_Enabled_ADeletedLabel_CannotComeBackFromItsProperties()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Security.SensitivityLabels.Set(s_idA, s_siteA, LabelAssignmentMethod.Standard);
        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        presentation.Security.SensitivityLabels.Clear();
        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.AreEqual(0, presentation.Properties.Custom.Count);
    }

    [TestMethod]
    public void Write_Enabled_AGroupThatIsNoLabel_IsNeverRemoved()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Properties.Custom.Set(Prefix + IdA + "_Enabled", PropertyValue.From("true"));
        _ = presentation.Properties.Custom.Set(Prefix + "not-a-guid_Enabled", PropertyValue.From("true"));
        _ = presentation.Security.SensitivityLabels.Set(s_idB, s_siteB, LabelAssignmentMethod.Standard);

        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.IsTrue(presentation.Properties.Custom.Contains(Prefix + IdA + "_Enabled"), "It has no site, so a load made no label of it either.");
        Assert.IsTrue(presentation.Properties.Custom.Contains(Prefix + "not-a-guid_Enabled"));
    }

    [TestMethod]
    public void Write_Enabled_OfTheLabelsOfAMixedFile_RoundTripsWhatWasRead()
    {
        using var presentation = Presentation.Create();
        SetGroup(presentation, IdA, s_sevenValues);
        _ = Read(presentation, labelInfoPartExists: false);
        string[] before = Names(presentation);

        bool changed = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.IsFalse(changed, "A group that was read is written as it is.");
        CollectionAssert.AreEqual(before, Names(presentation));
        for (int i = 0; i < s_sevenNames.Length; i++)
        {
            Assert.AreEqual(s_sevenValues[i], Text(presentation, s_sevenNames[i]));
        }
    }

    [TestMethod]
    public void Write_Enabled_ContentBitsOfTheLabelPartThatTheModelHasNoMarkingFor_AreWrittenBack()
    {
        using var presentation = Presentation.Create();
        ReadPart(
            presentation,
            "<clbl:labelList xmlns:clbl=\"http://schemas.microsoft.com/office/2020/mipLabelMetadata\"><clbl:label id=\"{" + IdA + "}\" enabled=\"1\" method=\"Standard\" siteId=\"{" + SiteA + "}\" contentBits=\"21\"/></clbl:labelList>");

        _ = MsipPropertyMapper.Write(presentation.Security, presentation.Properties.Custom, s_write);

        Assert.AreEqual("21", Text(presentation, s_sevenNames[6]), "16 is a bit that only the part knows.");
    }

    // One read of a label metadata part into a presentation, as the wiring does it.
    private static void ReadPart(Presentation presentation, string xml)
    {
        var mce = new MceOptions { Understood = PptxUnderstoodNamespaces.Default.With("http://schemas.microsoft.com/office/2020/mipLabelMetadata") };
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope, mceOptions: mce);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/docMetadata/LabelInfo.xml", ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, presentation.Security, scope);
        _ = LabelInfoReader.Read(context, reader, presentation.Security, recorder);
        while (reader.Read())
        {
        }

        recorder.Complete();
    }
}
