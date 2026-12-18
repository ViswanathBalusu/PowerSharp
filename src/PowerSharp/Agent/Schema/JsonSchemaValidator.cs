// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The limits of a <see cref="JsonSchemaValidator"/>: how deep, how long and how many problems it follows or reports, so that a hostile
/// value or a schema with a cycle cannot make validation unbounded (NFR-NFR-173, FR-AIX-135).
/// </summary>
public sealed class JsonSchemaLimits
{
    /// <summary>The default of <see cref="MaxDepth"/>: 256.</summary>
    public const int DefaultMaxDepth = 256;

    /// <summary>The default of <see cref="MaxViolations"/>: 100.</summary>
    public const int DefaultMaxViolations = 100;

    /// <summary>The default of <see cref="MaxSteps"/>: 10,000,000.</summary>
    public const long DefaultMaxSteps = 10_000_000;

    /// <summary>The default of <see cref="PatternTimeout"/>: 200 ms.</summary>
    public static readonly TimeSpan DefaultPatternTimeout = TimeSpan.FromMilliseconds(200);

    private readonly int _maxDepth = DefaultMaxDepth;
    private readonly int _maxViolations = DefaultMaxViolations;
    private readonly long _maxSteps = DefaultMaxSteps;
    private readonly TimeSpan _patternTimeout = DefaultPatternTimeout;

    /// <summary>Gets the default limits.</summary>
    public static JsonSchemaLimits Default { get; } = new();

    /// <summary>
    /// Gets the most levels of values, <c>$ref</c> links and alternatives that one check follows, 1 to 1,000, default 256. A value nested
    /// deeper, or a chain of references that never reaches a value, is reported once and checking stops. It also bounds the depth of the
    /// JSON text that <see cref="JsonSchemaValidator.Validate(ReadOnlyMemory{byte})"/> parses.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 1,000.</exception>
    public int MaxDepth
    {
        get => _maxDepth;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 1000);
            _maxDepth = value;
        }
    }

    /// <summary>Gets the most violations one check lists, at least 1, default 100; <see cref="JsonSchemaValidationResult.HasMoreViolations"/> says when there were more.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxViolations
    {
        get => _maxViolations;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxViolations = value;
        }
    }

    /// <summary>
    /// Gets the most schema applications, one for each value and keyword group, that one check performs, at least 1, default 10,000,000.
    /// A check that needs more is reported once and stops, so that the work is bounded by the limit and not by the value.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public long MaxSteps
    {
        get => _maxSteps;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            _maxSteps = value;
        }
    }

    /// <summary>Gets the time one <c>pattern</c> match may take, more than zero and at most 10 seconds, default 200 ms; a match that takes longer is a violation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not more than zero and at most 10 seconds.</exception>
    public TimeSpan PatternTimeout
    {
        get => _patternTimeout;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, TimeSpan.FromSeconds(10));
            _patternTimeout = value;
        }
    }
}

/// <summary>
/// One way in which a value does not satisfy a schema: a stable operation error code, the keyword that failed, the JSON Pointer of the
/// offending value and of the keyword, and the <c>expected</c>, <c>found</c> and <c>hint</c> of spec 38 section 6.3.
/// </summary>
/// <remarks>
/// <see cref="Message"/> and <see cref="Found"/> quote request text sanitized and truncated to 64 characters (FR-DIA-007); a consumer
/// that puts them in a prompt still treats them as untrusted.
/// </remarks>
public sealed class JsonSchemaViolation
{
    /// <summary>Creates a violation.</summary>
    /// <param name="code">The code.</param>
    /// <param name="keyword">The keyword.</param>
    /// <param name="instancePointer">The pointer of the value.</param>
    /// <param name="schemaPointer">The pointer of the keyword.</param>
    /// <param name="message">The message.</param>
    /// <param name="expected">What was expected.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">The hint, or <see langword="null"/>.</param>
    internal JsonSchemaViolation(
        string code,
        string keyword,
        string instancePointer,
        string schemaPointer,
        string message,
        IReadOnlyList<string> expected,
        string? found,
        string? hint)
    {
        Code = code;
        Keyword = keyword;
        InstancePointer = instancePointer;
        SchemaPointer = schemaPointer;
        Message = message;
        Expected = expected;
        Found = found;
        Hint = hint;
    }

    /// <summary>
    /// Gets the operation error code: <c>PSA3806</c> (value out of range) for <c>minimum</c>, <c>maximum</c>, <c>exclusiveMinimum</c>,
    /// <c>exclusiveMaximum</c>, <c>minLength</c>, <c>maxLength</c>, <c>minItems</c>, <c>maxItems</c>, <c>minProperties</c> and
    /// <c>maxProperties</c>; <c>PSA3805</c> (schema violation) for everything else.
    /// </summary>
    public string Code { get; }

    /// <summary>Gets the keyword that failed, for example <c>type</c>, <c>required</c> or <c>maximum</c>; <c>limits</c> when a limit stopped the check.</summary>
    public string Keyword { get; }

    /// <summary>
    /// Gets the JSON Pointer (RFC 6901) of the offending value into the checked value, such as <c>/bounds/width</c>; empty for the value
    /// itself. For a missing member it names the member that should be there, for an unknown member the member itself.
    /// </summary>
    public string InstancePointer { get; }

    /// <summary>Gets the JSON Pointer of the failed keyword in the schema document, such as <c>/properties/width/minimum</c>; a keyword reached through <c>$ref</c> is located in its definition.</summary>
    public string SchemaPointer { get; }

    /// <summary>Gets the message, written for a model to act on.</summary>
    public string Message { get; }

    /// <summary>Gets what was expected: the allowed types, the valid range, the allowed values or the closest known member names (up to three); empty when nothing more specific applies.</summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>Gets what was found: the JSON type, the value or its length, or the unknown member name; <see langword="null"/> for a missing member.</summary>
    public string? Found { get; }

    /// <summary>Gets the hint that says how to fix the problem, or <see langword="null"/>.</summary>
    public string? Hint { get; }

