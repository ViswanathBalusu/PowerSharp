// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The request envelope of the agent interface (spec 38 section 6.2, T38.03.10, threat model C12.1): <see cref="RequestReader"/> over a
/// registry of small test operations, with a request limit of 1,024 bytes and 8 operations so that the limits are reached by inputs of the
/// engine's length. A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when the reader throws,
/// when a result contradicts itself, when an error lacks a valid RFC 6901 pointer or has a code that does not belong to its kind, when a
/// limit does not hold, or when a request that the reader accepts does not read again after it is written.
/// </summary>
internal sealed class AgentRequestTarget : IFuzzTarget
{
    // Independent of RequestError: the codes of the operation-error catalog (spec 38 section 6.3).
    private const string SchemaViolation = "PSA3805";
    private const string UnknownOperation = "PSA3807";
    private const string RequestTooLarge = "PSA3808";

    private static readonly RequestLimits s_limits = new() { MaxOperations = 8, MaxRequestBytes = 1_024 };
    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new AgentRequestModule()).Build();

    public string Name => "agent-request";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <summary>Gets the registry of the test operations that the target reads requests against.</summary>
    internal static OperationRegistry Registry => s_registry;

    /// <summary>Gets the limits that the target reads requests under.</summary>
    internal static RequestLimits Limits => s_limits;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"ops":[{"op":"readDeck"},{"op":"setTitle","title":"Q3","id":"t","as":"a"}]}""",
        """{"ifMatchVersion":42,"atomic":false,"dryRun":true,"returnDiff":false,"lint":false,"ops":[{"op":"addNote","text":"x"}]}""",
        """{"ifMatchVersion":null,"ops":[{"op":"setBounds","target":"slide:257/shape:4","bounds":{"x":0,"y":10,"width":200,"height":100},"note":null,"count":7,"align":"left"},{"op":"setStyle","label":"L","steps":[1,2],"weights":{"a":0.5},"shape":{"kind":"circle","radius":2.5}}]}""",
        """{"ops":[{"op":"setStyle","shape":{"kind":"square","side":2}},{"op":"setStyle"}]}""",
        """{"ops":[{"op":"setTitel","title":"a"}]}""",
        """{"ops":[{"op":"setTitle","titel":"a","title":"b","title":"c"}],"dryrun":true}""",
        """{"atomic":"yes","lint":false,"lint":true,"ifMatchVersion":"7","ops":{}}""",
        """{"ops":[{"op":"setBounds","bounds":{"x":1,"y":"2","width":null},"target":5,"align":"up"},{"op":"setStyle","label":null,"steps":[1,"a"],"weights":{"k":"v"},"shape":{"kind":"hexagon"}}]}""",
        """{"ops":[{"op":"addNote","text":null},{"op":"setTitle"},{"op":7},{"id":"x"},3]}""",
        """{"ops":[{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"},{"op":"readDeck"}]}""",
        """{"ops":[{"op":"setTitle","title":"\ud800"}]}""",
        """{"ops":[{"op":"readDeck"},]}""");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "{\"ops\":[", "{\"op\":\"", "\"readDeck\"", "\"setTitle\"", "\"setBounds\"", "\"setStyle\"", "\"addNote\"", "\"title\"", "\"text\"", "\"target\"", "\"slide:257/shape:4\"",
        "\"bounds\"", "\"x\"", "\"y\"", "\"width\"", "\"height\"", "\"note\"", "\"label\"", "\"steps\"", "\"weights\"", "\"shape\"", "\"kind\"", "\"circle\"",
        "\"square\"", "\"radius\"", "\"side\"", "\"count\"", "\"align\"", "\"left\"", "\"id\"", "\"as\"", "\"ifMatchVersion\"", "\"atomic\"", "\"dryRun\"",
        "\"returnDiff\"", "\"lint\"", "\"ops\"", "\"op\"", "true", "false", "null", "[", "]", "{", "}", ":", ",", "\\u0000", "\\ud800", "\\ud83d\\ude00", "~", "/",
        "1e999", "-0", "9223372036854775808", "0.5", " ", "\"\"",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        byte[] bytes = input.ToArray();
        RequestReadResult result;
        try
        {
            result = RequestReader.Read(bytes, s_registry, s_limits);
        }
        catch (PowerSharpException exception)
        {
            // The oracle accepts a PowerSharpException; the reader reports every problem of a request in its result instead.
            throw new InvalidOperationException("RequestReader.Read threw " + exception.GetType().Name + " for a request.", exception);
        }

        Check(bytes, result);
        if (result.Succeeded)
        {
            // The operations that were read are the feedback: a new operation or a new count is a new behaviour.
            int operations = 0;
            foreach (DeckOperation operation in result.Request.Operations)
            {
                operations |= 1 << OperationNumber(operation);
            }

            return new FuzzRunResult(result.Request.Operations.Count, string.Concat(TextInput.Ok, "-", operations.ToString("x", CultureInfo.InvariantCulture)), Write(result.Request));
        }

        int kinds = 0;
        var digest = new StringBuilder();
        foreach (RequestError error in result.Errors)
        {
            kinds |= 1 << (int)error.Kind;
            _ = digest.Append(error.Code).Append('|').Append(error.Kind).Append('|').Append(error.JsonPointer).Append('|').Append(error.OperationIndex).Append('|')
                .AppendJoin(',', error.Expected).Append('|').Append(error.Found).Append('|').Append(error.Message).Append('\n');
        }

        _ = digest.Append(result.HasMoreErrors);
        return new FuzzRunResult(result.Errors.Count, string.Concat("errors-", kinds.ToString("x3", CultureInfo.InvariantCulture)), digest.ToString());
    }

    private static int OperationNumber(DeckOperation operation)
    {
        return operation switch
        {
            ReadDeckFuzzOperation => 0,
            SetTitleFuzzOperation => 1,
            SetBoundsFuzzOperation => 2,
            SetStyleFuzzOperation => 4,
            AddNoteFuzzOperation => 3,
            _ => throw new InvalidOperationException("The reader returned the operation type " + operation.GetType().Name + ", which is not registered."),
        };
    }

    private static string Write(ApplyRequest request)
    {
        return "{\"ops\":" + JsonSerializer.Serialize(request.Operations, s_registry.OperationListTypeInfo) + "}";
    }

    private static void Check(byte[] bytes, RequestReadResult result)
    {
        IReadOnlyList<RequestError> errors = result.Errors;
        Require(errors.Count <= RequestReader.MaxErrors, "The result lists more errors than MaxErrors.");
        Require(!result.HasMoreErrors || errors.Count == RequestReader.MaxErrors, "HasMoreErrors is set although the list is not full.");
        Require(result.Succeeded == (errors.Count == 0), "The result has " + (result.Succeeded ? "a request and errors" : "neither a request nor errors") + ".");
        Require(result.Request is null || result.Request.Operations.Count <= s_limits.MaxOperations, "An accepted request has more operations than MaxOperations.");

        // The document as an independent reader sees it, to say where a pointer may point.
        ReadOnlySpan<byte> body = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes.AsSpan(3) : bytes;
        JsonDocument? document = null;
        if (Utf8.IsValid(body))
        {
            try
            {
                document = JsonDocument.Parse(body.ToArray(), new JsonDocumentOptions { MaxDepth = RequestReader.MaxDepth });
            }
            catch (JsonException)
            {
            }
        }

        using (document)
        {
            CheckLimits(bytes.Length, result, document?.RootElement);
            foreach (RequestError error in errors)
            {
                CheckError(error, document?.RootElement);
            }
        }

        if (result.Request is { } request)
        {
            CheckAccepted(request);
        }
    }

    private static void CheckLimits(int length, RequestReadResult result, JsonElement? root)
    {
        IReadOnlyList<RequestError> errors = result.Errors;
        bool tooLarge = length > s_limits.MaxRequestBytes;
        Require(errors.Any(static e => e.Kind == RequestErrorKind.RequestTooLarge) == tooLarge, "RequestTooLarge is reported for a request of " + length.ToString(CultureInfo.InvariantCulture) + " bytes wrongly.");

        // What the first step rejects is the only error of the result.
        bool firstStep = errors.Any(static e => e.Kind is RequestErrorKind.RequestTooLarge or RequestErrorKind.TooManyOperations or RequestErrorKind.InvalidJson);
        Require(!firstStep || (errors.Count == 1 && !result.HasMoreErrors), "An error of the limits and syntax step is not the only error.");

        if (root is not { } document)
        {
            // Not UTF-8 or not JSON (or too deep): only the first step can have answered.
            Require(result.Request is null && errors.Count == 1 && firstStep, "A request that is not valid JSON was not rejected by the first step.");
            return;
        }

        // The document parses, so the first step rejects it only for a string that cannot be read (an unpaired surrogate escape), and then in
        // document order: an ops array that is longer than MaxOperations may come after it.
        bool unreadable = HasUnreadableString(document);
        Require(unreadable || !errors.Any(static e => e.Kind == RequestErrorKind.InvalidJson), "A request that is valid JSON was rejected as InvalidJson.");
        Require(!unreadable || tooLarge || firstStep, "A request with an unreadable string was not rejected by the first step.");

        bool tooMany = false;
        if (document.ValueKind == JsonValueKind.Object && !unreadable)
        {
            foreach (JsonProperty member in document.EnumerateObject())
            {
                tooMany |= member.Name == "ops" && member.Value.ValueKind == JsonValueKind.Array && member.Value.GetArrayLength() > s_limits.MaxOperations;
            }
        }

        if (tooMany && !tooLarge)
        {
            Require(errors.Count == 1 && errors[0].Kind == RequestErrorKind.TooManyOperations, "An ops array longer than MaxOperations was not rejected as TooManyOperations.");
        }
    }

    // A string or property name with a \u escape of an unpaired surrogate: the document parses, but the string cannot be read.
    private static bool HasUnreadableString(JsonElement element)
    {
        try
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    _ = element.GetString();
                    return false;
                case JsonValueKind.Array:
                    foreach (JsonElement item in element.EnumerateArray())
                    {
                        if (HasUnreadableString(item))
                        {
                            return true;
                        }
                    }

                    return false;
                case JsonValueKind.Object:
                    foreach (JsonProperty member in element.EnumerateObject())
                    {
                        _ = member.Name;
                        if (HasUnreadableString(member.Value))
                        {
                            return true;
                        }
                    }

                    return false;
                default:
                    return false;
            }
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static void CheckError(RequestError error, JsonElement? root)
    {
        string expectedCode = error.Kind switch
        {
            RequestErrorKind.RequestTooLarge or RequestErrorKind.TooManyOperations => RequestTooLarge,
            RequestErrorKind.UnknownOperation => UnknownOperation,
            _ => SchemaViolation,
        };
        Require(error.Code == expectedCode, "The " + error.Kind + " error has the code " + error.Code + " instead of " + expectedCode + ".");
        Require(IsPointer(error.JsonPointer), "The " + error.Kind + " error has a JsonPointer that is not an RFC 6901 pointer.");
        Require(!string.IsNullOrEmpty(error.Message) && error.Message.All(static c => !char.IsControl(c)) && IsWellFormed(error.Message), "The " + error.Kind + " error has no message, or one with control characters or invalid UTF-16.");
        Require(error.Found is null || IsWellFormed(error.Found), "The " + error.Kind + " error has a Found that is not valid UTF-16.");
        Require(error.Expected.All(static e => e is not null && IsWellFormed(e)), "The " + error.Kind + " error has an Expected value that is null or not valid UTF-16.");
        Require(error.Kind is not (RequestErrorKind.UnknownOperation or RequestErrorKind.UnknownMember) || error.Expected.Count <= 3, "The " + error.Kind + " error suggests more than three names.");
        Require(error.Kind != RequestErrorKind.TooManyOperations || error.JsonPointer == "/ops", "TooManyOperations does not point at /ops.");
        Require(error.Kind != RequestErrorKind.RequestTooLarge || error.JsonPointer.Length == 0, "RequestTooLarge does not point at the request.");

        // The operation index is the one of the pointer; the location of malformed JSON is the last one that was read, which is no location.
        if (error.Kind == RequestErrorKind.InvalidJson)
        {
            Require(error.OperationIndex is null, "InvalidJson names an operation.");
            return;
        }

        if (error.OperationIndex is { } index)
        {
            string prefix = "/ops/" + index.ToString(CultureInfo.InvariantCulture);
            Require(index >= 0 && index < s_limits.MaxOperations && (error.JsonPointer == prefix || error.JsonPointer.StartsWith(prefix + "/", StringComparison.Ordinal)), "The operation index " + index.ToString(CultureInfo.InvariantCulture) + " does not match the pointer.");
        }
        else
        {
            Require(!error.JsonPointer.StartsWith("/ops/", StringComparison.Ordinal), "An error inside /ops has no operation index.");
        }

        // Where the pointer points: the member or element of an error exists, or, for a member that is missing, its parent does.
        if (root is { } document && error.Kind != RequestErrorKind.RequestTooLarge)
        {
            bool parentOnly = error.Kind == RequestErrorKind.MissingMember;
            Require(TryResolve(document, error.JsonPointer, parentOnly), "The " + error.Kind + " error points at " + error.JsonPointer + ", which is not in the request.");
        }
    }

    // A request that the reader accepts is a request that it accepts again once it is written, to the same bytes.
    private static void CheckAccepted(ApplyRequest request)
    {
        for (int i = 0; i < request.Operations.Count; i++)
        {
            DeckOperation operation = request.Operations[i];
            Require(operation is not null && s_registry.TryGetDescriptor(operation.Op, out OperationDescriptor? descriptor) && descriptor.OperationType == operation.GetType(), "An accepted operation is null or not registered.");
        }

        string written = Write(request);
        RequestReadResult again = RequestReader.Read(written, s_registry);
        Require(again.Succeeded, "A request that was read does not read again once written: " + (again.Errors.Count == 0 ? string.Empty : again.Errors[0].ToString()));
        Require(string.Equals(Write(again.Request!), written, StringComparison.Ordinal), "A request that was read and written changes when it is read and written again.");
    }

    // RFC 6901 section 3: empty, or '/' tokens in which '~' is followed by '0' or '1'.
    private static bool IsPointer(string pointer)
    {
        if (pointer is null || !IsWellFormed(pointer))
        {
            return false;
        }

        if (pointer.Length == 0)
        {
            return true;
        }

        if (pointer[0] != '/')
        {
            return false;
        }

        for (int i = 0; i < pointer.Length; i++)
        {
            if (pointer[i] == '~' && (i + 1 >= pointer.Length || pointer[i + 1] is not ('0' or '1')))
            {
                return false;
            }
        }

        return true;
    }

    // Whether some chain of members and elements, with the names and indexes of the pointer, leads to a value: an object may have a name
    // twice, and the reader walks the first of them.
    private static bool TryResolve(JsonElement root, string pointer, bool parentOnly)
    {
        if (pointer.Length == 0)
        {
            return !parentOnly;
        }

        string[] tokens = pointer[1..].Split('/');
        for (int i = 0; i < tokens.Length; i++)
        {
            tokens[i] = tokens[i].Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
        }

        return TryResolve(root, tokens, 0, parentOnly ? tokens.Length - 1 : tokens.Length);
    }

    private static bool TryResolve(JsonElement current, string[] tokens, int index, int count)
    {
        if (index == count)
        {
            return true;
        }

        string token = tokens[index];
        if (current.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty member in current.EnumerateObject())
            {
                if (member.Name == token && TryResolve(member.Value, tokens, index + 1, count))
                {
                    return true;
                }
            }

            return false;
        }

        if (current.ValueKind == JsonValueKind.Array)
        {
            bool canonical = token.Length > 0 && token.All(static c => c is >= '0' and <= '9') && (token.Length == 1 || token[0] != '0');
            return canonical && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int element) && element < current.GetArrayLength()
                && TryResolve(current[element], tokens, index + 1, count);
        }

        return false;
    }

    private static bool IsWellFormed(string text)
    {
        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out int consumed) != System.Buffers.OperationStatus.Done)
            {
                return false;
            }

            rest = rest[consumed..];
        }

        return true;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}

