// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The immutable set of operations an engine knows (spec 38 section 6.1, FR-AIX-130 to FR-AIX-132): the descriptors of the registered
/// <see cref="IOperationModule"/>s by name and by type, and the JSON configuration that reads and writes any of them as a
/// <see cref="DeckOperation"/> with the <c>op</c> discriminator.
/// </summary>
/// <remarks>
/// <para>
/// Create a registry with <see cref="OperationRegistryBuilder"/>, which rejects two descriptors with the same name (FR-AIX-130, FR-AIX-211).
/// A registry is immutable and safe to use from several threads.
/// </para>
/// <para>
/// <see cref="SerializerOptions"/> are read-only options whose resolver combines the source-generated contracts of the core and the modules,
/// with a resolver modifier that declares every registered operation type as a derived type of <see cref="DeckOperation"/> under its name
/// (FR-AIX-131); nothing is serialized by reflection, so the registry is safe under NativeAOT and trimming (NFR-AIX-003). Because those
/// options, not a module context's own options, name the properties, the options use the camelCase naming policy of every operation
/// contract, and the builder checks that each operation type has the same property names under them as in its module's context. Other
/// options of a module context (converters, ignore conditions) do not carry over: put them on the types and properties as attributes. The
/// options also accept <c>op</c> anywhere in the object (not only first) and reject members that the contract does not have, <see langword="null"/>
/// for a non-nullable member and a missing required constructor parameter. To read a request envelope, combine <c>SerializerOptions.TypeInfoResolver</c>
/// first with the envelope's context, so that <see cref="DeckOperation"/> keeps the polymorphic contract.
/// </para>
/// <para>
/// An <c>op</c> that is not registered fails to read. The request parser looks the name up first with <see cref="TryGetDescriptor"/> and
/// reports <see cref="UnknownOperationError"/> (<c>PSA3807</c>) from <see cref="GetUnknownOperationError"/>, which lists up to three closest
/// known names (FR-AIX-132).
/// </para>
/// </remarks>
public sealed class OperationRegistry
{
    private static readonly Lazy<OperationRegistry> s_core = new(static () => new OperationRegistryBuilder().AddCore().Build());

    private readonly FrozenDictionary<string, OperationDescriptor> _byName;
    private readonly FrozenDictionary<Type, OperationDescriptor> _byType;
    private readonly string[] _sortedNames;

    /// <summary>Creates a registry from checked parts.</summary>
    /// <param name="modules">The modules, in registration order.</param>
    /// <param name="descriptors">The descriptors, in ordinal order of their names, unique by name and type.</param>
    /// <param name="options">The read-only serializer options.</param>
    internal OperationRegistry(IOperationModule[] modules, OperationDescriptor[] descriptors, JsonSerializerOptions options)
    {
        Modules = modules.AsReadOnly();
        Operations = descriptors.AsReadOnly();
        var byName = new Dictionary<string, OperationDescriptor>(descriptors.Length, StringComparer.Ordinal);
        var byType = new Dictionary<Type, OperationDescriptor>(descriptors.Length);
        _sortedNames = new string[descriptors.Length];
        for (int i = 0; i < descriptors.Length; i++)
        {
            OperationDescriptor descriptor = descriptors[i];
            byName.Add(descriptor.Name, descriptor);
            byType.Add(descriptor.OperationType, descriptor);
            _sortedNames[i] = descriptor.Name;
        }

        _byName = byName.ToFrozenDictionary(StringComparer.Ordinal);
        _byType = byType.ToFrozenDictionary();
        SerializerOptions = options;
        OperationTypeInfo = (JsonTypeInfo<DeckOperation>)options.GetTypeInfo(typeof(DeckOperation));
        OperationListTypeInfo = (JsonTypeInfo<IReadOnlyList<DeckOperation>>)options.GetTypeInfo(typeof(IReadOnlyList<DeckOperation>));
    }

    /// <summary>
    /// Gets the registry of the built-in operations: the modules of <see cref="CoreOperationModules"/>, which <c>Presentation.Apply</c> and the
    /// schema export use. Hosts that add modules of other packages combine them with <see cref="OperationRegistryBuilder.AddCore"/>.
    /// </summary>
    public static OperationRegistry Core => s_core.Value;

    /// <summary>Gets the registered modules, in registration order.</summary>
    public IReadOnlyList<IOperationModule> Modules { get; }

    /// <summary>Gets the descriptors of all registered operations, in ordinal order of their names.</summary>
    public IReadOnlyList<OperationDescriptor> Operations { get; }

    /// <summary>Gets the number of registered operations.</summary>
    public int Count => Operations.Count;

