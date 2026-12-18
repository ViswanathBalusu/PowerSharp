// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// What a cached math layout depends on (chapter 19 §6.6, FR-MTH-193): the math item and its version, the font size, and the version of
/// the font provider, plus a discriminator for any further input of the layout.
/// </summary>
/// <remarks>
/// <para>
/// The version of a math item is <see cref="PowerSharp.Presentation.Version"/> of the presentation that holds it when the item is laid out:
/// every mutation of math content increases it once (FR-MTH-010), so an edited item never matches the key of its earlier layout. The
/// version is of the whole presentation, so an edit anywhere also retires the layouts of other items; that costs a layout, never a stale
/// result. An item that is not in a presentation has no version and its mutations are not recorded, so it has no key
/// (<see cref="TryCreate(MathItem, float, long, int, out MathLayoutCacheKey)"/> returns <see langword="false"/>).
/// </para>
/// <para>
/// The item is compared by reference, the size by its exact value and the versions by number, so two keys are equal exactly when they
/// ask for the same layout of the same content on the same fonts.
/// </para>
/// </remarks>
internal readonly struct MathLayoutCacheKey : IEquatable<MathLayoutCacheKey>
{
    private readonly object _item;
    private readonly int _sizeBits;

    /// <summary>Initializes a key from values the caller already holds.</summary>
    /// <param name="item">The math item, or any object that stands for the content that is laid out; compared by reference.</param>
    /// <param name="itemVersion">The version of the item: it differs after every change of the content.</param>
    /// <param name="fontSizePt">The font size in points at the style the layout starts in, finite and above 0.</param>
    /// <param name="providerVersion">The <see cref="IFontProvider.Version"/> of the font provider.</param>
    /// <param name="variant">A discriminator for further inputs of the layout (for example the starting style, the math font name and the fallback mode of the layout context); 0 when there are none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSizePt"/> is not finite or not above 0.</exception>
    public MathLayoutCacheKey(object item, long itemVersion, float fontSizePt, long providerVersion, int variant = 0)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!float.IsFinite(fontSizePt) || fontSizePt <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSizePt), fontSizePt, "The font size must be finite and above 0.");
        }

        _item = item;
        ItemVersion = itemVersion;
        _sizeBits = BitConverter.SingleToInt32Bits(fontSizePt);
        ProviderVersion = providerVersion;
        Variant = variant;
    }

    /// <summary>Gets the object that stands for the content that is laid out.</summary>
    public object Item => _item;

    /// <summary>Gets the version of the item.</summary>
    public long ItemVersion { get; }

    /// <summary>Gets the font size in points.</summary>
    public float FontSizePt => BitConverter.Int32BitsToSingle(_sizeBits);

    /// <summary>Gets the version of the font provider.</summary>
    public long ProviderVersion { get; }

    /// <summary>Gets the discriminator for further inputs of the layout.</summary>
    public int Variant { get; }

    /// <summary>Creates the key of a math item in a presentation.</summary>
    /// <param name="item">The item.</param>
    /// <param name="fontSizePt">The font size in points, finite and above 0.</param>
    /// <param name="fonts">The font provider the layout runs on; its <see cref="IFontProvider.Version"/> is part of the key.</param>
    /// <param name="variant">A discriminator for further inputs of the layout; 0 when there are none.</param>
    /// <param name="key">Receives the key when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the item is not in a presentation, so that its changes are not versioned and its layout must not be cached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> or <paramref name="fonts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSizePt"/> is not finite or not above 0.</exception>
    public static bool TryCreate(MathItem item, float fontSizePt, IFontProvider fonts, int variant, out MathLayoutCacheKey key)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        return TryCreate(item, fontSizePt, fonts.Version, variant, out key);
    }

    /// <summary>Creates the key of a math item in a presentation.</summary>
    /// <param name="item">The item.</param>
    /// <param name="fontSizePt">The font size in points, finite and above 0.</param>
    /// <param name="providerVersion">The <see cref="IFontProvider.Version"/> of the font provider the layout runs on.</param>
    /// <param name="variant">A discriminator for further inputs of the layout; 0 when there are none.</param>
    /// <param name="key">Receives the key when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the item is not in a presentation, so that its changes are not versioned and its layout must not be cached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSizePt"/> is not finite or not above 0.</exception>
    public static bool TryCreate(MathItem item, float fontSizePt, long providerVersion, int variant, out MathLayoutCacheKey key)
    {
        ArgumentNullException.ThrowIfNull(item);
        var stamp = PresentationVersion.Find(item);
        if (stamp is null)
        {
            key = default;
            return false;
        }

        key = new MathLayoutCacheKey(item, stamp.Current, fontSizePt, providerVersion, variant);
        return true;
    }

    /// <summary>Determines whether two keys ask for the same layout.</summary>
    /// <param name="left">The first key.</param>
    /// <param name="right">The second key.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public static bool operator ==(MathLayoutCacheKey left, MathLayoutCacheKey right)
    {
        return left.Equals(right);
    }

    /// <summary>Determines whether two keys ask for different layouts.</summary>
    /// <param name="left">The first key.</param>
    /// <param name="right">The second key.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    public static bool operator !=(MathLayoutCacheKey left, MathLayoutCacheKey right)
    {
        return !left.Equals(right);
    }

    /// <inheritdoc/>
    public bool Equals(MathLayoutCacheKey other)
    {
        return ReferenceEquals(_item, other._item)
            && ItemVersion == other.ItemVersion
            && _sizeBits == other._sizeBits
            && ProviderVersion == other.ProviderVersion
            && Variant == other.Variant;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is MathLayoutCacheKey other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            _item is null ? 0 : RuntimeHelpers.GetHashCode(_item),
            ItemVersion,
            _sizeBits,
            ProviderVersion,
            Variant);
    }
}

