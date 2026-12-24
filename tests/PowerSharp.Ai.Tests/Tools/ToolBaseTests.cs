// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-010")]
[Requirement("FR-AIS-101")]
public sealed class ToolBaseTests
{
    private static readonly ToolsetOptions s_all = new() { IncludeReportTools = true };

    private static readonly (string Tool, JsonTypeInfo Contract)[] s_contracts =
    [
        ("describe_presentation", ToolJsonContext.Default.DescribePresentationArguments), ("describe_slide", ToolJsonContext.Default.DescribeSlideArguments),
        ("describe_template", ToolJsonContext.Default.DeckArguments), ("find_text", ToolJsonContext.Default.FindTextArguments),
        ("render_slide", ToolJsonContext.Default.RenderSlideArguments), ("render_contact_sheet", ToolJsonContext.Default.RenderContactSheetArguments),
        ("lint_presentation", ToolJsonContext.Default.LintArguments), ("build_from_outline", ToolJsonContext.Default.BuildArguments),
        ("undo", ToolJsonContext.Default.UndoArguments), ("get_schema", ToolJsonContext.Default.GetSchemaArguments),
        ("explain_text_layout", ToolJsonContext.Default.TargetArguments), ("measure_text", ToolJsonContext.Default.TargetArguments),
        ("explain_formatting", ToolJsonContext.Default.TargetArguments), ("inspect_document", ToolJsonContext.Default.CategoriesArguments),
        ("scan_security", ToolJsonContext.Default.ScanArguments), ("check_accessibility", ToolJsonContext.Default.AccessibilityArguments),
        ("check_brand_kit", ToolJsonContext.Default.BrandArguments), ("derive_brand_kit", ToolJsonContext.Default.DeckArguments),
    ];

    [TestMethod]
    public async Task Tools_ArgumentSchemas_MatchTheContracts()
    {
        using TestSession test = await TestSession.CreateAsync(s_all);
        Assert.HasCount(test.Tools.Count - 1, s_contracts, "Only apply_operations has no contract: the request reader of the engine reads it, and has a test of its own for its defaults.");
        foreach ((string name, JsonTypeInfo contract) in s_contracts)
        {
            JsonElement schema = test.Tool(name).JsonSchema;
            string[] described = [.. schema.GetProperty("properties").EnumerateObject().Select(static member => member.Name).Order(StringComparer.Ordinal)];
            string[] read = [.. contract.Properties.Select(static member => member.Name).Order(StringComparer.Ordinal)];
            CollectionAssert.AreEqual(read, described, name);
            string[] required = [.. schema.GetProperty("required").EnumerateArray().Select(static item => item.GetString()!).Order(StringComparer.Ordinal)];
            string[] demanded = [.. contract.Properties.Where(static member => member.IsRequired).Select(static member => member.Name).Order(StringComparer.Ordinal)];
            CollectionAssert.AreEqual(demanded, required, name);
            Assert.IsFalse(schema.GetProperty("additionalProperties").GetBoolean(), name);
        }
    }

    [TestMethod]
    public async Task Tools_DefaultsOfTheSchemas_AreThoseOfTheContracts()
    {
        using TestSession test = await TestSession.CreateAsync(s_all);
        int count = 0;
        foreach ((string name, JsonTypeInfo contract) in s_contracts)
        {
            // Only the required members: the rest must come from the contract.
            string required = string.Join(',', contract.Properties.Where(static member => member.IsRequired).Select(static member => "\"" + member.Name + "\":\"x\""));
            object value = JsonSerializer.Deserialize("{" + required + "}", contract)!;
            foreach (JsonProperty member in test.Tool(name).JsonSchema.GetProperty("properties").EnumerateObject())
            {
                object? actual = contract.Properties.Single(item => item.Name == member.Name).Get!(value);
                if (!member.Value.TryGetProperty("default", out JsonElement expected))
                {
                    Assert.IsTrue(actual is null || contract.Properties.Single(item => item.Name == member.Name).IsRequired, name + "." + member.Name + " has a default that its schema hides.");
                    continue;
                }

                count++;
                Assert.AreEqual(expected.ToString(), actual is Enum ? JsonNamingPolicy.CamelCase.ConvertName(actual.ToString()!) : Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture), true, name + "." + member.Name);
            }
        }

