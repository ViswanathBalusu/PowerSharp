// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The schema-validation stage of the apply pipeline (spec 38 section 6.2, FR-AIX-135): it checks each operation of a batch against the
/// published schema of its descriptor with <see cref="JsonSchemaValidator"/> and reports every violation as a
/// <see cref="ValidationError"/> whose pointer lies under <c>/ops/{index}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The stage runs after <see cref="RequestReader"/> and before the semantic validators. Two forms read the operations: typed operations
/// are written back to JSON with the registry's serializer options (<see cref="Validate"/>), which is what the engine uses; the JSON of
/// <c>ops</c> as the request has it is checked by <see cref="ValidateJson"/>. A typed operation shows its defaults, so a member that the
/// request left out is checked with the default of its contract: a schema must accept the defaults of its own contract, and the generated
/// schemas do. Operation schemas are compiled once per descriptor and kept; a schema that the validator refuses (an unsupported keyword)
/// is a defect of the module and surfaces as <see cref="InvalidOperationException"/> that names the operation.
/// </para>
/// <para>
/// The codes are those of <see cref="JsonSchemaViolation.Code"/>: <c>PSA3806</c> for numbers, lengths and counts out of their bounds,
/// <c>PSA3805</c> for everything else. At most <see cref="MaxErrors"/> errors are returned, and each operation contributes at most
/// <see cref="JsonSchemaLimits.MaxViolations"/>.
/// </para>
/// </remarks>
internal static class SchemaStage
{
    /// <summary>The most errors one result lists: 100, like <see cref="RequestReader.MaxErrors"/>.</summary>
    public const int MaxErrors = 100;

    private static readonly ConditionalWeakTable<OperationDescriptor, JsonSchemaValidator> s_validators = [];

    /// <summary>Checks typed operations against the schemas of their descriptors.</summary>
    /// <param name="operations">The operations, in batch order.</param>
    /// <param name="registry">The registry that holds their descriptors.</param>
    /// <returns>The errors, in batch order and document order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operations"/> or <paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An operation is <see langword="null"/> or its type is not registered.</exception>
    /// <exception cref="InvalidOperationException">The schema of an operation cannot be used by the validator.</exception>
    public static SchemaStageResult Validate(IReadOnlyList<DeckOperation> operations, OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(registry);
        var errors = new List<ValidationError>();
        bool more = false;
        for (int i = 0; i < operations.Count && !more; i++)
        {
            DeckOperation operation = operations[i] ?? throw new ArgumentException("Operation " + i.ToString(CultureInfo.InvariantCulture) + " is null.", nameof(operations));
            OperationDescriptor descriptor = registry.GetDescriptor(operation);
            JsonElement element = JsonSerializer.SerializeToElement(operation, registry.OperationTypeInfo);
            more = Check(descriptor, element, i, errors);
        }

        return new SchemaStageResult(errors, more);
    }

