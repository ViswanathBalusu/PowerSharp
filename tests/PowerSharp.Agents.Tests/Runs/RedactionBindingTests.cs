// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Agents.Tests.Uploads;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>What a run sends to a model has nothing in it that the redactor of the host finds (T41.14.03). Each kind of content has an address of its own.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-513")]
public sealed class RedactionBindingTests
{
    private const string Domain = "@canary.example";

    [TestMethod]
    public async Task NoKindOfContent_BringsAnAddressToTheModel()
    {
        await using RunTest test = await CreateAsync(new ChatScript()
            .Respond("Hello.")
            .Turn(static turn => turn.RespondWithFunctionCalls(
                RunTest.Call("a", "describe_slide", """{"slide":"slide:256"}"""),
                RunTest.Call("b", "find_text", """{"query":"arguments@canary.example"}"""),
                RunTest.Call("c", "describe_slide", """{"slide":"wrong@canary.example"}"""),
                RunTest.Call("d", "ask_presentation", """{"question":"Who is question@canary.example?"}""")))
            .Respond("""{"found":false,"statements":[]}""")
            .Respond("Done."));
        _ = await test.Host.ApplyAsync(TestHost.Ann, test.Workspace, """{"op":"setNotes","slide":"slide:256","text":"Ask notes@canary.example."}""");
        RunTest.AssertCompleted(await test.RunAsync("I am history@canary.example."));
        UploadRecord upload = await UploadTests.UploadAsync(test.Host, test.Workspace, Encoding.UTF8.GetBytes("Write to file@canary.example, please."), "name@canary.example.txt");
        RunRequest request = test.Request("Write to message@canary.example.", new ClientState { CurrentSlide = ElementRef.Parse("slide:256") }) with
        {
            Input = [new TextInput("Write to message@canary.example."), new UploadInput(upload.Id)],
            ClientTools = [new ClientToolDeclaration("pick", "Asks tool@canary.example.", JsonElement.Parse("""{"type":"object","description":"For schema@canary.example."}"""))],
            Context = [new ClientContextEntry("The page of page@canary.example", "value@canary.example")],
        };

        List<AgentEvent> events = await RunTest.ReadAsync(test.Host.StartRunAsync(request));

        RunTest.AssertCompleted(events);
        test.Model.VerifyAllConsumed();
        foreach (RecordedChatRequest sent in test.Model.Requests)
        {
            Assert.DoesNotContain(Domain, Everything(sent), StringComparison.OrdinalIgnoreCase);
        }

        // Each of them was there: the last request of the agent has placeholders in their places.
        Assert.Contains("I am [EMAIL_", Everything(test.Model.Requests[^1]));
        Assert.Contains("Write to [EMAIL_", Everything(test.Model.Requests[^1]));
        Assert.Contains("Ask [EMAIL_", Everything(test.Model.Requests[^1]));
        Assert.Contains("Who is [EMAIL_", Everything(test.Model.Requests[^1]));
        Assert.Contains("notes" + Domain, events.ResultOf("a").Result, "The person sees what is there.");
    }

