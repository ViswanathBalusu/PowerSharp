// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Collects the fields one <see cref="IDeckViewContributor"/> adds to one <see cref="DeckView"/> node (spec 38 section 5.1, FR-AIX-110).
/// The describe pipeline hands it to <see cref="IDeckViewContributor.Contribute(object, DeckViewNodeBuilder)"/>; it is valid only until
/// that call returns.
/// </summary>
/// <remarks>
/// <para>
/// The builder accepts only the fields the current contributor declared in <see cref="IDeckViewContributor.Fields"/>. A field whose
/// <see cref="DeckViewField.Level"/> is above <see cref="Detail"/> is checked and then dropped, and the call returns
/// <see langword="false"/>; <see cref="Includes(DeckViewField)"/> lets a contributor skip computing it. Each field is written at most once
/// per node; the order of the calls does not matter, because the node orders its fields itself (see <see cref="DeckViewNode"/>).
/// </para>
/// <para>
/// Misuse is a programming error of the contributor and throws: an undeclared field, a field written twice, document text in a
/// <see cref="DeckViewFieldKind.Value"/> field, a value in a child-node field or the reverse, a child without a ref, or a child that
/// contains its own ancestor.
/// </para>
/// </remarks>
public sealed class DeckViewNodeBuilder
{
    private readonly DeckViewContributors.DescribeRun _run;
    private DeckViewContributors.Draft? _draft;
    private DeckViewContributors.Registration? _registration;

    /// <summary>Creates the builder of one describe run.</summary>
    /// <param name="run">The run.</param>
    internal DeckViewNodeBuilder(DeckViewContributors.DescribeRun run)
    {
        _run = run;
    }

    /// <summary>Gets the requested detail level.</summary>
    public DetailLevel Detail => _run.Detail;

    /// <summary>
    /// Gets the options of the describe call, so that a contributor can honour the content filters that act on values rather than on child
    /// nodes: <see cref="DescribeOptions.IncludeNotes"/> for notes text, <see cref="DescribeOptions.IncludeHidden"/> for text taken from
    /// hidden slides (FR-AIX-111). Child nodes that the filters leave out are dropped by <see cref="AddChild(DeckViewField, object)"/> already.
    /// </summary>
    public DescribeOptions Options => _run.Options;

    /// <summary>Gets the canonical ref of the node being described.</summary>
    /// <exception cref="InvalidOperationException">The builder is used after the contributor returned.</exception>
    public ElementRef Ref => Active().Ref;

    /// <summary>Tells whether a declared field appears at the requested detail level, so that a contributor can skip computing it.</summary>
    /// <param name="field">A field the current contributor declared.</param>
    /// <returns><see langword="true"/> when <see cref="DeckViewField.Level"/> is at most <see cref="Detail"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The current contributor did not declare <paramref name="field"/>.</exception>
    /// <exception cref="InvalidOperationException">The builder is used after the contributor returned.</exception>
    public bool Includes(DeckViewField field)
    {
        _ = Active();
        CheckDeclared(field);
        return field.Level <= _run.Detail;
    }

    /// <summary>Writes a value field.</summary>
    /// <param name="field">A <see cref="DeckViewFieldKind.Value"/> or <see cref="DeckViewFieldKind.DocumentText"/> field the current contributor declared.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the field was written; <see langword="false"/> when its level is above <see cref="Detail"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The field is undeclared or holds child nodes, the value holds a node, or the value holds document text and the field is a
    /// <see cref="DeckViewFieldKind.Value"/> field.
    /// </exception>
    /// <exception cref="InvalidOperationException">The field was already written for this node, or the builder is used after the contributor returned.</exception>
    public bool Set(DeckViewField field, DeckViewValue value)
    {
        DeckViewContributors.Draft draft = Active();
        CheckDeclared(field);
        ArgumentNullException.ThrowIfNull(value);
        if (field.HoldsNodes)
        {
            throw new ArgumentException("The field \"" + field.Name + "\" holds child nodes; add them with AddChild.", nameof(field));
        }

        if (value.ContainsNode)
        {
            throw new ArgumentException("A DeckView node is added with AddChild, never inside the value of the field \"" + field.Name + "\".", nameof(value));
        }

        if (field.Kind == DeckViewFieldKind.Value && value.ContainsDocumentText)
        {
            throw new ArgumentException(
                "The field \"" + field.Name + "\" is declared as DeckViewFieldKind.Value and cannot hold document text; declare it as DocumentText (spec 38 section 5.4).",
                nameof(value));
        }

        if (field.Level > _run.Detail)
        {
            return false;
        }

        if (draft.Find(field) is not null)
        {
            throw AlreadyWritten(field);
        }

        draft.Entries.Add(new DeckViewContributors.DraftEntry(field, _run.Owner.OrdinalOf(field), value));
        return true;
    }

