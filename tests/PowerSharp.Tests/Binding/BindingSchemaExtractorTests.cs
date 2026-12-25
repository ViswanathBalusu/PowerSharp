// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Binding;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>The schema of the data of a template (T40.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-048")]
public sealed class BindingSchemaExtractorTests
{
    private static JsonElement Extract(params string[] paragraphs)
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, paragraphs);
        return deck.ExtractBindingSchema();
    }

    private static string Required(JsonElement schema)
    {
        return schema.TryGetProperty("required", out JsonElement names) ? string.Join(',', names.EnumerateArray().Select(static name => name.GetString())) : string.Empty;
    }

    [TestMethod]
    public void ATemplateWithEveryConstruct_HasTheSchemaOfTheSnapshot_AndItsDataFollowsIt()
    {
        using Presentation deck = BindingTemplateBuilder.Report();
        long version = deck.Version;

        JsonElement schema = deck.ExtractBindingSchema();

        Snapshot.Match(schema.GetRawText(), extension: ".json");
        Assert.AreEqual(version, deck.Version);
        JsonSchemaValidationResult validation = JsonSchemaValidator.Create(schema).Validate(BindingDecks.Json(BindingTemplateBuilder.ReportData));
        Assert.IsTrue(validation.IsValid, string.Join('\n', validation.Violations));
        Assert.IsFalse(JsonSchemaValidator.Create(schema).Validate(BindingDecks.Json("{}")).IsValid);
    }

    [TestMethod]
    [DataRow("{{a | number(\"0\")}}", "number")]
    [DataRow("{{a | percent(0)}}", "number")]
    [DataRow("{{a | currency(\"EUR\")}}", "number")]
    [DataRow("{{a | date(\"yyyy\")}}", "string")]
    [DataRow("{{#each a}}x{{/each}}", "array")]
    [DataRow("{{a[2]}}", "array")]
    [DataRow("{{a.b}}", "object")]
    public void TheUseOfAPath_GivesItsType(string text, string type)
    {
        JsonElement schema = Extract(text);

        Assert.AreEqual(type, schema.GetProperty("properties").GetProperty("a").GetProperty("type").GetString());
        Assert.AreEqual("a", Required(schema));
    }

    [TestMethod]
    public void ADate_HasItsFormat_AndAnIndexItsLength()
    {
        Assert.AreEqual("date", Extract("{{a | date(\"yyyy\")}}").GetProperty("properties").GetProperty("a").GetProperty("format").GetString());
        Assert.AreEqual(3, Extract("{{a[2]}}").GetProperty("properties").GetProperty("a").GetProperty("minItems").GetInt32());
    }

    [TestMethod]
    public void OnlyPathsOutsideOfConditions_AreRequired()
    {
        Assert.AreEqual("a", Required(Extract("{{a}}{{#if b}}{{c}}{{else}}{{d}}{{/if}}")));
        Assert.AreEqual("a,c", Required(Extract("{{a}}{{#if b}}{{c}}{{/if}}{{c}}")));
        Assert.AreEqual("c", Required(Extract("{{#if b}}{{c}}{{/if}}{{c}}")));
    }

    [TestMethod]
    public void ANameThatAScopeAroundHas_IsNotRequiredOfTheItems()
    {
        JsonElement schema = Extract("{{title}}", "{{#each items}}", "{{title}} {{name}} {{../title}} {{@index}}", "{{/each}}");

        Assert.AreEqual("title,items", Required(schema));
        Assert.AreEqual("name", Required(schema.GetProperty("properties").GetProperty("items").GetProperty("items")));
    }

    [TestMethod]
    public void MarkersOfSlidesAndShapes_AreRead()
    {
        using Presentation deck = BindingDecks.Create(2);
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items");
        BindingDecks.AddText(deck.Slides[0], "x").Name = "bind:name";
        _ = BindingDecks.AddMarker(deck.Slides[1], "bind:if=more");
        _ = BindingDecks.AddText(deck.Slides[1], "{{text}}");

        JsonElement schema = deck.ExtractBindingSchema();

        Assert.AreEqual("items", Required(schema));
        Assert.AreEqual("name", Required(schema.GetProperty("properties").GetProperty("items").GetProperty("items")));
        Assert.AreEqual("items,more,text", string.Join(',', schema.GetProperty("properties").EnumerateObject().Select(static property => property.Name)));
    }

    [TestMethod]
    public void ATemplateWithoutTags_TakesAnyObject()
    {
        Assert.AreEqual("""{"$schema":"https://json-schema.org/draft/2020-12/schema","type":"object"}""", Extract("plain").GetRawText());
    }

    [TestMethod]
    [DataRow("{{a +}}")]
    [DataRow("{{a | shout}}")]
    [DataRow("{{#each a}}")]
    [DataRow("{{/if}}")]
    public void ATemplateThatIsNotValid_IsAnErrorWithItsShape(string text)
    {
        using Presentation deck = BindingDecks.Create();
        string target = ElementRef.Of(BindingDecks.AddText(deck, text)).ToString();

        OpError error = Assert.ThrowsExactly<BindingException>(() => _ = deck.ExtractBindingSchema()).Errors.Single();
        Assert.AreEqual("PSA4003 " + target, error.Code + " " + error.Target);
        Assert.AreEqual("PSA4003 /template", Tool(deck));
    }

    [TestMethod]
    [Requirement("FR-ENH-053")]
    public void TheTool_GivesTheSchemaOfAnOpenDeck()
    {
        using Presentation deck = BindingTemplateBuilder.Report();

        ExtractBindingSchemaResult result = ExtractBindingSchemaTool.Run("t", handle => handle == "t" ? deck : null);

        Assert.AreEqual(deck.ExtractBindingSchema().GetRawText(), result.Schema);
        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual("PSA4010", ExtractBindingSchemaTool.Run("u", static _ => null).ErrorCode);
        Assert.AreEqual("PSA4010", ExtractBindingSchemaTool.Run(null, static _ => null).ErrorCode);
    }

    private static string Tool(Presentation deck)
    {
        ExtractBindingSchemaResult result = ExtractBindingSchemaTool.Run("t", _ => deck);
        Assert.IsNull(result.Schema);
        return result.ErrorCode + " " + result.JsonPointer;
    }
}
