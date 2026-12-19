// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Combines <see cref="IOperationModule"/>s into an immutable <see cref="OperationRegistry"/> (spec 38 section 6.1, FR-AIX-130,
/// FR-AIX-211). Hosts add the modules they use explicitly; nothing is discovered by reflection.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Build"/> reads every module's <see cref="IOperationModule.Operations"/> once and fails with one
/// <see cref="InvalidOperationException"/> that lists every problem it finds, one per line in a fixed order:
/// </para>
/// <list type="bullet">
/// <item><description>a module added twice, a module without a name or two modules with the same name;</description></item>
/// <item><description>
/// no operation at all, unless <see cref="AddCore"/> was called: the <c>op</c> discriminator needs at least one registered type, and the
/// core list may hold no operation until the first area registers its module;
/// </description></item>
/// <item><description>a module whose operation list is <see langword="null"/> or holds <see langword="null"/>;</description></item>
/// <item><description>two descriptors with the same operation name, in the same module or in two (FR-AIX-130, FR-AIX-211);</description></item>
/// <item><description>two descriptors with the same operation type, which can have only one <c>op</c>;</description></item>
/// <item><description>a descriptor whose type information has no resolver that the registry can combine;</description></item>
/// <item><description>
/// an operation type whose JSON property names under the registry's camelCase options differ from those of its module's context;
/// </description></item>
/// <item><description>
/// an operation type that reads from an empty JSON object and whose <see cref="DeckOperation.Op"/> differs from the descriptor name (an
/// operation with required members is checked each time one is read or written).
/// </description></item>
/// </list>
/// <para>A builder is not thread-safe. It can build several registries; each sees the modules added so far.</para>
/// </remarks>
public sealed class OperationRegistryBuilder
{
    private static readonly byte[] s_emptyObject = "{}"u8.ToArray();

    private readonly List<IOperationModule> _modules = [];
    private bool _coreAdded;

    /// <summary>Adds a module.</summary>
    /// <param name="module">The module.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="module"/> is <see langword="null"/>.</exception>
    public OperationRegistryBuilder Add(IOperationModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        _modules.Add(module);
        return this;
    }

    /// <summary>
    /// Adds the modules of the core package, the list in <see cref="CoreOperationModules"/>: the built-in operations of every area. Adding
    /// them twice to one builder fails at <see cref="Build"/> like any module added twice.
    /// </summary>
    /// <returns>This builder.</returns>
    public OperationRegistryBuilder AddCore()
    {
        _modules.AddRange(CoreOperationModules.All);
        _coreAdded = true;
        return this;
    }

    /// <summary>Builds the registry of the modules added so far.</summary>
    /// <returns>The registry.</returns>
    /// <exception cref="InvalidOperationException">The modules do not combine; the message lists every problem (see the class remarks).</exception>
    public OperationRegistry Build()
    {
        var problems = new List<string>();
        IOperationModule[] modules = [.. _modules];
        var entries = new List<Entry>();
        CollectEntries(modules, entries, problems);
        entries.Sort(Entry.Compare);
        CheckUniqueness(entries, problems);
        if (entries.Count == 0 && problems.Count == 0 && !_coreAdded)
        {
            problems.Add("No module contributes an operation; a registry needs at least one.");
        }

        List<IJsonTypeInfoResolver> resolvers = CollectResolvers(entries, problems);
        if (problems.Count > 0)
        {
            throw Fail(problems);
        }

        var descriptors = new OperationDescriptor[entries.Count];
        for (int i = 0; i < descriptors.Length; i++)
        {
            descriptors[i] = entries[i].Descriptor;
        }

        JsonSerializerOptions options = CreateOptions(PolymorphicOperationResolver.Create(descriptors, resolvers));
        foreach (Entry entry in entries)
        {
            CheckContract(entry, options, problems);
        }

        if (problems.Count > 0)
        {
            throw Fail(problems);
        }

        return new OperationRegistry(modules, descriptors, options);
    }

    private static void CollectEntries(IOperationModule[] modules, List<Entry> entries, List<string> problems)
    {
        var seenModules = new HashSet<IOperationModule>(ReferenceEqualityComparer.Instance);
        var moduleNames = new HashSet<string>(StringComparer.Ordinal);
        for (int m = 0; m < modules.Length; m++)
        {
            IOperationModule module = modules[m];
            string label = Label(module, m);
            if (!seenModules.Add(module))
            {
                problems.Add("The module " + label + " is added twice.");
                continue;
            }

            string? name = module.Name;
            if (string.IsNullOrEmpty(name))
            {
                problems.Add("The module " + label + " has no name.");
            }
            else if (!moduleNames.Add(name))
            {
                problems.Add("Two modules are named '" + MessageText.Sanitize(name) + "'.");
            }

            IReadOnlyList<OperationDescriptor>? operations = module.Operations;
            if (operations is null)
            {
                problems.Add("The module " + label + " has no operation list.");
                continue;
            }

            for (int i = 0; i < operations.Count; i++)
            {
                OperationDescriptor? descriptor = operations[i];
                if (descriptor is null)
                {
                    problems.Add("Operation " + i.ToString(CultureInfo.InvariantCulture) + " of the module " + label + " is null.");
                    continue;
                }

                entries.Add(new Entry(descriptor, label, m, i));
            }
        }
    }

