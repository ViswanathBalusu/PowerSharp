// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;

namespace PowerSharp.Charts;

/// <summary>The base of every element of a chart (spec 16 section 3.2, IR-CHM-001): a node of the document model that knows its chart and its ref.</summary>
/// <remarks>
/// A member that is <see langword="null"/> is not declared: PowerPoint chooses the value, and the model never invents one (spec 16 section 3.21). Every setter is one
/// change of the presentation (<see cref="Presentation.Version"/>); setting an equal value changes nothing.
/// </remarks>
[ModelHierarchy]
public abstract class ChartElement : ModelNode
{
    private static readonly Dictionary<string, KeptChartContent> s_noKeptChildren = [];

    private Dictionary<string, KeptChartContent>? _keptChildren;

    private protected ChartElement()
    {
    }

    /// <summary>Gets the chart that contains the element.</summary>
    /// <exception cref="InvalidOperationException">The element was removed from its chart.</exception>
    public Chart Chart => ChartOrNull ?? throw new InvalidOperationException("The " + DiagnosticName + " is not part of a chart.");

    /// <summary>Gets the ref of the element for the agent interface (spec 38 section 4).</summary>
    /// <exception cref="ArgumentException">The element has no ref: it is not in a page of a presentation, or no step of the ref grammar leads to it.</exception>
    public ElementRef Ref => ElementRef.Of(this);

