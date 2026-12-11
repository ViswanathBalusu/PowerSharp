// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A reflection check that a type has no way to change after construction (IR-DLS-001, IR-DLS-006): every type that a
/// display list exposes is immutable, and this check keeps it so as types are added.
/// </summary>
/// <remarks>
/// <para>A type fails the check when it has any of the following:</para>
/// <list type="bullet">
/// <item>a field, of any visibility and on the type or a base class, that is not <c>readonly</c> (instance or static), including
/// the backing field of an auto-property with a setter of any visibility;</item>
/// <item>a public or protected property setter, including an <c>init</c> accessor;</item>
/// <item>a public field or property of a mutable collection type: an array, <see cref="Span{T}"/>, <see cref="Memory{T}"/>,
/// or a type that implements <see cref="IList"/>, <see cref="IDictionary"/>, <see cref="ICollection{T}"/> or <see cref="ISet{T}"/>
/// other than the read-only wrappers and the types of <c>System.Collections.Immutable</c>;</item>
/// <item>a public property that returns a writable reference (<c>ref</c> rather than <c>ref readonly</c>);</item>
/// <item>for a value type, a declaration without <c>readonly</c>.</item>
/// </list>
/// <para>
/// Private arrays behind <c>readonly</c> fields are allowed: they are the storage that read-only spans expose. Methods are
/// not inspected, because the check cannot tell a mutator from a query; review them by hand. Enumerations always pass.
/// </para>
/// </remarks>
public static class ImmutabilityAssert
{
    private const BindingFlags DeclaredMembers =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Lists every way in which a type can change after construction.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns>One message per violation, naming the type and member; empty when the type is immutable.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<string> FindViolations(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var violations = new List<string>();
        if (type.IsEnum)
        {
            return violations;
        }

        if (type.IsValueType && !type.IsEnum && !type.IsPrimitive && !type.IsDefined(typeof(IsReadOnlyAttribute), inherit: false))
        {
            violations.Add($"{type.Name} is a struct that is not declared readonly.");
        }

        for (Type? current = type; current is not null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
        {
            foreach (FieldInfo field in current.GetFields(DeclaredMembers))
            {
                if (field.IsLiteral)
                {
                    continue;
                }

                if (!field.IsInitOnly)
                {
                    violations.Add(TryGetAutoPropertyName(field.Name, out string? property)
                        ? $"{current.Name}.{property} has a backing field that is not readonly."
                        : $"{current.Name}.{field.Name} is a field that is not readonly.");
                }

                if (field.IsPublic && IsMutableCollection(field.FieldType))
                {
                    violations.Add($"{current.Name}.{field.Name} is a public field of the mutable collection type {field.FieldType.Name}.");
                }
            }

            foreach (PropertyInfo property in current.GetProperties(DeclaredMembers))
            {
                MethodInfo? getter = property.GetMethod;
                MethodInfo? setter = property.SetMethod;
                bool visible = IsVisible(getter) || IsVisible(setter);
                if (!visible)
                {
                    continue;
                }

                if (IsVisible(setter))
                {
                    string accessor = IsInitOnly(setter!) ? "an init accessor" : "a setter";
                    violations.Add($"{current.Name}.{property.Name} has {accessor}.");
                }

                if (IsMutableCollection(property.PropertyType))
                {
                    violations.Add($"{current.Name}.{property.Name} returns the mutable collection type {property.PropertyType.Name}.");
                }

                if (property.PropertyType.IsByRef && getter is not null && !IsReadOnlyReturn(getter))
                {
                    violations.Add($"{current.Name}.{property.Name} returns a writable reference.");
                }
            }
        }

        return violations;
    }

    /// <summary>Fails the test when a type can change after construction.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    /// <exception cref="AssertFailedException">The type has at least one violation of <see cref="FindViolations(Type)"/>; the message lists all.</exception>
    public static void IsImmutable(Type type)
    {
        IReadOnlyList<string> violations = FindViolations(type);
        if (violations.Count != 0)
        {
            Assert.Fail($"{type.Name} is not immutable:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
        }
    }

    /// <summary>Tells whether a type is a collection whose contents a holder of it can change.</summary>
    /// <param name="type">The type of a field or property.</param>
    /// <returns><see langword="true"/> for arrays, writable spans and memories, and the mutable collection interfaces and their implementations.</returns>
    public static bool IsMutableCollection(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.IsByRef)
        {
            type = type.GetElementType()!;
        }

        if (type.IsArray)
        {
            return true;
        }

        if (type.Namespace == "System.Collections.Immutable")
        {
            return false;
        }

        if (type.IsGenericType)
        {
            Type definition = type.GetGenericTypeDefinition();
            if (definition == typeof(Span<>) || definition == typeof(Memory<>))
            {
                return true;
            }

            if (definition == typeof(ReadOnlyCollection<>) || definition == typeof(ReadOnlyDictionary<,>) || definition == typeof(ReadOnlySet<>))
            {
                return false;
            }
        }

        if (typeof(IList).IsAssignableFrom(type) || typeof(IDictionary).IsAssignableFrom(type))
        {
            return true;
        }

        IEnumerable<Type> interfaces = type.IsInterface ? type.GetInterfaces().Append(type) : type.GetInterfaces();
        return interfaces.Any(static i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ICollection<>) || i.GetGenericTypeDefinition() == typeof(ISet<>)));
    }

    // The compiler names the backing field of an auto-property "<Name>k__BackingField".
    private static bool TryGetAutoPropertyName(string fieldName, [NotNullWhen(true)] out string? property)
    {
        const string Suffix = ">k__BackingField";
        if (fieldName.StartsWith('<') && fieldName.EndsWith(Suffix, StringComparison.Ordinal))
        {
            property = fieldName[1..^Suffix.Length];
            return true;
        }

        property = null;
        return false;
    }

    private static bool IsVisible(MethodInfo? accessor)
    {
        return accessor is not null && (accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly);
    }

    private static bool IsInitOnly(MethodInfo setter)
    {
        return setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
    }

    private static bool IsReadOnlyReturn(MethodInfo getter)
    {
        return getter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(InAttribute))
            || getter.ReturnParameter.IsDefined(typeof(IsReadOnlyAttribute), inherit: false);
    }
}