    // Entries are in ordinal order of the names and then in registration order, so duplicates are next to each other.
    private static void CheckUniqueness(List<Entry> entries, List<string> problems)
    {
        for (int i = 1; i < entries.Count; i++)
        {
            Entry previous = entries[i - 1];
            Entry current = entries[i];
            if (string.Equals(previous.Descriptor.Name, current.Descriptor.Name, StringComparison.Ordinal))
            {
                problems.Add(
                    "The operation name '" + current.Descriptor.Name + "' is registered twice: by the module " + previous.Module + " for "
                        + previous.Descriptor.OperationType.Name + " and by the module " + current.Module + " for " + current.Descriptor.OperationType.Name
                        + ". Operation names are unique across all modules.");
            }
        }

        var byType = new Dictionary<Type, Entry>();
        foreach (Entry entry in entries)
        {
            if (!byType.TryAdd(entry.Descriptor.OperationType, entry))
            {
                Entry first = byType[entry.Descriptor.OperationType];
                if (!string.Equals(first.Descriptor.Name, entry.Descriptor.Name, StringComparison.Ordinal))
                {
                    problems.Add(
                        "The operation type " + entry.Descriptor.OperationType.Name + " is registered as '" + first.Descriptor.Name + "' by the module "
                            + first.Module + " and as '" + entry.Descriptor.Name + "' by the module " + entry.Module + "; a type has one op name.");
                }
            }
        }
    }

    // The distinct resolvers of the descriptors' type information, in registration order (entries are sorted by name, so the order is
    // restored from the module position).
    private static List<IJsonTypeInfoResolver> CollectResolvers(List<Entry> entries, List<string> problems)
    {
        var ordered = new List<(Entry Entry, IJsonTypeInfoResolver Resolver)>();
        var seen = new HashSet<IJsonTypeInfoResolver>(ReferenceEqualityComparer.Instance);
        foreach (Entry entry in entries)
        {
            JsonTypeInfo info = entry.Descriptor.JsonTypeInfo;
            IJsonTypeInfoResolver? resolver = info.OriginatingResolver ?? info.Options.TypeInfoResolver;
            if (resolver is null)
            {
                problems.Add(
                    "The type information of operation '" + entry.Descriptor.Name + "' (module " + entry.Module
                        + ") has no resolver; take it from a source-generated JsonSerializerContext.");
            }
            else if (seen.Add(resolver))
            {
                ordered.Add((entry, resolver));
            }
        }

        ordered.Sort(static (a, b) => a.Entry.Order != b.Entry.Order ? a.Entry.Order.CompareTo(b.Entry.Order) : a.Entry.Index.CompareTo(b.Entry.Index));
        var result = new List<IJsonTypeInfoResolver>(ordered.Count);
        foreach ((Entry _, IJsonTypeInfoResolver resolver) in ordered)
        {
            result.Add(resolver);
        }

        return result;
    }

    private static JsonSerializerOptions CreateOptions(IJsonTypeInfoResolver resolver)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowOutOfOrderMetadataProperties = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = true,
            TypeInfoResolver = resolver,
        };
        options.MakeReadOnly();
        return options;
    }

    private static void CheckContract(Entry entry, JsonSerializerOptions options, List<string> problems)
    {
        OperationDescriptor descriptor = entry.Descriptor;
        JsonTypeInfo bound = options.GetTypeInfo(descriptor.OperationType);
        string own = PropertyNames(descriptor.JsonTypeInfo);
        string registry = PropertyNames(bound);
        if (!string.Equals(own, registry, StringComparison.Ordinal))
        {
            problems.Add(
                "The JSON properties of operation '" + descriptor.Name + "' (" + descriptor.OperationType.Name + ", module " + entry.Module + ") are ["
                    + own + "] in the module's context but [" + registry + "] under the registry's camelCase options; generate the context with "
                    + "PropertyNamingPolicy = CamelCase or name every property with JsonPropertyName.");
        }

        // Reading an empty object runs the check of the contract that the record's Op is the descriptor's name. An operation with required
        // members does not read from an empty object; the contract checks it each time one is read or written.
        try
        {
            _ = JsonSerializer.Deserialize(s_emptyObject, bound);
        }
        catch (JsonException)
        {
        }
        catch (NotSupportedException)
        {
        }
        catch (InvalidOperationException exception)
        {
            problems.Add(exception.Message + " (module " + entry.Module + ")");
        }
    }

    private static string PropertyNames(JsonTypeInfo typeInfo)
    {
        var builder = new StringBuilder();
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            if (property.Get is null && property.Set is null)
            {
                // An ignored property, such as the Op of every operation.
                continue;
            }

            if (builder.Length > 0)
            {
                _ = builder.Append(", ");
            }

            _ = builder.Append(property.Name);
        }

        return builder.ToString();
    }

    private static string Label(IOperationModule module, int index)
    {
        string? name = module.Name;
        string position = "#" + index.ToString(CultureInfo.InvariantCulture);
        return string.IsNullOrEmpty(name) ? position : "'" + MessageText.Sanitize(name) + "' (" + position + ")";
    }

    private static InvalidOperationException Fail(List<string> problems)
    {
        return new InvalidOperationException(
            "The operation modules do not combine into a registry:\n" + string.Join('\n', problems));
    }

    // A descriptor with the label of its module, the module's position and its own position in the module.
    private readonly record struct Entry(OperationDescriptor Descriptor, string Module, int Order, int Index)
    {
        // Ordinal by name, then registration order, so that the order is total and duplicates are next to each other.
        public static int Compare(Entry a, Entry b)
        {
            int byName = string.CompareOrdinal(a.Descriptor.Name, b.Descriptor.Name);
            if (byName != 0)
            {
                return byName;
            }

            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : a.Index.CompareTo(b.Index);
        }
    }
}
