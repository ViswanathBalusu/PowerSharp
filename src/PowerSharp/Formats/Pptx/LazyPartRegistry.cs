// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a parser of a lazy part gets to work with: the part, its place in the part graph and the operation that loads the presentation.</summary>
/// <remarks>
/// The context belongs to one part and is the same object for every call of its parser. It carries the operation scope of the load, so a parser reports
/// to the diagnostics of the load, honours its limits and its cancellation, and may read the part and the parts it relates to.
/// </remarks>
internal sealed class LazyPartContext
{
    internal LazyPartContext(DispatchedPart part, OperationScope scope, BlobStore blobs)
    {
        Part = part;
        Scope = scope;
        Blobs = blobs;
    }

    /// <summary>Gets the dispatched part: its node in the part graph, its row of the part table and what decided the row.</summary>
    public DispatchedPart Part { get; }

    /// <summary>Gets the part of the package.</summary>
    public OpcPart OpcPart => Part.Node.Part;

    /// <summary>Gets the name of the part.</summary>
    public PartName Name => Part.Node.Name;

    /// <summary>Gets the kind of the part.</summary>
    public PartKind Kind => Part.Kind;

    /// <summary>Gets the operation scope of the load: limits, diagnostics, cancellation and registration of streams.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the reporter of the operation.</summary>
    public DiagnosticsReporter Diagnostics => Scope.Diagnostics;

    /// <summary>Gets the blob store of the presentation, for a parser that registers binary content it finds (an embedded workbook, for example).</summary>
    public BlobStore Blobs { get; }

    /// <summary>Opens the content of the part: a new forward-only stream that is bounded by the limits of the operation (<see cref="OpcPart.OpenRead"/>).</summary>
    /// <returns>The stream; the caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The package was disposed or its operation has ended.</exception>
    public Stream OpenRead()
    {
        return OpcPart.OpenRead();
    }
}

/// <summary>
/// A part that is parsed when somebody first asks for it (spec 21 section 6.1 and FR-PPTX-029). The handle is made by
/// <see cref="LazyPartRegistry.Attach(DispatchedPart)"/> while the part graph is loaded; it reads nothing until <see cref="Value"/> or
/// <see cref="Get{T}"/> is called.
/// </summary>
/// <remarks>
/// <para>
/// The parser of the part's kind runs once. When several threads ask for the value at the same time, one runs the parser and the others wait for its
/// result, so the part is parsed once and every caller gets the same object. A parser that fails (it throws) leaves the part not parsed, and the next
/// access runs it again; a parser must not ask for the value of its own part.
/// </para>
/// <para>
/// The parser reads through the package and the operation scope of the load. Asking for the value after that operation has ended therefore fails with
/// <see cref="ObjectDisposedException"/> unless the loader keeps the operation open: what "access" means for each kind, and how long the loader keeps
/// the package, is decided by the chapter that owns the kind (FR-PPTX-029).
/// </para>
/// </remarks>
internal sealed class LazyPart
{
    private readonly Lock _gate = new();
    private readonly LazyPartRegistry _registry;
    private readonly Func<LazyPartContext, object> _parser;
    private readonly LazyPartContext _context;
    private object? _value;
    private bool _parsing;

    internal LazyPart(LazyPartRegistry registry, LazyPartContext context, Type valueType, Func<LazyPartContext, object> parser)
    {
        _registry = registry;
        _context = context;
        ValueType = valueType;
        _parser = parser;
    }

    /// <summary>Gets the dispatched part.</summary>
    public DispatchedPart Part => _context.Part;

    /// <summary>Gets the name of the part.</summary>
    public PartName Name => _context.Name;

    /// <summary>Gets the kind of the part.</summary>
    public PartKind Kind => _context.Kind;

    /// <summary>Gets the type of the value that the parser of the kind produces.</summary>
    public Type ValueType { get; }

    /// <summary>Gets a value indicating whether the part was parsed already.</summary>
    public bool IsParsed => Volatile.Read(ref _value) is not null;

