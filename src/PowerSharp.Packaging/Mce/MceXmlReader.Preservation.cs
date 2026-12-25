// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// What the sink receives besides raw XML: <c>mc:AlternateContent</c> records and the markup-compatibility scope of delivered content (spec 06
/// sections 3.4 and 6.7, FR-PKG-236, FR-PKG-240, FR-PKG-241).
/// </summary>
public sealed partial class MceXmlReader
{
    // True while the sink receives an element, a wrapper or a block, whose own context is the innermost one open but whose scope is that of
    // its parent.
    private bool _deliveringElement;

    // The last scope of a current node, and the version of the contexts it was taken at.
    private MceScope? _scope;
    private long _scopeVersion;

    /// <summary>
    /// Returns the markup-compatibility values in scope where content goes back: while the reader calls the sink, those of the parent of
    /// the delivered element, <c>mc:ProcessContent</c> wrapper or <c>mc:AlternateContent</c> block, and those of the element a delivered
    /// attribute sits on; at other times, those in scope at the current node (FR-PKG-240, FR-PKG-241).
    /// </summary>
    /// <returns>
    /// A snapshot. Its <see cref="MceScope.MustUnderstand"/> holds the <c>mc:MustUnderstand</c> of the delivered element itself, or of
    /// the element the attribute sits on or the current node is.
    /// </returns>
    /// <remarks>
    /// The values of a delivered element itself are in its raw XML. A namespace that <see cref="MceOptions.TreatMustUnderstandAsIgnorable"/>
    /// made ignorable is listed in <see cref="MceScope.Ignorable"/> with the prefix of its <c>mc:MustUnderstand</c>.
    /// </remarks>
    public MceScope GetPreservationScope()
    {
        if (_deliveringElement)
        {
            return CollectScope(parent: true);
        }

        // Every element asks for its scope, and nearly all of them share the one of the root: a snapshot serves until a token comes into scope or leaves it.
        if (_scope is null || _scopeVersion != _contexts.Version)
        {
            _scope = CollectScope(parent: false);
            _scopeVersion = _contexts.Version;
        }

        return _scope;
    }

    private MceScope CollectScope(bool parent)
    {
        return new MceScope(
            Collect(MceAttributeKind.Ignorable, parent),
            Collect(MceAttributeKind.ProcessContent, parent),
            Collect(_contexts.CurrentMustUnderstand),
            Collect(MceAttributeKind.PreserveElements, parent),
            Collect(MceAttributeKind.PreserveAttributes, parent));
    }

    private List<KeyValuePair<string, string>>? Collect(MceAttributeKind kind, bool parent)
    {
        return Collect(parent ? _contexts.InScopeOfParent(kind) : _contexts.InScope(kind));
    }

    // The distinct (token, namespace) pairs of the names, in order.
    private static List<KeyValuePair<string, string>>? Collect(ReadOnlySpan<MceName> names)
    {
        if (names.IsEmpty)
        {
            return null;
        }

        var pairs = new List<KeyValuePair<string, string>>(names.Length);
        var seen = new HashSet<(string Token, string NamespaceUri)>();
        for (int i = 0; i < names.Length; i++)
        {
            MceName name = names[i];
            if (seen.Add((name.Token, name.NamespaceUri)))
            {
                pairs.Add(new KeyValuePair<string, string>(name.Token, name.NamespaceUri));
            }
        }

        return pairs;
    }

    // Gives the sink an ignored element; its own context is open (FR-PKG-232).
    private void DeliverIgnoredElement(IMcePreservationSink sink, string rawXml, int childIndex)
    {
        _deliveringElement = true;
        try
        {
            sink.OnIgnoredElement(rawXml, childIndex);
        }
        finally
        {
            _deliveringElement = false;
        }
    }

    // Gives the sink the start tag of an mc:ProcessContent wrapper; its own context is open (FR-PKG-233).
    private void DeliverWrapper(IMcePreservationSink sink, string rawStartTag, int childIndex)
    {
        _deliveringElement = true;
        try
        {
            sink.OnProcessContentWrapper(rawStartTag, childIndex);
        }
        finally
        {
            _deliveringElement = false;
        }
    }

    // Gives the sink a captured mc:AlternateContent block and the branch selected, the index of a child of the block or -1 for none; the
    // block's own context is open (FR-PKG-236).
    private void DeliverAlternateContent(string xml, List<BranchHead> children, int selected, List<KeyValuePair<string, string>> declarations)
    {
        if (_sink is null)
        {
            return;
        }

        int selectedChoice;
        if (selected < 0)
        {
            selectedChoice = -2;
        }
        else if (children[selected].Kind == BranchKind.Fallback)
        {
            selectedChoice = -1;
        }
        else
        {
            selectedChoice = 0;
            for (int i = 0; i < selected; i++)
            {
                if (children[i].Kind == BranchKind.Choice)
                {
                    selectedChoice++;
                }
            }
        }

        var record = new AlternateContentRecord(xml, selectedChoice, new ReadOnlyCollection<KeyValuePair<string, string>>(declarations));
        _deliveringElement = true;
        try
        {
            _sink.OnAlternateContent(record, _childCounts[_openElements]);
        }
        finally
        {
            _deliveringElement = false;
        }
    }
}
