// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Properties;

/// <summary>
/// Tests of the core and extended properties of a presentation: every property is a nullable declared value, the statistics, the
/// heading pairs and the titles of parts are read-only, <c>ClearBuiltIn</c> resets what the specification says and <c>Clone</c>
/// copies deeply (T07.05.01, FR-DOM-180, FR-DOM-181, FR-DOM-187).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-180")]
[Requirement("FR-DOM-181")]
[Requirement("FR-DOM-187")]
public sealed class BuiltInPropertiesTests
{
    private static readonly DateTimeOffset s_date = new(2024, 6, 30, 12, 34, 56, TimeSpan.FromMinutes(330));

    private static readonly string[] s_titles = ["Arial", "Calibri", "Intro"];

    private static readonly string[] s_coreNames =
    [
        "Title", "Subject", "Creator", "Keywords", "Description", "Category", "ContentStatus", "ContentType", "Identifier", "Language",
        "Version", "LastModifiedBy", "Revision", "Created", "Modified", "LastPrinted",
    ];

    private static readonly string[] s_statisticNames =
    [
        "Slides", "HiddenSlides", "Notes", "Paragraphs", "Words", "Characters", "CharactersWithSpaces", "Lines", "MultimediaClips", "Pages",
    ];

    private static readonly string[] s_otherExtendedNames =
    [
        "Application", "AppVersion", "Company", "Manager", "Template", "PresentationFormat", "HyperlinkBase", "TotalEditingTime",
        "DocSecurity", "ScaleCrop", "LinksUpToDate", "SharedDoc", "HyperlinksChanged", "HasDigitalSignature",
    ];