    /// <summary>Checks the <c>ops</c> array of a request, as the request has it, against the schemas of the operations it names.</summary>
    /// <param name="operations">The value of <c>ops</c>.</param>
    /// <param name="registry">The registry that holds the descriptors.</param>
    /// <returns>
    /// The errors. A value that is not an array, an item that is not an object, an <c>op</c> that is missing or not a string are
    /// <c>PSA3805</c>, an <c>op</c> that names no registered operation is <c>PSA3807</c> with the closest names.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The schema of an operation cannot be used by the validator.</exception>
    public static SchemaStageResult ValidateJson(JsonElement operations, OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var errors = new List<ValidationError>();
        if (operations.ValueKind != JsonValueKind.Array)
        {
            errors.Add(Wrong("/ops", -1, operations.ValueKind, "array"));
            return new SchemaStageResult(errors, false);
        }

        bool more = false;
        int index = 0;
        foreach (JsonElement item in operations.EnumerateArray())
        {
            if (more)
            {
                break;
            }

            string pointer = "/ops/" + index.ToString(CultureInfo.InvariantCulture);
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add(Wrong(pointer, index, item.ValueKind, "object"));
            }
            else if (!item.TryGetProperty(PolymorphicOperationResolver.DiscriminatorPropertyName, out JsonElement op))
            {
                errors.Add(
                    new ValidationError(
                        ValidationError.SchemaViolationCode,
                        index,
                        pointer + "/" + PolymorphicOperationResolver.DiscriminatorPropertyName,
                        "The operation at " + pointer + " lacks the required member 'op'.",
                        null,
                        [PolymorphicOperationResolver.DiscriminatorPropertyName],
                        null,
                        "Name the operation in 'op'."));
            }
            else if (op.ValueKind != JsonValueKind.String)
            {
                errors.Add(Wrong(pointer + "/" + PolymorphicOperationResolver.DiscriminatorPropertyName, index, op.ValueKind, "string"));
            }
            else
            {
                string name = op.GetString()!;
                if (registry.TryGetDescriptor(name, out OperationDescriptor? descriptor))
                {
                    more = Check(descriptor, item, index, errors);
                }
                else
                {
                    UnknownOperationError unknown = registry.GetUnknownOperationError(name);
                    errors.Add(
                        new ValidationError(
                            UnknownOperationError.ErrorCode,
                            index,
                            pointer + "/" + PolymorphicOperationResolver.DiscriminatorPropertyName,
                            unknown.Message,
                            null,
                            unknown.Expected,
                            MessageText.Sanitize(name),
                            "Use one of the known operation names."));
                }
            }

            more |= errors.Count >= MaxErrors;
            index++;
        }

        return new SchemaStageResult(errors, more);
    }

    // Returns whether the result is full.
    private static bool Check(OperationDescriptor descriptor, JsonElement element, int index, List<ValidationError> errors)
    {
        JsonSchemaValidator validator = GetValidator(descriptor);
        JsonSchemaValidationResult result = validator.ValidateOperation(element, index);
        bool more = result.HasMoreViolations;
        foreach (JsonSchemaViolation violation in result.Violations)
        {
            if (errors.Count >= MaxErrors)
            {
                return true;
            }

            errors.Add(
                new ValidationError(
                    violation.Code,
                    index,
                    violation.InstancePointer,
                    violation.Message,
                    null,
                    violation.Expected,
                    violation.Found,
                    violation.Hint));
        }

        return more || errors.Count >= MaxErrors;
    }

    private static JsonSchemaValidator GetValidator(OperationDescriptor descriptor)
    {
        if (s_validators.TryGetValue(descriptor, out JsonSchemaValidator? existing))
        {
            return existing;
        }

        JsonSchemaValidator created;
        try
        {
            created = JsonSchemaValidator.Create(descriptor.GetSchema());
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                "The schema of operation '" + descriptor.Name + "' cannot be used to validate requests: " + exception.Message,
                exception);
        }

        return s_validators.GetValue(descriptor, _ => created);
    }

    private static ValidationError Wrong(string pointer, int index, JsonValueKind kind, string expected)
    {
        string found = kind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "null",
        };
        string wanted = Article(expected);
        return new ValidationError(
            ValidationError.SchemaViolationCode,
            index,
            pointer,
            "The value at " + MessageText.Sanitize(pointer) + " is " + Article(found) + "; " + wanted + " is expected.",
            null,
            [expected],
            found,
            "Send " + wanted + ".");
    }

    private static string Article(string type)
    {
        return type switch
        {
            "null" => "null",
            "object" or "array" => "an " + type,
            _ => "a " + type,
        };
    }
}

/// <summary>The outcome of <see cref="SchemaStage"/>: the errors, in batch order.</summary>
internal sealed class SchemaStageResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="errors">The errors.</param>
    /// <param name="hasMoreErrors">Whether errors were left out.</param>
    public SchemaStageResult(List<ValidationError> errors, bool hasMoreErrors)
    {
        Errors = errors.AsReadOnly();
        HasMoreErrors = hasMoreErrors;
    }

    /// <summary>Gets the errors in batch order and document order; empty when every operation satisfies its schema.</summary>
    public IReadOnlyList<ValidationError> Errors { get; }

    /// <summary>Gets a value indicating whether there were more errors than <see cref="Errors"/> lists.</summary>
    public bool HasMoreErrors { get; }

    /// <summary>Gets a value indicating whether every operation satisfies its schema.</summary>
    public bool IsValid => Errors.Count == 0;
}
