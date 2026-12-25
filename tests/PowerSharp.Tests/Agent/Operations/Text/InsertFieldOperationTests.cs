// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operation <c>insertField</c> (FR-TXT-429).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-429")]
public sealed class InsertFieldOperationTests
{
    [TestMethod]
    [DataRow("\"slideNumber\"", "slidenum")]
    [DataRow("\"dateTime\"", "datetime")]
    [DataRow("\"dateTime\", \"format\": 4", "datetime4")]
    [DataRow("\"footer\"", "footer")]
    [DataRow("\"datetime11\"", "datetime11")]
    public void Insert_WritesTheFieldOfTheTypedCall(string type, string token)
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ { \"op\": \"insertField\", \"target\": \"@B/text/para:1@5..5\", \"type\": " + type + " } ] }"));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        TextField field = TextOps.Body(deck).Paragraphs[1].Items.OfType<TextField>().Single();
        Assert.AreEqual(token, field.Type.Token);
        Assert.AreEqual(ElementRef.Of(field), result.Operations[0].Created.Single());
        Assert.AreEqual("Costs", ((Run)TextOps.Body(deck).Paragraphs[1].Items[0]).Text);
    }

    [TestMethod]
    public void Insert_IsTheTypedCall()
    {
        // The id of a field is new each time, so the slides are compared without it.
        Presentation deck = TextOps.Deck();
        _ = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:0@8..8", "type": "slideNumber", "language": "de-DE" } ] }"""));
        Presentation other = TextOps.Deck();
        TextOps.Body(other).Paragraphs[0].GetRange(8, 0).InsertField(FieldType.SlideNumber).Properties.Language = "de-DE";

        Assert.AreEqual(Slide(other), Slide(deck));

        static string Slide(Presentation presentation)
        {
            string xml = Formats.Pptx.Objects.ObjectDecks.Text(Formats.Pptx.Objects.ObjectDecks.Save(presentation), Formats.Pptx.Objects.ObjectDecks.Slide1);
            return System.Text.RegularExpressions.Regex.Replace(xml, "<a:fld id=\"[^\"]*\"", "<a:fld");
        }
    }

    [TestMethod]
    public void WrongRequests_SayWhatToDo()
    {
        OpError type = TextOps.Error("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:0@0..0", "type": "author" } ] }""", "PSA1112", "/type");
        CollectionAssert.Contains(type.Expected!.ToArray(), "slideNumber");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:0@0..0", "type": "dateTime", "format": 14 } ] }""", "PSA3806", "/format");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:0@0..0", "type": "footer", "format": 1 } ] }""", "PSA3805", "/format");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:0@0..0", "type": "footer", "language": "not a tag" } ] }""", "PSA1106", "/language");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertField", "target": "@B/text/para:2@6..6", "type": "footer" } ] }""", "PSA1103", "/target");
    }
}