    /// <summary>Adds a child node whose ref the registered step resolvers give (<see cref="RefResolver.TryOf(object?, out ElementRef?)"/>).</summary>
    /// <param name="field">A <see cref="DeckViewFieldKind.Node"/> or <see cref="DeckViewFieldKind.Nodes"/> field the current contributor declared.</param>
    /// <param name="node">The model node; the contributors registered for its type describe it.</param>
    /// <returns>
    /// <see langword="true"/> when the child was added; <see langword="false"/> when the field's level is above <see cref="Detail"/> or the
    /// describe options leave the child out (scope, notes and hidden filters).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> or <paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The field is undeclared or does not hold child nodes.</exception>
    /// <exception cref="InvalidOperationException">
    /// The node has no canonical ref, it is the node being described or one of its ancestors, a <see cref="DeckViewFieldKind.Node"/> field
    /// already has its child, or the builder is used after the contributor returned.
    /// </exception>
    public bool AddChild(DeckViewField field, object node)
    {
        return AddChildCore(field, node, null);
    }

    /// <summary>Adds a child node with a ref the contributor computed, for an element the step resolvers do not address by type.</summary>
    /// <param name="field">A <see cref="DeckViewFieldKind.Node"/> or <see cref="DeckViewFieldKind.Nodes"/> field the current contributor declared.</param>
    /// <param name="node">The node; the contributors registered for its type describe it.</param>
    /// <param name="reference">The canonical ref of the node.</param>
    /// <returns>See <see cref="AddChild(DeckViewField, object)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="field"/>, <paramref name="node"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The field is undeclared or does not hold child nodes.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="AddChild(DeckViewField, object)"/>.</exception>
    public bool AddChild(DeckViewField field, object node, ElementRef reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return AddChildCore(field, node, reference);
    }

    /// <summary>
    /// Adds child nodes in sequence order to a <see cref="DeckViewFieldKind.Nodes"/> field and writes the field even when no child is added,
    /// as an empty array.
    /// </summary>
    /// <param name="field">A <see cref="DeckViewFieldKind.Nodes"/> field the current contributor declared.</param>
    /// <param name="nodes">The model nodes.</param>
    /// <returns><see langword="true"/> when the field was written; <see langword="false"/> when its level is above <see cref="Detail"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> or <paramref name="nodes"/> is <see langword="null"/>, or a node is.</exception>
    /// <exception cref="ArgumentException">The field is undeclared or is not a <see cref="DeckViewFieldKind.Nodes"/> field.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="AddChild(DeckViewField, object)"/>.</exception>
    public bool AddChildren(DeckViewField field, IEnumerable<object> nodes)
    {
        DeckViewContributors.Draft draft = Active();
        CheckDeclared(field);
        ArgumentNullException.ThrowIfNull(nodes);
        if (field.Kind != DeckViewFieldKind.Nodes)
        {
            throw new ArgumentException("AddChildren writes a field of kind Nodes; \"" + field.Name + "\" is of kind " + field.Kind.ToString() + ".", nameof(field));
        }

        if (field.Level > _run.Detail)
        {
            return false;
        }

        _ = EntryFor(draft, field);
        foreach (object node in nodes)
        {
            _ = AddChildCore(field, node, null);
        }

        return true;
    }

