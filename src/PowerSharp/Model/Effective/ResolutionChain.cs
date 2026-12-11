// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace PowerSharp;

/// <summary>
/// What one level of a resolution chain holds for an element: nothing because the level does not exist for it, a node that
/// does not declare the property ("inherit"), or a declared value.
/// </summary>
/// <typeparam name="T">The type of the property.</typeparam>
/// <remarks>
/// A declared value may itself be <see langword="null"/> or equal to the built-in default: declaring a value, even the
/// default, stops the walk, while not declaring it lets the next level decide. That is the difference between "set to the
/// default" and "inherit" (spec 01 section 6.2).
/// </remarks>
internal readonly struct LevelResult<T>
{
    private readonly State _state;

    private LevelResult(State state, T value, ModelNode? node)
    {
        _state = state;
        Value = value;
        Node = node;
    }

    private enum State : byte
    {
        Absent,
        Inherit,
        Declared,
    }

    /// <summary>Gets the result for a level that does not exist for the element, for example no matching layout placeholder.</summary>
    public static LevelResult<T> Absent => default;

    /// <summary>Gets a value indicating whether the level exists for the element (it may still declare nothing).</summary>
    public bool Exists => _state != State.Absent;

    /// <summary>Gets a value indicating whether the level declares the property; then <see cref="Value"/> is the value.</summary>
    public bool IsDeclared => _state == State.Declared;

    /// <summary>Gets the declared value, or <see langword="default"/> when <see cref="IsDeclared"/> is false.</summary>
    public T Value { get; }

    /// <summary>
    /// Gets the node the level consulted, or <see langword="null"/> when the level does not exist or its data is not held by
    /// a model node.
    /// </summary>
    public ModelNode? Node { get; }

    /// <summary>Returns the result for a level that exists for the element but does not declare the property.</summary>
    /// <param name="node">The node consulted, or <see langword="null"/> when the level's data is not held by a node.</param>
    /// <returns>The result.</returns>
    public static LevelResult<T> Inherit(ModelNode? node)
    {
        return new LevelResult<T>(State.Inherit, default!, node);
    }

    /// <summary>Returns the result for a level that declares the property.</summary>
    /// <param name="value">The declared value; it may be <see langword="null"/> where the property is optional.</param>
    /// <param name="node">The node that declares it, or <see langword="null"/> when the level's data is not held by a node.</param>
    /// <returns>The result.</returns>
    public static LevelResult<T> Declared(T value, ModelNode? node)
    {
        return new LevelResult<T>(State.Declared, value, node);
    }
}

/// <summary>Looks up one level of a resolution chain for an element.</summary>
/// <typeparam name="TContext">The element whose property is resolved.</typeparam>
/// <typeparam name="T">The type of the property.</typeparam>
/// <param name="context">The element.</param>
/// <returns>What the level holds for the element.</returns>
internal delegate LevelResult<T> LevelLookup<in TContext, T>(TContext context);

/// <summary>Reads the declared value of a property from a node; returns <see langword="false"/> when the node does not declare it.</summary>
/// <typeparam name="TNode">The node type that holds the declarations.</typeparam>
/// <typeparam name="T">The type of the property.</typeparam>
/// <param name="node">The node.</param>
/// <param name="value">The declared value when the method returns <see langword="true"/>.</param>
/// <returns><see langword="true"/> when the node declares the property.</returns>
internal delegate bool DeclaredValueReader<in TNode, T>(TNode node, [MaybeNullWhen(false)] out T value);

/// <summary>
/// Locates the node of one level of a family of chains for an element, for example the matching layout placeholder of a
/// shape; returns <see langword="null"/> when the level does not exist for the element.
/// </summary>
/// <typeparam name="TContext">The element whose properties are resolved.</typeparam>
/// <typeparam name="TNode">The node type that holds the declarations at every level of the family.</typeparam>
/// <param name="context">The element.</param>
/// <returns>The node of the level, or <see langword="null"/>.</returns>
internal delegate TNode? LevelLocator<in TContext, TNode>(TContext context)
    where TNode : ModelNode;