    /// <summary>Gets the parsed value, running the parser on the first access.</summary>
    /// <exception cref="InvalidOperationException">The parser asked for the value of its own part, or returned <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The package or its operation has ended before the part was parsed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public object Value => Volatile.Read(ref _value) ?? Parse();

    /// <summary>Gets the parsed value as a type, running the parser on the first access.</summary>
    /// <typeparam name="T">The type that the parser of the kind produces, or one that it derives from.</typeparam>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidCastException">The parsed value is not a <typeparamref name="T"/>.</exception>
    /// <inheritdoc cref="Value" path="/exception"/>
    public T Get<T>()
        where T : class
    {
        if (!typeof(T).IsAssignableFrom(ValueType))
        {
            throw new InvalidCastException("The parser of " + Kind + " produces " + ValueType.Name + ", not " + typeof(T).Name + ".");
        }

        return (T)Value;
    }

    /// <summary>Gets the value when the part was parsed already, without running the parser.</summary>
    /// <param name="value">The value, or <see langword="null"/> when the part was not parsed.</param>
    /// <returns><see langword="true"/> when the part was parsed.</returns>
    public bool TryGetParsed(out object? value)
    {
        value = Volatile.Read(ref _value);
        return value is not null;
    }

    private object Parse()
    {
        lock (_gate)
        {
            if (_value is { } parsed)
            {
                return parsed;
            }

            if (_parsing)
            {
                throw new InvalidOperationException("The parser of " + Name.Value + " asked for the value of its own part.");
            }

            _context.Scope.Cancellation.ThrowIfCancellationRequested();
            _parsing = true;
            try
            {
                object result = _parser(_context)
                    ?? throw new InvalidOperationException("The parser of " + Kind + " returned no value for " + Name.Value + ".");
                Volatile.Write(ref _value, result);
                _registry.CountParsed();
                return result;
            }
            finally
            {
                _parsing = false;
            }
        }
    }
}

/// <summary>
/// The lazy-part registry (spec 21 section 6.1, FR-PPTX-029): the area chapters register a parser for each part kind that they parse on first access (the
/// charts of chapter 16, the SmartArt parts of chapter 18, the embedded workbooks), and the loader attaches the dispatched parts of the part graph to it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registering.</b> <see cref="Register{T}"/> binds a parser to a <see cref="PartKind"/>; a kind has one parser, and registering it twice is an error, so
/// two chapters cannot claim one kind by accident. <see cref="SpecifiedKinds"/> lists the kinds that FR-PPTX-029 names (chart, SmartArt and embedded
/// workbook parts), which the registry does not enforce: a chapter registers the kinds it owns.
/// </para>
/// <para>
/// <b>Attaching.</b> <see cref="Attach(DispatchedPart)"/> makes the handle of a part whose kind has a parser and returns <see langword="null"/> for any other
/// part, which the loader reads eagerly or registers as a binary part (<see cref="BinaryPartRegistrar"/>). It reads nothing: a part is parsed when
/// <see cref="LazyPart.Value"/> is first asked for, once, also when several threads ask at the same time. A part that was attached already gives its first
/// handle again, so a part is never parsed twice through two handles.
/// </para>
/// <para>
/// <b>Reporting.</b> <see cref="Parts"/> lists the handles in the order in which they were attached, and <see cref="ParsedCount"/> says how many were
/// parsed since: the lazy parts of the load report (FR-PPTX-242). The members are thread-safe.
/// </para>
/// </remarks>
internal sealed class LazyPartRegistry
{
    private readonly Lock _gate = new();
    private readonly OperationScope _scope;
    private readonly BlobStore _blobs;
    private readonly Dictionary<PartKind, Registration> _registrations = [];
    private readonly Dictionary<PartName, LazyPart> _byName = [];
    private readonly List<LazyPart> _parts = [];
    private int _parsedCount;

