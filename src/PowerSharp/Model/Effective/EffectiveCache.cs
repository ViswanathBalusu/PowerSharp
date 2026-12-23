// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace PowerSharp;

/// <summary>
/// A property group of a node type: a named, pure computation of an effective snapshot from the model, for example the
/// effective fill of a shape or all effective run properties of a run (spec 01 section 6.3). <see cref="EffectiveCache"/>
/// caches its result per (node, group), stamped with the presentation version.
/// </summary>
/// <typeparam name="TContext">The node type whose group is computed.</typeparam>
/// <typeparam name="TValue">The immutable snapshot the group computes, for example <see cref="EffectiveValue{T}"/>.</typeparam>
/// <remarks>
/// <para>
/// A group is the cache key: area types declare each group once, as a static field, and the cache tells groups apart by
/// reference. Every <see cref="ResolutionChain{TContext, T}"/> owns the group of its own property; a chapter that computes
/// a record of many properties at once (for example <c>EffectiveRunProperties</c>) declares one group for the record.
/// </para>
/// <para>
/// The computation must be pure: it reads the model and nothing else, never mutates it and returns an immutable value,
/// because the result is shared by every reader of the same presentation version. It may read other groups of the same
/// or other nodes through the cache.
/// </para>
/// </remarks>
internal sealed class EffectiveGroup<TContext, TValue>
    where TContext : ModelNode
{
    private readonly Func<TContext, TValue> _compute;

    /// <summary>Initializes a property group.</summary>
    /// <param name="name">The name of the group, used by diagnostics (for example <c>fill</c> or a property name).</param>
    /// <param name="compute">Computes the snapshot of the group for a node from the model.</param>
    /// <exception cref="ArgumentNullException"><paramref name="compute"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty.</exception>
    public EffectiveGroup(string name, Func<TContext, TValue> compute)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(compute);
        Name = name;
        _compute = compute;
    }

    /// <summary>Gets the name of the group.</summary>
    public string Name { get; }

    /// <summary>Returns the snapshot of the group for <paramref name="node"/>, from the cache when it is current.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public TValue Get(TContext node)
    {
        return EffectiveCache.Get(node, this);
    }

    /// <summary>Computes the snapshot of the group for <paramref name="node"/> without the cache.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The snapshot.</returns>
    internal TValue Compute(TContext node)
    {
        return _compute(node);
    }
}

/// <summary>
/// The cache of effective values: one entry per (node, property group), stamped with the version of the node's
/// presentation (spec 01 sections 6.3 and 8, FR-ARC-031, FR-ARC-070, T01.06.02).
/// </summary>
/// <remarks>
/// <para>
/// Invalidation is lazy. Every mutation of a presentation increments its version, so an entry computed for an older
/// version, or for another presentation, is stale; it is recomputed on the next read and replaced. The stamp records the
/// presentation itself, not only its version number, because two presentations can have the same version and a node can
/// move from one to the other.
/// </para>
/// <para>
/// Publication is lock-free. The entries of a node are one immutable snapshot (presentation, version and the values of its
/// groups) that is only ever replaced, with <see cref="Interlocked.CompareExchange{T}(ref T, T, T)"/>, by a new snapshot.
/// Concurrent readers of an unmodified presentation are therefore safe; two of them may compute the same group the first
/// time, but once one has published it every reader returns the published value and none computes it again. A snapshot
/// holds the groups of one version only: the first entry published for a newer version drops the stale ones.
/// </para>
/// <para>
/// Memory is bounded by the live nodes. The snapshot of a node is held by the node itself (<see cref="ModelNode.EffectiveEntries"/>), so it never
/// keeps a node alive and disappears with it, and a read needs no table that all presentations share. A detached node has
/// no presentation and no version: reading it computes the value every time, caches nothing and drops the entries it had
/// while it was attached.
/// </para>
/// <para>
/// The cache uses no reflection and generates no code, so it is NativeAOT and trimming safe. A read that finds a current
/// entry allocates nothing.
/// </para>
/// </remarks>
internal static class EffectiveCache
{
    /// <summary>
    /// Returns the snapshot of <paramref name="group"/> for <paramref name="node"/>: the cached one when it was computed for
    /// the current version of the node's presentation, otherwise a newly computed one, which is published for later reads.
    /// </summary>
    /// <typeparam name="TContext">The node type.</typeparam>
    /// <typeparam name="TValue">The snapshot type.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="group">The property group.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="group"/> is <see langword="null"/>.</exception>
    public static TValue Get<TContext, TValue>(TContext node, EffectiveGroup<TContext, TValue> group)
        where TContext : ModelNode
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(group);
        ref Entry? slot = ref node.EffectiveEntries;
        var stamp = PresentationVersion.Find(node);
        if (stamp is null)
        {
            if (Volatile.Read(ref slot) is not null)
            {
                Volatile.Write(ref slot, null);
            }

            return group.Compute(node);
        }