/// <summary>
/// One level of a family of chains: a <see cref="SourceLevel"/> and how to find its node from the element. An area chapter
/// declares its levels once (for example declared, layout placeholder, master placeholder for a shape frame) and builds a
/// chain per property from them with <see cref="ResolutionChain.Create"/>.
/// </summary>
/// <typeparam name="TContext">The element whose properties are resolved.</typeparam>
/// <typeparam name="TNode">The node type that holds the declarations.</typeparam>
internal readonly struct LevelProvider<TContext, TNode>
    where TNode : ModelNode
{
    /// <summary>Initializes a level provider.</summary>
    /// <param name="level">The level reported for values found at this level.</param>
    /// <param name="locate">Finds the node of the level for an element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="locate"/> is <see langword="null"/>.</exception>
    public LevelProvider(SourceLevel level, LevelLocator<TContext, TNode> locate)
    {
        ArgumentNullException.ThrowIfNull(locate);
        Level = level;
        Locate = locate;
    }

    /// <summary>Gets the level reported for values found at this level.</summary>
    public SourceLevel Level { get; }

    /// <summary>Gets the function that finds the node of the level for an element.</summary>
    public LevelLocator<TContext, TNode> Locate { get; }
}

/// <summary>One step of a <see cref="ResolutionChain{TContext, T}"/>: the level it reports and how to look it up.</summary>
/// <typeparam name="TContext">The element whose property is resolved.</typeparam>
/// <typeparam name="T">The type of the property.</typeparam>
internal readonly struct ResolutionStep<TContext, T>
{
    /// <summary>Initializes a step.</summary>
    /// <param name="level">The level reported when this step supplies the value.</param>
    /// <param name="lookup">Looks the level up for an element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is <see langword="null"/>.</exception>
    public ResolutionStep(SourceLevel level, LevelLookup<TContext, T> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        Level = level;
        Lookup = lookup;
    }

    /// <summary>Gets the level reported when this step supplies the value.</summary>
    public SourceLevel Level { get; }

    /// <summary>Gets the function that looks the level up for an element.</summary>
    public LevelLookup<TContext, T> Lookup { get; }

    /// <summary>Returns the step that locates the node of <paramref name="provider"/> and reads the property from it.</summary>
    /// <typeparam name="TNode">The node type that holds the declarations.</typeparam>
    /// <param name="provider">The level.</param>
    /// <param name="read">Reads the declared value from the node.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    public static ResolutionStep<TContext, T> FromLevel<TNode>(LevelProvider<TContext, TNode> provider, DeclaredValueReader<TNode, T> read)
        where TNode : ModelNode
    {
        ArgumentNullException.ThrowIfNull(read);
        LevelLocator<TContext, TNode> locate = provider.Locate ?? throw new ArgumentException("The level provider is not initialized.", nameof(provider));
        return new ResolutionStep<TContext, T>(provider.Level, context =>
        {
            TNode? node = locate(context);
            if (node is null)
            {
                return LevelResult<T>.Absent;
            }

            return read(node, out T? value) ? LevelResult<T>.Declared(value, node) : LevelResult<T>.Inherit(node);
        });
    }
}