/// <summary>The module of the test operations of <see cref="AgentRequestTarget"/>.</summary>
internal sealed class AgentRequestModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<ReadDeckFuzzOperation>(
            "readDeck", "Deck", OperationFlags.ReadOnly, AgentRequestJsonContext.Default.ReadDeckFuzzOperation, Schema, static (_, _) => { }, static (_, _) => { }),
        new OperationDescriptor<SetTitleFuzzOperation>(
            "setTitle", "Text", OperationFlags.Idempotent, AgentRequestJsonContext.Default.SetTitleFuzzOperation, Schema, static (_, _) => { }, static (_, _) => { }),
        new OperationDescriptor<SetBoundsFuzzOperation>(
            "setBounds", "Shapes", OperationFlags.None, AgentRequestJsonContext.Default.SetBoundsFuzzOperation, Schema, static (_, _) => { }, static (_, _) => { }),
        new OperationDescriptor<SetStyleFuzzOperation>(
            "setStyle", "Shapes", OperationFlags.Idempotent, AgentRequestJsonContext.Default.SetStyleFuzzOperation, Schema, static (_, _) => { }, static (_, _) => { }),
        new OperationDescriptor<AddNoteFuzzOperation>(
            "addNote", "Text", OperationFlags.None, AgentRequestJsonContext.Default.AddNoteFuzzOperation, Schema, static (_, _) => { }, static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Fuzz.AgentRequest";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema()
    {
        return JsonElement.Parse("""{"type":"object"}""");
    }
}

