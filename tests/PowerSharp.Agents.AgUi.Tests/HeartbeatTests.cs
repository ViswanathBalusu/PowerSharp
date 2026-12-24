// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-214")]
public sealed class HeartbeatTests
{
    [TestMethod]
    [DataRow(15)]
    [DataRow(5)]
    public async Task SilentRun_HasACommentForEachInterval(int seconds)
    {
        using var answer = new ManualResetEventSlim();
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.Respond(_ =>
            {
                Assert.IsTrue(answer.Wait(AgUiTest.Patience));
                return new Microsoft.Extensions.AI.ChatResponse(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, "Hello."));
            })),
            options: new AgUiOptions { HeartbeatInterval = TimeSpan.FromSeconds(seconds) });
        using HttpResponseMessage response = await test.SendAsync(test.Input("Hi").ToJsonString());
        await using Stream body = await response.Content.ReadAsStreamAsync();
        var text = new StringBuilder();
        await ReadUntilAsync(body, text, "STATE_SNAPSHOT");
        for (int i = 1; i <= 3; i++)
        {
            // One tick before the time nothing comes, so the comment that follows belongs to this interval.
            test.Kit.Clock.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromTicks(1));
            Assert.AreEqual(i - 1, Comments(text), text.ToString());
            test.Kit.Clock.Advance(TimeSpan.FromTicks(1));
            int wanted = i;
            await ReadUntilAsync(body, text, () => Comments(text) == wanted);
        }

        answer.Set();
        await ReadUntilAsync(body, text, "RUN_FINISHED");
        var stream = AgUiStream.Read(text.ToString(), AgUiTest.Thread, "client-run-1");
        Assert.AreEqual(3, stream.Comments);
        Assert.AreEqual("success", stream.Outcome);
    }

    private static int Comments(StringBuilder text)
    {
        return text.ToString().Split('\n').Count(line => line.StartsWith(':'));
    }

    private static Task ReadUntilAsync(Stream body, StringBuilder text, string wanted)
    {
        return ReadUntilAsync(body, text, () => text.ToString() is var all && all.Contains(wanted, StringComparison.Ordinal) && all.EndsWith("\n\n", StringComparison.Ordinal));
    }

    private static async Task ReadUntilAsync(Stream body, StringBuilder text, Func<bool> isThere)
    {
        byte[] buffer = new byte[64 * 1024];
        while (!isThere())
        {
            int count = await body.ReadAsync(buffer).AsTask().WaitAsync(AgUiTest.Patience);
            Assert.AreNotEqual(0, count, text.ToString());
            _ = text.Append(Encoding.UTF8.GetString(buffer, 0, count));
        }
    }
}