    /// <summary>Whether the scope and the switches of the options keep a node, for a value that stands for the node without being one.</summary>
    /// <param name="node">The node.</param>
    /// <param name="reference">Its ref.</param>
    /// <returns><see langword="true"/> when the output covers the node.</returns>
    internal bool Keeps(object node, ElementRef reference)
    {
        return _run.Includes(node, reference);
    }

    /// <summary>Gives the canonical ref of another model node, for example the layout a slide uses, through the registered step resolvers.</summary>
    /// <param name="node">The node.</param>
    /// <param name="reference">The ref, or <see langword="null"/> when the node has none.</param>
    /// <returns><see langword="true"/> when the node has a canonical ref.</returns>
    public bool TryGetRef(object? node, [NotNullWhen(true)] out ElementRef? reference)
    {
        return _run.Resolver.TryOf(node, out reference);
    }

    /// <summary>Binds the builder to a node and a contributor before the contributor runs.</summary>
    /// <param name="draft">The node being described.</param>
    /// <param name="registration">The contributor.</param>
    internal void Begin(DeckViewContributors.Draft draft, DeckViewContributors.Registration registration)
    {
        _draft = draft;
        _registration = registration;
    }

    /// <summary>Unbinds the builder after the contributor returned or threw.</summary>
    internal void End()
    {
        _draft = null;
        _registration = null;
    }

    private static InvalidOperationException AlreadyWritten(DeckViewField field)
    {
        return new InvalidOperationException("The field \"" + field.Name + "\" was already written for this node; each field is written once.");
    }

    private static DeckViewContributors.DraftEntry EntryFor(DeckViewContributors.Draft draft, DeckViewField field)
    {
        DeckViewContributors.DraftEntry? entry = draft.Find(field);
        if (entry is null)
        {
            entry = new DeckViewContributors.DraftEntry(field, draft.Run.Owner.OrdinalOf(field), null);
            draft.Entries.Add(entry);
        }

        return entry;
    }

    private bool AddChildCore(DeckViewField field, object node, ElementRef? reference)
    {
        DeckViewContributors.Draft draft = Active();
        CheckDeclared(field);
        ArgumentNullException.ThrowIfNull(node);
        if (!field.HoldsNodes)
        {
            throw new ArgumentException("The field \"" + field.Name + "\" holds a value; write it with Set.", nameof(field));
        }

        if (field.Level > _run.Detail)
        {
            return false;
        }

        if (reference is null && !_run.Resolver.TryOf(node, out reference))
        {
            throw new InvalidOperationException(
                "A " + node.GetType().Name + " added to the field \"" + field.Name
                    + "\" has no canonical ref; register a step resolver that addresses it or pass its ref (spec 38 section 5.1: every node carries a ref).");
        }

        // Only a node that this run has met before can be an ancestor, so the walk is skipped for all others; it would make deep trees quadratic.
        for (DeckViewContributors.Draft? ancestor = draft.Run.HasMet(node) ? draft : null; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor.Source, node))
            {
                throw new InvalidOperationException(
                    "The " + node.GetType().Name + " " + reference + " added to the field \"" + field.Name + "\" is the node being described or one of its ancestors.");
            }
        }

        if (!_run.Includes(node, reference))
        {
            return false;
        }

        DeckViewContributors.DraftEntry entry = EntryFor(draft, field);
        entry.Children ??= [];
        if (field.Kind == DeckViewFieldKind.Node && entry.Children.Count > 0)
        {
            throw new InvalidOperationException("The field \"" + field.Name + "\" holds one child node and already has it.");
        }

        entry.Children.Add(_run.Enqueue(node, reference, draft));
        return true;
    }

    private DeckViewContributors.Draft Active()
    {
        return _draft ?? throw new InvalidOperationException("A DeckView node builder is valid only while the contributor it was given to runs.");
    }

    private void CheckDeclared(DeckViewField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!_run.Owner.IsDeclaredBy(field, _registration!))
        {
            throw new ArgumentException(
                "The contributor " + _registration!.Contributor.GetType().Name + " did not declare the field \"" + field.Name
                    + "\" in its Fields; only declared fields can be written (FR-AIX-110).",
                nameof(field));
        }
    }
}
