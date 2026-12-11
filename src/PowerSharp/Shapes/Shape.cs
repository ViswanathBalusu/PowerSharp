// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Shapes;

/// <summary>
/// The base of every shape of a shape tree: auto shapes and text boxes, groups, connectors, pictures, graphic frames,
/// content parts and unknown elements (spec 09 sections 3.3 and 3.4, IR-SHP-001).
/// </summary>
/// <remarks>
/// <para>
/// A shape is one child element of a shape tree (ECMA-376 Part 1, <c>p:spTree</c>) or of a group (<c>p:grpSp</c>). Each
/// concrete kind is a sealed subclass and reports its <see cref="ShapeKind"/>; only the document model of this library
/// derives from this class.
/// </para>
/// <para>
/// A shape has exactly one owner: the <see cref="ShapeCollection"/> of a <see cref="ShapeTree"/> or of a
/// <see cref="GroupShape"/>. <see cref="ParentGroup"/>, <see cref="Tree"/> and <see cref="ZIndex"/> are derived from that
/// position, so they follow every insert, removal and move without being stored, and reading them never records a
/// change. A shape removed from its collection is detached: it keeps its subtree and its <see cref="Id"/>, and its
/// <see cref="Tree"/> is <see langword="null"/> until it is inserted again.
/// </para>
/// <para>
/// The other members of spec 09 section 3.4 are added by the tasks that own them: the non-visual properties (T09.01.03),
/// hyperlinks (T09.01.04), the decorative flag and creation ID (T09.01.05), locks and <c>SupportedLocks</c> (T09.01.06),
/// <c>AlternateContent</c> (T09.01.08), the transform (S09.02), placeholders (chapter 07) and the effective frame, bounds
/// and hit testing (S09.06).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class Shape : ModelNode
{
    private uint _id;

    /// <summary>Initializes a detached shape without an ID. Only the shape kinds of the document model derive from this class.</summary>
    private protected Shape()
    {
    }

    /// <summary>
    /// Gets the ID of the shape (<c>cNvPr@id</c>, ECMA-376 Part 1 §19.3.1.12): unique among all shapes of its tree,
    /// nested groups included, and never reused within the life of the presentation. It is 0 while no ID was assigned.
    /// A removed shape keeps its ID.
    /// </summary>
    /// <remarks>
    /// IDs read from a file keep their value; new shapes, and shapes moved into another tree, receive one from the shape
    /// ID allocator of their tree (spec 09 section 3.7, IR-ARC-011). The model and the readers assign it; the public API
    /// does not.
    /// </remarks>
    public uint Id
    {
        get => _id;
        internal set
        {
            if (_id == value)
            {
                return;
            }

            _id = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the kind of the shape, decided by its element and content (spec 09 section 3.3, FR-SHP-010).</summary>
    public abstract ShapeKind Kind { get; }

    /// <summary>
    /// Gets the group that contains the shape (<c>p:grpSp</c>), or <see langword="null"/> when the shape is a direct child
    /// of its tree or is detached.
    /// </summary>
    public GroupShape? ParentGroup => Parent as GroupShape;

    /// <summary>
    /// Gets the shape tree (<c>p:spTree</c>) the shape belongs to, through any number of nested groups, or
    /// <see langword="null"/> while the shape, or one of the groups that contain it, is detached.
    /// </summary>
    public ShapeTree? Tree
    {
        get
        {
            ModelNode? node = Parent;
            while (node is GroupShape group)
            {
                node = group.Parent;
            }

            return node as ShapeTree;
        }
    }

    /// <summary>
    /// Gets the zero-based position of the shape in its parent's collection, or -1 while the shape is detached. Position 0
    /// is backmost: document order is z-order at every nesting level (spec 09 section 3.2, FR-SHP-003). Inserting, removing
    /// or moving a sibling changes it.
    /// </summary>
    public int ZIndex => ParentCollection?.IndexOf(this) ?? -1;

    /// <summary>
    /// Gets the collection that holds the shape: the shapes of its tree or of its group, or <see langword="null"/> while
    /// the shape is detached.
    /// </summary>
    internal ShapeCollection? ParentCollection => Parent switch
    {
        GroupShape group => group.Shapes,
        ShapeTree tree => tree.Shapes,
        _ => null,
    };

    /// <inheritdoc/>
    internal override string DiagnosticName =>
        _id == 0 ? GetType().Name : GetType().Name + " " + _id.ToString(CultureInfo.InvariantCulture);
}
