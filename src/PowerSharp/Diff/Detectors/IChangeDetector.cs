// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>Compares the declared values of two elements that a matcher paired (spec 40 FR-ENH-001, FR-ENH-010, T40.01.04).</summary>
/// <typeparam name="T">The kind of the elements.</typeparam>
internal interface IChangeDetector<in T>
{
    /// <summary>Adds a <see cref="DiffChangeKind.Changed"/> entry for each declared value that differs, in a fixed order.</summary>
    void Detect(T before, T after, DiffOptions options, ICollection<DiffChange> changes);
}

/// <summary>The two refs of a pair and the values that are compared; a value that differs becomes a change.</summary>
internal sealed class ChangeSink(ICollection<DiffChange> changes, DiffElementKind kind, ElementRef before, ElementRef after)
{
    public void Text(string path, string? was, string? now)
    {
        Add(!string.Equals(was, now, StringComparison.Ordinal), path, was, now);
    }

    public void Number(string path, long? was, long? now)
    {
        if (was != now)
        {
            changes.Add(DiffChange.Changed(kind, before, after, path, Raw(was?.ToString(CultureInfo.InvariantCulture)), Raw(now?.ToString(CultureInfo.InvariantCulture))));
        }
    }

    public void Flag(string path, bool was, bool now)
    {
        if (was != now)
        {
            changes.Add(DiffChange.Changed(kind, before, after, path, Raw(was ? "true" : "false"), Raw(now ? "true" : "false")));
        }
    }

    // Text that the reader compares: with the case and white space options of the diff.
    public void Content(string path, string? was, string? now, DiffOptions options)
    {
        Add(!string.Equals(Normalize(was, options), Normalize(now, options), StringComparison.Ordinal), path, was, now);
    }

    public void Add(bool differs, string path, string? was, string? now)
    {
        if (differs)
        {
            changes.Add(DiffChange.Changed(kind, before, after, path, Quote(was), Quote(now)));
        }
    }

    public static JsonElement Quote(string? value)
    {
        return Raw(value is null ? null : "\"" + JsonEncodedText.Encode(value) + "\"");
    }

    public void Json(string path, JsonElement was, JsonElement now)
    {
        if (!DiffJsonEquality.ValueEquals(was, now))
        {
            changes.Add(DiffChange.Changed(kind, before, after, path, was, now));
        }
    }

    public static JsonElement Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            write(json);
        }

        return JsonElement.Parse(buffer.WrittenSpan);
    }

    private static JsonElement Raw(string? json)
    {
        return JsonElement.Parse(json ?? "null");
    }

    public static string? Normalize(string? text, DiffOptions options)
    {
        if (text is null)
        {
            return null;
        }

        if (!options.WhitespaceSensitive)
        {
            text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        return options.CaseSensitive ? text : text.ToUpperInvariant();
    }
}