/// <summary>
/// The inheritance chain of one property: the ordered levels that may declare it, strongest first, and the built-in default
/// (spec 01 section 6.3, FR-ARC-030). It is the only code path that computes inherited values.
/// </summary>
/// <typeparam name="TContext">The element whose property is resolved, for example a run or a shape.</typeparam>
/// <typeparam name="T">The type of the property; for a property group (a whole fill), the group.</typeparam>
/// <remarks>
/// <para>
/// Chains are declared once, as static fields of the owning area type, with static lambdas: resolving allocates nothing for
/// a value-type property, uses no reflection and generates no code, so it is NativeAOT and trimming safe. A chain is
/// immutable and may be used from several threads.
/// </para>
/// <para>
/// Resolution is pure: it reads the model and nothing else, so the same model version gives the same result
/// (deterministic output). <see cref="Resolve(TContext, ref StampedEffectiveValue{T}?)"/> caches the result in a field of
/// the element, stamped with the presentation version, so any mutation of the presentation invalidates it (FR-ARC-031).
/// </para>
/// </remarks>
internal sealed class ResolutionChain<TContext, T>
    where TContext : ModelNode
{
    private readonly ResolutionStep<TContext, T>[] _steps;
    private readonly T _builtInDefault;
    private readonly Func<TContext, T>? _builtInDefaultOf;

    /// <summary>Initializes a chain whose built-in default is a constant.</summary>
    /// <param name="property">The name of the property, used by explanations and diagnostics (for example <c>size</c>).</param>
    /// <param name="builtInDefault">The value when no level declares the property.</param>
    /// <param name="steps">The levels, strongest first. A level may appear more than once.</param>
    /// <exception cref="ArgumentException"><paramref name="property"/> is empty, or a step is not initialized.</exception>
    public ResolutionChain(string property, T builtInDefault, params ReadOnlySpan<ResolutionStep<TContext, T>> steps)
        : this(property, steps)
    {
        _builtInDefault = builtInDefault;
    }

    /// <summary>Initializes a chain whose built-in default depends on the element, for example on its placeholder type.</summary>
    /// <param name="property">The name of the property, used by explanations and diagnostics.</param>
    /// <param name="builtInDefault">Returns the value when no level declares the property.</param>
    /// <param name="steps">The levels, strongest first. A level may appear more than once.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builtInDefault"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="property"/> is empty, or a step is not initialized.</exception>
    public ResolutionChain(string property, Func<TContext, T> builtInDefault, params ReadOnlySpan<ResolutionStep<TContext, T>> steps)
        : this(property, steps)
    {
        ArgumentNullException.ThrowIfNull(builtInDefault);
        _builtInDefaultOf = builtInDefault;
    }

    private ResolutionChain(string property, ReadOnlySpan<ResolutionStep<TContext, T>> steps)
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        foreach (ResolutionStep<TContext, T> step in steps)
        {
            if (step.Lookup is null)
            {
                throw new ArgumentException("A step of the chain of '" + property + "' is not initialized.", nameof(steps));
            }
        }

        Property = property;
        _steps = steps.ToArray();
        _builtInDefault = default!;
    }

    /// <summary>Gets the name of the property, as explanations and diagnostics report it.</summary>
    public string Property { get; }

    /// <summary>Gets the levels of the chain, strongest first, without the built-in default, for explanations (T01.06.03).</summary>
    public ReadOnlySpan<ResolutionStep<TContext, T>> Steps => _steps;

    /// <summary>
    /// Walks the chain for <paramref name="context"/>: returns the value of the first level that declares the property,
    /// otherwise the built-in default with <see cref="SourceLevel.BuiltInDefault"/> and no source node.
    /// </summary>
    /// <param name="context">The element.</param>
    /// <returns>The effective value with its level and the node that declared it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public EffectiveValue<T> Resolve(TContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (ResolutionStep<TContext, T> step in _steps)
        {
            LevelResult<T> result = step.Lookup(context);
            if (result.IsDeclared)
            {
                return new EffectiveValue<T>(result.Value, step.Level, result.Node);
            }
        }

        T value = _builtInDefaultOf is null ? _builtInDefault : _builtInDefaultOf(context);
        return new EffectiveValue<T>(value, SourceLevel.BuiltInDefault, null);
    }

    /// <summary>
    /// Returns the cached effective value of <paramref name="context"/> when <paramref name="cache"/> was computed for the
    /// current version of its presentation; otherwise resolves it, stores it in <paramref name="cache"/> and returns it.
    /// </summary>
    /// <param name="context">The element.</param>
    /// <param name="cache">
    /// A field of the element that holds the last result for this chain. It is only ever replaced by a new immutable
    /// snapshot, so concurrent readers of an unmodified presentation are safe and, once one of them has published the
    /// result, none of them computes it again.
    /// </param>
    /// <returns>The effective value.</returns>
    /// <remarks>
    /// Any mutation of the presentation increments its version (FR-ARC-031), so a change at any level, in this element or
    /// in a layout, master or theme, invalidates the cache. A detached element has no version: it is resolved on every call
    /// and nothing is cached.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public EffectiveValue<T> Resolve(TContext context, ref StampedEffectiveValue<T>? cache)
    {
        ArgumentNullException.ThrowIfNull(context);
        var stamp = PresentationVersion.Find(context);
        if (stamp is null)
        {
            return Resolve(context);
        }

        // Read the version before resolving: a result is never stamped with a version newer than the model it read.
        long version = stamp.Current;
        StampedEffectiveValue<T>? cached = Volatile.Read(ref cache);
        if (cached is not null && cached.IsCurrent(stamp, version))
        {
            return cached.Value;
        }

        EffectiveValue<T> value = Resolve(context);
        Interlocked.CompareExchange(ref cache, new StampedEffectiveValue<T>(stamp, version, value), cached);
        return value;
    }
}