    /// <summary>Gets the chart that contains the element, or <see langword="null"/> while it is detached.</summary>
    internal Chart? ChartOrNull
    {
        get
        {
            for (ModelNode? node = this; node is not null; node = node.Parent)
            {
                if (node is Chart chart)
                {
                    return chart;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Gets or sets the local names of the child elements that the file had, in file order, which the writer needs for the elements that are only written when they were read (SR-CHM-132). It is empty for an element
    /// that was not read. Children that no mapper reads yet are in <see cref="ModelNode.Preserved"/> as well.
    /// </summary>
    internal ImmutableArray<string> ReadChildren { get; set; } = [];

    /// <summary>Gets or sets the URIs of the extensions of the element in the order of the file, with an empty text for each that has no mapping and is preserved content.</summary>
    internal ImmutableArray<string> ReadExtensions { get; set; } = [];

    /// <summary>Gets or sets the names of the attributes that the element of an extended chart had in the file and that a reader took. An absent one can mean the same as a value.</summary>
    internal ImmutableArray<string> ReadAttributes { get; set; } = [];

    /// <summary>Gets what the file keeps beside the values that this element took from children without a node of their own, by the local name of the child. Most elements have none.</summary>
    internal IReadOnlyDictionary<string, KeptChartContent> KeptChildren => _keptChildren ?? s_noKeptChildren;

    /// <summary>Copies the element with everything below it, detached. <see cref="ChartCloner"/> calls it and copies the preserved content.</summary>
    /// <param name="cloner">The copy that is under way.</param>
    /// <returns>The copy.</returns>
    internal abstract ChartElement Copy(ChartCloner cloner);

    /// <summary>Tells the chart that something in it was edited, so that a save does not copy the chart part (SR-CHM-136).</summary>
    internal virtual void MarkChanged()
    {
        ChartOrNull?.SetChanged();
    }

    /// <summary>Tells the chart around a node of another area, such as a fill or a text run, that the node was edited.</summary>
    /// <param name="node">The node.</param>
    internal static void MarkChangedAround(ModelNode node)
    {
        for (ModelNode? current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is ChartElement element)
            {
                element.MarkChanged();
                return;
            }
        }
    }

    /// <summary>Gets a value indicating whether the file had a child element.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when the child was read.</returns>
    internal bool WasRead(string localName)
    {
        return ReadChildren.Contains(localName);
    }

    /// <summary>Keeps what the file has beside the values of a child without a node of its own.</summary>
    /// <param name="localName">The local name of the child.</param>
    /// <param name="content">The detached node with the kept content.</param>
    internal void KeepChild(string localName, KeptChartContent content)
    {
        content.AttachTo(this);
        (_keptChildren ??= new Dictionary<string, KeptChartContent>(StringComparer.Ordinal))[localName] = content;
    }

    /// <summary>Copies the kept content of the children of the element that this one is a copy of.</summary>
    /// <param name="source">The element.</param>
    /// <param name="cloner">The copy that is under way.</param>
    internal void CopyKeptChildren(ChartElement source, ChartCloner cloner)
    {
        foreach ((string name, KeptChartContent content) in source.KeptChildren)
        {
            KeepChild(name, cloner.Clone(content));
        }
    }

    internal override void BeforeChangeRecorded()
    {
        MarkChanged();
    }

    // The anchors of preserved content count the children of the element in the file, which the collections of the model are only a part of; the writer places payloads by schema order.
    internal override int PreservedChildBase(object collection)
    {
        return -1;
    }

    /// <summary>Gives a part that the element holds for its whole life, creating it the first time. That is no change of the chart.</summary>
    private protected T Part<T>(ref T? slot, Func<T> create)
        where T : ChartElement
    {
        T? existing = Volatile.Read(ref slot);
        if (existing is not null)
        {
            return existing;
        }

        T created = create();
        created.AttachTo(this);
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    /// <summary>Replaces an optional part as one change.</summary>
    private protected void SetPart<T>(ref T? field, T? value)
        where T : ModelNode
    {
        if (!ReferenceEquals(field, value))
        {
            value?.ThrowIfCannotAttachTo(this);
            MarkChanged();
            _ = SetChild(ref field, value);
        }
    }

    private protected void SetInRange(ref int field, int value, int minimum, int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, minimum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, maximum);
        _ = ModelProperty.Set(this, ref field, value);
    }

    private protected void SetInRange(ref int? field, int? value, int minimum, int maximum)
    {
        if (value is { } number)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(number, minimum, nameof(value));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(number, maximum, nameof(value));
        }

        _ = ModelProperty.Set(this, ref field, value);
    }

    private protected void SetEnum<TEnum>(ref TEnum field, TEnum value)
        where TEnum : struct, Enum
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        _ = ModelProperty.Set(this, ref field, value);
    }

    private protected void SetEnum<TEnum>(ref TEnum? field, TEnum? value)
        where TEnum : struct, Enum
    {
        if (value is { } member)
        {
            ModelProperty.ThrowIfUndefined(member, nameof(value));
        }

        _ = ModelProperty.Set(this, ref field, value);
    }

    /// <summary>Refuses a number that is not finite or not above zero.</summary>
    private protected static void ThrowIfNotPositive(double? value)
    {
        if (value is { } number && !(number > 0 && double.IsFinite(number)))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be a finite number greater than zero.");
        }
    }

    /// <summary>Refuses NaN and infinities, which no chart part can hold (SR-CHM-133).</summary>
    private protected static void ThrowIfNotFinite(double? value)
    {
        if (value is { } number && !double.IsFinite(number))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be a finite number.");
        }
    }
}

/// <summary>
/// What a file has in an element that the model holds as values of the owner: unknown attributes, children and extensions of <c>c:overlap</c>, for example, and everything of <c>c:chart</c>, whose values are on
/// <see cref="Chart"/> beside those of <c>c:chartSpace</c>.
/// </summary>
internal sealed class KeptChartContent : ChartElement
{
    /// <summary>Gets or sets a text of the element that the model does not show, such as the range of a formula that an extension holds.</summary>
    internal string? Text { get; set; }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new KeptChartContent { Text = Text };
    }
}

/// <summary>An owned list of chart elements.</summary>
/// <typeparam name="T">The type of the elements.</typeparam>
internal sealed class ChartElementList<T> : ModelCollection<T>
    where T : ChartElement
{
    private readonly ChartElement _owner;

    public ChartElementList(ChartElement owner)
        : base(owner)
    {
        _owner = owner;
    }

    private protected override void OnAttached(T item)
    {
        _owner.MarkChanged();
    }

    private protected override void OnDetached(T item)
    {
        _owner.MarkChanged();
    }

    private protected override void OnMoved(int fromIndex, int toIndex, T item)
    {
        _owner.MarkChanged();
    }
}

