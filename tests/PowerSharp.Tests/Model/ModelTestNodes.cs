// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tests.Model;

/// <summary>A minimal model node with a child collection and a single-child slot, standing in for area types.</summary>
internal sealed class TestNode : ModelNode
{
    private TestNode? _slot;
    private int _value;

    public TestNode(string name)
    {
        Name = name;
        Children = new TestNodeCollection(this);
    }

    public string Name { get; }

    public TestNodeCollection Children { get; }

    public TestNode? Slot => _slot;

    internal override string DiagnosticName => "TestNode '" + Name + "'";

    public bool SetSlot(TestNode? value)
    {
        return SetChild(ref _slot, value);
    }

    /// <summary>A property in the shape the area chapters use: the setter reports a mutation only when the value changes.</summary>
    public int Value
    {
        get => _value;
        set
        {
            if (_value == value)
            {
                return;
            }

            _value = value;
            OnChanged(ChangeKind.Property);
        }
    }

    public TestNode AdoptChild(TestNode child)
    {
        return Adopt(child);
    }
}

/// <summary>A typed collection in the shape the area chapters use: public typed mutators over the internal attach and detach.</summary>
internal sealed class TestNodeCollection : ModelCollection<TestNode>
{
    public TestNodeCollection(ModelNode owner)
        : base(owner)
    {
    }

    public TestNodeCollection(Presentation owner)
        : base(owner)
    {
    }

    public TestNode Add(TestNode node)
    {
        AttachLast(node);
        return node;
    }

    public TestNode Insert(int index, TestNode node)
    {
        AttachAt(index, node);
        return node;
    }

    public bool Remove(TestNode node)
    {
        return DetachItem(node);
    }

    public TestNode RemoveAt(int index)
    {
        return DetachAt(index);
    }

    public bool Move(int fromIndex, int toIndex)
    {
        return MoveItem(fromIndex, toIndex);
    }

    public void Clear()
    {
        DetachAll();
    }
}

/// <summary>
/// A model node with declared, inheritable properties, standing in for a shape, a placeholder, a style part or a theme in
/// effective-value tests (T01.06.01). Each declared property is nullable: <see langword="null"/> means "inherit". The links
/// to the next levels are references, not ownership, like the binding of a slide placeholder to its layout placeholder.
/// </summary>
internal sealed class StyledTestNode : ModelNode
{
    private int? _size;
    private string? _font;
    private bool _effectDeclared;
    private string? _effect;
    private StyledTestNode? _layout;
    private StyledTestNode? _master;
    private StyledTestNode? _theme;

    public StyledTestNode(string name)
    {
        Name = name;
    }

    public string Name { get; }

    internal override string DiagnosticName => "StyledTestNode '" + Name + "'";

