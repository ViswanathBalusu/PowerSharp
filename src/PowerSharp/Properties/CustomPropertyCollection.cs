// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp;

/// <summary>
/// The custom properties of a presentation, in file order (<see cref="DocumentProperties.Custom"/>; spec 07 section 3.7,
/// FR-DOM-183, FR-DOM-190, SR-DOM-064).
/// </summary>
/// <remarks>
/// <para>
/// Names are compared ordinally, ignoring case, so <c>Project</c> and <c>PROJECT</c> are one property. A name must not be empty
/// and must not be longer than <see cref="MaxNameLength"/> UTF-16 code units. <see cref="Set(string, PropertyValue)"/> replaces
/// the value of the property that has the name, which keeps its place, its name as first written and its identifier, or appends a
/// new property with the next free identifier: one more than the largest identifier, and at least 2. Removing a property leaves
/// the order of the others as it is.
/// </para>
/// <para>
/// The number of properties is limited by <c>MaxCustomProperties</c> (10,000 unless the reader of a file was given another limit);
/// setting a name that is not yet in the collection beyond it throws <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
public sealed class CustomPropertyCollection : ModelCollection<CustomProperty>
{
    /// <summary>The longest name of a custom property, in UTF-16 code units (FR-DOM-183).</summary>
    public const int MaxNameLength = 255;

    // The identifier of the first custom property of a file (SR-DOM-064): 1 is reserved by the property set format.
    private const int FirstPid = 2;

    private static readonly long s_defaultMaxCount = new ResourceLimits().MaxCustomProperties;

    private readonly DocumentProperties _properties;
    private readonly Dictionary<string, CustomProperty> _byName = new(StringComparer.OrdinalIgnoreCase);
    private int _maxPid;
    private bool _maxPidIsStale;

    /// <summary>Initializes the empty collection of <paramref name="properties"/>.</summary>
    /// <param name="properties">The properties that own the custom properties.</param>
    internal CustomPropertyCollection(DocumentProperties properties)
        : base(properties)
    {
        _properties = properties;
        MaxCount = s_defaultMaxCount;
    }

    /// <summary>Gets or sets the most properties the collection may hold (<c>MaxCustomProperties</c>); the readers set it from the limits of the load.</summary>
    internal long MaxCount { get; set; }

