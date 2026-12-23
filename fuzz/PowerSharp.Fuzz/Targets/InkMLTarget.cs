// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.InkML;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The InkML of an ink part (spec 15 section 6.6): the XML reader and the trace data decoder, with their limits.</summary>
internal sealed class InkMLTarget : IFuzzTarget
{
    public string Name => "inkml";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Encoding.UTF8.GetBytes("<inkml:ink xmlns:inkml=\"http://www.w3.org/2003/InkML\"><inkml:definitions><inkml:context xml:id=\"c\"><inkml:inkSource xml:id=\"s\"><inkml:traceFormat><inkml:channel name=\"X\" type=\"integer\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" units=\"cm\"/><inkml:channel name=\"F\" type=\"integer\" max=\"255\"/></inkml:traceFormat></inkml:inkSource></inkml:context><inkml:brush xml:id=\"b\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/></inkml:brush></inkml:definitions><inkml:trace contextRef=\"#c\" brushRef=\"#b\">1 2 3,'4'5'6,\"1\"1\"1,#A #B *,? ? ?</inkml:trace></inkml:ink>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["<inkml:trace>", "</inkml:trace>", "'", "\"", "!", "*", "?", "#", ",", "-", "contextRef=\"#c\"", "brushRef=\"#b\""];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        if (InkMLReader.Read(stream, scope, "/ppt/ink/ink1.xml") is not { } document)
        {
            return new FuzzRunResult(0, "invalid", "-");
        }

        int traces = TraceDataDecoder.DecodeAll(document, scope, "/ppt/ink/ink1.xml")?.Count ?? -1;
        return new FuzzRunResult(Math.Max(traces, 0), traces < 0 ? "over-limit" : TextInput.Ok, traces.ToString(CultureInfo.InvariantCulture));
    }
}
