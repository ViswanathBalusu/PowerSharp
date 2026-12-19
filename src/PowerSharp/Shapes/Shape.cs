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
public abstract partial class Shape : ModelNode
{
    private uint _id;
    private bool _zeroIdFromFile;
    private AlternateContentInfo? _alternateContent;
    private ShapeTree? _idTree;

    /// <summary>Initializes a detached shape without an ID. Only the shape kinds of the document model derive from this class.</summary>
    private protected Shape()
    {
    }

    /// <summary>
    /// Gets the ID of the shape (<c>cNvPr@id</c>, ECMA-376 Part 1 §19.3.1.12): unique among all shapes of its tree,
    /// nested groups included, and never reused within the life of the presentation. It is 0 while no ID was assigned,
    /// and for the one shape of a tree whose file declared the ID 0 (FR-SHP-275). A removed shape keeps its ID.
    /// </summary>
    /// <remarks>
    /// IDs read from a file keep their value, unless the tree used them already (spec 09 section 6.14); new shapes, and shapes
    /// moved into another tree, receive one from the shape ID allocator of their tree (spec 09 section 3.7, IR-ARC-011). The
    /// model and the readers assign it; the public API does not.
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

            ModelProperty.WillSet(this, ref _id);
            _id = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets a value indicating whether the shape has an ID: it is not 0, or the file it was read from declared the ID 0. A new shape has none
    /// until a tree assigns one, because 0 is never allocated (FR-SHP-275).
    /// </summary>
    internal bool HasId => _id != 0 || _zeroIdFromFile;

    /// <summary>
    /// Sets the ID read from <c>cNvPr@id</c> of a file, 0 included, and records that the shape has an ID, so that a tree keeps it when it is not
    /// used there already (FR-SHP-275, spec 09 section 6.14). Only the readers of files call it; it is not journaled, because a reader builds the
    /// shape before any transaction can see it.
    /// </summary>
    /// <param name="id">The ID as the file declares it, any <c>ST_DrawingElementId</c> value.</param>
    internal void SetIdFromFile(uint id)
    {
        _zeroIdFromFile = id == 0;
        Id = id;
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
    /// Gets the markup-compatibility block the shape was read from (<c>mc:AlternateContent</c>, FR-SHP-009), or
    /// <see langword="null"/> when the shape is a plain child of its tree or group. The shape models the selected branch;
    /// the block keeps every branch for re-emission (SR-SHP-070, SR-SHP-071).
    /// </summary>
    public AlternateContentInfo? AlternateContent
    {
        get => _alternateContent;
        internal set
        {
            if (ReferenceEquals(_alternateContent, value))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _alternateContent);
            _alternateContent = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the tree whose shape ID allocator issued or reserved <see cref="Id"/>, or <see langword="null"/> while the
    /// ID was assigned outside any tree (by a reader before the shape is attached) or not at all. Inserting the shape into
    /// that tree keeps the ID; inserting it into another tree gives it a new one (FR-SHP-012). Only
    /// <see cref="ShapeTree"/> sets it.
    /// </summary>
    internal ShapeTree? IdTree
    {
        get => _idTree;
        set
        {
            // Not versioned on its own: it changes with the ID, while the shape is attached (FR-AIX-140).
            ModelJournal.UnversionedFieldChanging(this, ref _idTree);
            _idTree = value;
        }
    }

    /// <summary>
    /// Sets <see cref="Id"/> to an ID that <paramref name="tree"/> just reserved or allocated, and <see cref="IdTree"/> to the tree. A rollback
    /// that gives the ID back also takes it from the shape, so that a shape a caller still holds gets a new ID when it is added again.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="tree">The tree that issued it.</param>
    /// <param name="journal">The journal that the allocation was reported to, or <see langword="null"/>.</param>
    internal void IssueId(uint id, ShapeTree tree, IAllocatorJournal? journal)
    {
        journal?.IdAssigning(this, ref _id);
        Id = id;
        journal?.IdAssigning(this, ref _idTree);
        IdTree = tree;
    }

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

    /// <summary>
    /// Gets the type name of the shape, followed by its ID when it has one and by its quoted name when the name is not empty
    /// and short (for example <c>GroupShape 7 'Title 1'</c>), for exception and diagnostic messages.
    /// </summary>
    internal override string DiagnosticName
    {
        get
        {
            string text = _id == 0 ? GetType().Name : GetType().Name + " " + _id.ToString(CultureInfo.InvariantCulture);
            return Name.Length is > 0 and <= 40 ? text + " '" + Name + "'" : text;
        }
    }
}