    private static PreservedPayload Payload(string name)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            "urn:test:x",
            name,
            "<x:" + name + " xmlns:x=\"urn:test:x\"/>",
            "x");
    }

    // Fills every settable property and every statistic with a value, so that nothing is left to the default.
    private static void FillAll(DocumentProperties properties)
    {
        CoreProperties core = properties.Core;
        core.Title = "Title";
        core.Subject = "Subject";
        core.Creator = "Creator";
        core.Keywords = "a, b";
        core.Description = "Description";
        core.Category = "Category";
        core.ContentStatus = "Draft";
        core.ContentType = "Presentation";
        core.Identifier = "id-1";
        core.Language = "en-US";
        core.Version = "1.2";
        core.LastModifiedBy = "Editor";
        core.Revision = "7";
        core.Created = s_date;
        core.Modified = s_date.AddDays(1);
        core.LastPrinted = s_date.AddDays(2);

        ExtendedProperties extended = properties.Extended;
        extended.Application = "PowerSharp";
        extended.AppVersion = "16.0000";
        extended.Company = "Company";
        extended.Manager = "Manager";
        extended.Template = "Office Theme";
        extended.PresentationFormat = "Widescreen";
        extended.HyperlinkBase = "https://example.test/";
        extended.TotalEditingTime = TimeSpan.FromMinutes(90);
        extended.DocSecurity = 2;
        extended.ScaleCrop = false;
        extended.LinksUpToDate = false;
        extended.SharedDoc = false;
        extended.HyperlinksChanged = true;
        extended.HasDigitalSignature = true;
        extended.SetHeadingPairs([new HeadingPair("Fonts Used", 2), new HeadingPair("Slide Titles", 1)]);
        extended.SetTitlesOfParts(s_titles);
        extended.Slides = 1;
        extended.HiddenSlides = 2;
        extended.Notes = 3;
        extended.Paragraphs = 4;
        extended.Words = 5;
        extended.Characters = 6;
        extended.CharactersWithSpaces = 7;
        extended.Lines = 8;
        extended.MultimediaClips = 9;
        extended.Pages = 10;
    }

    private static void AssertEveryDeclaredValueIsAbsent(DocumentProperties properties, bool statisticsToo)
    {
        foreach (string name in s_coreNames)
        {
            Assert.IsNull(Read(properties.Core, name), "Core." + name);
        }

        foreach (string name in s_otherExtendedNames)
        {
            Assert.IsNull(Read(properties.Extended, name), "Extended." + name);
        }

        Assert.IsEmpty(properties.Extended.HeadingPairs);
        Assert.IsEmpty(properties.Extended.TitlesOfParts);
        if (statisticsToo)
        {
            foreach (string name in s_statisticNames)
            {
                Assert.IsNull(Read(properties.Extended, name), "Extended." + name);
            }
        }
    }

    private static object? Read(object instance, string name)
    {
        return instance.GetType().GetProperty(name)!.GetValue(instance);
    }

    // ---- Shape of the types ----

    [TestMethod]
    public void EveryCoreProperty_IsANullableDeclaredValueWithAPublicSetter()
    {
        foreach (string name in s_coreNames)
        {
            PropertyInfo property = typeof(CoreProperties).GetProperty(name)!;

            Assert.IsNotNull(property, name);
            Assert.IsNotNull(property.GetSetMethod(), name + " has no public setter.");
            Assert.IsTrue(
                !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null,
                name + " is a non-nullable value type.");
        }

        Assert.HasCount(16, typeof(CoreProperties).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.DeclaringType == typeof(CoreProperties)).ToArray());
    }

    [TestMethod]
    public void EveryExtendedProperty_IsANullableDeclaredValue()
    {
        foreach (string name in s_otherExtendedNames.Concat(s_statisticNames))
        {
            PropertyInfo property = typeof(ExtendedProperties).GetProperty(name)!;

            Assert.IsNotNull(property, name);
            Assert.IsTrue(
                !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null,
                name + " is a non-nullable value type.");
        }
    }

    [TestMethod]
    public void TheStatisticsTheHeadingPairsAndTheTitlesOfParts_HaveNoPublicSetter()
    {
        foreach (string name in s_statisticNames.Concat(["HeadingPairs", "TitlesOfParts"]))
        {
            PropertyInfo property = typeof(ExtendedProperties).GetProperty(name)!;

            Assert.IsNotNull(property.GetGetMethod(), name);
            Assert.IsNull(property.GetSetMethod(), name + " is writable by the public API.");
        }

        foreach (string name in s_otherExtendedNames)
        {
            Assert.IsNotNull(typeof(ExtendedProperties).GetProperty(name)!.GetSetMethod(), name + " should be settable.");
        }
    }

    [TestMethod]
    public void TheHeadingPairsAndTheTitlesOfParts_CannotBeChangedThroughTheirListType()
    {
        var properties = new DocumentProperties();
        properties.Extended.SetHeadingPairs([new HeadingPair("Theme", 1)]);
        properties.Extended.SetTitlesOfParts(["Office Theme"]);

        Assert.IsNotInstanceOfType<HeadingPair[]>(properties.Extended.HeadingPairs);
        Assert.IsNotInstanceOfType<string[]>(properties.Extended.TitlesOfParts);
        Assert.IsTrue(((System.Collections.Generic.ICollection<HeadingPair>)properties.Extended.HeadingPairs).IsReadOnly);
        Assert.IsTrue(((System.Collections.Generic.ICollection<string>)properties.Extended.TitlesOfParts).IsReadOnly);
    }

    // ---- Defaults and values ----

    [TestMethod]
    public void ANewSet_DeclaresNothing()
    {
        var properties = new DocumentProperties();

        AssertEveryDeclaredValueIsAbsent(properties, statisticsToo: true);
        Assert.IsNotNull(properties.Core);
        Assert.IsNotNull(properties.Extended);
        Assert.AreSame(properties, properties.Core.Parent);
        Assert.AreSame(properties, properties.Extended.Parent);
        Assert.IsNull(properties.Presentation);
    }

    [TestMethod]
    public void EveryValue_ReadsBackAsAssigned_AndNullAndEmptyAreDifferent()
    {
        var properties = new DocumentProperties();
        FillAll(properties);

        Assert.AreEqual("Title", properties.Core.Title);
        Assert.AreEqual("Subject", properties.Core.Subject);
        Assert.AreEqual("Creator", properties.Core.Creator);
        Assert.AreEqual("a, b", properties.Core.Keywords);
        Assert.AreEqual("Description", properties.Core.Description);
        Assert.AreEqual("Category", properties.Core.Category);
        Assert.AreEqual("Draft", properties.Core.ContentStatus);
        Assert.AreEqual("Presentation", properties.Core.ContentType);
        Assert.AreEqual("id-1", properties.Core.Identifier);
        Assert.AreEqual("en-US", properties.Core.Language);
        Assert.AreEqual("1.2", properties.Core.Version);
        Assert.AreEqual("Editor", properties.Core.LastModifiedBy);
        Assert.AreEqual("7", properties.Core.Revision);
        Assert.AreEqual(s_date, properties.Core.Created);
        Assert.AreEqual(s_date.AddDays(1), properties.Core.Modified);
        Assert.AreEqual(s_date.AddDays(2), properties.Core.LastPrinted);

        Assert.AreEqual("PowerSharp", properties.Extended.Application);
        Assert.AreEqual("16.0000", properties.Extended.AppVersion);
        Assert.AreEqual("Company", properties.Extended.Company);
        Assert.AreEqual("Manager", properties.Extended.Manager);
        Assert.AreEqual("Office Theme", properties.Extended.Template);
        Assert.AreEqual("Widescreen", properties.Extended.PresentationFormat);
        Assert.AreEqual("https://example.test/", properties.Extended.HyperlinkBase);
        Assert.AreEqual(TimeSpan.FromMinutes(90), properties.Extended.TotalEditingTime);
        Assert.AreEqual(2, properties.Extended.DocSecurity);
        Assert.AreEqual(false, properties.Extended.ScaleCrop);
        Assert.AreEqual(false, properties.Extended.LinksUpToDate);
        Assert.AreEqual(false, properties.Extended.SharedDoc);
        Assert.AreEqual(true, properties.Extended.HyperlinksChanged);
        Assert.AreEqual(true, properties.Extended.HasDigitalSignature);
        CollectionAssert.AreEqual(new[] { new HeadingPair("Fonts Used", 2), new HeadingPair("Slide Titles", 1) }, properties.Extended.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(s_titles, properties.Extended.TitlesOfParts.ToArray());
        CollectionAssert.AreEqual(
            new int?[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 },
            new[]
            {
                properties.Extended.Slides, properties.Extended.HiddenSlides, properties.Extended.Notes, properties.Extended.Paragraphs,
                properties.Extended.Words, properties.Extended.Characters, properties.Extended.CharactersWithSpaces, properties.Extended.Lines,
                properties.Extended.MultimediaClips, properties.Extended.Pages,
            });

        properties.Core.Title = string.Empty;
        Assert.AreEqual(string.Empty, properties.Core.Title);
        properties.Core.Title = null;
        Assert.IsNull(properties.Core.Title);
    }

    [TestMethod]
    public void ADate_KeepsTheOffsetItWasGiven()
    {
        var properties = new DocumentProperties();
        properties.Core.Created = s_date;

        Assert.IsTrue(properties.Core.Created!.Value.EqualsExact(s_date));
    }

    // ---- Versioning ----

    [TestMethod]
    public void AnAssignmentThatChangesAValue_RecordsOneMutation_AndTheSameValueRecordsNone()
    {
        using var presentation = Presentation.Create();
        DocumentProperties properties = presentation.Properties;
        long version = presentation.Version;

        properties.Core.Title = "Quarterly";
        Assert.AreEqual(version + 1, presentation.Version);

        properties.Core.Title = "Quarterly";
        properties.Core.Subject = null;
        properties.Extended.Company = null;
        Assert.AreEqual(version + 1, presentation.Version);

        properties.Extended.TotalEditingTime = TimeSpan.FromMinutes(3);
        properties.Extended.HyperlinksChanged = false;
        properties.Core.Modified = s_date;
        Assert.AreEqual(version + 4, presentation.Version);

        properties.Extended.SetHeadingPairs([new HeadingPair("Theme", 1)]);
        Assert.AreEqual(version + 5, presentation.Version);
        properties.Extended.SetHeadingPairs([new HeadingPair("Theme", 1)]);
        properties.Extended.SetTitlesOfParts([]);
        Assert.AreEqual(version + 5, presentation.Version);
    }

    [TestMethod]
    public void ThePresentation_OwnsItsPropertiesForItsWholeLife()
    {
        using var presentation = Presentation.Create();

        DocumentProperties properties = presentation.Properties;

        Assert.AreSame(properties, presentation.Properties);
        Assert.AreSame(presentation, properties.Presentation);
        Assert.IsNull(properties.Parent);
        Assert.AreSame(presentation, properties.Core.Presentation);
        Assert.AreSame(presentation, properties.Extended.Presentation);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.Properties))!.GetSetMethod(nonPublic: true));
    }

    [TestMethod]
    public void ReadingThePropertiesOfAPresentation_RecordsNoMutation()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;

        _ = presentation.Properties.Core.Title;
        _ = presentation.Properties.Extended.Slides;

        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Statistics ----

    [TestMethod]
    public void TheStatistics_CanBeSetOnlyInsideTheLibrary_AndRecordAMutationThere()
    {
        using var presentation = Presentation.Create();
        ExtendedProperties extended = presentation.Properties.Extended;
        long version = presentation.Version;

        extended.Slides = 12;
        extended.Slides = 12;
        extended.SetTitlesOfParts(["A", "B"]);

        Assert.AreEqual(12, extended.Slides);
        Assert.AreEqual(version + 2, presentation.Version);
        Assert.HasCount(2, extended.TitlesOfParts);
    }

    [TestMethod]
    public void HeadingPairsAndTitles_RefuseNullsAndChangeNothing()
    {
        var properties = new DocumentProperties();
        properties.Extended.SetHeadingPairs([new HeadingPair("Theme", 1)]);

        Assert.ThrowsExactly<ArgumentNullException>(() => properties.Extended.SetHeadingPairs(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.Extended.SetHeadingPairs([new HeadingPair(null!, 1)]));
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.Extended.SetTitlesOfParts(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.Extended.SetTitlesOfParts(["A", null!]));

        CollectionAssert.AreEqual(new[] { new HeadingPair("Theme", 1) }, properties.Extended.HeadingPairs.ToArray());
        Assert.IsEmpty(properties.Extended.TitlesOfParts);
    }

    // ---- ClearBuiltIn ----

    [TestMethod]
    public void ClearBuiltIn_ResetsEveryCoreAndExtendedPropertyExceptTheStatistics()
    {
        var properties = new DocumentProperties();
        FillAll(properties);

        properties.ClearBuiltIn();

        AssertEveryDeclaredValueIsAbsent(properties, statisticsToo: false);
        CollectionAssert.AreEqual(
            new int?[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 },
            new[]
            {
                properties.Extended.Slides, properties.Extended.HiddenSlides, properties.Extended.Notes, properties.Extended.Paragraphs,
                properties.Extended.Words, properties.Extended.Characters, properties.Extended.CharactersWithSpaces, properties.Extended.Lines,
                properties.Extended.MultimediaClips, properties.Extended.Pages,
            });
    }

    [TestMethod]
    public void ClearBuiltIn_RecordsOneMutationForTheWholeCall_AndNoneWhenNothingWasDeclared()
    {
        using var presentation = Presentation.Create();
        DocumentProperties properties = presentation.Properties;

        // Create declares the creation time and the presentation format (FR-DOM-188, section 6.9); nothing is declared after this call.
        properties.ClearBuiltIn();
        long version = presentation.Version;

        properties.ClearBuiltIn();
        Assert.AreEqual(version, presentation.Version);

        FillAll(properties);
        long filled = presentation.Version;
        Assert.IsTrue(filled > version);

        properties.ClearBuiltIn();
        Assert.AreEqual(filled + 1, presentation.Version);

        properties.ClearBuiltIn();
        Assert.AreEqual(filled + 1, presentation.Version);
    }

    [TestMethod]
    public void ClearBuiltIn_OnJustTheStatistics_ChangesNothing()
    {
        using var presentation = Presentation.Create();
        presentation.Properties.ClearBuiltIn();
        presentation.Properties.Extended.Words = 40;
        long version = presentation.Version;

        presentation.Properties.ClearBuiltIn();

        Assert.AreEqual(40, presentation.Properties.Extended.Words);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ClearBuiltIn_KeepsPreservedContent()
    {
        var properties = new DocumentProperties();
        properties.Core.Preserved.Add(Payload("core"));
        properties.Extended.Preserved.Add(Payload("hlinks"));
        properties.Preserved.Add(Payload("set"));
        properties.Core.Title = "T";

        properties.ClearBuiltIn();

        Assert.IsNull(properties.Core.Title);
        Assert.HasCount(1, properties.Core.Preserved);
        Assert.HasCount(1, properties.Extended.Preserved);
        Assert.HasCount(1, properties.Preserved);
    }

    // ---- Clone ----

    [TestMethod]
    public void Clone_CopiesEveryValueIncludingTheStatistics()
    {
        var properties = new DocumentProperties();
        FillAll(properties);

        DocumentProperties copy = properties.Clone();

        foreach (string name in s_coreNames)
        {
            Assert.AreEqual(Read(properties.Core, name), Read(copy.Core, name), "Core." + name);
        }

        foreach (string name in s_otherExtendedNames.Concat(s_statisticNames))
        {
            Assert.AreEqual(Read(properties.Extended, name), Read(copy.Extended, name), "Extended." + name);
        }

        CollectionAssert.AreEqual(properties.Extended.HeadingPairs.ToArray(), copy.Extended.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(properties.Extended.TitlesOfParts.ToArray(), copy.Extended.TitlesOfParts.ToArray());
        Assert.IsTrue(copy.Core.Created!.Value.EqualsExact(s_date));
    }

    [TestMethod]
    public void Clone_IsDeep_NoNodeIsSharedAndEditsDoNotCross()
    {
        var properties = new DocumentProperties();
        FillAll(properties);

        DocumentProperties copy = properties.Clone();

        Assert.AreNotSame(properties, copy);
        Assert.AreNotSame(properties.Core, copy.Core);
        Assert.AreNotSame(properties.Extended, copy.Extended);
        Assert.AreSame(copy, copy.Core.Parent);
        Assert.AreSame(copy, copy.Extended.Parent);

        copy.Core.Title = "Changed";
        copy.Extended.Company = "Other";
        copy.Extended.Slides = 99;
        copy.Extended.SetHeadingPairs([]);
        copy.Extended.SetTitlesOfParts(["Only"]);
        properties.Core.Creator = "Someone else";

        Assert.AreEqual("Title", properties.Core.Title);
        Assert.AreEqual("Company", properties.Extended.Company);
        Assert.AreEqual(1, properties.Extended.Slides);
        Assert.HasCount(2, properties.Extended.HeadingPairs);
        Assert.HasCount(3, properties.Extended.TitlesOfParts);
        Assert.AreEqual("Creator", copy.Core.Creator);
    }

    [TestMethod]
    public void Clone_OfAPresentationsProperties_IsDetachedAndRecordsNothingOnThePresentation()
    {
        using var presentation = Presentation.Create();
        FillAll(presentation.Properties);
        long version = presentation.Version;

        DocumentProperties copy = presentation.Properties.Clone();
        copy.Core.Title = "Edited copy";
        copy.ClearBuiltIn();

        Assert.IsNull(copy.Presentation);
        Assert.IsNull(copy.Core.Presentation);
        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual("Title", presentation.Properties.Core.Title);
    }

    [TestMethod]
    public void Clone_OfAnEmptySet_IsEmpty()
    {
        DocumentProperties copy = new DocumentProperties().Clone();

        AssertEveryDeclaredValueIsAbsent(copy, statisticsToo: true);
    }

    [TestMethod]
    public void Clone_CopiesPreservedContentOfEveryNode()
    {
        var properties = new DocumentProperties();
        properties.Core.Preserved.Add(Payload("core"));
        properties.Extended.Preserved.Add(Payload("hlinks"));
        properties.Extended.Preserved.Add(Payload("digsig"));
        properties.Preserved.Add(Payload("set"));

        DocumentProperties copy = properties.Clone();

        Assert.HasCount(1, copy.Core.Preserved);
        Assert.HasCount(2, copy.Extended.Preserved);
        Assert.HasCount(1, copy.Preserved);
        Assert.AreNotSame(properties.Core.Preserved, copy.Core.Preserved);

        copy.Extended.Preserved.Add(Payload("more"));
        Assert.HasCount(2, properties.Extended.Preserved);
    }

    [TestMethod]
    public void Clone_OfASetWithoutPreservedContent_AllocatesNoPreservedLists()
    {
        DocumentProperties copy = new DocumentProperties().Clone();

        Assert.IsFalse(copy.HasPreserved);
        Assert.IsFalse(copy.Core.HasPreserved);
        Assert.IsFalse(copy.Extended.HasPreserved);
    }
}
