// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Features;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-070")]
public sealed class StructuredResponsesTests
{
    private static readonly StructuredResponses s_responses = new("list", JsonElement.Parse("""{"type":"array","items":{"type":"integer"}}"""));

    [TestMethod]
    [DataRow("[1,2]")]
    [DataRow(" [1,2]\n")]
    [DataRow("```json\n[1,2]\n```")]
    [DataRow("```\n[1,2]```")]
    public void AnswerThatFits_IsRead(string text)
    {
        Assert.IsEmpty(s_responses.Read(text, out JsonElement value));
        Assert.AreEqual(2, value.GetArrayLength());
    }

    [TestMethod]
    [DataRow("Here it is: [1,2]", "/: ")]
    [DataRow("", "/: ")]
    [DataRow("[1,2", "/: ")]
    [DataRow("{}", "/: ")]
    [DataRow("[1,\"two\"]", "/1: ")]
    public void AnswerThatDoesNot_HasItsErrorsWithTheirPlace(string text, string start)
    {
        IReadOnlyList<string> errors = s_responses.Read(text, out JsonElement value);
        Assert.HasCount(1, errors);
        Assert.StartsWith(start, errors[0]);
        Assert.AreEqual(JsonValueKind.Undefined, value.ValueKind);
    }
}
