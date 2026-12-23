// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Reads the JSON request envelope of spec 38 section 6.2 strictly into an <see cref="ApplyRequest"/> (FR-AIX-133, FR-AIX-134, FR-AIX-138),
/// or returns the errors that reject it, each with a code and a JSON Pointer to the offending location.
/// </summary>
/// <remarks>
/// <para>
/// Reading runs in three steps. An error of the first step is the only error of the result; the second and third steps run together and
/// report all their errors:
/// </para>
/// <list type="number">
/// <item><description>
/// Limits, before any operation is read (FR-AIX-138): more bytes than <see cref="RequestLimits.MaxRequestBytes"/> is
/// <see cref="RequestErrorKind.RequestTooLarge"/>; then one forward pass over the bytes checks that they are UTF-8 JSON no deeper than
/// <see cref="MaxDepth"/> levels (<see cref="RequestErrorKind.InvalidJson"/>) and counts the items of <c>ops</c>, and more than
/// <see cref="RequestLimits.MaxOperations"/> is <see cref="RequestErrorKind.TooManyOperations"/> (<c>PSA3808</c>). A leading UTF-8 byte
/// order mark is ignored; comments and trailing commas are not JSON and are rejected.
/// </description></item>
/// <item><description>
/// The envelope: an object with the optional members <c>ifMatchVersion</c> (integer or <c>null</c>), <c>atomic</c>, <c>dryRun</c>,
/// <c>returnDiff</c> and <c>lint</c> (booleans) and the required array <c>ops</c>, mapped one to one to <see cref="ApplyOptions"/>
/// (FR-AIX-133); an absent member keeps the default of <see cref="ApplyOptions"/>.
/// </description></item>
/// <item><description>
/// Each operation: an object whose <c>op</c> names a registered operation (otherwise <c>PSA3807</c> with the three closest names,
/// FR-AIX-132), walked against the source-generated JSON contract of its type under the registry's options. The walk reports, with the
/// pointer of the member, every member the contract does not have, every member given twice, every required member that is missing
/// (a <see langword="required"/> member or a constructor parameter without a default), <c>null</c> where the nullable annotations do not
/// allow it, an object, array or scalar where the contract expects another, and a scalar that its converter rejects (FR-AIX-134). Nested
/// polymorphic types are walked as the derived type their discriminator names. An operation without errors is then deserialized as a
/// <see cref="DeckOperation"/>.
/// </description></item>
/// </list>
/// <para>
/// Names are case-sensitive, like the contracts. Errors come in document order, at most <see cref="MaxErrors"/> of them. A member whose
/// property has its own converter or number handling is checked by the final deserialization only; when that fails, the error points as
/// deep as the serializer's path allows. Errors in the contracts themselves (an operation type that cannot be created, or a record whose
/// <see cref="DeckOperation.Op"/> is not its registered name) are programming errors and surface as the serializer's exceptions.
/// </para>
/// <para>Reading is thread-safe and deterministic: the same bytes and registry give the same request or the same errors.</para>
/// </remarks>
public static class RequestReader
{
    /// <summary>The deepest nesting of JSON objects and arrays that a request may have: 64, the System.Text.Json default.</summary>
    public const int MaxDepth = 64;

    /// <summary>The most errors one result lists: 100; <see cref="RequestReadResult.HasMoreErrors"/> says when there are more.</summary>
    public const int MaxErrors = 100;

    /// <summary>Reads a request from UTF-8 JSON under <see cref="RequestLimits.Default"/>.</summary>
    /// <param name="utf8Json">The request.</param>
    /// <param name="registry">The registered operations.</param>
    /// <returns>The request, or the errors that reject it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public static RequestReadResult Read(ReadOnlyMemory<byte> utf8Json, OperationRegistry registry)
    {
        return Read(utf8Json, registry, null);
    }

