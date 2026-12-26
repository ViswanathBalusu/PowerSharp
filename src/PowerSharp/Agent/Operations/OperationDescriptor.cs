// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Checks an operation against the presentation before anything changes: targets exist and have the right kind, values are in range
/// (spec 38 section 6.2, FR-AIX-030). It must not change the presentation.
/// </summary>
/// <typeparam name="TOperation">The operation type.</typeparam>
/// <param name="operation">The operation, already parsed and schema-checked.</param>
/// <param name="context">The presentation in the state left by the preceding operations of the batch, and the operation's position.</param>
public delegate void OperationValidator<in TOperation>(TOperation operation, ValidationContext context)
    where TOperation : DeckOperation;

/// <summary>
/// Applies a validated operation to the presentation and reports the refs it created, changed and deleted (spec 38 section 6.2,
/// FR-AIX-030, FR-AIX-035). The engine runs it inside a transaction, so an exception rolls the change back (FR-AIX-139).
/// </summary>
/// <typeparam name="TOperation">The operation type.</typeparam>
/// <param name="operation">The operation, already validated.</param>
/// <param name="context">The presentation to change and the lists of reported refs.</param>
public delegate void OperationApplier<in TOperation>(TOperation operation, ApplyContext context)
    where TOperation : DeckOperation;

