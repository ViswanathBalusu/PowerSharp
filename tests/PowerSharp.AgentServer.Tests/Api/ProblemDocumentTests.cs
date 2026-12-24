// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Http;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-352")]
public sealed class ProblemDocumentTests
{
    private const string Secret = "/Users/CANARY-7a11/sk-CANARY-7a11";

    [TestMethod]
    [DataRow("PSA4101", 404)]
    [DataRow("PSA4102", 409)]
    [DataRow("PSA4103", 409)]
    [DataRow("PSA4104", 404)]
    [DataRow("PSA4105", 410)]
    [DataRow("PSA4106", 422)]
    [DataRow("PSA4109", 503)]
    [DataRow("PSA4110", 400)]
    [DataRow("PSA4110", 413, true)]
    [DataRow("PSA4112", 415)]
    [DataRow("PSA4112", 413, true)]
    [DataRow("PSA4114", 500)]
    [DataRow("PSA3803", 404)]
    [DataRow("PSA3809", 500)]
    public async Task Code_HasTheStatusOfTheTable(string code, int status, bool isTooLarge = false)
    {
        var exception = new AgentHostException(code, requestPointer: "/x", innerException: new IOException(Secret)) { IsTooLarge = isTooLarge };
        Assert.AreEqual(status, ProblemDocuments.StatusOf(exception));
        string problem = await AnswerAsync(exception, (HttpStatusCode)status, code);
        Assert.Contains("\"pointer\":\"/x\"", problem);

        // The generic codes of chapter 38 have no advice of their own when the host throws them.
        Assert.AreEqual(exception.Hint.Length > 0, problem.Contains("\"hint\":", StringComparison.Ordinal));
        Assert.IsTrue(exception.Hint.Length > 0 || !code.StartsWith("PSA41", StringComparison.Ordinal));
    }

    [TestMethod]
    public void FullDisk_HasItsOwnStatus()
    {
        int code = OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28;
        Assert.AreEqual(StatusCodes.Status507InsufficientStorage, ProblemDocuments.StatusOf(new AgentHostException("PSA4114", innerException: new IOException(Secret, code))));
    }

    [TestMethod]
    public async Task Exception_ThatNobodyForesaw_SaysNothingAboutItself()
    {
        _ = await AnswerAsync(new InvalidOperationException(Secret, new IOException(Secret)), HttpStatusCode.InternalServerError, "PSA3809");
        _ = await AnswerAsync(new ObjectDisposedException(Secret), HttpStatusCode.ServiceUnavailable, null);
        _ = await AnswerAsync(new BadHttpRequestException(Secret, 413), HttpStatusCode.RequestEntityTooLarge, null);
    }

    [TestMethod]
    public async Task StoreThatFails_TellsNoPath()
    {
        using var root = new TestTempDirectory();
        string workspace;
        await using (TestServer first = await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            workspace = await first.CreateWorkspaceAsync();
        }

        foreach (string file in Directory.EnumerateFiles(root.GetPath("data"), "workspace.json", SearchOption.AllDirectories))
        {
            await File.WriteAllTextAsync(file, "{ broken");
        }

        await using TestServer server = await TestServer.StartAsync(dataRoot: root.GetPath("data"));
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/state");
        string problem = (await TestServer.ProblemAsync(answer, HttpStatusCode.InternalServerError, "PSA4114")).GetRawText();
        Assert.DoesNotContain(root.Path, problem);
        Assert.DoesNotContain(workspace, problem);
        Assert.DoesNotContain(root.Path, string.Join('\n', server.Log.Lines));
    }

    private static async Task<string> AnswerAsync(Exception exception, HttpStatusCode status, string? code)
    {
        var log = new LineLog();
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        var handler = new ErrorHandler(_ => throw exception, TestServer.OptionsFor("none"), log.CreateLogger<ErrorHandler>());
        await handler.InvokeAsync(context);
        Assert.AreEqual((int)status, context.Response.StatusCode);
        Assert.AreEqual("application/problem+json", context.Response.ContentType);
        string text = System.Text.Encoding.UTF8.GetString(body.ToArray());
        Assert.DoesNotContain("CANARY", text);
        Assert.DoesNotContain("   at ", text);
        Assert.DoesNotContain("CANARY", string.Join('\n', log.Lines));
        if (code is not null)
        {
            Assert.Contains("\"code\":\"" + code + "\"", text);
        }

        return text;
    }
}
