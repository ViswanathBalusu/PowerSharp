// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Builds the JSON contract resolver of an <see cref="OperationRegistry"/> (spec 38 FR-AIX-131): the source-generated contracts of the
/// core and of every module, combined, with a modifier that makes <see cref="DeckOperation"/> polymorphic on the <c>op</c> discriminator.
/// </summary>
/// <remarks>
/// <para>
/// Nothing here serializes by reflection. Every contract comes from a <see cref="JsonSerializerContext"/>: the core context of this file
/// for <see cref="DeckOperation"/> and lists of operations, and the module contexts (the resolvers of the descriptors' type information)
/// for the operation records and their parameter types. The first resolver that knows a type wins, the core first and then the modules
/// in registration order. The modifier then changes the resolved contracts:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <see cref="DeckOperation"/> gets <see cref="JsonPolymorphismOptions"/> with the discriminator <c>op</c> and one
/// <see cref="JsonDerivedType"/> per descriptor, in ordinal order of the names; serializing an unregistered type and reading an
/// unregistered <c>op</c> fail.
/// </description></item>
/// <item><description>
/// Each registered operation type gets a check after reading and before writing that the record's <see cref="DeckOperation.Op"/> is the
/// descriptor's name, so that a record that passes another name to its base constructor cannot pass for the operation it is registered as.
/// </description></item>
/// <item><description>
/// A member of type <see cref="GuardValue"/> of an operation is not written when it is <see langword="null"/>, because JSON <c>null</c> is a guard
/// of its own: written, the operation log would replay an operation without a guard as one that expects no value.
/// </description></item>
/// </list>
/// </remarks>
internal static class PolymorphicOperationResolver
{
    /// <summary>The name of the discriminator property.</summary>
    internal const string DiscriminatorPropertyName = "op";

    /// <summary>Creates the resolver.</summary>
    /// <param name="descriptors">The descriptors, in ordinal order of their names; names and types are unique.</param>
    /// <param name="moduleResolvers">The distinct resolvers of the descriptors' type information, in registration order.</param>
    /// <returns>The resolver.</returns>
    internal static IJsonTypeInfoResolver Create(IReadOnlyList<OperationDescriptor> descriptors, IReadOnlyList<IJsonTypeInfoResolver> moduleResolvers)
    {
        var resolvers = new IJsonTypeInfoResolver[moduleResolvers.Count + 1];
        resolvers[0] = OperationJsonContext.Default;
        for (int i = 0; i < moduleResolvers.Count; i++)
        {
            resolvers[i + 1] = moduleResolvers[i];
        }

        var modifier = new Modifier(descriptors);
        return JsonTypeInfoResolver.Combine(resolvers).WithAddedModifier(modifier.Modify);
    }

    /// <summary>The resolver modifier of the class remarks.</summary>
    private sealed class Modifier
    {
        private readonly IReadOnlyList<OperationDescriptor> _descriptors;
        private readonly FrozenDictionary<Type, string> _names;

        public Modifier(IReadOnlyList<OperationDescriptor> descriptors)
        {
            _descriptors = descriptors;
            var names = new Dictionary<Type, string>(descriptors.Count);
            foreach (OperationDescriptor descriptor in descriptors)
            {
                names.Add(descriptor.OperationType, descriptor.Name);
            }

            _names = names.ToFrozenDictionary();
        }

        public void Modify(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Type == typeof(DeckOperation))
            {
                if (_descriptors.Count == 0)
                {
                    // A registry without operations (the core list before any area registers its module): the discriminator needs at least
                    // one derived type, and there is nothing to read or write, so the contract stays the plain abstract record.
                    return;
                }

                var polymorphism = new JsonPolymorphismOptions
                {
                    TypeDiscriminatorPropertyName = DiscriminatorPropertyName,
                    UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
                    IgnoreUnrecognizedTypeDiscriminators = false,
                };
                foreach (OperationDescriptor descriptor in _descriptors)
                {
                    polymorphism.DerivedTypes.Add(new JsonDerivedType(descriptor.OperationType, descriptor.Name));
                }

                typeInfo.PolymorphismOptions = polymorphism;
                return;
            }

            if (!_names.TryGetValue(typeInfo.Type, out string? name))
            {
                return;
            }

            foreach (JsonPropertyInfo property in typeInfo.Properties)
            {
                if (property.PropertyType == typeof(GuardValue))
                {
                    property.ShouldSerialize = static (_, value) => value is not null;
                }
            }

            Action<object>? deserialized = typeInfo.OnDeserialized;
            typeInfo.OnDeserialized = value =>
            {
                deserialized?.Invoke(value);
                CheckOp(value, name);
            };
            Action<object>? serializing = typeInfo.OnSerializing;
            typeInfo.OnSerializing = value =>
            {
                CheckOp(value, name);
                serializing?.Invoke(value);
            };
        }

        private static void CheckOp(object value, string name)
        {
            var operation = (DeckOperation)value;
            if (!string.Equals(operation.Op, name, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(OpMismatchMessage(operation.GetType(), operation.Op, name));
            }
        }
    }

    /// <summary>The message of an operation record whose <see cref="DeckOperation.Op"/> differs from its descriptor's name.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="op">The name the record passes to its base constructor.</param>
    /// <param name="name">The descriptor's name.</param>
    /// <returns>The message.</returns>
    internal static string OpMismatchMessage(Type type, string op, string name)
    {
        return "The operation type " + type.Name + " is registered as '" + name + "' but passes '" + MessageText.Sanitize(op)
            + "' to the DeckOperation constructor; the descriptor name and the record's Op must be the same.";
    }
}

/// <summary>
/// The source-generated core contracts of the operation registry: <see cref="DeckOperation"/>, which the registry makes polymorphic, and the
/// lists of operations that a request envelope holds. Property names are camelCase, like those of every operation (spec 38 section 6.1).
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(DeckOperation))]
[JsonSerializable(typeof(IReadOnlyList<DeckOperation>))]
internal sealed partial class OperationJsonContext : JsonSerializerContext;