    /// <summary>A declared value-type property; <see langword="null"/> inherits.</summary>
    public int? Size
    {
        get => _size;
        set
        {
            if (_size == value)
            {
                return;
            }

            _size = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>A declared reference-type property; <see langword="null"/> inherits.</summary>
    public string? Font
    {
        get => _font;
        set
        {
            if (string.Equals(_font, value, StringComparison.Ordinal))
            {
                return;
            }

            _font = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>The level-one-up node, for example the matching layout placeholder; a reference, not a child.</summary>
    public StyledTestNode? Layout
    {
        get => _layout;
        set => SetLink(ref _layout, value);
    }

    /// <summary>The level-two-up node, for example the matching master placeholder.</summary>
    public StyledTestNode? Master
    {
        get => _master;
        set => SetLink(ref _master, value);
    }

    /// <summary>The theme-level node.</summary>
    public StyledTestNode? Theme
    {
        get => _theme;
        set => SetLink(ref _theme, value);
    }

    /// <summary>
    /// Declares the optional effect, possibly as <see langword="null"/> ("explicitly none"), which stops inheritance, like a
    /// declared empty 3-D scene.
    /// </summary>
    public void SetEffect(string? value)
    {
        _effectDeclared = true;
        _effect = value;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes the effect declaration, so the effect is inherited again.</summary>
    public void ClearEffect()
    {
        _effectDeclared = false;
        _effect = null;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Reads the effect declaration: <see langword="true"/> when the node declares one, even a null one.</summary>
    public bool TryGetEffect(out string? value)
    {
        value = _effect;
        return _effectDeclared;
    }

    /// <summary>Attaches a child owned for the node's whole life, like a run of a paragraph.</summary>
    public StyledTestNode AdoptChild(StyledTestNode child)
    {
        return Adopt(child);
    }

    private void SetLink(ref StyledTestNode? link, StyledTestNode? value)
    {
        if (ReferenceEquals(link, value))
        {
            return;
        }

        link = value;
        OnChanged(ChangeKind.Property);
    }
}

/// <summary>A collection of <see cref="StyledTestNode"/> owned by a presentation or a node.</summary>
internal sealed class StyledTestNodeCollection : ModelCollection<StyledTestNode>
{
    public StyledTestNodeCollection(Presentation owner)
        : base(owner)
    {
    }

    public StyledTestNode Add(StyledTestNode node)
    {
        AttachLast(node);
        return node;
    }

    public bool Remove(StyledTestNode node)
    {
        return DetachItem(node);
    }
}

/// <summary>
/// A presentation holding a theme, a master placeholder, a layout placeholder and a slide shape linked to them, for
/// effective-value, cache and explanation tests (T01.06.02, T01.06.03).
/// </summary>
internal sealed class StyledTestDeck
{
    public StyledTestDeck()
    {
        Presentation = new Presentation();
        Nodes = new StyledTestNodeCollection(Presentation);
        Theme = Nodes.Add(new StyledTestNode("theme"));
        Master = Nodes.Add(new StyledTestNode("master"));
        Layout = Nodes.Add(new StyledTestNode("layout"));
        Shape = Nodes.Add(new StyledTestNode("shape"));
        Shape.Layout = Layout;
        Shape.Master = Master;
        Shape.Theme = Theme;
    }

    public Presentation Presentation { get; }

    public StyledTestNodeCollection Nodes { get; }

    public StyledTestNode Theme { get; }

    public StyledTestNode Master { get; }

    public StyledTestNode Layout { get; }

    public StyledTestNode Shape { get; }

    /// <summary>Returns the node of <paramref name="level"/> in the synthetic chain.</summary>
    public StyledTestNode LevelNode(SourceLevel level)
    {
        return level switch
        {
            SourceLevel.Declared => Shape,
            SourceLevel.Layout => Layout,
            SourceLevel.Master => Master,
            SourceLevel.Theme => Theme,
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
    }

    /// <summary>Adds a further shape linked to the same layout, master and theme.</summary>
    public StyledTestNode AddShape(string name)
    {
        StyledTestNode shape = Nodes.Add(new StyledTestNode(name));
        shape.Layout = Layout;
        shape.Master = Master;
        shape.Theme = Theme;
        return shape;
    }
}

/// <summary>The synthetic chains over <see cref="StyledTestNode"/>: declared, layout, master, theme, then the built-in default.</summary>
internal static class StyledTestChains
{
    public const int DefaultSize = 18;
    public const string DefaultFont = "Calibri";

    public static readonly LevelProvider<StyledTestNode, StyledTestNode>[] Levels =
    [
        new(SourceLevel.Declared, static node => node),
        new(SourceLevel.Layout, static node => node.Layout),
        new(SourceLevel.Master, static node => node.Master),
        new(SourceLevel.Theme, static node => node.Theme),
    ];

    public static readonly ResolutionChain<StyledTestNode, int> Size = ResolutionChain.Create(
        "size", Levels, ResolutionChain.Nullable(static (StyledTestNode node) => node.Size), DefaultSize);

    public static readonly ResolutionChain<StyledTestNode, string> Font = ResolutionChain.Create(
        "font", Levels, ResolutionChain.Reference(static (StyledTestNode node) => node.Font), DefaultFont);

    public static readonly ResolutionChain<StyledTestNode, string?> Effect = ResolutionChain.Create<StyledTestNode, StyledTestNode, string?>(
        "effect", Levels, static (StyledTestNode node, out string? value) => node.TryGetEffect(out value), null);
}

/// <summary>
/// A collection of pages owned directly by a presentation, in the shape the page collections of T07.01.02 take: a page is
/// checked against its home presentation before it is attached (D-150).
/// </summary>
/// <typeparam name="TPage">The page kind.</typeparam>
internal sealed class TestPageCollection<TPage> : ModelCollection<TPage>
    where TPage : SlideBase
{
    private readonly Presentation _presentation;

    public TestPageCollection(Presentation owner)
        : base(owner)
    {
        _presentation = owner;
    }

    public TPage Add(TPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.ThrowIfFromAnotherPresentation(_presentation);
        AttachLast(page);
        return page;
    }

    public bool Remove(TPage page)
    {
        return DetachItem(page);
    }
}
