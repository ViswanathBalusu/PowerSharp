// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Mcp.Client;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Client;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-116")]
public sealed class ProgressTests
{
    private const string Token = ",\"_meta\":{\"progressToken\":\"p-1\",";

    [TestMethod]
    [DataRow("\"p-1\"")]
    [DataRow("42")]
    public async Task Batch_WithAToken_ReportsRisingValues(string token)
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        string call = WithToken("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""", token);
        await client.WriteAsync(call);
        _ = await client.ResponseAsync(500);
        JsonElement[] reports = [.. (await client.NotificationsSoFarAsync()).Where(static item => item.GetProperty("method").ValueEquals("notifications/progress"))];
        Assert.IsGreaterThanOrEqualTo(2, reports.Length);
        double last = -1;
        foreach (JsonElement report in reports)
        {
            JsonElement parameters = report.GetProperty("params");
            Assert.AreEqual(token, parameters.GetProperty("progressToken").GetRawText());
            Assert.IsGreaterThan(last, parameters.GetProperty("progress").GetDouble());
            last = parameters.GetProperty("progress").GetDouble();
            Assert.AreEqual(1, parameters.GetProperty("total").GetInt32());
        }

        Assert.AreEqual(1, last);
    }

    [TestMethod]
    [Requirement("FR-AIX-143")]
    [DataRow("render_contact_sheet", "{}", "Compressing")]
    [DataRow("build_from_outline", """{"outline":{"title":"Plan","slides":[{"kind":"title","title":"Plan"}]}}""", "Linting")]
    [DataRow("export_presentation", """{"format":"pdf","output":{"target":"plan.pdf"}}""", "Exporting")]
    public async Task LongTool_WithAToken_ReportsItsOwnProgressUpToTheEnd(string tool, string arguments, string lastPhase)
    {
        using var folder = new TestFolder();
        await using var client = TestClient.Create(new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] });
        _ = await client.BuildAsync();
        await client.WriteAsync(WithToken(tool, arguments, "\"p-1\""));
        _ = await client.ResponseAsync(500);
        JsonElement[] reports =
        [
            .. (await client.NotificationsSoFarAsync())
                .Where(static item => item.GetProperty("method").ValueEquals("notifications/progress"))
                .Select(static item => item.GetProperty("params")),
        ];
        double[] values = [.. reports.Select(static item => item.GetProperty("progress").GetDouble())];
        CollectionAssert.AreEqual(values.Order().Distinct().ToArray(), values, "The values rise.");

        // The server's own 0, at least one report from inside the work before its end, and the end.
        Assert.IsGreaterThanOrEqualTo(3, values.Length);
        Assert.AreEqual(1, values[^1]);
        Assert.AreEqual(lastPhase, reports[^1].GetProperty("message").GetString());
    }

    [TestMethod]
    public async Task Call_WithoutAToken_ReportsNothing()
    {
        await using var client = TestClient.Create();
        _ = await client.BuildAsync();
        _ = await client.UseAsync("apply_operations", """{"ops":[{"op":"deleteSlide","slides":["slide#2"]}]}""");
        Assert.IsEmpty(await client.NotificationsSoFarAsync());
    }

    [TestMethod]
    public async Task Http_ReportsAreInTheResponseOfTheCall()
    {
        await using HttpTestServer server = await HttpTestServer.StartAsync();
        HttpRequestMessage request = server.Call("create_presentation");
        string body = await request.Content!.ReadAsStringAsync();
        HttpRequestMessage call = server.Raw(body.Replace("\"_meta\":{", "\"_meta\":{\"progressToken\":7,", StringComparison.Ordinal));
        foreach (string header in new[] { "MCP-Protocol-Version", "Mcp-Method", "Mcp-Name" })
        {
            call.Headers.Add(header, request.Headers.GetValues(header));
        }

        using HttpResponseMessage response = await server.Http.SendAsync(call);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        Assert.AreEqual("notifications/progress", (await HttpTestServer.ReadEventAsync(reader)).GetProperty("method").GetString());
        Assert.IsTrue((await HttpTestServer.ReadEventAsync(reader)).TryGetProperty("result", out _));
        Assert.IsNull(await reader.ReadLineAsync());
    }

    [TestMethod]
    public void Bridge_DropsWhatDoesNotGetFurther_AndNamesNoFile()
    {
        var sent = new List<McpProgress>();
        var bridge = new ProgressBridge(sent.Add);
        bridge.Start();
        foreach (double fraction in new[] { 0, 0.5, 1, 0, 0.25, 1 })
        {
            bridge.Report(new ProgressInfo(default, fraction, 0, null, default, "secret.pptx"));
        }

        Assert.AreEqual("0 0.5 1", string.Join(' ', sent.Select(static item => item.Fraction.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.DoesNotContain("secret", string.Concat(sent));
    }

    private static string WithToken(string tool, string arguments, string token)
    {
        return "{\"jsonrpc\":\"2.0\",\"id\":500,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "," + TestClient.Meta.Replace("\"_meta\":{", Token[1..].Replace("\"p-1\"", token, StringComparison.Ordinal), StringComparison.Ordinal) + "}}";
    }
}
