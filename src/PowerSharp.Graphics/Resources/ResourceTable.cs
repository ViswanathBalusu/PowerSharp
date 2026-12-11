// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Resources;

/// <summary>Factory methods of <see cref="ResourceTable{TId, TValue}"/>; they live here so that the type arguments need not be repeated on a generic type.</summary>
public static class ResourceTable
{
    /// <summary>Creates a frozen table holding a copy of <paramref name="values"/> in order.</summary>
    /// <typeparam name="TId">The ID type of the kind.</typeparam>
    /// <typeparam name="TValue">The type of the resources.</typeparam>
    /// <param name="values">The resources; entry <c>i</c> is addressed by the ID with index <c>i</c>.</param>
    /// <returns>The table, or the shared empty table when <paramref name="values"/> is empty.</returns>
    public static ResourceTable<TId, TValue> Create<TId, TValue>(ReadOnlySpan<TValue> values)
        where TId : struct, IResourceId
    {
        return values.IsEmpty ? ResourceTable<TId, TValue>.EmptyInstance : new ResourceTable<TId, TValue>(values.ToArray());
    }

    /// <summary>Gets the table without entries.</summary>
    /// <typeparam name="TId">The ID type of the kind.</typeparam>
    /// <typeparam name="TValue">The type of the resources.</typeparam>
    /// <returns>The shared empty table; every ID is out of range.</returns>
    public static ResourceTable<TId, TValue> Empty<TId, TValue>()
        where TId : struct, IResourceId
    {
        return ResourceTable<TId, TValue>.EmptyInstance;
    }
}

/// <summary>
/// An immutable table of resources of one kind, addressed by the typed ID of that kind (IR-DLS-003, IR-DLS-006).
/// </summary>
/// <remarks>
/// The table owns a private copy of the values it is created from, so a builder that keeps adding to its own list after
/// <see cref="ResourceTable.Create{TId, TValue}(ReadOnlySpan{TValue})"/> does not change a finished table. Reading never mutates anything, so a table can be read
/// from any number of threads at once. Value objects are shared, not cloned; resource types are immutable themselves.
/// </remarks>
/// <typeparam name="TId">The ID type of the kind.</typeparam>
/// <typeparam name="TValue">The type of the resources.</typeparam>
public sealed class ResourceTable<TId, TValue>
    where TId : struct, IResourceId
{
    private readonly TValue[] _values;

    // The caller hands over ownership of the array; ResourceTable.Create copies before calling.
    internal ResourceTable(TValue[] values)
    {
        _values = values;
    }

    internal static ResourceTable<TId, TValue> EmptyInstance { get; } = new ResourceTable<TId, TValue>(Array.Empty<TValue>());

    /// <summary>Gets the number of resources in the table; valid indices are 0 to <c>Count - 1</c>.</summary>
    public int Count => _values.Length;

    /// <summary>Gets the resource with the given ID.</summary>
    /// <param name="id">The ID of the resource.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is negative or not less than <see cref="Count"/>.</exception>
    public TValue this[TId id]
    {
        get
        {
            int index = id.Index;
            if ((uint)index >= (uint)_values.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(id),
                    index,
                    string.Create(CultureInfo.InvariantCulture, $"Resource index {index} is outside the table of {_values.Length} {typeof(TId).Name} entries."));
            }

            return _values[index];
        }
    }

    /// <summary>Tells whether the ID refers to an entry of the table.</summary>
    /// <param name="id">The ID to test.</param>
    /// <returns><see langword="true"/> when the index is within 0 and <see cref="Count"/> - 1.</returns>
    public bool Contains(TId id)
    {
        return (uint)id.Index < (uint)_values.Length;
    }

    /// <summary>Gets the resource with the given ID when it exists.</summary>
    /// <param name="id">The ID of the resource.</param>
    /// <param name="value">The resource, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> refers to an entry.</returns>
    public bool TryGet(TId id, out TValue value)
    {
        int index = id.Index;
        if ((uint)index < (uint)_values.Length)
        {
            value = _values[index];
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>Gets the resources in ID order as a read-only view of the table's storage; enumerating it does not allocate.</summary>
    /// <returns>A span over all entries.</returns>
    public ReadOnlySpan<TValue> AsSpan()
    {
        return _values;
    }
}