/// <summary>An operation without parameters.</summary>
internal sealed record ReadDeckFuzzOperation() : DeckOperation("readDeck");

/// <summary>An operation with a required property.</summary>
internal sealed record SetTitleFuzzOperation() : DeckOperation("setTitle")
{
    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }
}

/// <summary>An operation with required, nested, nullable and enumeration members.</summary>
internal sealed record SetBoundsFuzzOperation() : DeckOperation("setBounds")
{
    /// <summary>Gets the target, a scalar with its own converter.</summary>
    public required ElementRef Target { get; init; }

    /// <summary>Gets the bounds.</summary>
    public required FuzzBounds Bounds { get; init; }

    /// <summary>Gets an optional note.</summary>
    public string? Note { get; init; }

    /// <summary>Gets a count.</summary>
    public int Count { get; init; }

    /// <summary>Gets an alignment, a property with its own converter.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<FuzzAlign>))]
    public FuzzAlign Align { get; init; }
}

/// <summary>
/// An operation with collection, dictionary and polymorphic members, whose non-nullable properties have initializers. They are
/// <c>set</c>, not <c>init</c>: the source-generated contract creates a record through a constructor delegate that gives an init-only
/// property that the JSON lacks the value null, whatever its initializer says, so that a missing member would read as null.
/// </summary>
internal sealed record SetStyleFuzzOperation() : DeckOperation("setStyle")
{
    /// <summary>Gets a label that is never null.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets steps.</summary>
    public IReadOnlyList<int> Steps { get; set; } = [];

