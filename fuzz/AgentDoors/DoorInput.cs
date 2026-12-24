// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Agents;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>What the targets of the doors of the agent host share (T41.16.04, FR-AGT-509): the guard that every body passes first, with small limits so that inputs of the engine reach them.</summary>
internal static class DoorInput
{
    /// <summary>What a run ends with whose input was refused as documented.</summary>
    internal const string Refused = "refused";

    // Tables that are made once and buffers of a fixed size. What comes above it must follow from the length of the input.
    private const long FixedBytes = 512 * 1024;
    private const long BytesForEachByte = 1024;

    /// <summary>The limits of FR-AGT-504, scaled down.</summary>
    internal static readonly AgentHostLimits Limits = new()
    {
        MaxRequestBytes = 8 * 1024,
        MaxRequestMessages = 8,
        MaxJsonDepth = 16,
        MaxJsonStringBytes = 1024,
        MaxJsonArrayItems = 64,
        MaxClientContextBytes = 512,
    };

    private static readonly JsonInputGuard s_guard = new(Limits);

    /// <summary>Reads an input like the body of a request and gives it to a parser. Only the documented exceptions are caught, so anything else is a finding.</summary>
    /// <param name="input">The body.</param>
    /// <param name="read">Reads the JSON and gives the outcome.</param>
    internal static FuzzRunResult Run(ReadOnlySpan<byte> input, Func<JsonElement, FuzzRunResult> read)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        FuzzRunResult result;
        try
        {
            JsonElement root = s_guard.Parse(input);
            CheckLimits(root, 1);
            result = read(root);
        }
        catch (AgentHostException exception)
        {
            // How deep the refused place is leads the engine further into the input. Its names may come from the input and are left out.
            int depth = Math.Min(exception.RequestPointer?.Count(static c => c == '/') ?? 0, 4);
            result = Refuse(exception.Code.ToString() + (depth == 0 ? string.Empty : " at " + depth.ToString(CultureInfo.InvariantCulture)));
        }

        CheckAllocation(input.Length, GC.GetAllocatedBytesForCurrentThread() - before);
        return result;
    }

    /// <summary>Makes the result of a refusal, which needs a code.</summary>
    internal static FuzzRunResult Refuse(string code)
    {
        return code.Length == 0 ? throw new InvalidOperationException("A refusal has no code.") : new FuzzRunResult(0, Refused + " " + code);
    }

    /// <summary>Fails the run when something does not hold.</summary>
    internal static void Require(bool holds, string message)
    {
        if (!holds)
        {
            throw new InvalidOperationException(message);
        }
    }

    internal static void CheckAllocation(int length, long allocated)
    {
        Require(
            allocated <= FixedBytes + (BytesForEachByte * length),
            string.Create(CultureInfo.InvariantCulture, $"An input of {length} bytes made the parser allocate {allocated} bytes."));
    }

    // Counted again without the guard: what it lets through keeps the limits.
    private static void CheckLimits(JsonElement value, int depth)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                Require(depth <= Limits.MaxJsonDepth, "The guard let a value through that is too deep.");
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty member in value.EnumerateObject())
                {
                    Require(names.Add(member.Name), "The guard let a member through twice.");
                    Require(Encoding.UTF8.GetByteCount(member.Name) <= Limits.MaxJsonStringBytes, "The guard let a name through that is too long.");
                    CheckLimits(member.Value, depth + 1);
                }

                Require(names.Count <= Limits.MaxJsonArrayItems, "The guard let an object through that has too many members.");
                break;
            case JsonValueKind.Array:
                Require(depth <= Limits.MaxJsonDepth && value.GetArrayLength() <= Limits.MaxJsonArrayItems, "The guard let an array through that is too deep or too long.");
                foreach (JsonElement item in value.EnumerateArray())
                {
                    CheckLimits(item, depth + 1);
                }

                break;
            case JsonValueKind.String:
                Require(Encoding.UTF8.GetByteCount(value.GetString()!) <= Limits.MaxJsonStringBytes, "The guard let a text through that is too long.");
                break;
        }
    }
}
