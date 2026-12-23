// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Transports;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize]
[Requirement("FR-AIS-120")]
public sealed class StdioTransportTests
{
    [TestMethod]
    public async Task Run_WritesOnlyMessages_AndEndsWithTheInput()
    {
        TextWriter output = Console.Out;
        TextWriter errors = Console.Error;
        using var console = new StringWriter();
        using var diagnostics = new StringWriter();
        Console.SetOut(console);
        Console.SetError(diagnostics);
        try
        {
            AIFunction noisy = AIFunctionFactory.Create(
                static () =>
                {
                    Console.WriteLine("NOISE");
                    return "done";
                },
                "noisy",
                "Writes to the console.");
            using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [noisy] } });
            string call = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"noisy\",\"arguments\":{}," + TestClient.Meta + "}}\n";
            var input = new Pipe();
            var written = new Pipe();
            using var reader = new StreamReader(written.Reader.AsStream());
            Task run = StdioTransport.RunAsync(
                (from, to, stop) => server.RunAsync(from, to, cancellationToken: stop), input.Reader.AsStream(), written.Writer.AsStream(), CancellationToken.None);
            _ = await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(call));
            var lines = new List<string> { (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)))! };

            // The client closes the input, and the run ends by itself.
            await input.Writer.CompleteAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(60));
            await written.Writer.CompleteAsync();
            while (await reader.ReadLineAsync() is { } more)
            {
                lines.Add(more);
            }

            foreach (string line in lines)
            {
                Assert.AreEqual("2.0", JsonElement.Parse(line).GetProperty("jsonrpc").GetString());
            }

            Assert.HasCount(1, lines);
            Assert.AreEqual(string.Empty, console.ToString());
            Assert.Contains("NOISE", diagnostics.ToString());
            Console.Write("back");
            Assert.AreEqual("back", console.ToString());
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(errors);
        }
    }
}