/// <summary>
/// Everything the operations engine needs to know about one operation (spec 38 section 6.1, FR-AIX-030, FR-AIX-130): its name (the
/// <c>op</c> discriminator), group, <see cref="OperationFlags"/>, CLR type with source-generated JSON type information, JSON schema,
/// validator and applier.
/// </summary>
/// <remarks>
/// <para>
/// Create descriptors with <see cref="OperationDescriptor{TOperation}"/>, which keeps the validator and applier typed; this base class lets
/// the registry and the engine hold descriptors of different operation types in one list and dispatch without reflection, so that the
/// engine is safe under NativeAOT and trimming (NFR-AIX-003). An <see cref="IOperationModule"/> contributes its descriptors explicitly.
/// </para>
/// <para>
/// A descriptor is immutable and safe to use from several threads. Its schema is read through the accessor on the first call of
/// <see cref="GetSchema"/> and kept.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class OperationDescriptor
{
    /// <summary>The largest number of characters in an operation or group name.</summary>
    public const int MaxNameLength = 64;

    private readonly Func<JsonElement> _schemaAccessor;

    // Set once by GetSchema; a box so that publication is a single reference write.
    private StrongBox<JsonElement>? _schema;

    /// <summary>Checks and stores the members common to every descriptor.</summary>
    /// <param name="name">The operation name.</param>
    /// <param name="group">The group name.</param>
    /// <param name="flags">The flags.</param>
    /// <param name="jsonTypeInfo">The JSON type information of the operation type.</param>
    /// <param name="schema">The schema accessor.</param>
    private protected OperationDescriptor(string name, string group, OperationFlags flags, JsonTypeInfo jsonTypeInfo, Func<JsonElement> schema)
    {
        CheckName(name, nameof(name), static first => first is >= 'a' and <= 'z', "a lowercase ASCII letter, as in setText");
        CheckName(group, nameof(group), char.IsAsciiLetter, "an ASCII letter, as in Text or SmartArt");
        CheckFlags(flags);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        ArgumentNullException.ThrowIfNull(schema);
        if (jsonTypeInfo.Kind != JsonTypeInfoKind.Object)
        {
            throw new ArgumentException(
                "The JSON type information of operation '" + name + "' describes a JSON " + jsonTypeInfo.Kind.ToString()
                    + "; an operation is a JSON object, so its type must be a record with properties.",
                nameof(jsonTypeInfo));
        }

        if (jsonTypeInfo.Type.IsAbstract)
        {
            throw new ArgumentException(
                "The operation type " + jsonTypeInfo.Type.Name + " of operation '" + name + "' is abstract; register a sealed record that derives from DeckOperation.",
                nameof(jsonTypeInfo));
        }

        Name = name;
        Group = group;
        Flags = flags;
        JsonTypeInfo = jsonTypeInfo;
        _schemaAccessor = schema;
    }

    /// <summary>
    /// Gets the operation name, the value of the <c>op</c> discriminator, for example <c>setText</c>: an ASCII letter-and-digit name
    /// that starts with a lowercase letter, at most <see cref="MaxNameLength"/> characters, unique across all modules (spec 38 section 6.6).
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the group the operation is listed under in the catalog and in tool lists, an ASCII letter-and-digit name that starts with a
    /// letter, for example <c>Deck</c>, <c>Slides</c>, <c>Text</c>, <c>Shapes</c>, <c>Pictures</c>, <c>Tables</c>, <c>Charts</c>,
    /// <c>SmartArt</c> or <c>Media</c> (the groups of spec 38 section 6.1); area chapters may add their own.
    /// </summary>
    public string Group { get; }

    /// <summary>Gets what the operation does to a presentation: read-only, destructive, idempotent.</summary>
    public OperationFlags Flags { get; }

    /// <summary>Gets the CLR type of the operation, a record derived from <see cref="DeckOperation"/>.</summary>
    public Type OperationType => JsonTypeInfo.Type;

    /// <summary>
    /// Gets the JSON type information of <see cref="OperationType"/>, normally from a source-generated
    /// <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>; its <see cref="JsonTypeInfo.Options"/> carry the resolver of
    /// the module's other types (FR-AIX-130, FR-AIX-131).
    /// </summary>
    public JsonTypeInfo JsonTypeInfo { get; }

    /// <summary>Gets a value indicating whether the operation never changes the presentation (<see cref="OperationFlags.ReadOnly"/>).</summary>
    public bool IsReadOnly => (Flags & OperationFlags.ReadOnly) != 0;

    /// <summary>Gets a value indicating whether the operation deletes or replaces content (<see cref="OperationFlags.Destructive"/>).</summary>
    public bool IsDestructive => (Flags & OperationFlags.Destructive) != 0;

    /// <summary>Gets a value indicating whether applying the operation twice equals applying it once (<see cref="OperationFlags.Idempotent"/>).</summary>
    public bool IsIdempotent => (Flags & OperationFlags.Idempotent) != 0;

    /// <summary>Gets the operation error that a host reports when a person does not approve the operation, or <see langword="null"/> for the general one (<c>PSA3901</c>).</summary>
    internal string? ApprovalDenied { get; init; }

    /// <summary>
    /// Returns the JSON schema (JSON Schema 2020-12) of the operation, as published with the package (spec 38 section 11). The accessor
    /// runs on the first call (concurrent first calls may each run it) and every call returns the element that was kept first.
    /// </summary>
    /// <returns>The schema, a JSON object that does not depend on any disposable document.</returns>
    /// <exception cref="InvalidOperationException">The accessor returned something other than a JSON object.</exception>
    public JsonElement GetSchema()
    {
        StrongBox<JsonElement>? box = Volatile.Read(ref _schema);
        if (box is null)
        {
            JsonElement schema = _schemaAccessor();
            if (schema.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException(
                    "The schema accessor of operation '" + Name + "' returned a JSON " + schema.ValueKind.ToString() + "; an operation schema is a JSON object.");
            }

            var created = new StrongBox<JsonElement>(schema.Clone());
            box = Interlocked.CompareExchange(ref _schema, created, null) ?? created;
        }

        return box.Value;
    }

    /// <summary>Runs the validator of this operation.</summary>
    /// <param name="operation">The operation, whose type is <see cref="OperationType"/> or derives from it.</param>
    /// <param name="context">The validation context.</param>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="operation"/> is not of <see cref="OperationType"/>.</exception>
    public abstract void Validate(DeckOperation operation, ValidationContext context);

    /// <summary>Runs the applier of this operation.</summary>
    /// <param name="operation">The operation, whose type is <see cref="OperationType"/> or derives from it.</param>
    /// <param name="context">The apply context.</param>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="operation"/> is not of <see cref="OperationType"/>.</exception>
    public abstract void Apply(DeckOperation operation, ApplyContext context);

    /// <summary>Returns the operation name.</summary>
    /// <returns>The value of <see cref="Name"/>.</returns>
    public override string ToString()
    {
        return Name;
    }

    /// <summary>Tells whether a text is a valid operation name: see <see cref="Name"/>.</summary>
    /// <param name="name">The text.</param>
    /// <returns><see langword="true"/> when the text could be the <c>op</c> of an operation.</returns>
    internal static bool IsValidName(ReadOnlySpan<char> name)
    {
        return name.Length is > 0 and <= MaxNameLength && name[0] is >= 'a' and <= 'z' && IsAsciiLettersAndDigits(name);
    }

    private static bool IsAsciiLettersAndDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static void CheckName(string value, string parameterName, Func<char, bool> isValidFirst, string firstDescription)
    {
        ArgumentNullException.ThrowIfNull(value, parameterName);
        if (value.Length is 0 or > MaxNameLength || !isValidFirst(value[0]) || !IsAsciiLettersAndDigits(value))
        {
            throw new ArgumentException(
                "The " + parameterName + " '" + MessageText.Sanitize(value) + "' is not valid: use 1 to 64 ASCII letters and digits starting with "
                    + firstDescription + ".",
                parameterName);
        }
    }

    private static void CheckFlags(OperationFlags flags)
    {
        const OperationFlags All = OperationFlags.ReadOnly | OperationFlags.Destructive | OperationFlags.Idempotent;
        if ((flags & ~All) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(flags), flags, "The value has bits that are not operation flags.");
        }

        if ((flags & (OperationFlags.ReadOnly | OperationFlags.Destructive)) == (OperationFlags.ReadOnly | OperationFlags.Destructive))
        {
            throw new ArgumentException("An operation cannot be both read-only and destructive.", nameof(flags));
        }
    }
}