        // Read the version before computing: a value is never stamped with a version newer than the model it read.
        object owner = stamp.CacheOwner;
        long version = stamp.Current;
        Entry? seen = Volatile.Read(ref slot);
        if (TryGet<TValue>(seen, owner, version, group, out TValue? cached))
        {
            return cached;
        }

        TValue value = group.Compute(node);
        while (true)
        {
            // The entries of the same version stay; those of another one are dropped with the snapshot that held them.
            var next = new Entry<TValue>(owner, version, group, value, seen is not null && seen.IsFor(owner, version) ? seen : null);
            Entry? witnessed = Interlocked.CompareExchange(ref slot, next, seen);
            if (ReferenceEquals(witnessed, seen))
            {
                return value;
            }

            // Another reader published first. Share its value when it holds this group, so that every reader of one
            // version returns the same snapshot; never replace a snapshot of a newer version with an older one.
            seen = witnessed;
            if (TryGet<TValue>(seen, owner, version, group, out cached))
            {
                return cached;
            }

            if (seen is not null && seen.IsNewerThan(owner, version))
            {
                return value;
            }
        }
    }

    /// <summary>Returns the number of groups cached for <paramref name="node"/> at the current version, for tests.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The number of current entries; 0 when there are none or they are stale.</returns>
    internal static int CountCurrent(ModelNode node)
    {
        var stamp = PresentationVersion.Find(node);
        Entry? first = Volatile.Read(ref node.EffectiveEntries);
        int count = 0;
        if (stamp is not null && first is not null && first.IsFor(stamp.CacheOwner, stamp.Current))
        {
            for (Entry? entry = first; entry is not null; entry = entry.Next)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Returns whether the cache holds entries for <paramref name="node"/>, current or stale, for tests.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the node has an entry in the cache.</returns>
    internal static bool IsTracked(ModelNode node)
    {
        return Volatile.Read(ref node.EffectiveEntries) is not null;
    }

    /// <summary>Drops the entries of every node of a presentation, for changes that keep its version (<see cref="DerivedUpdate"/>).</summary>
    /// <param name="stamp">The version stamp of the presentation.</param>
    internal static void Forget(PresentationVersion stamp)
    {
        // Every entry names the owner it was computed for, so none of them is current any more.
        stamp.CacheOwner = new object();
    }

    private static bool TryGet<TValue>(Entry? first, object owner, long version, object group, [MaybeNullWhen(false)] out TValue value)
    {
        if (first is not null && first.IsFor(owner, version))
        {
            for (Entry? entry = first; entry is not null; entry = entry.Next)
            {
                if (ReferenceEquals(entry.Group, group))
                {
                    // The group object fixes the value type, so the cast cannot fail.
                    value = ((Entry<TValue>)entry).Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// <summary>
    /// The immutable values of the groups of a node, all computed for one version of one presentation: the value of one group, and the entries before it.
    /// </summary>
    internal abstract class Entry
    {
        private readonly object _owner;
        private readonly long _version;

        protected Entry(object owner, long version, object group, Entry? next)
        {
            _owner = owner;
            _version = version;
            Group = group;
            Next = next;
        }

        public object Group { get; }

        public Entry? Next { get; }

        public bool IsFor(object owner, long version)
        {
            return ReferenceEquals(_owner, owner) && _version == version;
        }

        public bool IsNewerThan(object owner, long version)
        {
            return ReferenceEquals(_owner, owner) && _version > version;
        }
    }

    private sealed class Entry<TValue> : Entry
    {
        public Entry(object owner, long version, object group, TValue value, Entry? next)
            : base(owner, version, group, next)
        {
            Value = value;
        }

        public TValue Value { get; }
    }
}
