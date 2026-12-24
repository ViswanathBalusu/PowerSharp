// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Interactions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-130")]
[Requirement("SR-AGT-011")]
public sealed class InteractionContractTests
{
    private static readonly InputField[] s_fields =
    [
        new("title", "Title", InputFieldType.String, true),
        new("day", "Day", InputFieldType.String, false) { Format = "date" },
        new("count", "Slides", InputFieldType.Integer, false),
        new("share", "Share", InputFieldType.Number, false),
        new("notes", "With notes?", InputFieldType.Boolean, false),
        new("tone", "Tone", InputFieldType.Enum, true) { Values = ["formal", "relaxed"] },
    ];

    private static readonly ChoiceOption[] s_options = [new("board", "The board"), new("team", "The team")];

    [TestMethod]
    [DataRow(InteractionKind.Approval)]
    [DataRow(InteractionKind.OutlineReview)]
    [DataRow(InteractionKind.Input)]
    [DataRow(InteractionKind.Choice)]
    public void ToJson_EachKind_HasItsGoldenForm(InteractionKind kind)
    {
        string json = Sample(kind).ToJson();
        Assert.DoesNotContain('\n', json);
        Snapshot.Match(json, kind.ToString(), ".json");
    }

    [TestMethod]
    [DataRow(InteractionKind.Approval)]
    [DataRow(InteractionKind.Input)]
    [DataRow(InteractionKind.Choice)]
    [DataRow(InteractionKind.OutlineReview)]
    public void ResponseSchema_IsFlatAndClosed(InteractionKind kind)
    {
        JsonElement schema = Sample(kind).ResponseSchema;
        Assert.IsFalse(schema.GetProperty("additionalProperties").GetBoolean());
        foreach (JsonProperty member in schema.GetProperty("properties").EnumerateObject())
        {
            string type = member.Value.GetProperty("type").GetString()!;
            if (kind == InteractionKind.OutlineReview && member.Name == "editedArgs")
            {
                Assert.AreEqual("outline", member.Value.GetProperty("properties").EnumerateObject().Single().Name);
                Assert.IsFalse(member.Value.GetProperty("additionalProperties").GetBoolean());
            }
            else
            {
                Assert.Contains(type, (string[])["string", "number", "integer", "boolean"]);
                Assert.IsFalse(member.Value.TryGetProperty("properties", out _), member.Name);
            }
        }
    }

    [TestMethod]
    [DataRow(InteractionKind.Approval, """{"approved":true}""", true)]
    [DataRow(InteractionKind.Approval, """{"approved":false,"comment":"No."}""", true)]
    [DataRow(InteractionKind.Approval, """{}""", false)]
    [DataRow(InteractionKind.Approval, """{"approved":"true"}""", false)]
    [DataRow(InteractionKind.Approval, """{"approved":true,"editedArgs":{"ops":[]}}""", false)]
    [DataRow(InteractionKind.Approval, "\"approved\"", false)]
    [DataRow(InteractionKind.Choice, """{"choice":"team"}""", true)]
    [DataRow(InteractionKind.Choice, """{"choice":"The team"}""", false)]
    [DataRow(InteractionKind.Choice, """{"choice":["team"]}""", false)]
    [DataRow(InteractionKind.Input, """{"title":"Plan","tone":"formal"}""", true)]
    [DataRow(InteractionKind.Input, """{"title":"Plan","tone":"formal","day":"2026-01-02","count":3,"share":0.5,"notes":true}""", true)]
    [DataRow(InteractionKind.Input, """{"title":"Plan"}""", false)]
    [DataRow(InteractionKind.Input, """{"title":"Plan","tone":"loud"}""", false)]
    [DataRow(InteractionKind.Input, """{"title":"Plan","tone":"formal","count":1.5}""", false)]
    [DataRow(InteractionKind.Input, """{"title":"Plan","tone":"formal","more":1}""", false)]
    [DataRow(InteractionKind.OutlineReview, """{"approved":true}""", true)]
    [DataRow(InteractionKind.OutlineReview, """{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"twoColumn","title":"A","left":{"bullets":[{"text":"x"}]},"right":{"bullets":[{"text":"y"}]}}]}}}""", true)]
    [DataRow(InteractionKind.OutlineReview, """{"approved":true,"editedArgs":{"outline":{"slides":[{"kind":"nonsense"}]}}}""", false)]
    [DataRow(InteractionKind.OutlineReview, """{"approved":true,"editedArgs":{"template":"deck-1"}}""", false)]
    [DataRow(InteractionKind.OutlineReview, """{"approved":true,"editedArgs":{"outline":{"slides":[]},"name":"x"}}""", false)]
    public void Response_IsCheckedAgainstTheSchema(InteractionKind kind, string response, bool isValid)
    {
        JsonSchemaValidationResult result = JsonSchemaValidator.Create(Sample(kind).ResponseSchema).Validate(JsonElement.Parse(response));
        Assert.AreEqual(isValid, result.IsValid, string.Join("; ", result.Violations.Select(violation => violation.Message)));
    }

    [TestMethod]
    public void Comment_TooLong_IsRefused()
    {
        string comment = new('x', ResponseSchemas.MaxCommentLength + 1);
        Assert.IsFalse(JsonSchemaValidator.Create(ResponseSchemas.Approval).Validate(JsonElement.Parse("{\"approved\":false,\"comment\":\"" + comment + "\"}")).IsValid);
    }

    private static Interaction Sample(InteractionKind kind)
    {
        (JsonElement schema, InteractionPayload payload) = kind switch
        {
            InteractionKind.Approval => (ResponseSchemas.Approval, (InteractionPayload)new ApprovalPayload(
                "apply_operations", "Deletes 1 slide (number 3).", [new SlideImpact(ElementRef.Parse("slide:258"), SlideChangeKind.Deleted, 3, 0, 0, 0)], 7, "00ff")
            {
                MoreSlides = 1,
                Explanation = "I <b>only</b> tidy up.",
            }),
            InteractionKind.OutlineReview => (ResponseSchemas.OutlineReview, new OutlineReviewPayload(JsonElement.Parse("""{"slides":[{"kind":"title","title":"Plan"}]}"""), 2, 7, "00ff")),
            InteractionKind.Input => (ResponseSchemas.Input(s_fields), new InputPayload(s_fields)),
            _ => (ResponseSchemas.Choice(s_options), new ChoicePayload(s_options)),
        };
        return new Interaction(
            "i_00000000000000000000000000000001", kind, "A title", "A message", schema, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)), payload, "call_1");
    }
}