/// <summary>
/// An effective value stamped with the presentation version it was computed for: the immutable snapshot that
/// <see cref="ResolutionChain{TContext, T}.Resolve(TContext, ref StampedEffectiveValue{T}?)"/> publishes into a field of the
/// element.
/// </summary>
/// <typeparam name="T">The type of the property.</typeparam>
internal sealed class StampedEffectiveValue<T>
{
    // The stamp object, not only its number, identifies the presentation: two presentations can have the same version
    // number, and a node can move from one to the other.
    private readonly PresentationVersion _stamp;

    /// <summary>Initializes a stamped value.</summary>
    /// <param name="stamp">The version stamp of the presentation the value was computed in.</param>
    /// <param name="version">The version of that presentation when the value was computed.</param>
    /// <param name="value">The value.</param>
    internal StampedEffectiveValue(PresentationVersion stamp, long version, EffectiveValue<T> value)
    {
        _stamp = stamp;
        Version = version;
        Value = value;
    }

    /// <summary>Gets the presentation version the value was computed for.</summary>
    public long Version { get; }

    /// <summary>Gets the value.</summary>
    public EffectiveValue<T> Value { get; }

    /// <summary>Returns whether the value was computed for <paramref name="version"/> of the presentation of <paramref name="stamp"/>.</summary>
    /// <param name="stamp">The version stamp of the element's presentation now.</param>
    /// <param name="version">The current version.</param>
    /// <returns><see langword="true"/> when the value is still valid.</returns>
    internal bool IsCurrent(PresentationVersion stamp, long version)
    {
        return ReferenceEquals(_stamp, stamp) && Version == version;
    }
}

/// <summary>Builds <see cref="ResolutionChain{TContext, T}"/> instances from the level providers of an area chapter.</summary>
internal static class ResolutionChain
{
    /// <summary>
    /// Returns the chain that reads <paramref name="read"/> at each of <paramref name="levels"/> in order, then falls back
    /// to <paramref name="builtInDefault"/>.
    /// </summary>
    /// <typeparam name="TContext">The element whose property is resolved.</typeparam>
    /// <typeparam name="TNode">The node type that holds the declarations at every level.</typeparam>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="property">The name of the property.</param>
    /// <param name="levels">The levels of the family, strongest first.</param>
    /// <param name="read">Reads the declared value from a node of any level.</param>
    /// <param name="builtInDefault">The value when no level declares the property.</param>
    /// <returns>The chain.</returns>
    public static ResolutionChain<TContext, T> Create<TContext, TNode, T>(
        string property,
        ReadOnlySpan<LevelProvider<TContext, TNode>> levels,
        DeclaredValueReader<TNode, T> read,
        T builtInDefault)
        where TContext : ModelNode
        where TNode : ModelNode
    {
        ArgumentNullException.ThrowIfNull(read);
        var steps = new ResolutionStep<TContext, T>[levels.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            steps[i] = ResolutionStep<TContext, T>.FromLevel(levels[i], read);
        }

        return new ResolutionChain<TContext, T>(property, builtInDefault, steps);
    }

    /// <summary>
    /// Returns a reader for a declared property of value type stored as <see cref="Nullable{T}"/>, where
    /// <see langword="null"/> means "inherit" (spec 01 section 6.2).
    /// </summary>
    /// <typeparam name="TNode">The node type.</typeparam>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="read">Returns the declared value, or <see langword="null"/> when the node does not declare it.</param>
    /// <returns>The reader.</returns>
    public static DeclaredValueReader<TNode, T> Nullable<TNode, T>(Func<TNode, T?> read)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(read);
        return (TNode node, out T value) =>
        {
            T? declared = read(node);
            value = declared.GetValueOrDefault();
            return declared.HasValue;
        };
    }

    /// <summary>
    /// Returns a reader for a declared property of reference type, where <see langword="null"/> means "inherit" (spec 01
    /// section 6.2). Properties whose effective value may itself be absent use a <see cref="DeclaredValueReader{TNode, T}"/>
    /// that tells "declared as none" from "not declared".
    /// </summary>
    /// <typeparam name="TNode">The node type.</typeparam>
    /// <typeparam name="T">The type of the property.</typeparam>
    /// <param name="read">Returns the declared value, or <see langword="null"/> when the node does not declare it.</param>
    /// <returns>The reader.</returns>
    public static DeclaredValueReader<TNode, T> Reference<TNode, T>(Func<TNode, T?> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);
        return (TNode node, [MaybeNullWhen(false)] out T value) =>
        {
            value = read(node);
            return value is not null;
        };
    }
}
