// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tests.Model;

/// <summary>A minimal model node with a child collection and a single-child slot, standing in for area types.</summary>
internal sealed class TestNode : ModelNode
{
    private TestNode? _slot;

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