    /// <summary>Gets weights by name.</summary>
    public IReadOnlyDictionary<string, double> Weights { get; set; } = new Dictionary<string, double>();

    /// <summary>Gets a shape.</summary>
    public FuzzShape? Shape { get; init; }
}

/// <summary>An operation whose parameter is a constructor parameter.</summary>
/// <param name="Text">The text.</param>
internal sealed record AddNoteFuzzOperation(string Text) : DeckOperation("addNote");

/// <summary>Bounds whose members are all constructor parameters.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal sealed record FuzzBounds(long X, long Y, long Width, long Height);

/// <summary>An alignment.</summary>
internal enum FuzzAlign
{
    /// <summary>Left.</summary>
    Left,

    /// <summary>Right.</summary>
    Right,
}

/// <summary>A polymorphic parameter type.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(FuzzCircle), "circle")]
[JsonDerivedType(typeof(FuzzSquare), "square")]
internal abstract record FuzzShape;

/// <summary>A circle.</summary>
internal sealed record FuzzCircle : FuzzShape
{
    /// <summary>Gets the radius.</summary>
    public double Radius { get; init; }
}

/// <summary>A square.</summary>
internal sealed record FuzzSquare : FuzzShape
{
    /// <summary>Gets the side.</summary>
    public double Side { get; init; }
}

/// <summary>The source-generated context of the test operations: no reflection-based serialization.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReadDeckFuzzOperation))]
[JsonSerializable(typeof(SetTitleFuzzOperation))]
[JsonSerializable(typeof(SetBoundsFuzzOperation))]
[JsonSerializable(typeof(SetStyleFuzzOperation))]
[JsonSerializable(typeof(AddNoteFuzzOperation))]
internal sealed partial class AgentRequestJsonContext : JsonSerializerContext;