    /// <summary>Reads a request from JSON text under <see cref="RequestLimits.Default"/>; its size is its length in UTF-8.</summary>
    /// <param name="json">The request.</param>
    /// <param name="registry">The registered operations.</param>
    /// <returns>The request, or the errors that reject it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="registry"/> is <see langword="null"/>.</exception>
    public static RequestReadResult Read(string json, OperationRegistry registry)
    {
        return Read(json, registry, null);
    }

    /// <summary>Reads a request from UTF-8 JSON.</summary>
    /// <param name="utf8Json">The request.</param>
    /// <param name="registry">The registered operations.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <returns>The request, or the errors that reject it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public static RequestReadResult Read(ReadOnlyMemory<byte> utf8Json, OperationRegistry registry, RequestLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(registry);
        limits ??= RequestLimits.Default;
        if (utf8Json.Length > limits.MaxRequestBytes)
        {
            return Fail(TooLarge(utf8Json.Length, limits.MaxRequestBytes));
        }

        return ReadChecked(utf8Json, registry, limits);
    }

    /// <summary>Reads a request from JSON text, whose size is its length in UTF-8.</summary>
    /// <param name="json">The request.</param>
    /// <param name="registry">The registered operations.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</param>
    /// <returns>The request, or the errors that reject it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> or <paramref name="registry"/> is <see langword="null"/>.</exception>
    public static RequestReadResult Read(string json, OperationRegistry registry, RequestLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(registry);
        limits ??= RequestLimits.Default;

        // Counted without encoding, so that a text that is too large is never copied.
        long bytes = Utf8Length(json);
        if (bytes > limits.MaxRequestBytes)
        {
            return Fail(TooLarge(bytes, limits.MaxRequestBytes));
        }

        return ReadChecked(Encoding.UTF8.GetBytes(json), registry, limits);
    }

    private static RequestReadResult ReadChecked(ReadOnlyMemory<byte> utf8Json, OperationRegistry registry, RequestLimits limits)
    {
        if (utf8Json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            utf8Json = utf8Json[3..];
        }

        if (!Utf8.IsValid(utf8Json.Span))
        {
            return Fail(new RequestError(RequestErrorKind.InvalidJson, string.Empty, -1, [], null, "The request is not valid UTF-8; send JSON encoded as UTF-8."));
        }

        RequestError? scanError = Scanner.Scan(utf8Json.Span, limits.MaxOperations);
        if (scanError is not null)
        {
            return Fail(scanError);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = MaxDepth });
        }
        catch (JsonException)
        {
            // The scan accepts what the document accepts; this is a safety net.
            return Fail(new RequestError(RequestErrorKind.InvalidJson, string.Empty, -1, [], null, "The request is not valid JSON."));
        }

        using (document)
        {
            return new Walker(registry).ReadEnvelope(document.RootElement);
        }
    }

    private static RequestReadResult Fail(RequestError error)
    {
        return new RequestReadResult(null, [error], hasMoreErrors: false);
    }

    private static RequestError TooLarge(long bytes, long max)
    {
        string limit = max.ToString(CultureInfo.InvariantCulture);
        string found = bytes.ToString(CultureInfo.InvariantCulture);
        return new RequestError(
            RequestErrorKind.RequestTooLarge,
            string.Empty,
            -1,
            [limit],
            found,
            "The request has " + found + " bytes; MaxRequestBytes allows " + limit + ". Split the batch into smaller requests.");
    }

    private static long Utf8Length(string json)
    {
        // In chunks, so that no count overflows; a chunk never ends between the two halves of a surrogate pair, which encode together.
        const int Chunk = 1 << 20;
        long total = 0;
        int start = 0;
        while (start < json.Length)
        {
            int length = Math.Min(Chunk, json.Length - start);
            if (start + length < json.Length && char.IsHighSurrogate(json[start + length - 1]))
            {
                length--;
            }

            total += Encoding.UTF8.GetByteCount(json.AsSpan(start, length));
            start += length;
        }

        return total;
    }

    /// <summary>The JSON type that a scalar CLR type reads from, or <see langword="null"/> when its converter decides.</summary>
    private static string? JsonTypeName(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type == typeof(DateTime) || type == typeof(DateTimeOffset)
            || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(Uri) || type == typeof(Version))
        {
            return "string";
        }

        if (type == typeof(bool))
        {
            return "boolean";
        }

        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(sbyte) || type == typeof(byte)
            || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) || type == typeof(Int128) || type == typeof(UInt128))
        {
            return "integer";
        }

        if (type == typeof(double) || type == typeof(float) || type == typeof(decimal) || type == typeof(Half))
        {
            return "number";
        }

        return null;
    }

    private static string KindName(JsonValueKind kind)
    {
        return kind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "null",
        };
    }

    private static bool Matches(string jsonType, JsonValueKind kind)
    {
        return jsonType switch
        {
            "string" => kind == JsonValueKind.String,
            "boolean" => kind is JsonValueKind.True or JsonValueKind.False,
            "integer" or "number" => kind == JsonValueKind.Number,
            "object" => kind == JsonValueKind.Object,
            "array" => kind == JsonValueKind.Array,
            _ => false,
        };
    }

    private static string Where(string pointer)
    {
        return pointer.Length == 0 ? "the root of the request" : MessageText.Sanitize(pointer);
    }

    private static string QuotedList(IReadOnlyList<string> names)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0)
            {
                _ = builder.Append(i == names.Count - 1 ? " and " : ", ");
            }

            _ = builder.Append('\'').Append(MessageText.Sanitize(names[i])).Append('\'');
        }

        return builder.ToString();
    }

    /// <summary>
    /// The forward pass of step 1: checks the JSON syntax and depth and counts the items of the top-level <c>ops</c> array, without
    /// allocating for the values.
    /// </summary>
    private static class Scanner
    {
        public static RequestError? Scan(ReadOnlySpan<byte> json, int maxOperations)
        {
            var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = MaxDepth, CommentHandling = JsonCommentHandling.Disallow });
            Span<Frame> frames = new Frame[MaxDepth + 1];
            int depth = 0;
            long operations = 0;
            try
            {
                while (reader.Read())
                {
                    JsonTokenType token = reader.TokenType;
                    if (token == JsonTokenType.PropertyName)
                    {
                        ref Frame frame = ref frames[depth - 1];
                        frame.NameStart = (int)reader.TokenStartIndex;
                        frame.NameIsOps = depth == 1 && reader.ValueTextEquals("ops"u8);
                        CheckEscapes(ref reader);
                        continue;
                    }

                    if (token is JsonTokenType.EndObject or JsonTokenType.EndArray)
                    {
                        depth--;
                        continue;
                    }

                    if (depth > 0 && frames[depth - 1].IsArray)
                    {
                        frames[depth - 1].Index++;
                        if (frames[depth - 1].IsOps)
                        {
                            operations++;
                        }
                    }

                    if (token == JsonTokenType.String)
                    {
                        CheckEscapes(ref reader);
                    }
                    else if (token is JsonTokenType.StartObject or JsonTokenType.StartArray)
                    {
                        bool isArray = token == JsonTokenType.StartArray;
                        frames[depth] = new Frame
                        {
                            IsArray = isArray,
                            Index = -1,
                            NameStart = -1,
                            IsOps = isArray && depth == 1 && !frames[0].IsArray && frames[0].NameIsOps,
                        };
                        depth++;
                    }
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
                if (operations > maxOperations)
                {
                    return TooMany(operations, maxOperations, complete: false);
                }

                string pointer = Pointer(json, frames[..depth]);
                string position = exception is JsonException { LineNumber: long l, BytePositionInLine: long b }
                    ? "line " + (l + 1).ToString(CultureInfo.InvariantCulture) + ", byte " + (b + 1).ToString(CultureInfo.InvariantCulture)
                    : "byte " + (reader.TokenStartIndex + 1).ToString(CultureInfo.InvariantCulture) + " of the request";
                string reason = depth >= MaxDepth
                    ? "The request nests objects and arrays deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels"
                    : "The request is not valid JSON";
                return new RequestError(
                    RequestErrorKind.InvalidJson,
                    pointer,
                    -1,
                    [],
                    null,
                    reason + " at " + position + (pointer.Length == 0 ? string.Empty : " (" + MessageText.Sanitize(pointer) + ")") + ".");
            }

            return operations > maxOperations ? TooMany(operations, maxOperations, complete: true) : null;
        }

        // Unescaping a string checks what the forward pass does not: that \u escapes pair their surrogates.
        private static void CheckEscapes(ref Utf8JsonReader reader)
        {
            if (reader.ValueIsEscaped)
            {
                _ = reader.GetString();
            }
        }

        private static RequestError TooMany(long operations, int maxOperations, bool complete)
        {
            string limit = maxOperations.ToString(CultureInfo.InvariantCulture);
            string count = operations.ToString(CultureInfo.InvariantCulture);
            return new RequestError(
                RequestErrorKind.TooManyOperations,
                "/ops",
                -1,
                [limit],
                count,
                "The request has " + (complete ? string.Empty : "at least ") + count + " operations; MaxOperations allows " + limit
                    + ". Split the batch into smaller requests.");
        }

        private static string Pointer(ReadOnlySpan<byte> json, ReadOnlySpan<Frame> frames)
        {
            var tracker = new JsonPointerTracker();
            foreach (Frame frame in frames)
            {
                if (frame.IsArray)
                {
                    if (frame.Index >= 0)
                    {
                        tracker.Push(frame.Index);
                    }
                }
                else if (frame.NameStart >= 0 && TryReadName(json[frame.NameStart..], out string? name))
                {
                    tracker.Push(name);
                }
            }

            return tracker.ToString();
        }

        // A property name read again from its opening quote, so that the forward pass keeps only its position.
        private static bool TryReadName(ReadOnlySpan<byte> json, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? name)
        {
            try
            {
                var reader = new Utf8JsonReader(json, isFinalBlock: false, state: default);
                if (reader.Read() && reader.TokenType == JsonTokenType.String)
                {
                    name = reader.GetString()!;
                    return true;
                }
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException)
            {
            }

            name = null;
            return false;
        }

        private struct Frame
        {
            public bool IsArray;
            public bool IsOps;
            public bool NameIsOps;
            public int Index;
            public int NameStart;
        }
    }

    /// <summary>Steps 2 and 3: the envelope and the contract walk of each operation.</summary>
    private sealed class Walker
    {
        private static readonly string[] s_envelopeMembers = ["ifMatchVersion", "atomic", "dryRun", "returnDiff", "lint", "ops"];

        private readonly OperationRegistry _registry;
        private readonly JsonSerializerOptions _options;
        private readonly JsonPointerTracker _tracker = new();
        private readonly List<RequestError> _errors = [];
        private bool _hasMoreErrors;
        private int _operationIndex = -1;
        private string? _operationName;

        public Walker(OperationRegistry registry)
        {
            _registry = registry;
            _options = registry.SerializerOptions;
        }

        private bool Full => _errors.Count >= MaxErrors;

        public RequestReadResult ReadEnvelope(JsonElement root)
        {
            ApplyOptions options = ApplyOptions.Default;
            DeckOperation[]? operations = null;
            if (root.ValueKind != JsonValueKind.Object)
            {
                WrongType(root, "object");
                return Result(null);
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty member in root.EnumerateObject())
            {
                if (!seen.Add(member.Name))
                {
                    Duplicate(member.Name, "The request");
                    continue;
                }

                _tracker.Push(member.Name);
                JsonElement value = member.Value;
                switch (member.Name)
                {
                    case "ifMatchVersion":
                        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long version))
                        {
                            options = options with { IfMatchVersion = version };
                        }
                        else if (value.ValueKind == JsonValueKind.Number)
                        {
                            Add(RequestErrorKind.InvalidValue, _tracker.ToString(), ["integer"], value.GetRawText(), "The value at " + Where(_tracker.ToString()) + " is not an integer that a deck version can have.");
                        }
                        else if (value.ValueKind != JsonValueKind.Null)
                        {
                            WrongType(value, "integer");
                        }

                        break;
                    case "atomic":
                        options = options with { Atomic = ReadBoolean(value, options.Atomic) };
                        break;
                    case "dryRun":
                        options = options with { DryRun = ReadBoolean(value, options.DryRun) };
                        break;
                    case "returnDiff":
                        options = options with { ReturnDiff = ReadBoolean(value, options.ReturnDiff) };
                        break;
                    case "lint":
                        options = options with { Lint = ReadBoolean(value, options.Lint) };
                        break;
                    case "ops":
                        if (value.ValueKind == JsonValueKind.Array)
                        {
                            operations = ReadOperations(value);
                        }
                        else
                        {
                            WrongType(value, "array");
                        }

                        break;
                    default:
                        _tracker.Pop();
                        Unknown(member.Name, s_envelopeMembers, "The request");
                        continue;
                }

                _tracker.Pop();
            }

            if (!seen.Contains("ops"))
            {
                Missing("ops", "The request");
            }

            return Result(_errors.Count == 0 && operations is not null ? new ApplyRequest(operations, options) : null);
        }

        private RequestReadResult Result(ApplyRequest? request)
        {
            return new RequestReadResult(request, [.. _errors], _hasMoreErrors);
        }

        private bool ReadBoolean(JsonElement value, bool current)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.True:
                    return true;
                case JsonValueKind.False:
                    return false;
                default:
                    WrongType(value, "boolean");
                    return current;
            }
        }

        private DeckOperation[] ReadOperations(JsonElement ops)
        {
            var operations = new DeckOperation[ops.GetArrayLength()];
            int index = 0;
            foreach (JsonElement item in ops.EnumerateArray())
            {
                if (Full)
                {
                    _hasMoreErrors = true;
                    break;
                }

                _operationIndex = index;
                _tracker.Push(index);
                operations[index] = ReadOperation(item)!;
                _tracker.Pop();
                _operationIndex = -1;
                _operationName = null;
                index++;
            }

            return operations;
        }

        private DeckOperation? ReadOperation(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                WrongType(element, "object");
                return null;
            }

            string subject = "The operation at " + Where(_tracker.ToString());
            JsonElement op = default;
            bool hasOp = false;
            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (!member.NameEquals(PolymorphicOperationResolver.DiscriminatorPropertyName))
                {
                    continue;
                }

                if (hasOp)
                {
                    Duplicate(member.Name, subject);
                    return null;
                }

                op = member.Value;
                hasOp = true;
            }

            if (!hasOp)
            {
                Missing(PolymorphicOperationResolver.DiscriminatorPropertyName, subject);
                return null;
            }

            _tracker.Push(PolymorphicOperationResolver.DiscriminatorPropertyName);
            if (op.ValueKind != JsonValueKind.String)
            {
                WrongType(op, "string");
                _tracker.Pop();
                return null;
            }

            string name = op.GetString()!;
            if (!_registry.TryGetDescriptor(name, out OperationDescriptor? descriptor))
            {
                UnknownOperationError unknown = _registry.GetUnknownOperationError(name);
                Add(RequestErrorKind.UnknownOperation, _tracker.ToString(), unknown.Expected, name, unknown.Message);
                _tracker.Pop();
                return null;
            }

            _tracker.Pop();
            _operationName = name;
            int errors = _errors.Count;
            WalkObject(element, _options.GetTypeInfo(descriptor.OperationType), PolymorphicOperationResolver.DiscriminatorPropertyName, "The operation '" + name + "' at " + Where(_tracker.ToString()));
            if (_errors.Count > errors || _hasMoreErrors)
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize(element, _registry.OperationTypeInfo);
            }
            catch (JsonException exception)
            {
                int pushed = _tracker.TryAppendJsonPath(exception.Path);
                string pointer = _tracker.ToString();
                if (pushed > 0)
                {
                    _tracker.Pop(pushed);
                }

                Add(RequestErrorKind.InvalidValue, pointer, [], null, "The value at " + Where(pointer) + " does not convert to what operation '" + name + "' takes.");
                return null;
            }
        }

        private void WalkObject(JsonElement element, JsonTypeInfo info, string? discriminator, string subject)
        {
            IList<JsonPropertyInfo> properties = info.Properties;
            bool hasExtensionData = false;
            foreach (JsonPropertyInfo property in properties)
            {
                hasExtensionData |= property.IsExtensionData;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (Full)
                {
                    _hasMoreErrors = true;
                    return;
                }

                if (discriminator is not null && member.NameEquals(discriminator))
                {
                    continue;
                }

                if (!seen.Add(member.Name))
                {
                    Duplicate(member.Name, subject);
                    continue;
                }

                JsonPropertyInfo? property = Find(properties, member.Name);
                if (property is null)
                {
                    if (!hasExtensionData)
                    {
                        Unknown(member.Name, KnownNames(properties), subject);
                    }

                    continue;
                }

                _tracker.Push(member.Name);
                CheckMember(member.Value, property, info);
                _tracker.Pop();
            }

            foreach (JsonPropertyInfo property in properties)
            {
                if (IsKnown(property) && IsRequired(property) && !seen.Contains(property.Name))
                {
                    Missing(property.Name, subject);
                }
            }
        }

        private void CheckMember(JsonElement value, JsonPropertyInfo property, JsonTypeInfo owner)
        {
            if (property.Set is null && property.AssociatedParameter is null)
            {
                // A get-only member: the serializer writes it and skips it on reading.
                return;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                bool nullable = property.AssociatedParameter is { IsMemberInitializer: false } parameter ? parameter.IsNullable : property.IsSetNullable;
                if (!nullable && property.AttributeProvider?.IsDefined(typeof(AcceptsNullAttribute), inherit: false) != true)
                {
                    WrongType(value, JsonTypeName(property.PropertyType) ?? ContractName(_options.GetTypeInfo(property.PropertyType)));
                }

                return;
            }

            if (property.CustomConverter is not null)
            {
                return;
            }

            WalkValue(value, _options.GetTypeInfo(property.PropertyType), property.NumberHandling is null && owner.NumberHandling is null);
        }

        private void WalkValue(JsonElement value, JsonTypeInfo info, bool checkScalars)
        {
            if (value.ValueKind == JsonValueKind.Null && !info.Type.IsValueType)
            {
                return;
            }

            switch (info.Kind)
            {
                case JsonTypeInfoKind.Object:
                    if (value.ValueKind != JsonValueKind.Object)
                    {
                        WrongType(value, "object");
                        return;
                    }

                    JsonTypeInfo? resolved = ResolvePolymorphic(value, info, out string? discriminator);
                    if (resolved is not null)
                    {
                        WalkObject(value, resolved, discriminator, "The object at " + Where(_tracker.ToString()));
                    }

                    return;
                case JsonTypeInfoKind.Enumerable:
                    if (value.ValueKind != JsonValueKind.Array)
                    {
                        WrongType(value, "array");
                        return;
                    }

                    JsonTypeInfo item = _options.GetTypeInfo(info.ElementType!);
                    int index = 0;
                    foreach (JsonElement element in value.EnumerateArray())
                    {
                        if (Full)
                        {
                            _hasMoreErrors = true;
                            return;
                        }

                        _tracker.Push(index++);
                        WalkValue(element, item, checkScalars);
                        _tracker.Pop();
                    }

                    return;
                case JsonTypeInfoKind.Dictionary:
                    if (value.ValueKind != JsonValueKind.Object)
                    {
                        WrongType(value, "object");
                        return;
                    }

                    JsonTypeInfo entry = _options.GetTypeInfo(info.ElementType!);
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonProperty member in value.EnumerateObject())
                    {
                        if (!keys.Add(member.Name))
                        {
                            Duplicate(member.Name, "The object at " + Where(_tracker.ToString()));
                            continue;
                        }

                        _tracker.Push(member.Name);
                        WalkValue(member.Value, entry, checkScalars);
                        _tracker.Pop();
                    }

                    return;
                default:
                    if (checkScalars)
                    {
                        CheckScalar(value, info);
                    }

                    return;
            }
        }

        // The derived contract that a polymorphic object's discriminator names, or null after reporting why there is none.
        private JsonTypeInfo? ResolvePolymorphic(JsonElement value, JsonTypeInfo info, out string? discriminator)
        {
            JsonPolymorphismOptions? polymorphism = info.PolymorphismOptions;
            if (polymorphism is null)
            {
                discriminator = null;
                return info;
            }

            discriminator = polymorphism.TypeDiscriminatorPropertyName;
            string subject = "The object at " + Where(_tracker.ToString());
            if (!value.TryGetProperty(discriminator, out JsonElement tag))
            {
                if (info.Type.IsAbstract)
                {
                    Missing(discriminator, subject);
                    return null;
                }

                return info;
            }

            var names = new List<string>();
            foreach (JsonDerivedType derived in polymorphism.DerivedTypes)
            {
                switch (derived.TypeDiscriminator)
                {
                    case string text:
                        names.Add(text);
                        if (tag.ValueKind == JsonValueKind.String && tag.ValueEquals(text))
                        {
                            return _options.GetTypeInfo(derived.DerivedType);
                        }

                        break;
                    case int number:
                        names.Add(number.ToString(CultureInfo.InvariantCulture));
                        if (tag.ValueKind == JsonValueKind.Number && tag.TryGetInt32(out int found) && found == number)
                        {
                            return _options.GetTypeInfo(derived.DerivedType);
                        }

                        break;
                }
            }

            if (polymorphism.IgnoreUnrecognizedTypeDiscriminators && !info.Type.IsAbstract)
            {
                return info;
            }

            _tracker.Push(discriminator);
            string pointer = _tracker.ToString();
            _tracker.Pop();
            string raw = tag.ValueKind == JsonValueKind.String ? tag.GetString()! : tag.GetRawText();
            var suggestions = new NameSuggestions();
            foreach (string name in names)
            {
                suggestions.Offer(name, raw);
            }

            string[] closest = suggestions.ToArray();
            Add(
                RequestErrorKind.InvalidValue,
                pointer,
                closest,
                raw,
                "The '" + MessageText.Sanitize(discriminator) + "' at " + Where(pointer) + " is '" + MessageText.Sanitize(raw) + "', which names no known kind"
                    + (closest.Length == 0 ? "." : ". The closest known kinds are " + QuotedList(closest) + "."));
            return null;
        }

        private void CheckScalar(JsonElement value, JsonTypeInfo info)
        {
            Type type = info.Type;
            if (type == typeof(JsonElement) || type == typeof(object) || type == typeof(JsonDocument) || typeof(JsonNode).IsAssignableFrom(type))
            {
                return;
            }

            try
            {
                _ = JsonSerializer.Deserialize(value, info);
            }
            catch (JsonException exception)
            {
                if (ValueLiteralException.TryGetFailure(exception, out ValueFailure? failure))
                {
                    AddValueFailure(value, failure);
                    return;
                }

                string? expected = JsonTypeName(type);
                if (expected is not null && !Matches(expected, value.ValueKind))
                {
                    WrongType(value, expected);
                    return;
                }

                string pointer = _tracker.ToString();
                string name = expected ?? ContractName(info);
                Add(
                    expected is null && value.ValueKind == JsonValueKind.Null ? RequestErrorKind.WrongType : RequestErrorKind.InvalidValue,
                    pointer,
                    [name],
                    KindName(value.ValueKind),
                    "The " + KindName(value.ValueKind) + " at " + Where(pointer) + " is not a valid " + name + ".");
            }
        }

        // A shared value (a length, a color) that does not parse: its own code and hint, the pointer of the offending part and the allowed forms.
        private void AddValueFailure(JsonElement value, ValueFailure failure)
        {
            if (Full)
            {
                _hasMoreErrors = true;
                return;
            }

            string pointer = _tracker.ToString() + failure.MemberPointer;
            string kind = KindName(value.ValueKind);
            string message = PsaCodes.Format(failure.Code, "At " + Where(pointer) + ": " + failure.Text);
            _errors.Add(new RequestError(failure.Code, pointer, _operationIndex, failure.Expected, failure.Found ?? kind, message, failure.Hint));
        }

        private static JsonPropertyInfo? Find(IList<JsonPropertyInfo> properties, string name)
        {
            foreach (JsonPropertyInfo property in properties)
            {
                if (IsKnown(property) && string.Equals(property.Name, name, StringComparison.Ordinal))
                {
                    return property;
                }
            }

            return null;
        }

        // A property that takes part in the contract: not ignored (an ignored one has neither accessor) and not the extension data.
        private static bool IsKnown(JsonPropertyInfo property)
        {
            return !property.IsExtensionData && (property.Get is not null || property.Set is not null || property.AssociatedParameter is not null);
        }

        private static bool IsRequired(JsonPropertyInfo property)
        {
            return property.IsRequired || property.AssociatedParameter is { IsMemberInitializer: false, HasDefaultValue: false };
        }

        private static List<string> KnownNames(IList<JsonPropertyInfo> properties)
        {
            var names = new List<string>(properties.Count);
            foreach (JsonPropertyInfo property in properties)
            {
                if (IsKnown(property))
                {
                    names.Add(property.Name);
                }
            }

            return names;
        }

        private static string ContractName(JsonTypeInfo info)
        {
            Type type = Nullable.GetUnderlyingType(info.Type) ?? info.Type;
            return type.Name;
        }

        private void Unknown(string name, IReadOnlyList<string> known, string subject)
        {
            string pointer = _tracker.ToStringWith(name);
            var suggestions = new NameSuggestions();
            foreach (string candidate in known)
            {
                suggestions.Offer(candidate, name);
            }

            string[] closest = suggestions.ToArray();
            string message = subject + " has no member '" + MessageText.Sanitize(name) + "'."
                + (closest.Length == 0 ? " It takes no members other than those of every operation."
                    : closest.Length == 1 ? " The closest known member is " + QuotedList(closest) + "."
                    : " The closest known members are " + QuotedList(closest) + ".");
            Add(RequestErrorKind.UnknownMember, pointer, closest, name, message);
        }

        private void Duplicate(string name, string subject)
        {
            Add(RequestErrorKind.DuplicateMember, _tracker.ToStringWith(name), [], name, subject + " has the member '" + MessageText.Sanitize(name) + "' more than once; give it once.");
        }

        private void Missing(string name, string subject)
        {
            Add(RequestErrorKind.MissingMember, _tracker.ToStringWith(name), [name], null, subject + " lacks the required member '" + MessageText.Sanitize(name) + "'.");
        }

        private void WrongType(JsonElement value, string expected)
        {
            string pointer = _tracker.ToString();
            string found = KindName(value.ValueKind);
            Add(RequestErrorKind.WrongType, pointer, [expected], found, "The value at " + Where(pointer) + " is " + Article(found) + "; " + Article(expected) + " is expected.");
        }

        private static string Article(string name)
        {
            return name switch
            {
                "null" => "null",
                "integer" or "object" or "array" => "an " + name,
                _ => "a " + name,
            };
        }

        private void Add(RequestErrorKind kind, string pointer, IReadOnlyList<string> expected, string? found, string message)
        {
            if (Full)
            {
                _hasMoreErrors = true;
                return;
            }

            _errors.Add(new RequestError(kind, pointer, _operationIndex, expected, found, message));
        }
    }
}

/// <summary>Marks a <see cref="JsonElement"/> member of an operation whose JSON <c>null</c> says something, so that it is not refused.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class AcceptsNullAttribute : Attribute
{
}
