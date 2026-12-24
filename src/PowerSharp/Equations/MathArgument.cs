// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// An argument of a structure: an ordered list of nodes with an optional size (<c>m:e</c>, <c>m:num</c>, <c>m:den</c>, <c>m:sub</c>,
/// <c>m:sup</c>, <c>m:deg</c>, <c>m:lim</c>, <c>m:fName</c>, <c>CT_OMathArg</c> of ECMA-376-1 section 22.1.2.4; spec 19 section 3.3,
/// FR-MTH-004, FR-MTH-005, FR-MTH-074).
/// </summary>
/// <remarks>
/// <para>
/// A structure owns exactly its arguments from its creation, never replaces them and never exposes a null one (spec 19 section
/// 3.2 invariant 1); an argument may be empty. Its <see cref="Nodes"/> follow single ownership: adding a node that already has an
/// owner throws <see cref="InvalidOperationException"/> naming it. Every call that changes the argument records one change and marks
/// the text body that holds it layout-dirty (FR-MTH-010).
/// </para>
/// </remarks>
public sealed class MathArgument : ModelNode
{
    /// <summary>The smallest value of <see cref="ArgumentSize"/> (<c>ST_Integer2</c>).</summary>
    public const int MinimumArgumentSize = -2;

    /// <summary>The largest value of <see cref="ArgumentSize"/> (<c>ST_Integer2</c>).</summary>
    public const int MaximumArgumentSize = 2;

    private readonly MathNodeList _nodes;
    private int? _argumentSize;
    private string? _argumentSizeToken;
    private RunProperties? _controlProperties;

    /// <summary>Initializes a detached, empty argument that declares no size. Structures create their arguments with it.</summary>
    internal MathArgument()
    {
        _nodes = new MathNodeList(this);
    }

    /// <summary>Gets the nodes of the argument in document order.</summary>
    public IReadOnlyList<MathNode> Nodes => _nodes;

    /// <summary>
    /// Gets or sets the declared size of the argument (<c>m:argPr/m:argSz</c>), from -2 to 2: how many levels smaller or larger the
    /// argument is set than its context. <see langword="null"/> declares none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside -2 to 2; nothing changes.</exception>
    public int? ArgumentSize
    {
        get => _argumentSize;
        set
        {
            if (value is { } size && (size < MinimumArgumentSize || size > MaximumArgumentSize))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    size,
                    "The size of a math argument (m:argSz) is " + MinimumArgumentSize + " to " + MaximumArgumentSize + ".");
            }

            if (EqualityComparer<int?>.Default.Equals(_argumentSize, value))
            {
                return;
            }

            // An edit: the token that a file held for a value outside the range no longer stands for the size (SR-MTH-056).
            if (_argumentSizeToken is not null)
            {
                ModelProperty.WillSet(this, ref _argumentSizeToken);
                _argumentSizeToken = null;
            }

