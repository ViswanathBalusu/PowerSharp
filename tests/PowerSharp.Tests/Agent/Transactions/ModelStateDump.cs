// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace PowerSharp.Tests.Agent.Transactions;

/// <summary>
/// Writes the complete state of a presentation as text, independently of the code under test: every instance field of every object
/// reachable from the presentation, read by reflection, with object identity. Two dumps made with one instance share the identity
/// numbers, so equal dumps mean equal values and the same objects in the same places.
/// </summary>
/// <remarks>
/// The PPTX writer is a stub in this build (E21 is open), so the transaction tests compare this dump instead of saved bytes; it is
/// stricter, as it also covers state that a writer does not emit. Left out: the version stamp (the version keeps growing by design,
/// FR-ARC-031), the history (it describes changes, not the deck), the mutation guard, the blob store (blobs are immutable and never
/// removed; nodes refer to them by ID, which the dump covers), delegates and caches that are recomputed from the version. Unordered
/// collections are written sorted and shallow. The ID allocators are left out unless asked for: undo and redo keep the IDs they handed out,
/// while a rollback restores them (<see cref="AllocatorRollbackTests"/>).
/// </remarks>
/// <param name="includeAllocators">Whether the dump covers the ID allocators and the counters of ref numbers.</param>
internal sealed class ModelStateDump(bool includeAllocators = false)
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // Counters that hand out ref numbers, like the ID allocators.
    private static readonly HashSet<string> s_counterFields = new(StringComparer.Ordinal) { "_lastCommentRefNumber" };

    private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);

    /// <summary>Asserts that two dumps are equal; on a difference the message shows the first differing lines with their context.</summary>
    internal static void AssertSame(string expected, string actual, string? message = null)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return;
        }

        string[] left = expected.Split(Environment.NewLine);
        string[] right = actual.Split(Environment.NewLine);
        int line = 0;
        while (line < left.Length && line < right.Length && string.Equals(left[line], right[line], StringComparison.Ordinal))
        {
            line++;
        }

        int from = Math.Max(0, line - 12);
        string Context(string[] lines)
        {
            return string.Join(Environment.NewLine, lines.Skip(from).Take(line - from + 6));
        }

        Assert.Fail((message ?? "The model state differs.") + " First difference at line " + line.ToString(CultureInfo.InvariantCulture)
            + "." + Environment.NewLine + "Expected:" + Environment.NewLine + Context(left) + Environment.NewLine + "Actual:" + Environment.NewLine + Context(right));
    }

    internal string Dump(Presentation presentation)
    {
        var builder = new StringBuilder();
        var expanded = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Write(builder, presentation, expanded, 0);
        return builder.ToString();
    }

    private bool IsSkipped(Type type)
    {
        return type == typeof(PresentationVersion)
            || type == typeof(PowerSharp.AgentInterface.History.PresentationHistory)
            || type == typeof(MutationGuard)
            || type == typeof(PowerSharp.Primitives.Blobs.BlobStore)
            || (!includeAllocators && (type == typeof(IdAllocator) || type == typeof(GuidIdAllocator)))
            || typeof(Delegate).IsAssignableFrom(type)
            || typeof(TimeProvider).IsAssignableFrom(type)
            || typeof(MemberInfo).IsAssignableFrom(type)
            || type.Name.Contains("Cache", StringComparison.Ordinal)
            || (type.Namespace?.StartsWith("System.Threading", StringComparison.Ordinal) ?? false);
    }

    private static bool IsScalar(object value)
    {
        Type type = value.GetType();
        return type.IsPrimitive || type.IsEnum || value is string or decimal or DateTime or DateTimeOffset or Guid or TimeSpan;
    }

    private static string Scalar(object value)
    {
        return value is string text ? "\"" + text + "\"" : value.GetType().Name + ":" + Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static bool IsUnordered(object value)
    {
        Type type = value.GetType();
        return value is IDictionary || (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(HashSet<>) || type.GetGenericTypeDefinition() == typeof(Dictionary<,>) || type.GetGenericTypeDefinition() == typeof(SortedSet<>)));
    }

    private static bool IsFrameworkCollection(object value)
    {
        return value is IEnumerable && value.GetType().Namespace is { } ns && (ns.StartsWith("System.Collections", StringComparison.Ordinal) || ns == "System");
    }

    private static IEnumerable<FieldInfo> FieldsOf(Type type)
    {
        var chain = new List<Type>();
        for (Type? current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            chain.Add(current);
        }

        chain.Reverse();
        foreach (Type declaring in chain)
        {
            foreach (FieldInfo field in declaring.GetFields(InstanceFields).OrderBy(static field => field.MetadataToken))
            {
                yield return field;
            }
        }
    }

    private int IdOf(object value)
    {
        if (!_ids.TryGetValue(value, out int id))
        {
            id = _ids.Count + 1;
            _ids.Add(value, id);
        }

        return id;
    }

    private void Write(StringBuilder builder, object? value, HashSet<object> expanded, int indent)
    {
        if (value is null || value is PreservedContent { Count: 0 })
        {
            builder.Append("null");
            return;
        }

        if (IsScalar(value))
        {
            builder.Append(Scalar(value));
            return;
        }

        Type type = value.GetType();
        if (IsSkipped(type))
        {
            builder.Append('<').Append(type.Name).Append('>');
            return;
        }

        if (IsUnordered(value))
        {
            var items = new List<string>();
            foreach (object? item in (IEnumerable)value)
            {
                items.Add(Shallow(item));
            }

            items.Sort(StringComparer.Ordinal);
            builder.Append(type.Name).Append(" {").Append(string.Join(", ", items)).Append('}');
            return;
        }

        if (value is Array || IsFrameworkCollection(value))
        {
            builder.Append(type.Name).Append(" [");
            foreach (object? item in (IEnumerable)value)
            {
                builder.AppendLine().Append(' ', indent + 2);
                Write(builder, item, expanded, indent + 2);
            }

            builder.Append(" ]");
            return;
        }

        if (!type.IsValueType)
        {
            int id = IdOf(value);
            builder.Append('#').Append(id.ToString(CultureInfo.InvariantCulture));
            if (!expanded.Add(value))
            {
                return;
            }
        }

        builder.Append(' ').Append(type.Name).Append(" {");
        foreach (FieldInfo field in FieldsOf(type))
        {
            // Cached effective values are made by reading and recomputed from the version, so they are no state of the model.
            if (field.FieldType == typeof(EffectiveCache.Entry) || (!includeAllocators && s_counterFields.Contains(field.Name)))
            {
                continue;
            }

            // What a number format culture derives from its other fields on first use. The en-US culture is one object for the process, so another test can fill them.
            if (type.Name == "NumberFormatCulture" && field.Name is "_builtInCodes" or "_longDateSection" or "_longTimeSection")
            {
                continue;
            }

            builder.AppendLine().Append(' ', indent + 2).Append(field.Name).Append(" = ");
            Write(builder, field.GetValue(value), expanded, indent + 2);
        }

        builder.Append(" }");
    }

    private string Shallow(object? item)
    {
        if (item is null)
        {
            return "null";
        }

        if (IsScalar(item))
        {
            return Scalar(item);
        }

        if (item is DictionaryEntry entry)
        {
            return Shallow(entry.Key) + ": " + Shallow(entry.Value);
        }

        Type type = item.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            return Shallow(type.GetProperty("Key")!.GetValue(item)) + ": " + Shallow(type.GetProperty("Value")!.GetValue(item));
        }

        if (type.IsValueType)
        {
            return type.Name + "(" + string.Join(", ", FieldsOf(type).Select(field => Shallow(field.GetValue(item)))) + ")";
        }

        return "#" + IdOf(item).ToString(CultureInfo.InvariantCulture);
    }
}