/// <summary>
/// The cache of math layouts (chapter 19 §6.6, FR-MTH-193): a layout is computed once per (math item version, size, provider version) and
/// every later request for the same key gets the same <see cref="MathLayoutBox"/>.
/// </summary>
/// <remarks>
/// <para>
/// Layout is deterministic (nothing but the content, the size and the fonts is consulted), so a cached box is exactly what a new layout
/// would give; the cache never changes a result, only the time it takes. A box is immutable, so many readers and threads share one.
/// </para>
/// <para>
/// The cache holds at most <see cref="Capacity"/> layouts and drops the one used least recently when it is full, so a long session over
/// many equations stays bounded. When a layout of a newer version of an item is stored, the layouts of its older versions are dropped:
/// the version of a presentation only grows, so they can never be asked for again.
/// </para>
/// <para>
/// All members are safe to call from any thread. The layout function runs outside the lock; when two threads ask for the same key at
/// once both may run it, the first result is kept and both callers get that one.
/// </para>
/// </remarks>
internal sealed class MathLayoutCache
{
    /// <summary>The number of layouts a cache holds unless told otherwise.</summary>
    public const int DefaultCapacity = 256;

    /// <summary>The largest capacity a cache accepts.</summary>
    public const int MaxCapacity = 1 << 16;

    private readonly object _gate = new();
    private readonly Dictionary<MathLayoutCacheKey, LinkedListNode<Entry>> _entries = new();
    private readonly LinkedList<Entry> _byRecency = new();
    private long _hits;
    private long _misses;

    /// <summary>Initializes a cache.</summary>
    /// <param name="capacity">The most layouts to hold, from 1 to <see cref="MaxCapacity"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
    public MathLayoutCache(int capacity = DefaultCapacity)
    {
        if (capacity < 1 || capacity > MaxCapacity)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "The capacity is from 1 to " + MaxCapacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        }

