// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// Writes the complete state of a presentation as text, independently of the code under test: every instance field of every object
/// reachable from the presentation, read by reflection, with object identity. Two dumps made with one instance share the identity
/// numbers, so equal dumps mean equal values and the same objects in the same places; that is how the kit proves that a dry run or a
/// rollback left the model and its ID allocators as they were (FR-AIX-032, FR-AIX-034, FR-AIX-140).
/// </summary>
/// <remarks>
/// <para>
/// The dump is stricter than a saved file, as it also covers state that a writer does not emit, and it does not depend on a writer,
/// which several formats still lack. Left out: the version stamp (the version keeps growing by design, FR-ARC-031, and the kit checks
/// it separately), the mutation guard, the blob store (blobs are immutable and never removed, and nodes refer to them by ID, which the
/// dump covers), delegates and caches that are recomputed from the version. Unordered collections are written sorted and shallow.
/// </para>
/// <para>
/// A test that needs another notion of "unchanged", for example the bytes of the saved file, passes its own function to
/// <see cref="OperationTestKit.WithSnapshot"/>.
/// </para>
/// </remarks>
public sealed class DeckStateDump
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;


    // Internal types of the library, matched by name because the kit sees only the public API.
    private static readonly HashSet<string> s_skippedTypeNames = new(StringComparer.Ordinal)
    {
        "PresentationVersion",
        "MutationGuard",
        "ImageUses", // the uses of the images, recomputed from the version

    };

    private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);

    /// <summary>Writes the state of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The dump, independent of the current culture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public string Dump(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var builder = new StringBuilder();
        var expanded = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Write(builder, presentation, expanded, 0);
        return builder.ToString();
    }

    /// <summary>Asserts that two dumps are equal; on a difference the message shows the first differing lines with their context.</summary>
    /// <param name="expected">The dump before.</param>
    /// <param name="actual">The dump after.</param>
    /// <param name="message">The failure message, or <see langword="null"/> for a default one.</param>
    /// <exception cref="AssertFailedException">The dumps differ.</exception>
    public static void AssertSame(string expected, string actual, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return;
        }

        string[] left = expected.Split('\n');
        string[] right = actual.Split('\n');
        int line = 0;
        while (line < left.Length && line < right.Length && string.Equals(left[line], right[line], StringComparison.Ordinal))
        {
            line++;
        }

        int from = Math.Max(0, line - 12);
        string Context(string[] lines)
        {
            return string.Join('\n', lines.Skip(from).Take(line - from + 6));
        }

        Assert.Fail(
            (message ?? "The model state differs.") + " First difference at line " + (line + 1).ToString(CultureInfo.InvariantCulture)
                + "." + Environment.NewLine + "Before:" + Environment.NewLine + Context(left) + Environment.NewLine + "After:" + Environment.NewLine + Context(right));
    }

    private static bool IsSkipped(Type type)
    {
        return s_skippedTypeNames.Contains(type.Name)
            || type == typeof(BlobStore)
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
        // An empty preserved-content list stands for "nothing preserved", the same as no list at all.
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
                builder.Append('\n').Append(' ', indent + 2);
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
            // The effective values that a node keeps from a read, which EffectiveCache drops by the version, and the mark that a link to a page was ever made, which only saves a
            // search when the page is removed.
            if ((field.DeclaringType == typeof(ModelNode) && field.Name == "_effective") || field.Name == "<MayBeTarget>k__BackingField")
            {
                continue;
            }

            // What the image collection keeps from a read of the document: its snapshot and how often it walked.
            if ((type.Name == "ImageCollection" && field.Name == "_snapshot") || (type.Name == "ImageUsageTracker" && field.Name == "_walks"))
            {
                continue;
            }

            // How far a source file was read, which every read of a part on demand moves. Its bytes are compared.
            if (type == typeof(MemoryStream) && field.Name == "_position")
            {
                continue;
            }

            // What a number format culture derives from its other fields on first use. The en-US culture is one object for the process, so another test can fill them.
            if (type.Name == "NumberFormatCulture" && field.Name is "_builtInCodes" or "_longDateSection" or "_longTimeSection")
            {
                continue;
            }

            builder.Append('\n').Append(' ', indent + 2).Append(field.Name).Append(" = ");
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