        Assert.IsGreaterThan(15, count);
    }

    [TestMethod]
    [Requirement("FR-AIX-133")]
    public async Task ApplyOperations_DefaultsOfTheSchema_AreThoseOfTheEngine()
    {
        using TestSession test = await TestSession.CreateAsync();

        // A request without the optional members: what the engine then does is what the schema must say.
        ApplyOptions real = RequestReader.Read("{\"ops\":[]}", OperationRegistry.Core).Request!.Options;
        JsonElement properties = test.Tool("apply_operations").JsonSchema.GetProperty("properties");
        CollectionAssert.AreEquivalent(
            (string[])["deck", "ops", "ifMatchVersion", "atomic", "dryRun", "returnDiff", "lint"], properties.EnumerateObject().Select(static member => member.Name).ToArray());
        (string Name, bool Value)[] switches = [("atomic", real.Atomic), ("dryRun", real.DryRun), ("returnDiff", real.ReturnDiff), ("lint", real.Lint)];
        foreach ((string name, bool value) in switches)
        {
            Assert.AreEqual(value, properties.GetProperty(name).GetProperty("default").GetBoolean(), name);
        }

        Assert.IsNull(real.IfMatchVersion);
        Assert.IsFalse(properties.GetProperty("ifMatchVersion").TryGetProperty("default", out _));
    }

    [TestMethod]
    public async Task Tools_Metadata_IsCompleteAndTheExampleIsValid()
    {
        using TestSession test = await TestSession.CreateAsync(s_all);
        foreach (PowerSharpToolFunction tool in test.Tools.Cast<PowerSharpToolFunction>())
        {
            StringAssert.Matches(tool.Name, new("^[a-z]+(_[a-z]+)*$"));
            Assert.IsGreaterThan(3, tool.Title.Length);
            Assert.IsLessThanOrEqualTo(420, tool.Description.Length, tool.Name);
            int at = tool.Description.IndexOf("Example: ", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, at, tool.Name + " has no example.");
            Schemas.AssertValid(tool.JsonSchema, JsonElement.Parse(tool.Description[(at + 9)..]), tool.Name);
            Assert.IsNotNull(tool.ReturnJsonSchema);
            Assert.AreEqual("object", tool.ReturnJsonSchema.Value.GetProperty("type").GetString(), tool.Name);
            Assert.IsFalse(tool.Annotations.ReadOnly && tool.Annotations.Destructive, tool.Name);
            foreach (JsonProperty member in tool.JsonSchema.GetProperty("properties").EnumerateObject())
            {
                Assert.IsTrue(member.Value.TryGetProperty("description", out _), tool.Name + "." + member.Name);
            }
        }

        CollectionAssert.AreEqual(
            (string[])["apply_operations", "undo"],
            test.Tools.Cast<PowerSharpToolFunction>().Where(static tool => tool.Annotations.Destructive).Select(static tool => tool.Name).ToArray());
    }

    [TestMethod]
    public async Task InvokeAsync_PlainValuesAndJson_ReadAlike()
    {
        using TestSession test = await TestSession.CreateAsync();
        AIFunction tool = test.Tool("find_text");
        object? plain = await tool.InvokeAsync(new AIFunctionArguments { ["query"] = "2027", ["maxMatches"] = 1, ["matchCase"] = true, ["scopes"] = new List<string> { "slides" } });
        object? json = await tool.InvokeAsync(new AIFunctionArguments { ["query"] = JsonValue.Create("2027"), ["maxMatches"] = JsonElement.Parse("1"), ["matchCase"] = JsonElement.Parse("true"), ["scopes"] = new JsonArray("slides") });
        Assert.IsInstanceOfType<string>(plain);
        Assert.AreEqual(plain, json);
    }

    [TestMethod]
    [DataRow("describe_slide", "{}", "PSA3805", "/slide")]
    [DataRow("describe_slide", "{\"slide\":7}", "PSA3805", "/slide")]
    [DataRow("describe_presentation", "{\"detial\":\"full\"}", "PSA3805", "/detial")]
    [DataRow("describe_presentation", "{\"detail\":\"everything\"}", "PSA3805", "/detail")]
    [DataRow("undo", "{\"steps\":0}", "PSA3806", "/steps")]
    [DataRow("describe_slide", "{\"slide\":\"slide:9999\"}", "PSA3803", "/slide")]
    [DataRow("describe_slide", "{\"slide\":\"nonsense\"}", "PSA3803", "/slide")]
    [DataRow("describe_presentation", "{\"deck\":\"deck-0123456789abcdef0123456789abcdef\"}", "PSA4010", "/deck")]
    public async Task InvokeAsync_WrongArguments_ExplainsTheMistake(string tool, string arguments, string code, string location)
    {
        using TestSession test = await TestSession.CreateAsync();
        JsonElement error = await test.ErrorAsync(tool, arguments, code);
        Assert.AreEqual(location, error.GetProperty("jsonPointer").GetString(), error.ToString());
    }

    [TestMethod]
    public async Task InvokeAsync_ValueWithoutJsonForm_IsAnError()
    {
        using TestSession test = await TestSession.CreateAsync();
        string result = (string)(await test.Tool("get_schema").InvokeAsync(new AIFunctionArguments { ["name"] = new object() }))!;
        StringAssert.Contains(result, "PSA3805");
        StringAssert.Contains(result, "\"/name\"");
    }

    [TestMethod]
    public async Task InvokeAsync_DeepOrLargeArguments_AreRefusedBeforeTheyAreRead()
    {
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions { RequestLimits = new RequestLimits { MaxRequestBytes = 2000 } });
        object deep = "x";
        for (int i = 0; i < 5000; i++)
        {
            deep = new List<object> { deep };
        }

        string nested = (string)(await test.Tool("get_schema").InvokeAsync(new AIFunctionArguments { ["name"] = deep }))!;
        StringAssert.Contains(nested, "PSA3805");
        string large = (string)(await test.Tool("get_schema").InvokeAsync(new AIFunctionArguments { ["name"] = new string('x', 3000) }))!;
        StringAssert.Contains(large, "PSA3808");
    }

    [TestMethod]
    public async Task InvokeAsync_TwoDecksAndNoHandle_AsksForOne()
    {
        using TestSession test = await TestSession.CreateAsync();
        DeckHandle other = await test.Session.CreateAsync();
        _ = await test.ErrorAsync("describe_presentation", "{}", "PSA4010");
        JsonElement view = await test.CallAsync("describe_presentation", "{\"deck\":\"" + other + "\"}");
        Assert.AreEqual(0, view.GetProperty("deck").GetProperty("slides").GetArrayLength());
    }

    [TestMethod]
    public async Task InvokeAsync_Defect_TellsTheHostAndNotTheModel()
    {
        Exception? seen = null;
        string? id = null;
        using TestSession test = await TestSession.CreateAsync(new ToolsetOptions
        {
            Tokens = new FailingEstimator(),
            UnexpectedError = (exception, correlation) => (seen, id) = (exception, correlation),
        });
        JsonElement error = await test.ErrorAsync("describe_presentation", "{}", "PSA3809");
        Assert.IsNotNull(seen);
        Assert.AreEqual(id, error.GetProperty("correlationId").GetString());
        Assert.DoesNotContain("secret", error.ToString());
    }

    [TestMethod]
    public async Task InvokeAsync_Cancelled_Throws()
    {
        using TestSession test = await TestSession.CreateAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await test.Tool("describe_presentation").InvokeAsync(new AIFunctionArguments(), new CancellationToken(canceled: true)));
    }

    private sealed class FailingEstimator : AgentInterface.Views.ITokenEstimator
    {
        public int Count(ReadOnlySpan<char> text)
        {
            throw new FormatException("secret path");
        }
    }
}