    /// <summary>Returns the code, the pointer and the message.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Code + " at " + (InstancePointer.Length == 0 ? "/" : InstancePointer) + ": " + Message;
    }
}

/// <summary>The outcome of <see cref="JsonSchemaValidator.Validate(JsonElement)"/>: every violation found, in document order.</summary>
public sealed class JsonSchemaValidationResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="violations">The violations.</param>
    /// <param name="hasMore">Whether more violations were left out.</param>
    internal JsonSchemaValidationResult(JsonSchemaViolation[] violations, bool hasMore)
    {
        Violations = violations.AsReadOnly();
        HasMoreViolations = hasMore;
    }

    /// <summary>Gets the violations in document order; empty when the value satisfies the schema.</summary>
    public IReadOnlyList<JsonSchemaViolation> Violations { get; }

    /// <summary>Gets a value indicating whether the value has more violations than <see cref="Violations"/> lists (at most <see cref="JsonSchemaLimits.MaxViolations"/>).</summary>
    public bool HasMoreViolations { get; }

    /// <summary>Gets a value indicating whether the value satisfies the schema.</summary>
    public bool IsValid => Violations.Count == 0;
}

/// <summary>
/// A validator for a subset of JSON Schema 2020-12 (spec 38 section 6.2, FR-AIX-135): it checks a value against a schema and reports every
/// violation with a JSON Pointer, so that a model sees all problems of an operation at once. The operations engine checks each operation
/// against its published schema with it, and E39 uses it to check structured model output.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keywords that are evaluated.</b> These are the keywords that <c>tools/PowerSharp.SchemaGen</c> and <see cref="SchemaConstraint"/>
/// can write, see <see cref="SupportedKeywords"/>: <c>type</c> (a name or an array; <c>integer</c> accepts any number without a
/// fraction), <c>enum</c>, <c>const</c>, <c>minimum</c>, <c>maximum</c>, <c>exclusiveMinimum</c>, <c>exclusiveMaximum</c>,
/// <c>multipleOf</c>, <c>minLength</c>, <c>maxLength</c> (Unicode code points), <c>pattern</c>, <c>items</c>, <c>minItems</c>,
/// <c>maxItems</c>, <c>uniqueItems</c>, <c>required</c>, <c>properties</c>, <c>additionalProperties</c> (<see langword="false"/> or a
/// schema), <c>minProperties</c>, <c>maxProperties</c>, <c>anyOf</c>, <c>oneOf</c> and <c>$ref</c> with <c>$defs</c>. A reference is a
/// fragment of the same document (<c>#</c> or <c>#/$defs/name</c>); recursive schemas are fine. Sibling keywords of <c>$ref</c> apply
/// too. <c>$schema</c>, <c>$id</c>, <c>$comment</c>, <c>title</c>, <c>description</c>, <c>default</c>, <c>examples</c>,
/// <c>format</c>, <c>deprecated</c>, <c>readOnly</c>, <c>writeOnly</c> and the content keywords are annotations and are ignored
/// (<c>format</c> does not assert, as in the 2020-12 default vocabulary), as are keywords that no vocabulary defines.
/// </para>
/// <para>
/// <b>Keywords that are refused.</b> A schema with a keyword of 2020-12 that is not implemented (<c>allOf</c>, <c>not</c>, <c>if</c>,
/// <c>then</c>, <c>else</c>, <c>patternProperties</c>, <c>prefixItems</c>, <c>contains</c>, <c>minContains</c>, <c>maxContains</c>,
/// <c>dependentRequired</c>, <c>dependentSchemas</c>, <c>propertyNames</c>, <c>unevaluatedProperties</c>, <c>unevaluatedItems</c>,
/// <c>$anchor</c>, <c>$dynamicRef</c>, <c>$dynamicAnchor</c>, <c>$vocabulary</c>), a remote <c>$ref</c>, a dangling <c>$ref</c> or a
/// pattern that is not an ECMAScript-style regular expression fails in <see cref="Create(JsonElement)"/> with an
/// <see cref="ArgumentException"/> that names the location, instead of accepting values that the schema rejects.
/// </para>
/// <para>
/// <b>Tagged unions.</b> When every alternative of <c>oneOf</c> or <c>anyOf</c> requires the same member with a different string
/// <c>const</c> (the <c>op</c> of an operation, the <c>$type</c> of a polymorphic type), that member selects the alternative and only it
/// is checked, so errors point into the right operation. An unknown or missing tag is one violation with the closest known tags. Other
/// alternatives are tried in turn; when none matches, the violations of the alternative that accepts the value's JSON type with the fewest
/// violations are reported, or one violation that lists the types the alternatives accept; <c>oneOf</c> with more than one match is one
/// violation.
/// </para>
/// <para>
/// <b>Codes.</b> Bounds on a number, a length or a count are <c>PSA3806</c>; every other violation is <c>PSA3805</c>
/// (<see cref="JsonSchemaViolation.Code"/>). <c>multipleOf</c>, <c>pattern</c> and <c>uniqueItems</c> constrain the form of a value,
/// not its range, so they are <c>PSA3805</c>.
/// </para>
/// <para>
/// <b>Bounds.</b> Checking never throws for a value: nesting, evaluation steps, the number of violations and the time of a pattern are
/// limited by <see cref="JsonSchemaLimits"/>, and a limit that stops a check is itself a violation (keyword <c>limits</c>). Patterns run
/// with <see cref="RegexOptions.ECMAScript"/> (ASCII <c>\d</c>, <c>\w</c> and <c>\s</c>, as ECMA 262 has them) and the pattern timeout;
/// <see cref="RegexOptions.NonBacktracking"/> cannot be combined with that mode, so the timeout is the guard against catastrophic
/// patterns. Numbers compare as decimals when they fit and as doubles otherwise. A validator is immutable and safe to use from several
/// threads.
/// </para>
/// </remarks>
public sealed class JsonSchemaValidator
{
    private readonly SchemaNode _root;

    private JsonSchemaValidator(SchemaNode root, JsonSchemaLimits limits)
    {
        _root = root;
        Limits = limits;
    }