/// <summary>An override that exists only while it declares something (spec 16 section 3.21, invariant 4).</summary>
internal interface ISparseChartElement
{
    /// <summary>Gets the position that the override is for.</summary>
    long Key { get; }

    /// <summary>Gets a value indicating whether the override declares something.</summary>
    bool IsDeclared { get; }
}

/// <summary>
/// The overrides of an element by position. An override that was asked for stays the same object after its last property was cleared, but the public list shows it only while it declares something, and the writer skips it.
/// </summary>
/// <typeparam name="T">The type of the overrides.</typeparam>
/// <param name="owner">The element that owns them.</param>
internal sealed class SparseChartElements<T>(ChartElement owner)
    where T : ChartElement, ISparseChartElement
{
    // In the order of the keys.
    private readonly ChartElementList<T> _items = new(owner);

    /// <summary>Gets every override that was read or asked for, in the order of the positions.</summary>
    public IReadOnlyList<T> All => _items;

    public T? Find(long key)
    {
        int index = IndexOf(key);
        return index >= 0 && _items[index].IsDeclared ? _items[index] : null;
    }

    public T GetOrAdd(long key, Func<T> create)
    {
        int index = IndexOf(key);
        if (index >= 0)
        {
            return _items[index];
        }

        T item = create();
        _items.AttachAt(~index, item);
        return item;
    }

    /// <summary>Adds an override that was read. A reader adds them in ascending order, which costs nothing per item.</summary>
    /// <param name="item">The override.</param>
    /// <returns><see langword="false"/> when the position has one.</returns>
    public bool Add(T item)
    {
        int index = _items.Count > 0 && _items[^1].Key < item.Key ? ~_items.Count : IndexOf(item.Key);
        if (index >= 0)
        {
            return false;
        }

        _items.AttachAt(~index, item);
        return true;
    }

    /// <summary>Takes the overrides of a file, which can be in any order.</summary>
    /// <param name="items">The overrides, each with a position of its own.</param>
    public void Load(IEnumerable<T> items)
    {
        foreach (T item in items.OrderBy(static item => item.Key))
        {
            _items.AttachLastForRead(item);
        }
    }

    public void Remove(long key)
    {
        int index = IndexOf(key);
        if (index >= 0)
        {
            _ = _items.DetachAt(index);
        }
    }

    public IReadOnlyList<T> ToList()
    {
        List<T> declared = [];
        foreach (T item in _items)
        {
            if (item.IsDeclared)
            {
                declared.Add(item);
            }
        }

        return declared.AsReadOnly();
    }

    public void CopyTo(SparseChartElements<T> target, ChartCloner cloner)
    {
        cloner.Copy(_items, target._items);
    }

    /// <summary>Gives items other keys, or removes them.</summary>
    /// <param name="map">Gives the new key of an item, or <see langword="null"/> to remove it.</param>
    /// <param name="setKey">Stores a new key in a copy of the item.</param>
    public void Rekey(Func<long, long?> map, Action<T, long> setKey)
    {
        List<(T Item, long? Key)> changed = [];
        foreach (T item in _items)
        {
            long? key = map(item.Key);
            if (key != item.Key)
            {
                changed.Add((item, key));
            }
        }

        foreach ((T item, _) in changed)
        {
            _ = _items.DetachItem(item);
        }

        foreach ((T item, long? key) in changed)
        {
            if (key is { } target)
            {
                T copy = new ChartCloner().Clone(item);
                setKey(copy, target);
                _ = Add(copy);
            }
        }
    }

    private int IndexOf(long key)
    {
        int low = 0;
        int high = _items.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            long found = _items[middle].Key;
            if (found == key)
            {
                return middle;
            }

            if (found < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return ~low;
    }
}
