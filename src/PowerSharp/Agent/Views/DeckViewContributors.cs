// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// An immutable, explicitly registered set of <see cref="IDeckViewContributor"/> implementations: the extension point through which core
/// and area chapters add <see cref="DeckView"/> fields per node kind and detail level (spec 38 section 5.1, FR-AIX-110, AP9 of spec 01).
/// </summary>
/// <remarks>
/// <para>
/// Registration checks every declaration once, before any document is described: each field instance belongs to one contributor, names
/// are unique within a contributor, and two contributors whose node types can describe the same node (one type is assignable to the
/// other) declare different names. The order of registration is part of the output contract: it orders the fields of a node (see
/// <see cref="DeckViewNode"/>) and the calls to the contributors.
/// </para>
/// <para>
/// <see cref="Default"/> holds the contributors of the core chapters. To add area contributors, pass <see cref="Contributors"/> of
/// <see cref="Default"/> followed by the area contributors to the constructor. A set is safe to use from several threads.
/// </para>
/// </remarks>
public sealed class DeckViewContributors
{
    private static readonly Lazy<DeckViewContributors> s_default = new(static () => new DeckViewContributors(
    [
        .. OutlineContributor.All,
        .. ContentContributor.All,
        .. ContentContributor.Areas,
        .. LayoutContributor.All,
        new ShapeLayoutDescriber(),
        .. StyleContributor.All,
        .. FullContributor.All,
        new ShapeFullDescriber(),
        .. AnimationViewBuilder.All,
        .. DocumentModelViewBuilder.All,
        .. OdfDeckViewContributor.All,
        new PptDeckViewContributor(),
        new PackageViewContributor(),
        .. SecurityDeckViewContributor.All,
        new VbaDeckViewContributor(),
        .. DeckViewThemes.All,
        .. PowerSharp.Formats.ImportDeckViewContributor.All,
    ]));

    private readonly Registration[] _registrations;

    // The contributors of each type of node that was described so far. There are few types, and an edit describes each changed element for itself.
    private readonly ConcurrentDictionary<Type, Registration[]> _applicable = new();

    // Every declared field, by reference, with its owner and its rank in the field order of a node.
    private readonly Dictionary<DeckViewField, (Registration Owner, int Ordinal)> _fields = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates a set with exactly the given contributors, in this order.</summary>
    /// <param name="contributors">The contributors.</param>
    /// <exception cref="ArgumentNullException"><paramref name="contributors"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A contributor has no node type, a value type as node type, a missing or <see langword="null"/> field, a field instance or name it
    /// declares twice, a field instance another contributor declares, or a field name that another contributor for an overlapping node
    /// type declares.
    /// </exception>
    public DeckViewContributors(IEnumerable<IDeckViewContributor> contributors)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        var registrations = new List<Registration>();
        var all = new List<IDeckViewContributor>();
        foreach (IDeckViewContributor contributor in contributors)
        {
            if (contributor is null)
            {
                throw new ArgumentNullException(nameof(contributors), "The contributors must not contain null.");
            }

            var registration = new Registration(contributor, registrations.Count, ReadFields(contributor, nameof(contributors)));
            foreach (Registration earlier in registrations)
            {
                CheckOverlap(earlier, registration, nameof(contributors));
            }

            registrations.Add(registration);
            all.Add(contributor);
        }

        _registrations = registrations.ToArray();
        Contributors = new ReadOnlyCollection<IDeckViewContributor>(all.ToArray());

        // The field order of a node: value fields before child fields, then detail level, then registration, then declaration.
        var order = new List<(DeckViewField Field, Registration Owner, int Declared)>();
        foreach (Registration registration in _registrations)
        {
            for (int i = 0; i < registration.Fields.Length; i++)
            {
                order.Add((registration.Fields[i], registration, i));
            }
        }