    /// <summary>Initializes an empty registry for one load.</summary>
    /// <param name="scope">The operation of the load, which the parsers report to and read in.</param>
    /// <param name="blobs">The blob store of the presentation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public LazyPartRegistry(OperationScope scope, BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(blobs);
        _scope = scope;
        _blobs = blobs;
    }

    /// <summary>
    /// Gets the part kinds that FR-PPTX-029 says are parsed on first access: the charts, the SmartArt parts and the embedded packages that hold workbooks.
    /// </summary>
    public static ImmutableArray<PartKind> SpecifiedKinds { get; } =
    [
        PartKind.Chart,
        PartKind.ChartEx,
        PartKind.DiagramData,
        PartKind.DiagramLayout,
        PartKind.DiagramQuickStyle,
        PartKind.DiagramColors,
        PartKind.DiagramDrawing,
        PartKind.EmbeddedPackage,
    ];

    /// <summary>Gets the handles of the lazy parts in the order in which they were attached.</summary>
    public ImmutableArray<LazyPart> Parts
    {
        get
        {
            lock (_gate)
            {
                return [.. _parts];
            }
        }
    }

    /// <summary>Gets the number of lazy parts that were parsed so far.</summary>
    public int ParsedCount => Volatile.Read(ref _parsedCount);

    /// <summary>Registers the parser of a part kind.</summary>
    /// <typeparam name="T">The type of the value that the parser produces.</typeparam>
    /// <param name="kind">The kind.</param>
    /// <param name="parser">The parser, which runs on the first access to a part of the kind and must not return <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parser"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="PartKind"/>.</exception>
    /// <exception cref="InvalidOperationException">The kind has a parser already.</exception>
    public void Register<T>(PartKind kind, Func<LazyPartContext, T> parser)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(parser);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a part kind.");
        }

        lock (_gate)
        {
            if (!_registrations.TryAdd(kind, new Registration(typeof(T), context => parser(context))))
            {
                throw new InvalidOperationException("The part kind " + kind + " has a lazy parser already.");
            }
        }
    }

    /// <summary>Tells whether a part kind has a parser.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> when a parser was registered for the kind.</returns>
    public bool IsRegistered(PartKind kind)
    {
        lock (_gate)
        {
            return _registrations.ContainsKey(kind);
        }
    }

    /// <summary>Makes the lazy handle of a part, without reading the part.</summary>
    /// <param name="part">A dispatched part of the part graph that the registry is used with.</param>
    /// <returns>The handle; the first one when the part was attached before; <see langword="null"/> when the kind of the part has no parser.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public LazyPart? Attach(DispatchedPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        lock (_gate)
        {
            if (!_registrations.TryGetValue(part.Kind, out Registration? registration))
            {
                return null;
            }

            if (_byName.TryGetValue(part.Node.Name, out LazyPart? existing))
            {
                return existing;
            }

            var handle = new LazyPart(this, new LazyPartContext(part, _scope, _blobs), registration.ValueType, registration.Parser);
            _byName.Add(part.Node.Name, handle);
            _parts.Add(handle);
            return handle;
        }
    }

    /// <summary>Attaches every part of a list whose kind has a parser, in the order of the list.</summary>
    /// <param name="parts">The dispatched parts, for example the result of <see cref="PartDispatcher.DispatchAll"/>.</param>
    /// <returns>The handles of the parts that were attached or were attached before, in the order of the list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public ImmutableArray<LazyPart> AttachAll(IEnumerable<DispatchedPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint();
        ImmutableArray<LazyPart>.Builder attached = ImmutableArray.CreateBuilder<LazyPart>();
        foreach (DispatchedPart part in parts)
        {
            checkpoint.Tick();
            if (Attach(part) is { } handle)
            {
                attached.Add(handle);
            }
        }

        return attached.ToImmutable();
    }

    /// <summary>Finds the handle of an attached part.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="part">The handle, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part was attached.</returns>
    public bool TryGet(PartName name, out LazyPart? part)
    {
        lock (_gate)
        {
            return _byName.TryGetValue(name, out part);
        }
    }

    internal void CountParsed()
    {
        Interlocked.Increment(ref _parsedCount);
    }

    private sealed record Registration(Type ValueType, Func<LazyPartContext, object> Parser);
}
