// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The markup-compatibility values in scope at one place of a part, which a writer re-emits with the content preserved there (spec 06
/// section 6.7, FR-PKG-240, FR-PKG-241); see <see cref="MceXmlReader.GetPreservationScope"/>. Immutable.
/// </summary>
/// <remarks>
/// Each list holds pairs of the token as written and the namespace name it resolved to at the element that carried it: a prefix for
/// <see cref="Ignorable"/> and <see cref="MustUnderstand"/>, a qualified name or <c>prefix:*</c> for the others. The tokens of the
/// outermost element come first, in document order within an element, and a pair that two elements in scope carry is listed once, where
/// it first appears. A token whose prefix was not declared is not listed (PS0650).
/// </remarks>
public sealed class MceScope
{
    private static readonly ReadOnlyCollection<KeyValuePair<string, string>> s_none = new([]);

    internal MceScope(
        IList<KeyValuePair<string, string>>? ignorable,
        IList<KeyValuePair<string, string>>? processContent,
        IList<KeyValuePair<string, string>>? mustUnderstand,
        IList<KeyValuePair<string, string>>? preserveElements,
        IList<KeyValuePair<string, string>>? preserveAttributes)
    {
        Ignorable = Wrap(ignorable);
        ProcessContent = Wrap(processContent);
        MustUnderstand = Wrap(mustUnderstand);
        PreserveElements = Wrap(preserveElements);
        PreserveAttributes = Wrap(preserveAttributes);
    }

    /// <summary>Gets the prefixes of <c>mc:Ignorable</c> in scope and the namespaces they name.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Ignorable { get; }

    /// <summary>Gets the qualified names of <c>mc:ProcessContent</c> in scope and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> ProcessContent { get; }

    /// <summary>
    /// Gets the prefixes of the <c>mc:MustUnderstand</c> of one element and the namespaces they name: the element that the delivered
    /// content is, or that a delivered attribute sits on (the attribute applies to that element only).
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> MustUnderstand { get; }

    /// <summary>Gets the qualified names of <c>mc:PreserveElements</c> in scope and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> PreserveElements { get; }

    /// <summary>Gets the qualified names of <c>mc:PreserveAttributes</c> in scope and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> PreserveAttributes { get; }

    /// <summary>Gets a value indicating whether every list is empty.</summary>
    public bool IsEmpty =>
        Ignorable.Count == 0
        && ProcessContent.Count == 0
        && MustUnderstand.Count == 0
        && PreserveElements.Count == 0
        && PreserveAttributes.Count == 0;

    private static ReadOnlyCollection<KeyValuePair<string, string>> Wrap(IList<KeyValuePair<string, string>>? items)
    {
        return items is null || items.Count == 0 ? s_none : new ReadOnlyCollection<KeyValuePair<string, string>>(items);
    }
}
