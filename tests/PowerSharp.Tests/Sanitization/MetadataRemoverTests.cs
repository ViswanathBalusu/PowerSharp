// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Objects;
using PowerSharp.Sanitization;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Tests of the removal of data about the presentation (T40.14.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
public sealed class MetadataRemoverTests
{
    [TestMethod]
    public void PersonalProperties_AreCleared_AndTheTitleStays()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        deck.Properties.Core.Title = "Plan";
        deck.Properties.Extended.Manager = "Somebody";

        _ = deck.Sanitize(SanitizeCategory.PersonalDocumentProperties);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsNull(loaded.Properties.Core.Creator);
        Assert.IsNull(loaded.Properties.Core.LastModifiedBy);
        Assert.IsTrue(string.IsNullOrEmpty(loaded.Properties.Extended.Company));
        Assert.IsTrue(string.IsNullOrEmpty(loaded.Properties.Extended.Manager));
        Assert.AreEqual("Plan", loaded.Properties.Core.Title);
        Assert.IsNotEmpty(loaded.Properties.Custom);
    }

    [TestMethod]
    public void CustomPropertiesAndLabels_AreApart()
    {
        using Presentation labels = SanitizeAssert.Seeded();
        using Presentation all = SanitizeAssert.Seeded();

        _ = labels.Sanitize(SanitizeCategory.SensitivityLabels);
        _ = all.Sanitize(SanitizeCategory.CustomProperties);

        Assert.AreEqual("Project", labels.Properties.Custom.Single().Name);
        Assert.IsEmpty(all.Properties.Custom);
        Assert.IsFalse(ObjectDecks.PartNames(labels.Bytes()).Any(static name => name.Contains("LabelInfo", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CustomXml_GoesWithTheTags()
    {
        using Presentation deck = SanitizeAssert.Seeded();

        _ = deck.Sanitize(SanitizeCategory.CustomXmlParts);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsFalse(loaded.Counts().ContainsKey(InspectionCategory.CustomXmlParts));
        Assert.IsFalse(ObjectDecks.PartNames(deck.Bytes()).Any(static name => name.StartsWith("customXml/", StringComparison.Ordinal) || name.Contains("/tags/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ThumbnailAndRevisionParts_AreNotWritten()
    {
        using Presentation deck = SanitizeAssert.Seeded();

        SanitizeResult result = deck.Sanitize(SanitizeCategory.Thumbnails, SanitizeCategory.RevisionAndCreationIds);
        using Presentation loaded = deck.SaveAndLoad();

        string[] names = ObjectDecks.PartNames(deck.Bytes());
        Assert.IsFalse(names.Any(static name => name.Contains("thumbnail", StringComparison.Ordinal) || name.Contains("revisionInfo", StringComparison.Ordinal)));
        Assert.IsTrue(result.Removals.Any(static removal => removal.PartNames.Contains("/docProps/thumbnail.jpeg") && removal.BytesFreed == ObjectDecks.Png.Length));
        Assert.IsNull(loaded.Slides[0].CreationId);
        Assert.IsTrue(loaded.Slides[0].Shapes.Shapes.All(static shape => shape.CreationId is null));
    }

    [TestMethod]
    public void TheIdThatAZoomNames_Stays_AndTheResultSaysSo()
    {
        using Presentation deck = ScanDecks.Create();
        Slide target = deck.Slides.Add(deck.Layouts[^1]);
        _ = deck.Slides[0].Shapes.Shapes.AddSlideZoom(target, ScanDecks.Box);

        SanitizeResult result = deck.Sanitize(SanitizeCategory.RevisionAndCreationIds);

        Assert.IsNotNull(target.CreationId);
        Assert.IsNull(deck.Slides[0].CreationId);
        Assert.AreEqual(ElementRef.Of(target), result.NotRemoved.Single().Refs.Single());
    }
}
