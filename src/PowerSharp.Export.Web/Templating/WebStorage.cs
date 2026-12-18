// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// Named <see cref="WebValue"/> entries that templates read as <c>@global.name</c> and <c>@local.name</c> (spec 30 section 3.6, FR-WEB-209). Only
/// code writes storage (callers before the export, hooks and custom engines during it); a template can read it and nothing else. The pipeline owns
/// the global storage, which every render sees (<see cref="WebExportPipeline.Global"/>); each render of an output file gets a local storage of its own,
/// which is empty at the start and which <see cref="WebTemplateContext.Local"/> gives to the engine.
/// </summary>
/// <remarks>
/// Keys are compared ordinally. A template reaches an entry only when its key is a name of the template grammar (an ASCII letter, then letters,
/// digits, <c>_</c> and <c>-</c>); other keys are kept for custom engines. Values are immutable, so an entry cannot change under a render except by
/// a <see cref="Put"/>. The storage is not thread-safe: the pipeline renders one file at a time, and code that writes during a render does so from the
/// thread that renders.
/// </remarks>
public sealed class WebStorage
{
    private readonly Dictionary<string, WebValue> _entries = new(StringComparer.Ordinal);

    internal WebStorage()
    {
    }

    /// <summary>Gets the entries that the renderer of the safe engine reads (the live dictionary, which the renderer never writes).</summary>
    internal IReadOnlyDictionary<string, WebValue> Entries => _entries;

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;

    /// <summary>Sets an entry; an entry with the same key is replaced.</summary>
    /// <param name="key">The key; it must not be empty.</param>
    /// <param name="value">The value. Use <see cref="WebValue.Null"/> for a value that is present and empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> is empty.</exception>
    public void Put(string key, WebValue value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        _entries[key] = value;
    }

    /// <summary>Reads an entry.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The value, or <see cref="WebValue.Null"/> when there is no entry with the key.</param>
    /// <returns><see langword="true"/> when the storage holds an entry with the key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public bool TryGet(string key, out WebValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_entries.TryGetValue(key, out WebValue? found))
        {
            value = found;
            return true;
        }

        value = WebValue.Null;
        return false;
    }

    /// <summary>Tells whether the storage holds an entry with a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when there is an entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public bool ContainsKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _entries.ContainsKey(key);
    }
}