    /// <summary>Gets the keywords that the validator evaluates; see the class remarks for the annotations it ignores and the keywords it refuses.</summary>
    public static IReadOnlyList<string> SupportedKeywords => JsonSchemaCompiler.Keywords;

    /// <summary>Gets the limits of this validator.</summary>
    public JsonSchemaLimits Limits { get; }

    /// <summary>Creates a validator for a schema under <see cref="JsonSchemaLimits.Default"/>.</summary>
    /// <param name="schema">The schema, a JSON object or boolean; it is copied, so the document it belongs to may be disposed.</param>
    /// <returns>The validator.</returns>
    /// <exception cref="ArgumentException">The schema is not valid, uses a keyword that is not supported or refers to something that does not exist; the message names the location.</exception>
    public static JsonSchemaValidator Create(JsonElement schema)
    {
        return Create(schema, null);
    }

    /// <summary>Creates a validator for a schema.</summary>
    /// <param name="schema">The schema, a JSON object or boolean; it is copied, so the document it belongs to may be disposed.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="JsonSchemaLimits.Default"/>.</param>
    /// <returns>The validator.</returns>
    /// <exception cref="ArgumentException">The schema is not valid, uses a keyword that is not supported or refers to something that does not exist; the message names the location.</exception>
    public static JsonSchemaValidator Create(JsonElement schema, JsonSchemaLimits? limits)
    {
        if (schema.ValueKind == JsonValueKind.Undefined)
        {
            throw new ArgumentException("The schema is undefined; pass a JSON object or boolean.", nameof(schema));
        }

        limits ??= JsonSchemaLimits.Default;
        JsonElement copy = schema.Clone();
        return new JsonSchemaValidator(JsonSchemaCompiler.Compile(copy, limits), limits);
    }

    /// <summary>Checks a value against the schema.</summary>
    /// <param name="instance">The value.</param>
    /// <returns>Every violation, in document order, up to <see cref="JsonSchemaLimits.MaxViolations"/>.</returns>
    public JsonSchemaValidationResult Validate(JsonElement instance)
    {
        if (instance.ValueKind == JsonValueKind.Undefined)
        {
            throw new ArgumentException("The value is undefined; pass a JSON value.", nameof(instance));
        }

        return new Evaluator(Limits).Run(_root, instance, -1);
    }

    /// <summary>Checks one operation of a batch, with pointers that start at <c>/ops/{index}</c>, as the messages of a request quote them.</summary>
    /// <param name="operation">The operation as JSON.</param>
    /// <param name="operationIndex">The zero-based position of the operation in <c>ops</c>.</param>
    /// <returns>The violations; their <see cref="JsonSchemaViolation.InstancePointer"/> includes <c>/ops/{index}</c>.</returns>
    internal JsonSchemaValidationResult ValidateOperation(JsonElement operation, int operationIndex)
    {
        return new Evaluator(Limits).Run(_root, operation, operationIndex);
    }

    /// <summary>Parses UTF-8 JSON and checks it against the schema.</summary>
    /// <param name="utf8Json">The JSON text, with or without a byte order mark.</param>
    /// <returns>
    /// Every violation, in document order. Text that is not valid JSON, nests deeper than <see cref="JsonSchemaLimits.MaxDepth"/> or
    /// repeats a member name is one violation of keyword <c>json</c> with code <c>PSA3805</c>.
    /// </returns>
    public JsonSchemaValidationResult Validate(ReadOnlyMemory<byte> utf8Json)
    {
        if (utf8Json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            utf8Json = utf8Json[3..];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = Limits.MaxDepth, AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            string position = exception is { LineNumber: long line, BytePositionInLine: long column }
                ? " at line " + (line + 1).ToString(CultureInfo.InvariantCulture) + ", byte " + (column + 1).ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            return new JsonSchemaValidationResult(
                [
                    new JsonSchemaViolation(
                        ValidationError.SchemaViolationCode,
                        "json",
                        string.Empty,
                        string.Empty,
                        "The text is not valid JSON" + position + ", is nested deeper than " + Limits.MaxDepth.ToString(CultureInfo.InvariantCulture)
                            + " levels or repeats a member name.",
                        [],
                        null,
                        "Send one well-formed JSON value."),
                ],
                false);
        }

        using (document)
        {
            return Validate(document.RootElement);
        }
    }

    /// <summary>Compares two JSON numbers by value: as decimals when both fit, otherwise as doubles, so that <c>1</c>, <c>1.0</c> and <c>1e0</c> are equal.</summary>
    /// <param name="left">The first number.</param>
    /// <param name="right">The second number.</param>
    /// <returns>A negative, zero or positive number as <paramref name="left"/> is less than, equal to or greater than <paramref name="right"/>.</returns>
    internal static int CompareNumbers(JsonElement left, JsonElement right)
    {
        if (left.TryGetDecimal(out decimal a) && right.TryGetDecimal(out decimal b))
        {
            return a.CompareTo(b);
        }

        return ToDouble(left).CompareTo(ToDouble(right));
    }

    // A number beyond the range of double is an infinity of its sign.
    private static double ToDouble(JsonElement number)
    {
        if (number.TryGetDouble(out double value))
        {
            return value;
        }

        return number.GetRawText().StartsWith('-') ? double.NegativeInfinity : double.PositiveInfinity;
    }

    private static bool IsInteger(JsonElement number)
    {
        if (number.TryGetInt64(out _))
        {
            return true;
        }

        if (number.TryGetDecimal(out decimal exact))
        {
            return decimal.Truncate(exact) == exact;
        }

        // A magnitude past the range of double has no fraction that a double could show.
        return !number.TryGetDouble(out double approximate) || (double.IsFinite(approximate) && Math.Floor(approximate) == approximate);
    }