        Capacity = capacity;
    }

    /// <summary>Gets the most layouts the cache holds.</summary>
    public int Capacity { get; }

    /// <summary>Gets the number of layouts held now.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Gets the number of requests that found their layout.</summary>
    public long HitCount
    {
        get
        {
            lock (_gate)
            {
                return _hits;
            }
        }
    }

    /// <summary>Gets the number of requests that had to lay out.</summary>
    public long MissCount
    {
        get
        {
            lock (_gate)
            {
                return _misses;
            }
        }
    }

    /// <summary>Gets a layout that is held, and marks it as used last.</summary>
    /// <param name="key">The key.</param>
    /// <param name="layout">Receives the layout when the method returns <see langword="true"/>; <see langword="null"/> otherwise.</param>
    /// <returns><see langword="true"/> when the layout is in the cache.</returns>
    public bool TryGet(MathLayoutCacheKey key, out MathLayoutBox? layout)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out LinkedListNode<Entry>? node))
            {
                Touch(node);
                _hits++;
                layout = node.Value.Layout;
                return true;
            }

            layout = null;
            return false;
        }
    }

    /// <summary>Gets the layout of a key, laying it out with <paramref name="layout"/> when the cache does not hold it.</summary>
    /// <param name="key">The key.</param>
    /// <param name="layout">The function that lays the content out; called outside the lock, at most once per call.</param>
    /// <returns>The cached layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="layout"/> returned <see langword="null"/>.</exception>
    public MathLayoutBox GetOrCreate(MathLayoutCacheKey key, Func<MathLayoutBox> layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (TryGet(key, out MathLayoutBox? cached))
        {
            return cached!;
        }

        MathLayoutBox created = layout() ?? throw new InvalidOperationException("The layout function returned no box.");
        lock (_gate)
        {
            _misses++;
            if (_entries.TryGetValue(key, out LinkedListNode<Entry>? existing))
            {
                // Another thread laid the same key out first: keep its box so that every caller shares one.
                Touch(existing);
                return existing.Value.Layout;
            }

            Store(key, created);
            return created;
        }
    }

    /// <summary>Holds a layout, replacing the one of the same key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="layout">The layout.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public void Set(MathLayoutCacheKey key, MathLayoutBox layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out LinkedListNode<Entry>? existing))
            {
                existing.Value = new Entry(key, layout);
                Touch(existing);
                return;
            }

            Store(key, layout);
        }
    }

    /// <summary>Drops every layout of an item, whatever its version, size and provider.</summary>
    /// <param name="item">The item, as given to the key.</param>
    /// <returns>The number of layouts dropped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    public int Invalidate(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            return RemoveWhere(item, long.MaxValue);
        }
    }

    /// <summary>Drops every layout.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _byRecency.Clear();
        }
    }

    // Must hold the lock. Adds an entry that is not held yet, after dropping what it makes obsolete and what does not fit.
    private void Store(MathLayoutCacheKey key, MathLayoutBox layout)
    {
        _ = RemoveWhere(key.Item, key.ItemVersion);
        while (_entries.Count >= Capacity)
        {
            LinkedListNode<Entry> oldest = _byRecency.Last!;
            _ = _entries.Remove(oldest.Value.Key);
            _byRecency.RemoveLast();
        }

        var node = new LinkedListNode<Entry>(new Entry(key, layout));
        _byRecency.AddFirst(node);
        _entries.Add(key, node);
    }

    // Must hold the lock. Drops the entries of an item whose version is below the given one.
    private int RemoveWhere(object item, long belowVersion)
    {
        int removed = 0;
        LinkedListNode<Entry>? node = _byRecency.First;
        while (node is not null)
        {
            LinkedListNode<Entry>? next = node.Next;
            MathLayoutCacheKey key = node.Value.Key;
            if (ReferenceEquals(key.Item, item) && key.ItemVersion < belowVersion)
            {
                _ = _entries.Remove(key);
                _byRecency.Remove(node);
                removed++;
            }

            node = next;
        }

        return removed;
    }

    private void Touch(LinkedListNode<Entry> node)
    {
        if (!ReferenceEquals(_byRecency.First, node))
        {
            _byRecency.Remove(node);
            _byRecency.AddFirst(node);
        }
    }

    private readonly record struct Entry(MathLayoutCacheKey Key, MathLayoutBox Layout);
}
