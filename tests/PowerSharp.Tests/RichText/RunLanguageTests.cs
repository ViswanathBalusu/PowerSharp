// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// The language setters of the run properties (T11.09.01, FR-TXT-210): the public setters accept only well-formed BCP 47 tags and
/// the reader entry points keep any string that a file holds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-210")]
public sealed class RunLanguageTests
{
    private static (Presentation Presentation, RunProperties Properties) Attached()
    {
        var presentation = new Presentation();
        var properties = new RunProperties();
        properties.AttachTo(presentation);
        return (presentation, properties);
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("EN-us")]
    [DataRow("zh-Hans-CN")]
    [DataRow("sl-rozaj-biske")]
    [DataRow("de-DE-u-co-phonebk")]
    [DataRow("x-private")]
    [DataRow("i-klingon")]
    public void Language_WellFormedTag_IsKeptVerbatim(string tag)
    {
        var properties = new RunProperties { Language = tag, AlternateLanguage = tag };

        Assert.AreEqual(tag, properties.Language);
        Assert.AreEqual(tag, properties.AlternateLanguage);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("en_US")]
    [DataRow("en-")]
    [DataRow("en US")]
    [DataRow(" en-US")]
    [DataRow("0409")]
    [DataRow("English_US")]
    [DataRow("en-US-US")]
    [DataRow("de-419-DE")]
    [DataRow("a-DE")]
    public void Language_IllFormedTag_ThrowsAndChangesNothing(string tag)
    {
        var properties = new RunProperties { Language = "fr-FR", AlternateLanguage = "de-DE" };

        ArgumentException language = Assert.ThrowsExactly<ArgumentException>(() => properties.Language = tag);
        ArgumentException alternate = Assert.ThrowsExactly<ArgumentException>(() => properties.AlternateLanguage = tag);

        Assert.AreEqual(nameof(RunProperties.Language), language.ParamName);
        Assert.AreEqual(nameof(RunProperties.AlternateLanguage), alternate.ParamName);
        Assert.AreEqual("fr-FR", properties.Language);
        Assert.AreEqual("de-DE", properties.AlternateLanguage);
    }

    [TestMethod]
    public void Language_Null_RemovesTheDeclaredValue()
    {
        var properties = new RunProperties { Language = "en-US", AlternateLanguage = "de-DE" };

        properties.Language = null;
        properties.AlternateLanguage = null;

        Assert.IsNull(properties.Language);
        Assert.IsNull(properties.AlternateLanguage);
    }

    [TestMethod]
    public void Language_RefusedTag_RecordsNoMutation()
    {
        (Presentation presentation, RunProperties properties) = Attached();
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => properties.Language = "en_US");
        Assert.ThrowsExactly<ArgumentException>(() => properties.AlternateLanguage = "");

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Reader_KeepsAnyStringVerbatim()
    {
        var properties = new RunProperties();

        properties.SetLanguageFromFile("0409");
        properties.SetAlternateLanguageFromFile("en_US ");

        Assert.AreEqual("0409", properties.Language);
        Assert.AreEqual("en_US ", properties.AlternateLanguage);

        properties.SetLanguageFromFile(string.Empty);
        Assert.AreEqual(string.Empty, properties.Language);

        properties.SetLanguageFromFile(null);
        properties.SetAlternateLanguageFromFile(null);
        Assert.IsNull(properties.Language);
        Assert.IsNull(properties.AlternateLanguage);
    }

    [TestMethod]
    public void Reader_ValueThatTheSetterRefuses_SurvivesACloneAndCanBeReplaced()
    {
        var properties = new RunProperties();
        properties.SetLanguageFromFile("EN_us");

        RunProperties copy = properties.Clone();
        Assert.AreEqual("EN_us", copy.Language);

        copy.Language = "en-US";
        Assert.AreEqual("en-US", copy.Language);
        Assert.AreEqual("EN_us", properties.Language);
    }

    [TestMethod]
    public void Reader_RecordsOneMutationPerChangeAndNothingForTheSameValue()
    {
        (Presentation presentation, RunProperties properties) = Attached();
        long before = presentation.Version;

        properties.SetLanguageFromFile("0409");
        Assert.AreEqual(before + 1, presentation.Version);

        properties.SetLanguageFromFile("0409");
        Assert.AreEqual(before + 1, presentation.Version);
    }
}
