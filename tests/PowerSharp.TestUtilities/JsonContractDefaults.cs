// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Testing;

/// <summary>
/// The JSON source generator sets every <c>init</c> property itself, also one that the JSON does not have, and overwrites its initializer with the
/// default of the type. A record that gives such a property a default would lose it without a sound. This class reads every type of every JSON contract of
/// a library from an empty object and compares it with a new one.
/// </summary>
public static class JsonContractDefaults
{
    /// <summary>Finds the properties that lose their default.</summary>
    /// <param name="library">The library with the contracts.</param>
    /// <param name="compared">Receives the number of types that were compared.</param>
    /// <param name="writeOnly">The names of the contexts that nothing is read with.</param>
    /// <returns>The context, the type and the property of each loss.</returns>
    public static IReadOnlyList<string> FindLost(Assembly library, out int compared, params string[] writeOnly)
    {
        ArgumentNullException.ThrowIfNull(library);
        compared = 0;
        var lost = new List<string>();
        foreach (Type contextType in library.GetTypes().Where(type => type.IsSubclassOf(typeof(JsonSerializerContext)) && !writeOnly.Contains(type.Name, StringComparer.Ordinal)))
        {
            var context = (JsonSerializerContext)contextType.GetProperty("Default", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            var options = new JsonSerializerOptions(context.Options)
            {
                TypeInfoResolver = ((IJsonTypeInfoResolver)context).WithAddedModifier(static info =>
                {
                    foreach (JsonPropertyInfo property in info.Properties)
                    {
                        property.IsRequired = false;
                    }
                }),
            };
            foreach (Type type in TypesOf(contextType, library))
            {
                if (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null || context.GetTypeInfo(type)?.Kind != JsonTypeInfoKind.Object)
                {
                    continue;
                }

                object read;
                try
                {
                    read = JsonSerializer.Deserialize("{}", type, options)!;
                }
                catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException)
                {
                    // A contract that is only written.
                    continue;
                }

                object made = Activator.CreateInstance(type)!;
                compared++;
                lost.AddRange(type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property => property.GetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0 && !Same(property.GetValue(made), property.GetValue(read)))
                    .Select(property => contextType.Name + ": " + type.Name + "." + property.Name));
            }
        }

        return lost;
    }

    private static HashSet<Type> TypesOf(Type context, Assembly library)
    {
        var found = new HashSet<Type>();
        var open = new Stack<Type>(context.GetCustomAttributesData().Where(static data => data.AttributeType == typeof(JsonSerializableAttribute)).Select(static data => (Type)data.ConstructorArguments[0].Value!));
        while (open.TryPop(out Type? type))
        {
            foreach (Type part in type.IsGenericType ? type.GetGenericArguments() : type.IsArray ? [type.GetElementType()!] : [])
            {
                open.Push(part);
            }

            if (type.Assembly != library || !type.IsClass || !found.Add(type))
            {
                continue;
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                open.Push(property.PropertyType);
            }
        }

        return found;
    }

    private static bool Same(object? made, object? read)
    {
        return Equals(made, read)
            || (made is not string && made is IEnumerable first && read is IEnumerable second && first.Cast<object?>().SequenceEqual(second.Cast<object?>()));
    }
}
