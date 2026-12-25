// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Building;

// The sub-list half of DisplayListBuilder (T03.02.04, FR-DLS-015). A builder that records a sub-list is a DisplayListBuilder too, so
// that code which records content (scene construction, metafile interpretation, effects) takes one builder type whether it draws
// on the page or into reusable content.
public sealed partial class DisplayListBuilder
{
    private readonly bool _isSubList;
    private bool _finished;

    // Creates the builder of a sub-list: it records its own commands and payloads and shares the resource tables of its parent.
    private DisplayListBuilder(DisplayListBuilder parent)
    {
        PageSize = parent.PageSize;
        Info = parent.Info;
        Diagnostics = parent.Diagnostics;
        _limits = parent._limits;
        _resources = parent._resources;
        _isSubList = true;
        ColorFilter = parent.ColorFilter;
        StructureViolation = parent.StructureViolation;
    }

    /// <summary>
    /// Gets a value that tells whether this builder records a sub-list, created by <see cref="BeginSubList"/>, instead of a page.
    /// </summary>
    public bool IsSubList => _isSubList;

    // When set, on a sub-list builder and those begun from it, a tag or an element annotation is noted: content that must add no structure (FR-SCN-433).
    internal System.Runtime.CompilerServices.StrongBox<bool>? StructureViolation { get; set; }

    /// <summary>
    /// Starts a sub-list: a reusable run of commands that <see cref="DrawList"/>, a pattern paint or a soft mask draws by ID
    /// (FR-DLS-015).
    /// </summary>
    /// <returns>
    /// A builder for the content of the sub-list. It has its own commands, scopes and current transform (the identity), and shares
    /// the resource tables of this builder, so a path or paint added through either is one resource with one ID. Finish it with
    /// <see cref="EndSubList"/>.
    /// </returns>
    /// <remarks>
    /// <para>
    /// A sub-list has no ID until <see cref="EndSubList"/> returns it, so content that refers to an unfinished sub-list cannot be
    /// written: a sub-list cannot draw itself or one that contains it, and the sub-lists form no cycle. A sub-list builder that is
    /// dropped without <see cref="EndSubList"/> leaves no commands behind, which lets a contributor record a frame and discard it on
    /// failure; the resources it added stay in the tables.
    /// </para>
    /// <para>Sub-lists nest: <see cref="BeginSubList"/> can be called on a sub-list builder.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">This builder already finished its sub-list.</exception>
    public DisplayListBuilder BeginSubList()
    {
        EnsureRecording();
        return new DisplayListBuilder(this);
    }

    /// <summary>Finishes the sub-list that this builder records and adds it to the resources of the page.</summary>
    /// <returns>
    /// The ID that <see cref="DrawList"/>, <see cref="Paints.PatternPaint.FromSubList(SubListId, PowerSharp.Primitives.Geometry.RectangleF, System.Numerics.Matrix3x2?)"/>
    /// and <see cref="Layers.SoftMask"/> take. IDs are assigned in the order that sub-lists are finished, so a sub-list always has a
    /// higher ID than the sub-lists it refers to.
    /// </returns>
    /// <remarks>
    /// The sub-list is stored once however many commands draw it. The builder cannot record anything afterwards.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// This builder does not record a sub-list (<see cref="IsSubList"/> is <see langword="false"/>); the sub-list was already
    /// finished; a scope is still open (the message lists the open scopes innermost first); or the page of the parent builder was
    /// built in the meantime.
    /// </exception>
    public SubListId EndSubList()
    {
        if (!_isSubList)
        {
            throw new InvalidOperationException("EndSubList finishes the builder that BeginSubList returned; this builder records the page, which Build finishes.");
        }

        EnsureRecording();
        if (_scopes.Count != 0)
        {
            throw new InvalidOperationException("The sub-list cannot be finished: " + _scopes.DescribeOpenScopes());
        }

        if (_resources.IsClosed)
        {
            throw new InvalidOperationException("The sub-list cannot be finished: the page it belongs to was already built.");
        }

        var subList = new SubList(_commands.ToArray(), _payloads.Build(), _depthBelow + 1);
        SubListId id = _resources.AddSubList(subList, _bounds.Total);
        _resources.AddDropped(_noOps.Dropped);
        _finished = true;
        _commands.Clear();
        _payloads.Clear();
        _bounds.Clear();
        _noOps.Reset();
        return id;
    }

    // Every method that records something calls this first; a finished sub-list builder records nothing more.
    private void EnsureRecording()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The sub-list was already finished by EndSubList; start another with BeginSubList.");
        }

        EnsureNotPooled();
    }
}
