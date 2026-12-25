// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Generators.Reading;

/// <summary>What a placeholder of a layout says about itself.</summary>
/// <param name="Name">The name of its shape.</param>
/// <param name="Type">The token of its type, <c>obj</c> when the file has none.</param>
/// <param name="Index">Its index, 0 when the file has none.</param>
internal sealed record PlaceholderInfo(string Name, string Type, uint Index);

/// <summary>What the generator knows about a layout.</summary>
/// <param name="Name">The name, which may be empty.</param>
/// <param name="Type">The token of its type, <c>cust</c> when the file has none.</param>
/// <param name="Placeholders">The placeholders that a new slide gets, in the order of the file.</param>
internal sealed record LayoutInfo(string Name, string Type, ValueList<PlaceholderInfo> Placeholders);

/// <summary>Why a template gives no layouts.</summary>
internal enum TemplateError
{
    None,
    Unreadable,
    TooLarge,
}

/// <summary>The layouts of a template, or the reason why there are none.</summary>
/// <param name="Error">The reason.</param>
/// <param name="Layouts">The layouts, in the order of the masters and their lists.</param>
internal sealed record TemplateInfo(TemplateError Error, ValueList<LayoutInfo> Layouts)
{
    public static TemplateInfo Failed(TemplateError error)
    {
        return new TemplateInfo(error, new ValueList<LayoutInfo>([]));
    }
}

/// <summary>A list that is equal to another with equal items, as the cache of the compiler needs it.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
internal sealed class ValueList<T>(IReadOnlyList<T> items) : IEquatable<ValueList<T>>
{
    public IReadOnlyList<T> Items { get; } = items;

    public bool Equals(ValueList<T>? other)
    {
        return other is not null && Items.SequenceEqual(other.Items);
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as ValueList<T>);
    }

    public override int GetHashCode()
    {
        return Items.Aggregate(Items.Count, static (hash, item) => unchecked((hash * 31) + (item?.GetHashCode() ?? 0)));
    }
}