    [TestMethod]
    public async Task Values_ComeBack_InTheText_AndInTheChange()
    {
        await using RunTest test = await CreateAsync(new ChatScript()
            .Turn(static turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "Write to [EMAIL_1]"))))
            .Turn(static turn => turn.StreamText("The title has [EM", "AIL_", "1] now, and [1] stays [as it is")), "One");

        List<AgentEvent> events = await test.RunAsync("Put me@canary.example into the title.");

        RunTest.AssertCompleted(events);
        CollectionAssert.AreEqual((string[])["Write to me@canary.example", "Two"], await test.TitlesAsync());
        const string Answer = "The title has me@canary.example now, and [1] stays [as it is";
        Assert.AreEqual(Answer, string.Concat(events.OfType<TextDelta>().Select(static item => item.Text)));
        Assert.AreEqual(Answer, (await test.MessagesAsync()).OfType<AssistantMessage>().Last().Text);
        Assert.DoesNotContain(Domain, Everything(test.Model.Requests[^1]));
    }

    [TestMethod]
    public async Task WithoutARedactor_TextsAreSentAsTheyAre()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript().Respond("I know [EMAIL_1]."));
        List<AgentEvent> events = await test.RunAsync("I am message@canary.example.");
        Assert.Contains("message@canary.example", Everything(test.Model.Requests[0]));
        Assert.AreEqual("I know [EMAIL_1].", string.Concat(events.OfType<TextDelta>().Select(static item => item.Text)));
    }

    [TestMethod]
    public void Json_IsRedactedByItsStrings()
    {
        var binding = new RedactionBinding(new PatternRedactor());
        string hidden = binding.Redact("""<document_content>{"a":"me\u0040canary.example","b":[4111111111111111,12],"c@canary.example":null}</document_content>""");
        Assert.AreEqual("""<document_content>{"a":"[EMAIL_1]","b":["[CARD_1]",12],"[EMAIL_2]":null}</document_content>""", hidden);
        const string Same = """<document_content>{ "a" : "Nothing \u0041 here" }</document_content>""";
        Assert.AreEqual(Same, binding.Redact(Same));
        Assert.AreEqual("""{"to":"me@canary.example"}""", binding.Restore(JsonElement.Parse("""{"to":"[EMAIL_1]"}""")).GetRawText());
    }

    [TestMethod]
    public void Text_ThatLooksLikeAPlaceholder_IsNotTakenForAnotherValue()
    {
        var binding = new RedactionBinding(new PatternRedactor());
        string hidden = binding.Redact("I am me@canary.example, and [EMAIL_1] is what I wrote.");
        RedactionBinding.Restorer restorer = binding.CreateRestorer();
        Assert.AreEqual("I am me@canary.example, and [EMAIL_1] is what I wrote.", restorer.Add(hidden) + restorer.Complete());
    }

    [TestMethod]
    public void Cut_GoesNotThroughAValue()
    {
        const string Text = "Write to me@canary.example today.";
        Assert.AreEqual(9, RedactionBinding.Cut(new PatternRedactor(), Text, 15));
        Assert.AreEqual(5, RedactionBinding.Cut(new PatternRedactor(), Text, 5));
        Assert.AreEqual(15, RedactionBinding.Cut(null, Text, 15));
    }

    private static Task<RunTest> CreateAsync(ChatScript script, string title = "Ask title@canary.example")
    {
        return RunTest.CreateAsync(new AgentTestHost(script, static options => options with { Redactor = new PatternRedactor(), AllowClientTools = true }), title, "Two");
    }

    // All that the client was given, whatever the kind of content. JSON is read, as an escape hides nothing from a model.
    private static string Everything(RecordedChatRequest request)
    {
        var all = new StringBuilder();
        foreach (AIContent content in request.Messages.SelectMany(static message => message.Contents))
        {
            _ = all.AppendLine(content switch
            {
                TextContent text => text.Text,
                FunctionCallContent call => call.Name + JsonSerializer.Serialize(call.Arguments),
                FunctionResultContent { Result: string text } => text,
                FunctionResultContent result => string.Join('\n', ((IEnumerable<AIContent>)result.Result!).OfType<TextContent>().Select(static text => text.Text)),
                _ => throw new AssertFailedException("A kind of content that the test does not know: " + content.GetType().Name),
            });
        }

        foreach (AIFunctionDeclaration tool in request.Options?.Tools?.OfType<AIFunctionDeclaration>() ?? [])
        {
            _ = all.AppendLine(tool.Name).AppendLine(tool.Description).AppendLine(tool.JsonSchema.GetRawText());
        }

        return all.ToString().Replace("\\u0040", "@", StringComparison.OrdinalIgnoreCase);
    }
}
