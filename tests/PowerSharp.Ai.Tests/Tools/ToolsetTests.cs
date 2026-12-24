// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-010")]
[Requirement("FR-AIS-103")]
public sealed class ToolsetTests
{
    [TestMethod]
    public void Create_Default_HasEveryToolOfTheSpecificationInOrder()
    {
        using var session = new PresentationSession();
        CollectionAssert.AreEqual(
            (string[])[
                "describe_presentation", "describe_slide", "describe_template", "find_text", "render_slide", "render_contact_sheet", "lint_presentation",
                "apply_operations", "build_from_outline", "undo", "explain_text_layout", "measure_text", "explain_formatting", "get_schema"],
            Names(new ToolsetOptions { Session = session }));
        CollectionAssert.AreEqual(
            (string[])["inspect_document", "scan_security", "check_accessibility", "check_brand_kit", "derive_brand_kit"],
            Names(new ToolsetOptions { Session = session, IncludeReportTools = true })[14..]);
    }

    [TestMethod]
    public void Create_IncludeExcludeAndReadOnly_Select()
    {
        using var session = new PresentationSession();
        var options = new ToolsetOptions { Session = session };
        CollectionAssert.AreEqual((string[])["describe_slide", "undo"], Names(options with { Include = ["undo", "describe_slide"] }));
        CollectionAssert.AreEqual((string[])["describe_slide"], Names(options with { Include = ["undo", "describe_slide"], ReadOnly = true }));
        CollectionAssert.DoesNotContain(Names(options with { Exclude = ["render_slide"] }), "render_slide");
        Assert.IsTrue(PowerSharpTools.Create(options with { ReadOnly = true }).Cast<PowerSharpToolFunction>().All(static tool => tool.Annotations.ReadOnly));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Names(options with { Include = ["describe_slides"] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Names(options with { Exclude = ["aply_operations"] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PowerSharpTools.Create(ToolsetOptions.Default));
    }

    [TestMethod]
    public void Create_AdditionalTools_JoinAndMustHaveTheirOwnName()
    {
        using var session = new PresentationSession();
        var options = new ToolsetOptions { Session = session, ReadOnly = true };
        AIFunction own = AIFunctionFactory.Create(static () => "x", "company_facts");
        Assert.AreEqual("company_facts", Names(options with { AdditionalTools = [own] })[^1]);
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => Names(options with { AdditionalTools = [AIFunctionFactory.Create(static () => "x", "undo")] }));
        StringAssert.Contains(error.Message, "undo");
        _ = Assert.ThrowsExactly<ArgumentException>(() => Names(options with { AdditionalTools = [own, own] }));
    }

    [TestMethod]
    [Requirement("FR-AIS-210")]
    public async Task Tools_FunctionCallLoop_ReadsChangesAndLooks()
    {
        using TestSession test = await TestSession.CreateAsync();
        string shape = (await test.ShapesAsync(1))[0];
        using ScriptedChatClient client = new FunctionCallScript()
            .Call("find_text", new Dictionary<string, object?> { ["query"] = "Goals" })
            .ExpectResultContains("find_text", shape)
            .Call("apply_operations", new Dictionary<string, object?>
            {
                ["ops"] = JsonElement.Parse("[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"Aims\"}]"),
            })
            .ExpectResultContains("apply_operations", "\"status\":\"applied\"")
            .Call("render_slide", new Dictionary<string, object?> { ["slide"] = "slide#2", ["maxLongEdge"] = 200 })
            .Finish("Renamed.")
            .CreateClient();

        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(
            client, [new ChatMessage(ChatRole.User, "Call the goals aims.")], new ChatOptions { Tools = [.. test.Tools] });

        Assert.AreEqual("Renamed.", result.Text);
        StringAssert.Contains((await test.CallAsync("describe_slide", "{\"slide\":\"slide#2\"}")).ToString(), "Aims");
    }

    private static string[] Names(ToolsetOptions options)
    {
        return [.. PowerSharpTools.Create(options).Select(static tool => tool.Name)];
    }
}