/// <summary>The descriptor of one operation type, with its typed validator and applier (spec 38 FR-AIX-030, FR-AIX-130).</summary>
/// <typeparam name="TOperation">The operation type, a sealed record derived from <see cref="DeckOperation"/>.</typeparam>
/// <remarks>
/// <code>
/// new OperationDescriptor&lt;SetTextOperation&gt;(
///     "setText", "Text", OperationFlags.Idempotent,
///     TextOperationsJsonContext.Default.SetTextOperation, TextSchemas.SetText,
///     TextOperations.ValidateSetText, TextOperations.ApplySetText);
/// </code>
/// </remarks>
public sealed class OperationDescriptor<TOperation> : OperationDescriptor
    where TOperation : DeckOperation
{
    /// <summary>Creates a descriptor.</summary>
    /// <param name="name">
    /// The operation name, the <c>op</c> discriminator that <see cref="DeckOperation.Op"/> of <typeparamref name="TOperation"/> returns:
    /// 1 to 64 ASCII letters and digits starting with a lowercase letter, for example <c>setText</c>.
    /// </param>
    /// <param name="group">The catalog group: 1 to 64 ASCII letters and digits starting with a letter, for example <c>Text</c>.</param>
    /// <param name="flags">What the operation does to a presentation; <see cref="OperationFlags.ReadOnly"/> and <see cref="OperationFlags.Destructive"/> exclude each other.</param>
    /// <param name="jsonTypeInfo">The source-generated JSON type information of <typeparamref name="TOperation"/>.</param>
    /// <param name="schema">
    /// Returns the operation's JSON schema, a JSON object, normally read from an embedded resource. It is called once, on the first
    /// <see cref="OperationDescriptor.GetSchema"/>.
    /// </param>
    /// <param name="validator">The semantic validator.</param>
    /// <param name="applier">The applier.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> or <paramref name="group"/> is not a valid name; <paramref name="flags"/> is both read-only and destructive;
    /// <paramref name="jsonTypeInfo"/> does not describe a JSON object, or <typeparamref name="TOperation"/> is abstract.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="flags"/> has undefined bits.</exception>
    public OperationDescriptor(
        string name,
        string group,
        OperationFlags flags,
        JsonTypeInfo<TOperation> jsonTypeInfo,
        Func<JsonElement> schema,
        OperationValidator<TOperation> validator,
        OperationApplier<TOperation> applier)
        : base(name, group, flags, jsonTypeInfo, schema)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(applier);
        TypedJsonTypeInfo = jsonTypeInfo;
        Validator = validator;
        Applier = applier;
    }

    /// <summary>Gets the JSON type information of <typeparamref name="TOperation"/>, the same object as <see cref="OperationDescriptor.JsonTypeInfo"/>.</summary>
    public JsonTypeInfo<TOperation> TypedJsonTypeInfo { get; }

    /// <summary>Gets the semantic validator.</summary>
    public OperationValidator<TOperation> Validator { get; }

    /// <summary>Gets the applier.</summary>
    public OperationApplier<TOperation> Applier { get; }

    /// <inheritdoc/>
    public override void Validate(DeckOperation operation, ValidationContext context)
    {
        TOperation typed = Cast(operation);
        ArgumentNullException.ThrowIfNull(context);
        Validator(typed, context);
    }

    /// <inheritdoc/>
    public override void Apply(DeckOperation operation, ApplyContext context)
    {
        TOperation typed = Cast(operation);
        ArgumentNullException.ThrowIfNull(context);
        Applier(typed, context);
    }

    private TOperation Cast(DeckOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation is TOperation typed)
        {
            return typed;
        }

        throw new ArgumentException(
            "The descriptor of operation '" + Name + "' handles " + typeof(TOperation).Name + ", not " + operation.GetType().Name + ".",
            nameof(operation));
    }
}