    private static bool IsMultiple(JsonElement number, JsonElement divisor)
    {
        if (number.TryGetDecimal(out decimal exact) && divisor.TryGetDecimal(out decimal step))
        {
            return exact % step == 0;
        }

        double value = ToDouble(number);
        double by = ToDouble(divisor);
        if (!double.IsFinite(value) || !double.IsFinite(by))
        {
            return false;
        }

        double quotient = value / by;
        return Math.Abs(quotient - Math.Round(quotient)) <= 1e-9 * Math.Max(1, Math.Abs(quotient));
    }

    private static int CodePoints(string text)
    {
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            count++;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
        }

        return count;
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

    private static string Article(string name)
    {
        return name switch
        {
            "null" => "null",
            "integer" or "object" or "array" => "an " + name,
            _ => "a " + name,
        };
    }

    private static string Where(string pointer)
    {
        return pointer.Length == 0 ? "the root of the value" : MessageText.Sanitize(pointer);
    }

    private static string Join(IReadOnlyList<string> items, string last)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
            {
                _ = builder.Append(i == items.Count - 1 ? " " + last + " " : ", ");
            }

            _ = builder.Append(items[i]);
        }

        return builder.ToString();
    }

    /// <summary>One check of one value. It holds the state that a check shares: the pointer, the violations and the budget.</summary>
    private sealed class Evaluator
    {
        private readonly JsonSchemaLimits _limits;
        private readonly JsonPointerTracker _pointer = new();
        private List<JsonSchemaViolation> _violations = [];
        private bool _hasMore;
        private bool _stopped;
        private long _steps;

        public Evaluator(JsonSchemaLimits limits)
        {
            _limits = limits;
        }

        public JsonSchemaValidationResult Run(SchemaNode root, JsonElement instance, int operationIndex)
        {
            if (operationIndex >= 0)
            {
                _pointer.Push("ops");
                _pointer.Push(operationIndex);
            }

            Apply(root, instance, 0);
            return new JsonSchemaValidationResult([.. _violations], _hasMore);
        }

        private void Apply(SchemaNode node, JsonElement value, int depth)
        {
            if (_stopped)
            {
                return;
            }

            if (++_steps > _limits.MaxSteps)
            {
                Stop(node, "The value needs more than " + _limits.MaxSteps.ToString(CultureInfo.InvariantCulture) + " schema applications to check; split it into smaller values.");
                return;
            }

            if (depth > _limits.MaxDepth)
            {
                Stop(node, "The value, with the references and alternatives of the schema, nests deeper than " + _limits.MaxDepth.ToString(CultureInfo.InvariantCulture) + " levels.");
                return;
            }

            if (node.Boolean is { } allowed)
            {
                if (!allowed)
                {
                    Add(ValidationError.SchemaViolationCode, node, "false", "The schema allows no value at " + Where(_pointer.ToString()) + ".", [], Describe(value), "Leave this value out.");
                }

                return;
            }

            if (node.Ref is { } target)
            {
                Apply(target, value, depth + 1);
            }

            if (node.HasType && !CheckType(node, value))
            {
                return;
            }

            if (node.Enum is not null)
            {
                CheckEnum(node, value);
            }

            if (node.HasConst && !Equal(node.ConstValue, value, 0))
            {
                string wanted = Describe(node.ConstValue);
                Add(
                    ValidationError.SchemaViolationCode,
                    node,
                    "const",
                    "The value at " + Where(_pointer.ToString()) + " is " + Quote(value) + "; it must be " + Quote(node.ConstValue) + ".",
                    [wanted],
                    Describe(value),
                    "Use the value " + Quote(node.ConstValue) + ".");
            }

            switch (value.ValueKind)
            {
                case JsonValueKind.Number:
                    CheckNumber(node, value);
                    break;
                case JsonValueKind.String:
                    CheckString(node, value);
                    break;
                case JsonValueKind.Array:
                    CheckArray(node, value, depth);
                    break;
                case JsonValueKind.Object:
                    CheckObject(node, value, depth);
                    break;
                default:
                    break;
            }

            if (node.AnyOf is not null)
            {
                Alternatives(node, node.AnyOf, node.AnyOfDiscriminator, "anyOf", exactlyOne: false, value, depth);
            }

            if (node.OneOf is not null)
            {
                Alternatives(node, node.OneOf, node.OneOfDiscriminator, "oneOf", exactlyOne: true, value, depth);
            }
        }

        // ------------------------------------------------------------------ type, enum, const

        private bool CheckType(SchemaNode node, JsonElement value)
        {
            if (TypeMatches(node.Types, value))
            {
                return true;
            }

            List<string> expected = TypeNames(node.Types);
            string found = KindName(value.ValueKind);
            string wanted = Join([.. expected.ConvertAll(Article)], "or");
            Add(
                ValidationError.SchemaViolationCode,
                node,
                "type",
                "The value at " + Where(_pointer.ToString()) + " is " + Article(found) + "; " + wanted + " is expected.",
                expected,
                found,
                "Send the value as " + wanted + ".");
            return false;
        }

        private static bool TypeMatches(SchemaTypes types, JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.Null => (types & SchemaTypes.Null) != 0,
                JsonValueKind.True or JsonValueKind.False => (types & SchemaTypes.Boolean) != 0,
                JsonValueKind.String => (types & SchemaTypes.String) != 0,
                JsonValueKind.Object => (types & SchemaTypes.Object) != 0,
                JsonValueKind.Array => (types & SchemaTypes.Array) != 0,
                JsonValueKind.Number => (types & SchemaTypes.Number) != 0 || ((types & SchemaTypes.Integer) != 0 && IsInteger(value)),
                _ => false,
            };
        }

        private static List<string> TypeNames(SchemaTypes types)
        {
            var names = new List<string>();
            AddType(names, types, SchemaTypes.Null, "null");
            AddType(names, types, SchemaTypes.Boolean, "boolean");
            AddType(names, types, SchemaTypes.Object, "object");
            AddType(names, types, SchemaTypes.Array, "array");
            AddType(names, types, SchemaTypes.Number, "number");
            AddType(names, types, SchemaTypes.Integer, "integer");
            AddType(names, types, SchemaTypes.String, "string");
            return names;
        }

        private static void AddType(List<string> names, SchemaTypes types, SchemaTypes flag, string name)
        {
            if ((types & flag) != 0)
            {
                names.Add(name);
            }
        }

        private void CheckEnum(SchemaNode node, JsonElement value)
        {
            JsonElement[] allowed = node.Enum!;
            foreach (JsonElement candidate in allowed)
            {
                if (Equal(candidate, value, 0))
                {
                    return;
                }
            }

            string[] expected;
            if (allowed.Length <= 12)
            {
                expected = [.. allowed.Select(static item => Describe(item))];
            }
            else if (value.ValueKind == JsonValueKind.String)
            {
                string text = value.GetString()!;
                var suggestions = new NameSuggestions();
                foreach (JsonElement candidate in allowed)
                {
                    if (candidate.ValueKind == JsonValueKind.String)
                    {
                        suggestions.Offer(candidate.GetString()!, text);
                    }
                }

                expected = suggestions.ToArray();
            }
            else
            {
                expected = [.. allowed.Take(12).Select(static item => Describe(item))];
            }

            string list = Join([.. expected.Select(static item => "'" + MessageText.Sanitize(item) + "'")], "or");
            string lead = allowed.Length <= 12 ? "it must be one of " : "the closest allowed values are ";
            Add(
                ValidationError.SchemaViolationCode,
                node,
                "enum",
                "The value at " + Where(_pointer.ToString()) + " is " + Quote(value) + ", which is not allowed; " + lead + list + ".",
                expected,
                Describe(value),
                allowed.Length <= 12 ? "Use one of the allowed values." : "Use one of the closest allowed values, or read the schema for the full list.");
        }

        // ------------------------------------------------------------------ numbers and strings

        private void CheckNumber(SchemaNode node, JsonElement value)
        {
            string? keyword = null;
            if (node.Minimum is { } minimum && CompareNumbers(value, minimum) < 0)
            {
                keyword = "minimum";
            }
            else if (node.ExclusiveMinimum is { } exclusiveMinimum && CompareNumbers(value, exclusiveMinimum) <= 0)
            {
                keyword = "exclusiveMinimum";
            }
            else if (node.Maximum is { } maximum && CompareNumbers(value, maximum) > 0)
            {
                keyword = "maximum";
            }
            else if (node.ExclusiveMaximum is { } exclusiveMaximum && CompareNumbers(value, exclusiveMaximum) >= 0)
            {
                keyword = "exclusiveMaximum";
            }

            if (keyword is not null)
            {
                string requirement = RangeText(node);
                string found = Describe(value);
                Add(
                    ValidationError.ValueOutOfRangeCode,
                    node,
                    keyword,
                    "The value " + found + " at " + Where(_pointer.ToString()) + " is out of range; it must be " + requirement + ".",
                    [RangeShort(node)],
                    found,
                    "Use a value that is " + requirement + ".");
            }

            if (node.MultipleOf is { } step && !IsMultiple(value, step))
            {
                string found = Describe(value);
                string by = step.GetRawText();
                Add(
                    ValidationError.SchemaViolationCode,
                    node,
                    "multipleOf",
                    "The value " + found + " at " + Where(_pointer.ToString()) + " is not a multiple of " + by + ".",
                    ["a multiple of " + by],
                    found,
                    "Use a multiple of " + by + ".");
            }
        }

        private void CheckString(SchemaNode node, JsonElement value)
        {
            if (node.MinLength is null && node.MaxLength is null && node.Pattern is null)
            {
                return;
            }

            string text = value.GetString()!;
            if (node.MinLength is not null || node.MaxLength is not null)
            {
                int length = CodePoints(text);
                bool tooShort = node.MinLength is { } min && length < min;
                bool tooLong = node.MaxLength is { } max && length > max;
                if (tooShort || tooLong)
                {
                    string requirement = CountRequirement(node.MinLength, node.MaxLength, "characters");
                    string found = length.ToString(CultureInfo.InvariantCulture);
                    Add(
                        ValidationError.ValueOutOfRangeCode,
                        node,
                        tooShort ? "minLength" : "maxLength",
                        "The text at " + Where(_pointer.ToString()) + " has " + found + " characters; it must have " + requirement + ".",
                        [CountShort(node.MinLength, node.MaxLength)],
                        found,
                        tooShort ? "Give a longer text." : "Shorten the text.");
                }
            }

            if (node.Pattern is { } pattern)
            {
                bool matches;
                try
                {
                    matches = pattern.IsMatch(text);
                }
                catch (RegexMatchTimeoutException)
                {
                    Add(
                        ValidationError.SchemaViolationCode,
                        node,
                        "pattern",
                        "The text at " + Where(_pointer.ToString()) + " took longer than " + _limits.PatternTimeout.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)
                            + " ms to check against the pattern " + Quote(node.PatternText) + ", so it is rejected.",
                        [node.PatternText!],
                        Describe(value),
                        "Send a shorter or simpler text.");
                    return;
                }

                if (!matches)
                {
                    Add(
                        ValidationError.SchemaViolationCode,
                        node,
                        "pattern",
                        "The text " + Quote(value) + " at " + Where(_pointer.ToString()) + " does not match the pattern " + Quote(node.PatternText) + ".",
                        [node.PatternText!],
                        Describe(value),
                        "Use text that matches the pattern " + Quote(node.PatternText) + ".");
                }
            }
        }

        // ------------------------------------------------------------------ arrays and objects

        private void CheckArray(SchemaNode node, JsonElement value, int depth)
        {
            int count = value.GetArrayLength();
            bool tooFew = node.MinItems is { } min && count < min;
            bool tooMany = node.MaxItems is { } max && count > max;
            if (tooFew || tooMany)
            {
                string requirement = CountRequirement(node.MinItems, node.MaxItems, "items");
                string found = count.ToString(CultureInfo.InvariantCulture);
                Add(
                    ValidationError.ValueOutOfRangeCode,
                    node,
                    tooFew ? "minItems" : "maxItems",
                    "The array at " + Where(_pointer.ToString()) + " has " + found + " items; it must have " + requirement + ".",
                    [CountShort(node.MinItems, node.MaxItems)],
                    found,
                    tooFew ? "Add items." : "Remove items or split the array.");
            }

            if (node.Items is { } items)
            {
                int index = 0;
                foreach (JsonElement item in value.EnumerateArray())
                {
                    if (_stopped)
                    {
                        return;
                    }

                    _pointer.Push(index++);
                    Apply(items, item, depth + 1);
                    _pointer.Pop();
                }
            }

            if (node.UniqueItems)
            {
                CheckUnique(node, value);
            }
        }

        private void CheckUnique(SchemaNode node, JsonElement array)
        {
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            int index = 0;
            var key = new StringBuilder();
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (_stopped)
                {
                    return;
                }

                _ = key.Clear();
                if (!AppendCanonical(key, item, 0) || ++_steps > _limits.MaxSteps)
                {
                    Stop(node, "The array has items nested too deeply, or too many, to compare for uniqueness.");
                    return;
                }

                if (seen.TryGetValue(key.ToString(), out int first))
                {
                    _pointer.Push(index);
                    string pointer = _pointer.ToString();
                    _pointer.Pop();
                    Add(
                        ValidationError.SchemaViolationCode,
                        node,
                        "uniqueItems",
                        "The items at " + Where(pointer) + " and at index " + first.ToString(CultureInfo.InvariantCulture) + " are equal; the items must be unique.",
                        ["unique items"],
                        Describe(item),
                        "Remove the duplicate item.",
                        pointer);
                }
                else
                {
                    seen.Add(key.ToString(), index);
                }

                index++;
            }
        }

        private void CheckObject(SchemaNode node, JsonElement value, int depth)
        {
            HashSet<string>? names = node.Required is null ? null : new HashSet<string>(StringComparer.Ordinal);
            int count = 0;
            foreach (JsonProperty member in value.EnumerateObject())
            {
                if (_stopped)
                {
                    return;
                }

                count++;
                string name = member.Name;
                _ = names?.Add(name);
                if (node.Properties is not null && node.Properties.TryGetValue(name, out SchemaNode? child))
                {
                    _pointer.Push(name);
                    Apply(child, member.Value, depth + 1);
                    _pointer.Pop();
                }
                else if (node.AdditionalProperties is { } extra)
                {
                    if (extra.Boolean == false)
                    {
                        Unknown(node, name);
                    }
                    else if (extra.Boolean is null)
                    {
                        _pointer.Push(name);
                        Apply(extra, member.Value, depth + 1);
                        _pointer.Pop();
                    }
                }
            }

            if (node.Required is not null)
            {
                foreach (string name in node.Required)
                {
                    if (!names!.Contains(name))
                    {
                        Missing(node, name);
                    }
                }
            }

            bool tooFew = node.MinProperties is { } min && count < min;
            bool tooMany = node.MaxProperties is { } max && count > max;
            if (tooFew || tooMany)
            {
                string requirement = CountRequirement(node.MinProperties, node.MaxProperties, "members");
                string found = count.ToString(CultureInfo.InvariantCulture);
                Add(
                    ValidationError.ValueOutOfRangeCode,
                    node,
                    tooFew ? "minProperties" : "maxProperties",
                    "The object at " + Where(_pointer.ToString()) + " has " + found + " members; it must have " + requirement + ".",
                    [CountShort(node.MinProperties, node.MaxProperties)],
                    found,
                    tooFew ? "Add members." : "Remove members.");
            }
        }

        private void Unknown(SchemaNode node, string name)
        {
            var suggestions = new NameSuggestions();
            foreach (string candidate in node.PropertyNames)
            {
                suggestions.Offer(candidate, name);
            }

            string[] closest = suggestions.ToArray();
            string pointer = _pointer.ToStringWith(name);
            string known = closest.Length == 0
                ? " It takes no members."
                : (closest.Length == 1 ? " The closest known member is " : " The closest known members are ") + Join([.. closest.Select(static item => "'" + MessageText.Sanitize(item) + "'")], "and") + ".";
            Add(
                ValidationError.SchemaViolationCode,
                node,
                "additionalProperties",
                "The object at " + Where(_pointer.ToString()) + " has no member '" + MessageText.Sanitize(name) + "'." + known,
                closest,
                MessageText.Sanitize(name),
                closest.Length == 0 ? "Remove the member." : "Remove the member or use one of the known names.",
                pointer);
        }

        private void Missing(SchemaNode node, string name, string keyword = "required")
        {
            string pointer = _pointer.ToStringWith(name);
            Add(
                ValidationError.SchemaViolationCode,
                node,
                keyword,
                "The object at " + Where(_pointer.ToString()) + " lacks the required member '" + MessageText.Sanitize(name) + "'.",
                [name],
                null,
                "Add the member '" + MessageText.Sanitize(name) + "'.",
                pointer);
        }

        // ------------------------------------------------------------------ anyOf and oneOf

        private void Alternatives(
            SchemaNode node,
            SchemaNode[] branches,
            SchemaDiscriminator? discriminator,
            string keyword,
            bool exactlyOne,
            JsonElement value,
            int depth)
        {
            if (discriminator is not null)
            {
                Tagged(node, discriminator, keyword, value, depth);
                return;
            }

            var results = new List<List<JsonSchemaViolation>>(branches.Length);
            int matches = 0;
            foreach (SchemaNode branch in branches)
            {
                if (_stopped)
                {
                    return;
                }

                List<JsonSchemaViolation> found = Trial(branch, value, depth + 1);
                results.Add(found);
                if (found.Count == 0)
                {
                    matches++;
                    if (!exactlyOne)
                    {
                        return;
                    }
                }
            }

            if (matches == 1 && exactlyOne)
            {
                return;
            }

            if (matches > 1)
            {
                Add(
                    ValidationError.SchemaViolationCode,
                    node,
                    keyword,
                    "The value at " + Where(_pointer.ToString()) + " matches " + matches.ToString(CultureInfo.InvariantCulture) + " of the " + branches.Length.ToString(CultureInfo.InvariantCulture)
                        + " alternatives; it must match exactly one.",
                    [],
                    Describe(value),
                    "Make the value fit one alternative only.");
                return;
            }

            int best = -1;
            for (int i = 0; i < branches.Length; i++)
            {
                if (Accepts(branches[i], value, 0) && (best < 0 || results[i].Count < results[best].Count))
                {
                    best = i;
                }
            }

            if (best >= 0)
            {
                foreach (JsonSchemaViolation violation in results[best])
                {
                    Append(violation);
                }

                return;
            }

            var types = new List<string>();
            foreach (SchemaNode branch in branches)
            {
                CollectTypes(branch, types, 0);
            }

            string found2 = KindName(value.ValueKind);
            string wanted = types.Count == 0 ? "one of the allowed forms" : Join([.. types.ConvertAll(Article)], "or");
            Add(
                ValidationError.SchemaViolationCode,
                node,
                keyword,
                "The value at " + Where(_pointer.ToString()) + " is " + Article(found2) + ", which none of the allowed forms accepts; " + wanted + " is expected.",
                types,
                found2,
                "Send " + wanted + ".");
        }

        private void Tagged(SchemaNode node, SchemaDiscriminator discriminator, string keyword, JsonElement value, int depth)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                string found = KindName(value.ValueKind);
                Add(
                    ValidationError.SchemaViolationCode,
                    node,
                    keyword,
                    "The value at " + Where(_pointer.ToString()) + " is " + Article(found) + "; an object with a '" + MessageText.Sanitize(discriminator.Name) + "' member is expected.",
                    ["object"],
                    found,
                    "Send an object with the member '" + MessageText.Sanitize(discriminator.Name) + "'.");
                return;
            }

            if (!TryGetMember(value, discriminator.Name, out JsonElement tag))
            {
                Missing(node, discriminator.Name, keyword);
                return;
            }

            string tagPointer = _pointer.ToStringWith(discriminator.Name);
            if (tag.ValueKind != JsonValueKind.String)
            {
                string found = KindName(tag.ValueKind);
                Add(
                    ValidationError.SchemaViolationCode,
                    node,
                    keyword,
                    "The value at " + Where(tagPointer) + " is " + Article(found) + "; a string is expected.",
                    ["string"],
                    found,
                    "Send one of the known names as a string.",
                    tagPointer);
                return;
            }

            string text = tag.GetString()!;
            if (discriminator.Branches.TryGetValue(text, out SchemaNode? branch))
            {
                Apply(branch, value, depth + 1);
                return;
            }

            var suggestions = new NameSuggestions();
            foreach (string candidate in discriminator.Values)
            {
                suggestions.Offer(candidate, text);
            }

            string[] closest = suggestions.ToArray();
            Add(
                ValidationError.SchemaViolationCode,
                node,
                keyword,
                "The '" + MessageText.Sanitize(discriminator.Name) + "' at " + Where(tagPointer) + " is '" + MessageText.Sanitize(text) + "', which names no known kind."
                    + (closest.Length == 0 ? string.Empty : " The closest known kinds are " + Join([.. closest.Select(static item => "'" + MessageText.Sanitize(item) + "'")], "and") + "."),
                closest,
                MessageText.Sanitize(text),
                "Use one of the known kinds.",
                tagPointer);
        }

        private static bool TryGetMember(JsonElement value, string name, out JsonElement member)
        {
            foreach (JsonProperty property in value.EnumerateObject())
            {
                if (property.NameEquals(name))
                {
                    member = property.Value;
                    return true;
                }
            }

            member = default;
            return false;
        }

        // Applies a schema to a value into a list of its own, so that the violations of an alternative that is not taken are not reported.
        private List<JsonSchemaViolation> Trial(SchemaNode node, JsonElement value, int depth)
        {
            List<JsonSchemaViolation> saved = _violations;
            bool savedMore = _hasMore;
            var local = new List<JsonSchemaViolation>();
            _violations = local;
            try
            {
                Apply(node, value, depth);
            }
            finally
            {
                _violations = saved;
                _hasMore = savedMore;
            }

            return local;
        }

        // Whether the keywords that fix the JSON type of a schema accept the value, so that an alternative that is the wrong kind of value is not blamed.
        private static bool Accepts(SchemaNode node, JsonElement value, int hops)
        {
            if (hops > 16 || node.Boolean == false)
            {
                return false;
            }

            if (node.HasType && !TypeMatches(node.Types, value))
            {
                return false;
            }

            return node.Ref is not { } target || Accepts(target, value, hops + 1);
        }

        private static void CollectTypes(SchemaNode node, List<string> types, int hops)
        {
            if (hops > 16)
            {
                return;
            }

            if (node.HasType)
            {
                foreach (string name in TypeNames(node.Types))
                {
                    if (!types.Contains(name))
                    {
                        types.Add(name);
                    }
                }
            }
            else if (node.Ref is { } target)
            {
                CollectTypes(target, types, hops + 1);
            }
        }

        // ------------------------------------------------------------------ equality

        private bool Equal(JsonElement left, JsonElement right, int depth)
        {
            if (depth > _limits.MaxDepth)
            {
                return false;
            }

            if (left.ValueKind != right.ValueKind)
            {
                return false;
            }

            switch (left.ValueKind)
            {
                case JsonValueKind.Number:
                    return CompareNumbers(left, right) == 0;
                case JsonValueKind.String:
                    return string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal);
                case JsonValueKind.Array:
                    if (left.GetArrayLength() != right.GetArrayLength())
                    {
                        return false;
                    }

                    using (JsonElement.ArrayEnumerator other = right.EnumerateArray().GetEnumerator())
                    {
                        foreach (JsonElement item in left.EnumerateArray())
                        {
                            _ = other.MoveNext();
                            if (!Equal(item, other.Current, depth + 1))
                            {
                                return false;
                            }
                        }
                    }

                    return true;
                case JsonValueKind.Object:
                    if (left.GetPropertyCount() != right.GetPropertyCount())
                    {
                        return false;
                    }

                    foreach (JsonProperty property in left.EnumerateObject())
                    {
                        if (!TryGetMember(right, property.Name, out JsonElement counterpart) || !Equal(property.Value, counterpart, depth + 1))
                        {
                            return false;
                        }
                    }

                    return true;
                default:
                    return true;
            }
        }

        // A canonical text of a value in which equal values (in the sense of JSON Schema) have equal text; false when it nests too deep.
        private bool AppendCanonical(StringBuilder builder, JsonElement value, int depth)
        {
            if (depth > _limits.MaxDepth)
            {
                return false;
            }

            switch (value.ValueKind)
            {
                case JsonValueKind.Number:
                    _ = builder.Append('n').Append(CanonicalNumber(value)).Append(';');
                    return true;
                case JsonValueKind.String:
                    string text = value.GetString()!;
                    _ = builder.Append('s').Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text);
                    return true;
                case JsonValueKind.True:
                    _ = builder.Append('t');
                    return true;
                case JsonValueKind.False:
                    _ = builder.Append('f');
                    return true;
                case JsonValueKind.Null:
                    _ = builder.Append('z');
                    return true;
                case JsonValueKind.Array:
                    _ = builder.Append('[');
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        if (!AppendCanonical(builder, item, depth + 1))
                        {
                            return false;
                        }
                    }

                    _ = builder.Append(']');
                    return true;
                default:
                    var members = new List<KeyValuePair<string, JsonElement>>();
                    foreach (JsonProperty property in value.EnumerateObject())
                    {
                        members.Add(new KeyValuePair<string, JsonElement>(property.Name, property.Value));
                    }

                    members.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
                    _ = builder.Append('{');
                    foreach (KeyValuePair<string, JsonElement> member in members)
                    {
                        _ = builder.Append(member.Key.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(member.Key);
                        if (!AppendCanonical(builder, member.Value, depth + 1))
                        {
                            return false;
                        }
                    }

                    _ = builder.Append('}');
                    return true;
            }
        }

        private static string CanonicalNumber(JsonElement number)
        {
            if (number.TryGetDecimal(out decimal exact))
            {
                // The trailing zeros that decimal keeps are dropped, so that 1 and 1.0 have one text.
                string text = exact.ToString("G29", CultureInfo.InvariantCulture);
                return text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
            }

            return ToDouble(number).ToString("R", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ reporting

        private void Add(string code, SchemaNode node, string keyword, string message, IReadOnlyList<string> expected, string? found, string? hint, string? pointer = null)
        {
            if (_violations.Count >= _limits.MaxViolations)
            {
                _hasMore = true;
                return;
            }

            _violations.Add(
                new JsonSchemaViolation(
                    code,
                    keyword,
                    pointer ?? _pointer.ToString(),
                    node.Boolean is null ? node.Pointer + "/" + keyword : node.Pointer,
                    message,
                    expected,
                    found,
                    hint));
        }

        private void Append(JsonSchemaViolation violation)
        {
            if (_violations.Count >= _limits.MaxViolations)
            {
                _hasMore = true;
                return;
            }

            _violations.Add(violation);
        }

        private void Stop(SchemaNode node, string message)
        {
            _stopped = true;
            if (_violations.Count >= _limits.MaxViolations)
            {
                _hasMore = true;
                return;
            }

            _violations.Add(
                new JsonSchemaViolation(
                    ValidationError.SchemaViolationCode,
                    "limits",
                    _pointer.ToString(),
                    node.Pointer,
                    message + " The value was not checked completely, so it is rejected.",
                    [],
                    null,
                    "Send a smaller or less deeply nested value."));
        }

        // The text of a value for a message and for Found: text and numbers as they are, containers by their kind.
        private static string Describe(JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => MessageText.Sanitize(value.GetString()),
                JsonValueKind.Number => MessageText.Sanitize(value.GetRawText()),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null => "null",
                JsonValueKind.Array => "an array",
                _ => "an object",
            };
        }

        private static string Quote(JsonElement value)
        {
            return value.ValueKind == JsonValueKind.String ? "'" + Describe(value) + "'" : Describe(value);
        }

        private static string Quote(string? text)
        {
            return "'" + MessageText.Sanitize(text) + "'";
        }

        private static string RangeText(SchemaNode node)
        {
            var parts = new List<string>();
            if (node.Minimum is { } minimum)
            {
                parts.Add("at least " + minimum.GetRawText());
            }

            if (node.ExclusiveMinimum is { } exclusiveMinimum)
            {
                parts.Add("greater than " + exclusiveMinimum.GetRawText());
            }

            if (node.Maximum is { } maximum)
            {
                parts.Add("at most " + maximum.GetRawText());
            }

            if (node.ExclusiveMaximum is { } exclusiveMaximum)
            {
                parts.Add("less than " + exclusiveMaximum.GetRawText());
            }

            return Join(parts, "and");
        }

        private static string RangeShort(SchemaNode node)
        {
            if (node.Minimum is { } minimum && node.Maximum is { } maximum && node.ExclusiveMinimum is null && node.ExclusiveMaximum is null)
            {
                return minimum.GetRawText() + ".." + maximum.GetRawText();
            }

            return RangeText(node);
        }

        private static string CountRequirement(long? minimum, long? maximum, string unit)
        {
            return (minimum, maximum) switch
            {
                ({ } low, { } high) => "between " + Count(low) + " and " + Count(high) + " " + unit,
                ({ } low, null) => "at least " + Count(low) + " " + unit,
                (null, { } high) => "at most " + Count(high) + " " + unit,
                _ => "a count of " + unit,
            };
        }

        private static string CountShort(long? minimum, long? maximum)
        {
            return (minimum, maximum) switch
            {
                ({ } low, { } high) => Count(low) + ".." + Count(high),
                ({ } low, null) => "at least " + Count(low),
                (null, { } high) => "at most " + Count(high),
                _ => string.Empty,
            };
        }

        private static string Count(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