    /// <summary>Gets the property that has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">The collection has no property with the name. <see cref="TryGet"/> does not throw.</exception>
    public CustomProperty this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            return _byName.TryGetValue(name, out CustomProperty? property)
                ? property
                : throw new KeyNotFoundException("The presentation has no custom property named '" + name + "'.");
        }
    }

    /// <summary>
    /// Gives the property its value, creating the property when the name is new (FR-DOM-183). The value of an existing property is
    /// replaced in place; its name keeps the case it was first written in.
    /// </summary>
    /// <param name="name">The name; compared ordinally and ignoring case.</param>
    /// <param name="value">The value.</param>
    /// <returns>The new or changed property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or longer than <see cref="MaxNameLength"/> code units. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The name is new and the collection already holds the most properties it may.</exception>
    public CustomProperty Set(string name, PropertyValue value)
    {
        ValidateName(name, nameof(name));
        if (_byName.TryGetValue(name, out CustomProperty? existing))
        {
            existing.Value = value;
            return existing;
        }

        EnsureRoom();
        var property = new CustomProperty(name, value, NextPid());
        AttachLast(property);
        return property;
    }

    /// <summary>Finds the property that has <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <param name="property">The property, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when the collection has the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGet(string name, [NotNullWhen(true)] out CustomProperty? property)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out property);
    }

    /// <summary>Returns whether the collection has a property named <paramref name="name"/>, compared ordinally and ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool Contains(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.ContainsKey(name);
    }

    /// <summary>Removes the property that has <paramref name="name"/>, compared ordinally and ignoring case, and detaches it.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the property was removed; <see langword="false"/> when there is none with the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool Remove(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out CustomProperty? property) && DetachItem(property);
    }

    /// <summary>Removes every property. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        DetachAll();
    }

    /// <summary>
    /// Appends a property read from a file with the identifier it carries, which is kept (SR-DOM-064). The format readers call it.
    /// </summary>
    /// <param name="name">The name, which must not be in the collection yet; <see cref="Contains(string)"/> tells.</param>
    /// <param name="value">The value.</param>
    /// <param name="pid">The <c>pid</c> as read, or <see langword="null"/> when the file has none, which takes the next free one.</param>
    /// <param name="linkTarget">The <c>linkTarget</c> as read, or <see langword="null"/>.</param>
    /// <returns>The new property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty, too long or already in the collection. Readers keep the first property of a name and
    /// give the others to <see cref="PreserveDuplicate"/>.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most properties it may.</exception>
    internal CustomProperty AddLoaded(string name, PropertyValue value, int? pid, string? linkTarget)
    {
        ValidateName(name, nameof(name));
        if (_byName.ContainsKey(name))
        {
            throw new ArgumentException(
                "The custom property '" + name + "' is already in the collection; give the duplicate to PreserveDuplicate (FR-DOM-190).",
                nameof(name));
        }

        EnsureRoom();
        var property = new CustomProperty(name, value, pid ?? NextPid()) { LinkTarget = linkTarget };
        AttachLast(property);
        return property;
    }

    /// <summary>
    /// Keeps the entry of a later property whose name an earlier one already has as preserved content of the properties, and reports
    /// <c>PS0714</c> once per file (FR-DOM-190). The first property of the name stays the only one the model knows.
    /// </summary>
    /// <param name="entry">The <c>property</c> element as read; the writer puts it back after the known properties.</param>
    /// <param name="reporter">The reporter of the load, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    internal void PreserveDuplicate(PreservedPayload entry, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _properties.Preserved.Add(entry);
        reporter?.Report(DiagnosticDescriptors.CustomPropertyDuplicate, deduplicationKey: "customPropertyDuplicate");
    }

    /// <summary>Appends a copy of every property of <paramref name="source"/>, with its identifier, to this empty collection.</summary>
    /// <param name="source">The collection to copy.</param>
    internal void CopyFrom(CustomPropertyCollection source)
    {
        MaxCount = source.MaxCount;
        foreach (CustomProperty property in source)
        {
            AttachLast(property.Clone());
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(CustomProperty item)
    {
        if (_byName.ContainsKey(item.Name))
        {
            throw new ArgumentException(
                "The custom property '" + item.Name + "' is already in the collection; names are compared ignoring case (FR-DOM-183).",
                nameof(item));
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(CustomProperty item)
    {
        _byName.Add(item.Name, item);
        if (item.Pid > _maxPid)
        {
            _maxPid = item.Pid;
        }
    }

    /// <inheritdoc/>
    private protected override void OnDetached(CustomProperty item)
    {
        _ = _byName.Remove(item.Name);
        if (Count == 0)
        {
            _maxPid = 0;
            _maxPidIsStale = false;
        }
        else if (item.Pid == _maxPid)
        {
            _maxPidIsStale = true;
        }
    }

    private static void ValidateName(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        if (name.Length == 0)
        {
            throw new ArgumentException("A custom property name must not be empty (FR-DOM-183).", paramName);
        }

        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException(
                "A custom property name must not be longer than 255 UTF-16 code units, but this one has "
                + name.Length.ToString(CultureInfo.InvariantCulture) + " (FR-DOM-183).",
                paramName);
        }
    }

    // The limit is checked before the new property exists, so a refused call changes nothing. A model that was never given a
    // reporter reports to nobody; the exception is what the caller gets either way.
    private void EnsureRoom()
    {
        if (Count < MaxCount)
        {
            return;
        }

        DiagnosticsReporter reporter = _properties.Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        reporter.ThrowLimitExceeded(LimitIds.MaxCustomProperties, MaxCount, (long)Count + 1);
    }

    // One more than the largest identifier, and at least 2 (SR-DOM-064). The largest is kept up to date by the attach and detach
    // hooks and recomputed here only after the property that had it was removed. When every identifier up to int.MaxValue is
    // taken the lowest free one is used, which a real file never needs.
    private int NextPid()
    {
        if (_maxPidIsStale)
        {
            int largest = 0;
            foreach (CustomProperty property in this)
            {
                if (property.Pid > largest)
                {
                    largest = property.Pid;
                }
            }

            _maxPid = largest;
            _maxPidIsStale = false;
        }

        if (_maxPid < FirstPid - 1)
        {
            return FirstPid;
        }

        if (_maxPid < int.MaxValue)
        {
            return _maxPid + 1;
        }

        var used = new HashSet<int>();
        foreach (CustomProperty property in this)
        {
            _ = used.Add(property.Pid);
        }

        int candidate = FirstPid;
        while (used.Contains(candidate))
        {
            candidate++;
        }

        return candidate;
    }
}
