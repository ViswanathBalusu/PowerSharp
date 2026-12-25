// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Mcp.Smoke;

/// <summary>
/// The framing of MCP over standard input and output: each message is one line of UTF-8 that ends with a line feed, and nothing else is on the two streams. There is no handshake; every request carries the
/// protocol version and the capabilities of the client in <c>_meta</c> (revision 2026-07-28).
/// </summary>
/// <param name="input">What the server reads.</param>
/// <param name="output">What the server writes.</param>
/// <param name="patience">How long an answer may take.</param>
internal sealed class StdioMcpClient(Stream input, Stream output, TimeSpan patience) : IDisposable
{
    internal const string Revision = "2026-07-28";

    private const string Meta =
        "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"" + Revision + "\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"smoke\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}";

    // Bytes that are no UTF-8 are an error and not a replacement character.
    private readonly StreamReader _reader = new(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false);
    private int _id;

    /// <summary>Sends a request and waits for its result. Notifications that come before it are passed over.</summary>
    /// <param name="method">The method.</param>
    /// <param name="parameters">The members of <c>params</c> before <c>_meta</c>, without braces.</param>
    /// <exception cref="InvalidDataException">A line is no message of the protocol, or the server answered with an error.</exception>
    /// <exception cref="TimeoutException">There was no answer in time.</exception>
    internal async Task<JsonElement> RequestAsync(string method, string parameters = "")
    {
        int id = ++_id;
        string separator = parameters.Length == 0 ? string.Empty : ",";
        string request = string.Create(CultureInfo.InvariantCulture, $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"{method}\",\"params\":{{{parameters}{separator}{Meta}}}}}\n");
        await input.WriteAsync(Encoding.UTF8.GetBytes(request));
        await input.FlushAsync();
        while (true)
        {
            string line = await _reader.ReadLineAsync().WaitAsync(patience) ?? throw new InvalidDataException("the server closed its output before it answered " + method);
            JsonElement message = Parse(line);
            if (message.TryGetProperty("method", out _) && !message.TryGetProperty("id", out _))
            {
                continue;
            }

            if (!message.TryGetProperty("id", out JsonElement answered) || answered.ValueKind != JsonValueKind.Number || answered.GetInt32() != id)
            {
                throw new InvalidDataException("the answer to " + method + " does not have its id: " + Shorten(line));
            }

            return message.TryGetProperty("result", out JsonElement result) ? result : throw new InvalidDataException(method + " failed: " + Shorten(line));
        }
    }

    /// <summary>Closes the input of the server, which ends it, and gives what it wrote after its last answer.</summary>
    internal async Task<string> EndAsync()
    {
        input.Close();
        return await _reader.ReadToEndAsync().WaitAsync(patience);
    }

    public void Dispose()
    {
        _reader.Dispose();
        input.Dispose();
    }

    private static JsonElement Parse(string line)
    {
        JsonElement message;
        try
        {
            message = JsonElement.Parse(line);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("a line of the output is no JSON: " + Shorten(line), exception);
        }

        return message.ValueKind == JsonValueKind.Object && message.TryGetProperty("jsonrpc", out JsonElement version) && version.ValueKind == JsonValueKind.String && version.GetString() == "2.0"
            ? message
            : throw new InvalidDataException("a line of the output is no message of JSON-RPC 2.0: " + Shorten(line));
    }

    private static string Shorten(string line)
    {
        return line.Length <= 500 ? line : line[..500] + "...";
    }
}