        order.Sort(static (a, b) =>
        {
            int c = a.Field.HoldsNodes.CompareTo(b.Field.HoldsNodes);
            c = c != 0 ? c : a.Field.Level.CompareTo(b.Field.Level);
            c = c != 0 ? c : a.Owner.Index.CompareTo(b.Owner.Index);
            return c != 0 ? c : a.Declared.CompareTo(b.Declared);
        });
        for (int i = 0; i < order.Count; i++)
        {
            if (!_fields.TryAdd(order[i].Field, (order[i].Owner, i)))
            {
                throw new ArgumentException(
                    "The field \"" + order[i].Field.Name + "\" is declared by more than one contributor; each contributor declares its own field instances.",
                    nameof(contributors));
            }
        }
    }

    /// <summary>
    /// Gets the set with the contributors of the core chapters: the Outline fields of the deck, the sections and the slides (spec 38
    /// section 5.1, spec 07 section 12.1), then the Content fields of the slides, shapes, text bodies, paragraphs and comments, then the
    /// area contributors of the models in the core assembly (tables, charts, SmartArt, pictures) as those models are added, then the Layout
    /// and Style fields; the Full level adds its own as they are implemented.
    /// </summary>
    public static DeckViewContributors Default => s_default.Value;

    /// <summary>Gets the registered contributors in registration order.</summary>
    public IReadOnlyList<IDeckViewContributor> Contributors { get; }

    /// <summary>
    /// Describes a model node and, through the child nodes the contributors add, its subtree at a detail level. The walk uses an explicit
    /// work list, so the depth of the model does not grow the call stack.
    /// </summary>
    /// <param name="root">The model node at the root of the view, usually the <see cref="Presentation"/>.</param>
    /// <param name="detail">The detail level.</param>
    /// <param name="resolver">The resolver whose step resolvers give the refs of the nodes.</param>
    /// <param name="include">
    /// Decides whether a child node is described, from the node and its ref (scope, notes and hidden filters of the describe options), or
    /// <see langword="null"/> to describe every child. The root is always described.
    /// </param>
    /// <param name="options">The options that contributors read through <see cref="DeckViewNodeBuilder.Options"/>, or <see langword="null"/> for <see cref="DescribeOptions.Default"/>.</param>
    /// <returns>The view node of <paramref name="root"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> has no canonical ref.</exception>
    /// <exception cref="InvalidOperationException">A contributor misused its builder, or two contributors that describe the same node declare the same name.</exception>
    internal DeckViewNode Describe(
        object root,
        DetailLevel detail,
        RefResolver resolver,
        Func<object, ElementRef, bool>? include = null,
        DescribeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(resolver);
        if (!resolver.TryOf(root, out ElementRef? reference))
        {
            throw new ArgumentException("A " + root.GetType().Name + " has no canonical ref, so it cannot be the root of a DeckView.", nameof(root));
        }

        return Describe(root, reference, detail, resolver, include, options);
    }

    /// <summary>Describes a model node whose ref the caller gives (see <see cref="Describe(object, DetailLevel, RefResolver, Func{object, ElementRef, bool}?, DescribeOptions?)"/>).</summary>
    /// <param name="root">The model node at the root of the view.</param>
    /// <param name="reference">The canonical ref of <paramref name="root"/>.</param>
    /// <param name="detail">The detail level.</param>
    /// <param name="resolver">The resolver whose step resolvers give the refs of the child nodes.</param>
    /// <param name="include">Decides whether a child node is described, or <see langword="null"/> to describe every child.</param>
    /// <param name="options">The options that contributors read, or <see langword="null"/> for <see cref="DescribeOptions.Default"/>.</param>
    /// <returns>The view node of <paramref name="root"/>.</returns>
    internal DeckViewNode Describe(
        object root,
        ElementRef reference,
        DetailLevel detail,
        RefResolver resolver,
        Func<object, ElementRef, bool>? include = null,
        DescribeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(resolver);
        if (detail is < DetailLevel.Outline or > DetailLevel.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(detail), detail, "The value is not a defined detail level.");
        }

        return new DescribeRun(this, detail, resolver, include, options ?? DescribeOptions.Default).Run(root, reference);
    }

    /// <summary>Gives the rank of a declared field in the field order of a node.</summary>
    /// <param name="field">A registered field.</param>
    /// <returns>The rank.</returns>
    internal int OrdinalOf(DeckViewField field)
    {
        return _fields[field].Ordinal;
    }

    /// <summary>Tells whether a contributor declared a field.</summary>
    /// <param name="field">The field.</param>
    /// <param name="registration">The contributor.</param>
    /// <returns><see langword="true"/> when the field is one of the contributor's registered fields.</returns>
    internal bool IsDeclaredBy(DeckViewField field, Registration registration)
    {
        return _fields.TryGetValue(field, out (Registration Owner, int Ordinal) entry) && ReferenceEquals(entry.Owner, registration);
    }

    private static DeckViewField[] ReadFields(IDeckViewContributor contributor, string paramName)
    {
        string name = contributor.GetType().Name;
        Type? type = contributor.NodeType;
        if (type is null)
        {
            throw new ArgumentException("The contributor " + name + " has no node type.", paramName);
        }

        if (type.IsValueType)
        {
            throw new ArgumentException("The contributor " + name + " describes the value type " + type.Name + "; model nodes are reference types.", paramName);
        }

        IReadOnlyList<DeckViewField>? declared = contributor.Fields
            ?? throw new ArgumentException("The contributor " + name + " declares no field list.", paramName);
        var fields = new DeckViewField[declared.Count];
        for (int i = 0; i < fields.Length; i++)
        {
            DeckViewField field = declared[i] ?? throw new ArgumentException("The contributor " + name + " declares a null field.", paramName);
            for (int j = 0; j < i; j++)
            {
                if (string.Equals(fields[j].Name, field.Name, StringComparison.Ordinal))
                {
                    throw new ArgumentException("The contributor " + name + " declares the field \"" + field.Name + "\" twice.", paramName);
                }
            }

            fields[i] = field;
        }

        return fields;
    }

    private static void CheckOverlap(Registration earlier, Registration later, string paramName)
    {
        if (!earlier.NodeType.IsAssignableFrom(later.NodeType) && !later.NodeType.IsAssignableFrom(earlier.NodeType))
        {
            return;
        }

        foreach (DeckViewField field in later.Fields)
        {
            if (earlier.FindName(field.Name) is not null)
            {
                throw new ArgumentException(
                    "The contributors " + earlier.Contributor.GetType().Name + " and " + later.Contributor.GetType().Name + " both declare the field \""
                        + field.Name + "\" for nodes that can be both a " + earlier.NodeType.Name + " and a " + later.NodeType.Name + ".",
                    paramName);
            }
        }
    }

    /// <summary>One registered contributor with its declarations.</summary>
    internal sealed class Registration
    {
        /// <summary>Creates a registration.</summary>
        /// <param name="contributor">The contributor.</param>
        /// <param name="index">The registration index.</param>
        /// <param name="fields">The declared fields.</param>
        internal Registration(IDeckViewContributor contributor, int index, DeckViewField[] fields)
        {
            Contributor = contributor;
            Index = index;
            Fields = fields;
            NodeType = contributor.NodeType;
            MinLevel = DetailLevel.Full;
            foreach (DeckViewField field in fields)
            {
                MinLevel = field.Level < MinLevel ? field.Level : MinLevel;
            }
        }

        /// <summary>Gets the contributor.</summary>
        internal IDeckViewContributor Contributor { get; }

        /// <summary>Gets the registration index.</summary>
        internal int Index { get; }

        /// <summary>Gets the declared fields in declaration order.</summary>
        internal DeckViewField[] Fields { get; }

        /// <summary>Gets the node type, read once at registration.</summary>
        internal Type NodeType { get; }

        /// <summary>Gets the lowest level of a declared field; below it the contributor is not called.</summary>
        internal DetailLevel MinLevel { get; }

        /// <summary>Finds a declared field by name.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The field, or <see langword="null"/>.</returns>
        internal DeckViewField? FindName(string name)
        {
            foreach (DeckViewField field in Fields)
            {
                if (string.Equals(field.Name, name, StringComparison.Ordinal))
                {
                    return field;
                }
            }

            return null;
        }
    }

    /// <summary>A view node under construction.</summary>
    internal sealed class Draft
    {
        /// <summary>Creates a draft.</summary>
        /// <param name="run">The run.</param>
        /// <param name="source">The model node.</param>
        /// <param name="reference">Its ref.</param>
        /// <param name="parent">The draft of the parent view node, or <see langword="null"/> for the root.</param>
        internal Draft(DescribeRun run, object source, ElementRef reference, Draft? parent)
        {
            Run = run;
            Source = source;
            Ref = reference;
            Parent = parent;
        }

        /// <summary>Gets the run.</summary>
        internal DescribeRun Run { get; }

        /// <summary>Gets the model node.</summary>
        internal object Source { get; }

        /// <summary>Gets the ref.</summary>
        internal ElementRef Ref { get; }

        /// <summary>Gets the draft of the parent view node.</summary>
        internal Draft? Parent { get; }

        /// <summary>Gets the fields written so far.</summary>
        internal List<DraftEntry> Entries { get; } = new(8);

        /// <summary>Gets or sets the finished node.</summary>
        internal DeckViewNode? Built { get; set; }

        /// <summary>Finds the entry of a field.</summary>
        /// <param name="field">The field.</param>
        /// <returns>The entry, or <see langword="null"/>.</returns>
        internal DraftEntry? Find(DeckViewField field)
        {
            foreach (DraftEntry entry in Entries)
            {
                if (ReferenceEquals(entry.Field, field))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>Builds the node from the entries; every child draft is already built.</summary>
        internal void Build()
        {
            Entries.Sort(static (a, b) => a.Ordinal.CompareTo(b.Ordinal));
            var fields = new KeyValuePair<DeckViewField, DeckViewValue>[Entries.Count];
            for (int i = 0; i < fields.Length; i++)
            {
                DraftEntry entry = Entries[i];
                DeckViewValue value;
                if (entry.Value is not null)
                {
                    value = entry.Value;
                }
                else if (entry.Field.Kind == DeckViewFieldKind.Node)
                {
                    value = DeckViewValue.FromNode(entry.Children![0].Built!);
                }
                else
                {
                    List<Draft> children = entry.Children ?? [];
                    var items = new DeckViewValue[children.Count];
                    for (int c = 0; c < items.Length; c++)
                    {
                        items[c] = DeckViewValue.FromNode(children[c].Built!);
                    }

                    value = DeckViewValue.FromArray(items);
                }

                fields[i] = new KeyValuePair<DeckViewField, DeckViewValue>(entry.Field, value);
            }

            Built = new DeckViewNode(Ref, fields);
        }
    }

    /// <summary>A written field of a draft: a value, or the child drafts of a child-node field.</summary>
    internal sealed class DraftEntry
    {
        /// <summary>Creates an entry.</summary>
        /// <param name="field">The field.</param>
        /// <param name="ordinal">The rank of the field.</param>
        /// <param name="value">The value, or <see langword="null"/> for a child-node field.</param>
        internal DraftEntry(DeckViewField field, int ordinal, DeckViewValue? value)
        {
            Field = field;
            Ordinal = ordinal;
            Value = value;
        }

        /// <summary>Gets the field.</summary>
        internal DeckViewField Field { get; }

        /// <summary>Gets the rank of the field in the node.</summary>
        internal int Ordinal { get; }

        /// <summary>Gets the value of a value field.</summary>
        internal DeckViewValue? Value { get; }

        /// <summary>Gets or sets the child drafts of a child-node field.</summary>
        internal List<Draft>? Children { get; set; }
    }

    /// <summary>One call of <see cref="Describe(object, ElementRef, DetailLevel, RefResolver, Func{object, ElementRef, bool}?, DescribeOptions?)"/>.</summary>
    internal sealed class DescribeRun
    {
        private readonly Func<object, ElementRef, bool>? _include;

        // Drafts in creation order: a child is always created after its parent, so building in reverse order builds children first.
        private readonly List<Draft> _drafts = [];
        private readonly Stack<Draft> _pending = new();
        private readonly HashSet<object> _met = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Type, Registration[]> _byType = [];
        private readonly DeckViewNodeBuilder _builder;

        /// <summary>Creates a run.</summary>
        /// <param name="owner">The contributor set.</param>
        /// <param name="detail">The detail level.</param>
        /// <param name="resolver">The ref resolver.</param>
        /// <param name="include">The child filter.</param>
        /// <param name="options">The options of the call.</param>
        internal DescribeRun(DeckViewContributors owner, DetailLevel detail, RefResolver resolver, Func<object, ElementRef, bool>? include, DescribeOptions options)
        {
            Owner = owner;
            Detail = detail;
            Resolver = resolver;
            Options = options;
            _include = include;
            _builder = new DeckViewNodeBuilder(this);
        }

        /// <summary>Gets the contributor set.</summary>
        internal DeckViewContributors Owner { get; }

        /// <summary>Gets the detail level.</summary>
        internal DetailLevel Detail { get; }

        /// <summary>Gets the ref resolver.</summary>
        internal RefResolver Resolver { get; }

        /// <summary>Gets the options of the call.</summary>
        internal DescribeOptions Options { get; }

        /// <summary>Describes the root and everything the contributors add below it.</summary>
        /// <param name="root">The root model node.</param>
        /// <param name="reference">Its ref.</param>
        /// <returns>The root view node.</returns>
        internal DeckViewNode Run(object root, ElementRef reference)
        {
            Draft first = Enqueue(root, reference, null);
            while (_pending.Count > 0)
            {
                Draft draft = _pending.Pop();
                foreach (Registration registration in For(draft.Source.GetType()))
                {
                    _builder.Begin(draft, registration);
                    try
                    {
                        registration.Contributor.Contribute(draft.Source, _builder);
                    }
                    finally
                    {
                        _builder.End();
                    }
                }
            }

            for (int i = _drafts.Count - 1; i >= 0; i--)
            {
                _drafts[i].Build();
            }

            return first.Built!;
        }

        /// <summary>Asks the child filter about a node.</summary>
        /// <param name="node">The node.</param>
        /// <param name="reference">Its ref.</param>
        /// <returns><see langword="true"/> when the node is described.</returns>
        internal bool Includes(object node, ElementRef reference)
        {
            return _include is null || _include(node, reference);
        }

        /// <summary>Determines whether this run has created a draft of a node.</summary>
        /// <param name="node">The node.</param>
        /// <returns><see langword="true"/> when it has.</returns>
        internal bool HasMet(object node)
        {
            return _met.Contains(node);
        }

        /// <summary>Creates the draft of a node and schedules its contributors.</summary>
        /// <param name="node">The node.</param>
        /// <param name="reference">Its ref.</param>
        /// <param name="parent">The parent draft.</param>
        /// <returns>The draft.</returns>
        internal Draft Enqueue(object node, ElementRef reference, Draft? parent)
        {
            var draft = new Draft(this, node, reference, parent);
            _drafts.Add(draft);
            _ = _met.Add(node);
            _pending.Push(draft);
            return draft;
        }

        // The contributors that describe nodes of a type at this level, in registration order.
        private Registration[] For(Type type)
        {
            if (_byType.TryGetValue(type, out Registration[]? cached))
            {
                return cached;
            }

            Registration[] result = Array.FindAll(Owner._applicable.GetOrAdd(type, static (key, owner) => ApplicableTo(key, owner), Owner), registration => registration.MinLevel <= Detail);
            _byType.Add(type, result);
            return result;
        }

        // The contributors that describe nodes of a type at any level; names checked once per type.
        private static Registration[] ApplicableTo(Type type, DeckViewContributors owner)
        {
            var applicable = new List<Registration>();
            foreach (Registration registration in owner._registrations)
            {
                if (!registration.NodeType.IsAssignableFrom(type))
                {
                    continue;
                }

                foreach (Registration earlier in applicable)
                {
                    foreach (DeckViewField field in registration.Fields)
                    {
                        if (earlier.FindName(field.Name) is not null)
                        {
                            throw new InvalidOperationException(
                                "The contributors " + earlier.Contributor.GetType().Name + " and " + registration.Contributor.GetType().Name
                                    + " both declare the field \"" + field.Name + "\" for " + type.Name + " nodes.");
                        }
                    }
                }

                applicable.Add(registration);
            }

            return [.. applicable];
        }
    }
}