    /// <summary>
    /// Gets the read-only serializer options that read and write registered operations as <see cref="DeckOperation"/> with the <c>op</c>
    /// discriminator (FR-AIX-131); see the class remarks for what they set.
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get; }

    /// <summary>Gets the polymorphic contract of <see cref="DeckOperation"/> under <see cref="SerializerOptions"/>.</summary>
    public JsonTypeInfo<DeckOperation> OperationTypeInfo { get; }

    /// <summary>Gets the contract of a list of operations, the <c>ops</c> of a request, under <see cref="SerializerOptions"/>.</summary>
    public JsonTypeInfo<IReadOnlyList<DeckOperation>> OperationListTypeInfo { get; }

    /// <summary>Looks up an operation by name, the value of <c>op</c>; names are case-sensitive.</summary>
    /// <param name="name">The operation name.</param>
    /// <param name="descriptor">The descriptor, or <see langword="null"/> when the name is not registered.</param>
    /// <returns><see langword="true"/> when the name is registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetDescriptor(string name, [NotNullWhen(true)] out OperationDescriptor? descriptor)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out descriptor);
    }

    /// <summary>Returns the descriptor of an operation, which the engine dispatches validation and application to.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The descriptor registered for the operation's type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The type of <paramref name="operation"/> is not registered.</exception>
    public OperationDescriptor GetDescriptor(DeckOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (_byType.TryGetValue(operation.GetType(), out OperationDescriptor? descriptor))
        {
            return descriptor;
        }

        throw new ArgumentException(
            "The operation type " + operation.GetType().Name + " ('" + operation.Op + "') is not registered; add the module that contributes it to the registry.",
            nameof(operation));
    }

    /// <summary>
    /// Returns up to three registered names closest to a name, closest first (FR-AIX-132): by an edit distance in which an insertion, a
    /// deletion or a substitution of a UTF-16 code unit costs 2 and a substitution that only changes the case costs 1, over the first
    /// 64 code units; names that are equally close come in ordinal order.
    /// </summary>
    /// <param name="name">The name, typically one that is not registered.</param>
    /// <returns>One to three names, or none when no operation is registered. A registered name is its own closest name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<string> GetClosestNames(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var suggestions = new NameSuggestions();
        foreach (string candidate in _sortedNames)
        {
            suggestions.Offer(candidate, name);
        }

        return suggestions.ToArray();
    }

    /// <summary>Creates the <c>PSA3807</c> error of an <c>op</c> that is not registered, with the closest known names (FR-AIX-132).</summary>
    /// <param name="name">The <c>op</c> as the request has it.</param>
    /// <returns>The error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is registered.</exception>
    public UnknownOperationError GetUnknownOperationError(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_byName.ContainsKey(name))
        {
            throw new ArgumentException("The operation '" + name + "' is registered.", nameof(name));
        }

        return new UnknownOperationError(name, GetClosestNames(name));
    }
}

/// <summary>
/// The error of an <c>op</c> that names no registered operation, code <c>PSA3807</c> (spec 38 section 6.3, FR-AIX-132): the name as the
/// request has it and up to three closest known names, which the operation error reports in <c>expected</c>.
/// </summary>
/// <remarks>The message quotes the name sanitized and truncated (FR-DIA-007), because it comes from the request.</remarks>
public sealed class UnknownOperationError
{
    /// <summary>The operation error code, <c>PSA3807</c>.</summary>
    public const string ErrorCode = "PSA3807";

    /// <summary>Creates an error.</summary>
    /// <param name="name">The unknown name.</param>
    /// <param name="expected">The closest known names, closest first.</param>
    internal UnknownOperationError(string name, IReadOnlyList<string> expected)
    {
        Name = name;
        Expected = expected;
        Message = CreateMessage(name, expected);
    }

    /// <summary>Gets the error code, <see cref="ErrorCode"/>.</summary>
    public string Code { get; } = ErrorCode;

    /// <summary>Gets the <c>op</c> as the request has it.</summary>
    public string Name { get; }

    /// <summary>Gets up to three known operation names closest to <see cref="Name"/>, closest first.</summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>
    /// Gets the message, for example <c>The operation 'setTxet' is unknown. The closest known operations are 'setText', 'setTitle' and
    /// 'setTable'.</c>
    /// </summary>
    public string Message { get; }

    /// <summary>Returns <see cref="Message"/>.</summary>
    /// <returns>The message.</returns>
    public override string ToString()
    {
        return Message;
    }

    private static string CreateMessage(string name, IReadOnlyList<string> expected)
    {
        var builder = new StringBuilder("The operation '");
        _ = builder.Append(MessageText.Sanitize(name)).Append("' is unknown.");
        if (expected.Count == 0)
        {
            return builder.Append(" No operation is registered.").ToString();
        }

        _ = builder.Append(expected.Count == 1 ? " The closest known operation is " : " The closest known operations are ");
        for (int i = 0; i < expected.Count; i++)
        {
            if (i > 0)
            {
                _ = builder.Append(i == expected.Count - 1 ? " and " : ", ");
            }

            _ = builder.Append('\'').Append(expected[i]).Append('\'');
        }

        return builder.Append('.').ToString();
    }
}