            _ = ModelProperty.Set(this, ref _argumentSize, value);
        }
    }

    /// <summary>Gets <see cref="ArgumentSize"/> when declared, otherwise the default 0: the argument has the size of its context.</summary>
    public int EffectiveArgumentSize => _argumentSize ?? MathDefaults.ArgumentSize;

    /// <summary>
    /// Gets the control properties of the argument (the trailing <c>m:ctrlPr</c>, SR-MTH-037): the DrawingML character formatting of
    /// the argument's end mark (FR-MTH-006). They are created, declaring nothing, the first time they are read.
    /// </summary>
    public RunProperties ControlProperties
    {
        get
        {
            RunProperties? existing = Volatile.Read(ref _controlProperties);
            if (existing is not null)
            {
                return existing;
            }

            // The loser of a race discards its instance, which is attached to this argument but referenced by nothing else.
            RunProperties created = Adopt(new RunProperties());
            return Interlocked.CompareExchange(ref _controlProperties, created, null) ?? created;
        }
    }

    /// <summary>
    /// Gets the <c>m:val</c> of <c>m:argSz</c> as the file held it when that value was outside -2 to 2 and was clamped into <see cref="ArgumentSize"/> (SR-MTH-056), or
    /// <see langword="null"/>. For writers, which write it back while the size is unedited; setting <see cref="ArgumentSize"/> to another value drops it.
    /// </summary>
    internal string? ArgumentSizeToken => _argumentSizeToken;

    /// <summary>Gets the control properties if they were created, without creating them; for writers, which write <c>m:ctrlPr</c> only for an argument that has them.</summary>
    internal RunProperties? ControlPropertiesOrNull => Volatile.Read(ref _controlProperties);

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathArgument";

    /// <summary>Appends a detached node.</summary>
    /// <param name="node">The node; it must have no owner, for example because it was built or cloned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="node"/> already has an owner (the message names it) or contains this argument. Nothing changes.
    /// </exception>
    public void Add(MathNode node)
    {
        _nodes.Add(node);
    }

    /// <summary>Inserts a detached node at <paramref name="index"/>; the nodes from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to the number of nodes inclusive.</param>
    /// <param name="node">The node; it must have no owner.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of nodes.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="node"/> already has an owner (the message names it) or contains this argument. Nothing changes.
    /// </exception>
    public void Insert(int index, MathNode node)
    {
        _nodes.Insert(index, node);
    }

    /// <summary>Removes the node at <paramref name="index"/>; it is detached and keeps its content.</summary>
    /// <param name="index">The position of the node.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of nodes.</exception>
    public void RemoveAt(int index)
    {
        _nodes.RemoveAt(index);
    }

    /// <summary>Removes every node. Clearing an empty argument changes nothing.</summary>
    public void Clear()
    {
        _nodes.Clear();
    }

    /// <summary>
    /// Creates a detached deep copy of the argument: its size, a clone of every node and the preserved content (FR-MTH-009). The copy
    /// has no owner; a structure's clone copies each of its arguments into the arguments of the new structure.
    /// </summary>
    /// <returns>The copy.</returns>
    public MathArgument Clone()
    {
        var copy = new MathArgument();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Appends a node to an argument that a reader fills and that no equation holds yet (<see cref="MathNodeList.AddForRead"/>).</summary>
    /// <param name="node">The node.</param>
    internal void AddForRead(MathNode node)
    {
        _nodes.AddForRead(node);
    }

    /// <summary>
    /// Copies the size, a clone of every node and the preserved content of <paramref name="source"/> into this argument. For the clone of
    /// a structure, whose arguments are created with it: the argument must be empty and outside any presentation, so that nothing is recorded.
    /// </summary>
    /// <param name="source">The argument to copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This argument is part of a presentation or holds nodes.</exception>
    internal void CopyFrom(MathArgument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (Presentation is not null || _nodes.Count > 0)
        {
            throw new InvalidOperationException("CopyFrom fills an empty argument outside any presentation; this one is part of one or holds nodes.");
        }

        _argumentSize = source._argumentSize;
        _argumentSizeToken = source._argumentSizeToken;
        if (Volatile.Read(ref source._controlProperties) is { } sourceProperties)
        {
            _controlProperties = Adopt(sourceProperties.Clone());
        }

        _nodes.AppendClonesOf(source._nodes);
        MathCloning.CopyPreserved(source, this);
    }

    /// <summary>
    /// Sets <see cref="ArgumentSize"/> to the value that a file declares, keeping the token of a value that was outside the range and clamped (SR-MTH-056). For readers, on an
    /// argument that is outside any presentation.
    /// </summary>
    /// <param name="size">The size, from -2 to 2.</param>
    /// <param name="originalToken">The <c>m:val</c> as the file held it when <paramref name="size"/> is its clamped value, otherwise <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is outside -2 to 2.</exception>
    internal void SetArgumentSizeFromFile(int size, string? originalToken)
    {
        ArgumentSize = size;
        if (!string.Equals(_argumentSizeToken, originalToken, StringComparison.Ordinal))
        {
            ModelProperty.WillSet(this, ref _argumentSizeToken);
            _argumentSizeToken = originalToken;
        }
    }

    /// <summary>Marks the text body that holds the argument layout-dirty before a change is recorded (FR-MTH-010).</summary>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }
}
