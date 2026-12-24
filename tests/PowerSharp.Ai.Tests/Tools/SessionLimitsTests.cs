// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

/// <summary>Tests of the limits of a tool session (T05.12.01): the preset, the choice of the host, and the time of a call.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-132")]
[Requirement("FR-DIA-314")]
public sealed class SessionLimitsTests
{
    private const string Picture = """{"ops":[{"op":"addPicture","target":"slide#1","source":{"path":"a.png"},"bounds":{"x":"1in","y":"1in","width":"2in","height":"2in"},"altText":"A"}]}""";

    [TestMethod]
    public void Preset_IsUntrustedUnlessTheHostChoosesAnother()
    {
        using var session = new PresentationSession();
        Assert.AreEqual(ResourceLimits.Untrusted, session.Options.Limits);
        Assert.AreEqual(TimeSpan.FromSeconds(60), session.Options.Limits.MaxDuration);
        Assert.AreEqual("untrusted", session.LimitsPreset);

        foreach ((ResourceLimits limits, string name) in ((ResourceLimits, string)[])
        [
            (ResourceLimits.Untrusted with { }, "untrusted"),
            (ResourceLimits.Server, "server"),
            (ResourceLimits.TrustedDesktop, "trusted-desktop"),
            (ResourceLimits.Untrusted with { MaxSlides = 7 }, "custom"),
        ])
        {
            using var other = new PresentationSession(new PresentationSessionOptions { Limits = limits });
            Assert.AreEqual(name, other.LimitsPreset);
        }
    }

    [TestMethod]
    public async Task Open_AppliesTheLimitsOfTheSession_AndNotThoseOfTheCaller()
    {
        using var small = new PresentationSession(new PresentationSessionOptions { Limits = ResourceLimits.Untrusted with { MaxSlides = 2 } });
        using TestSession test = await TestSession.CreateAsync();
        using var file = new MemoryStream();
        await test.Session.SaveAsync(test.Deck, file, DocumentFormat.Pptx);
        file.Position = 0;

        ResourceLimitExceededException exception = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(
            async () => await small.OpenAsync(file, options: new LoadOptions { Limits = ResourceLimits.TrustedDesktop }));

        Assert.AreEqual(LimitIds.MaxSlides, exception.LimitId);
        Assert.IsEmpty(small.GetDecks());
    }

    [TestMethod]
    public async Task ToolCall_ThatTakesLongerThanTheLimit_AnswersWithTheTimeBudgetAndChangesNothing()
    {
        var clock = new TestClock();
        var resolver = new ActingResolver(() => clock.Advance(TimeSpan.FromSeconds(60)));
        (PresentationSession session, PowerSharpToolFunction tool, DeckHandle deck) = await CreateAsync(clock, resolver, null);
        using (session)
        {
            long before = await session.ReadAsync(deck, static presentation => presentation.Version);

            JsonElement error = await CallAsync(tool, Picture);

            Assert.AreEqual("PSA0507", error.GetProperty("error").GetProperty("code").GetString(), error.ToString());
            Assert.AreEqual("MaxDuration = 60000 ms", error.GetProperty("error").GetProperty("expected")[0].GetString());
            Assert.AreEqual(1, resolver.Calls);
            Assert.AreEqual(before, await session.ReadAsync(deck, static presentation => presentation.Version));
        }
    }

    [TestMethod]
    public async Task ToolCall_WithinTheLimit_IsNotStopped_NorIsOneOfASessionWithoutALimit()
    {
        foreach ((ResourceLimits limits, TimeSpan time) in ((ResourceLimits, TimeSpan)[])
        [
            (ResourceLimits.Untrusted, TimeSpan.FromSeconds(59)),
            (ResourceLimits.TrustedDesktop, TimeSpan.FromHours(1)),
        ])
        {
            var clock = new TestClock();
            (PresentationSession session, PowerSharpToolFunction tool, _) = await CreateAsync(clock, new ActingResolver(() => clock.Advance(time)), null, limits);
            using (session)
            {
                JsonElement result = await CallAsync(tool, Picture);
                Assert.AreEqual("applied", result.GetProperty("status").GetString(), result.ToString());
            }
        }
    }

    [TestMethod]
    public async Task ToolCall_ThatWaitsForAnApproval_DoesNotSpendTheTimeOfThePerson()
    {
        var clock = new TestClock();
        var slow = new SlowApproval(() => clock.Advance(TimeSpan.FromMinutes(30)));
        (PresentationSession session, PowerSharpToolFunction tool, _) = await CreateAsync(clock, new ActingResolver(static () => { }), slow);
        using (session)
        {
            JsonElement result = await CallAsync(tool, """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
            Assert.AreEqual("applied", result.GetProperty("status").GetString(), result.ToString());
            Assert.AreEqual(1, slow.Calls);
        }
    }

    [TestMethod]
    public async Task ToolCall_ThatTheCallerCancels_IsACancellation()
    {
        using var source = new CancellationTokenSource();
        var clock = new TestClock();
        var resolver = new ActingResolver(() =>
        {
            source.Cancel();
            clock.Advance(TimeSpan.FromSeconds(61));
        });
        (PresentationSession session, PowerSharpToolFunction tool, _) = await CreateAsync(clock, resolver, null);
        using (session)
        {
            try
            {
                JsonElement answer = Parse(await tool.InvokeAsync(ArgumentsOf(Picture), source.Token));
                Assert.AreNotEqual("PSA0507", answer.TryGetProperty("error", out JsonElement error) ? error.GetProperty("code").GetString() : null, answer.ToString());
            }
            catch (OperationCanceledException)
            {
                // The usual end of a cancelled call.
            }
        }
    }

    private static async Task<(PresentationSession Session, PowerSharpToolFunction Tool, DeckHandle Deck)> CreateAsync(
        TimeProvider clock, IResourceResolver resolver, IApprovalHandler? approval, ResourceLimits? limits = null)
    {
        var session = new PresentationSession(new PresentationSessionOptions { Resources = resolver, Limits = limits ?? ResourceLimits.Untrusted }, clock);
        SessionBuildResult built = await session.BuildAsync(DeckOutline.FromJson(TestSession.Outline));
        var tool = (PowerSharpToolFunction)PowerSharpTools.Create(new ToolsetOptions { Session = session, Approval = approval }).Single(static item => item.Name == "apply_operations");
        return (session, tool, built.Deck!.Value);
    }

    private static async Task<JsonElement> CallAsync(PowerSharpToolFunction tool, string arguments)
    {
        return Parse(await tool.InvokeAsync(ArgumentsOf(arguments)));
    }

    private static JsonElement Parse(object? result)
    {
        return JsonElement.Parse((string)result!);
    }

    private static Microsoft.Extensions.AI.AIFunctionArguments ArgumentsOf(string arguments)
    {
        var values = new Microsoft.Extensions.AI.AIFunctionArguments();
        foreach (JsonProperty member in JsonElement.Parse(arguments).EnumerateObject())
        {
            values[member.Name] = member.Value;
        }

        return values;
    }

    // Does something, and then answers with a small picture.
    private sealed class ActingResolver(Action act) : IResourceResolver
    {
        private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        internal int Calls { get; private set; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            act();
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, "image/png")));
        }
    }

    private sealed class SlowApproval(Action wait) : IApprovalHandler
    {
        internal int Calls { get; private set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            wait();
            return ValueTask.FromResult(ApprovalDecision.Approved);
        }
    }
}
