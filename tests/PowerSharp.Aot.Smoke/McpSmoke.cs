// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Text;
using System.Globalization;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Mcp;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>The MCP step of the NativeAOT smoke app (T39.02.01, decision D-012): the server and the SDK below it work over streams without reflection.</summary>
internal static class McpSmoke
{
    private const string Meta =
        "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"smoke\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}";

    public static bool Run(ISmokeHost host)
    {
        return RunAsync(host).GetAwaiter().GetResult();
    }

    private static async Task<bool> RunAsync(ISmokeHost host)
    {
        (string Method, string Parameters)[] requests =
        [
            ("server/discover", string.Empty),
            ("tools/list", string.Empty),
            ("tools/call", "\"name\":\"create_presentation\",\"arguments\":{\"name\":\"Smoke\"},"),
            ("tools/call", "\"name\":\"save_presentation\",\"arguments\":{\"path\":\"mcp.pptx\"},"),
            ("tools/call", "\"name\":\"open_presentation\",\"arguments\":{\"path\":\"mcp.pptx\"},"),
            ("resources/templates/list", string.Empty),
            ("resources/read", "\"uri\":\"powersharp://schemas/deck-view\","),
            ("prompts/list", string.Empty),
            ("prompts/get", "\"name\":\"review_deck\","),
        ];
        var input = new Pipe();
        var output = new Pipe();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = [Path.GetFullPath(host.TemporaryDirectory)] });
        Task run = server.RunAsync(input.Reader.AsStream(), output.Writer.AsStream());
        using var reader = new StreamReader(output.Reader.AsStream(), Encoding.UTF8);
        for (int i = 0; i < requests.Length; i++)
        {
            (string method, string parameters) = requests[i];
            string line = string.Create(CultureInfo.InvariantCulture, $"{{\"jsonrpc\":\"2.0\",\"id\":{i},\"method\":\"{method}\",\"params\":{{{parameters}{Meta}}}}}\n");
            _ = await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(line)).ConfigureAwait(false);
            string answer = await reader.ReadLineAsync().ConfigureAwait(false) ?? string.Empty;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"mcp {method}: {answer.Length} characters"));
            if (!JsonElement.Parse(answer).TryGetProperty("result", out JsonElement result) || result.TryGetProperty("isError", out _))
            {
                host.WriteLine(answer);
                return false;
            }
        }

        await input.Writer.CompleteAsync().ConfigureAwait(false);
        await run.ConfigureAwait(false);
        return await RunHttpAsync(host).ConfigureAwait(false);
    }

    // The same over HTTP on a free port of loopback, with a token, so that the host of ASP.NET Core and the check of signatures run as native code.
    private static async Task<bool> RunHttpAsync(ISmokeHost host)
    {
        const string Issuer = "https://login.example.com";
        const string Resource = "https://slides.example.com/mcp";
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        ECPoint point = key.ExportParameters(false).Q;
        string keys = "{\"keys\":[{\"kty\":\"EC\",\"crv\":\"P-256\",\"kid\":\"k\",\"x\":\"" + Base64Url.EncodeToString(point.X) + "\",\"y\":\"" + Base64Url.EncodeToString(point.Y) + "\"}]}";
        string claims = "{\"iss\":\"" + Issuer + "\",\"aud\":\"" + Resource + "\",\"sub\":\"smoke\",\"scope\":\"slides:read slides:write\",\"exp\":" + DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "}";
        string signed = Base64Url.EncodeToString("{\"alg\":\"ES256\",\"kid\":\"k\"}"u8) + "." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims));
        string token = signed + "." + Base64Url.EncodeToString(key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256));
        using var server = new PowerSharpMcpServer();
        McpHttpHost port = await server.StartHttpAsync(new McpHttpOptions
        {
            Endpoint = new IPEndPoint(IPAddress.Loopback, 0),
            Authorization = new McpAuthorizationOptions
            {
                Resource = new Uri(Resource),
                AuthorizationServers = [new Uri(Issuer)],
                Validator = new JwtTokenValidator(new JwtTokenValidatorOptions
                {
                    Issuer = Issuer,
                    Audience = Resource,
                    FetchKeys = _ => ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(keys)),
                }),
            },
        }).ConfigureAwait(false);
        await using (port.ConfigureAwait(false))
        {
            using var client = new HttpClient();
            const string Outline = "{\"outline\":{\"title\":\"Smoke\",\"slides\":[{\"title\":\"One\"},{\"title\":\"Two\"}]}}";
            const string Delete = "{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide#2\"]}]}";
            return await CallAsync("build_from_outline", Outline, "{}", "\"deck\"").ConfigureAwait(false)
                && await CallAsync("apply_operations", Delete, "{\"elicitation\":{\"form\":{}}}", "\"requestState\"").ConfigureAwait(false)
                && await CallAsync("render_contact_sheet", "{}", "{\"extensions\":{\"io.modelcontextprotocol/tasks\":{}}}", "\"taskId\"").ConfigureAwait(false);

            async Task<bool> CallAsync(string tool, string arguments, string capabilities, string expected)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, port.Address)
                {
                    Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments + "," + Meta.Replace("Capabilities\":{}", "Capabilities\":" + capabilities, StringComparison.Ordinal) + "}}", Encoding.UTF8, "application/json"),
                };
                request.Headers.Add("MCP-Protocol-Version", "2026-07-28");
                request.Headers.Add("Mcp-Method", "tools/call");
                request.Headers.Add("Mcp-Name", tool);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
                string answer = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"mcp http {tool}: status {(int)response.StatusCode}, {answer.Length} characters"));
                return response.IsSuccessStatusCode && answer.Contains(expected, StringComparison.Ordinal);
            }
        }
    }
}
