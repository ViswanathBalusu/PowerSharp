// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.AgentServer.Http;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Security;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-009")]
public sealed partial class PathTraversalTests
{
    private const string Secret = "CANARY-outside";

    [TestMethod]
    [DataRow("..%2f..%2foutside.txt")]
    [DataRow("%2e%2e%2f%2e%2e%2foutside.txt")]
    [DataRow("..%5c..%5coutside.txt")]
    [DataRow("%2fetc%2fpasswd")]
    [DataRow("%00")]
    [DataRow("%2e%2e%00")]
    [DataRow("%252e%252e%252foutside.txt")]
    [DataRow("C%3a%5coutside.txt")]
    [DataRow("workspace.json")]
    [DataRow("a%0d%0aX-Injected%3a1")]
    public async Task EveryIdPosition_TakesNoPath(string value)
    {
        using var root = new TestTempDirectory();
        _ = root.WriteAllText("outside.txt", Secret);
        await using TestServer server = await TestServer.StartAsync(new ChatScript().CreateClient(), dataRoot: root.GetPath("data"));
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace);
        string[] before = Files(root);
        foreach ((string endpoint, EndpointRules _) in EndpointCases.Of(server))
        {
            string[] parts = endpoint.Split(' ');
            MatchCollection holes = Hole().Matches(parts[1]);
            for (int i = 0; i < holes.Count; i++)
            {
                // The other IDs are right where they can be, so that the bad one is looked at.
                StringBuilder path = new StringBuilder(parts[1]).Replace(holes[i].Value, value, holes[i].Index, holes[i].Length);
                string filled = Hole().Replace(path.ToString(), hole => hole.Value switch { "{id}" => workspace, "{slideId}" => "256", "{number}" => "0", _ => "x" });
                using HttpResponseMessage answer = await server.SendAsync(new HttpMethod(parts[0]), filled, Body(endpoint));
                string text = await answer.Content.ReadAsStringAsync();
                Assert.IsTrue(answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.MethodNotAllowed or HttpStatusCode.UnsupportedMediaType, filled + " " + answer.StatusCode);
                Assert.DoesNotContain(Secret, text);
                Assert.DoesNotContain(root.Path, text);
                Assert.IsFalse(answer.Headers.Contains("X-Injected"));
            }
        }

        CollectionAssert.AreEqual(before, Files(root), "No file came or went.");
    }

    [TestMethod]
    [DataRow("../../outside")]
    [DataRow("/etc/passwd")]
    [DataRow("..\\outside")]
    public async Task IdInABody_TakesNoPath(string value)
    {
        using var root = new TestTempDirectory();
        await using TestServer server = await TestServer.StartAsync(new ChatScript().CreateClient(), dataRoot: root.GetPath("data"));
        _ = await server.CreateWorkspaceAsync();
        string[] before = Files(root);
        using HttpResponseMessage run = await server.StartRunAsync(value);
        Assert.IsTrue(run.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest, run.StatusCode.ToString());
        Assert.DoesNotContain(root.Path, await run.Content.ReadAsStringAsync());
        CollectionAssert.AreEqual(before, Files(root));
    }

    private static HttpContent? Body(string endpoint)
    {
        return new World("w", "256", "t", "r", "i", "a", "u").Body(endpoint, 1);
    }

    private static string[] Files(TestTempDirectory root)
    {
        return [.. Directory.EnumerateFileSystemEntries(root.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"\{[a-zA-Z]+\}")]
    private static partial Regex Hole();
}
