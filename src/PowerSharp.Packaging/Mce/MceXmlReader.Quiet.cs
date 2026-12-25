// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Packaging.Mce;

/// <content>
/// The short way for the nodes of a scanned part that markup compatibility has nothing to do with (NFR-PKG-005): an element in an understood namespace, with
/// attributes in no namespace, in understood ones or, when nobody asks for them, in ignored ones, outside of an extension list. The view is the same as that of the long way, which takes all the others.
/// </content>
public sealed partial class MceXmlReader
{
    private const PlainXmlFlags NamedAttributes = PlainXmlFlags.Declares | PlainXmlFlags.Prefixed;

    // Namespaces that are understood and neither that of markup compatibility nor that of xml:lang, compared by reference: a scanned part gives each as one string.
    private string? _quietNamespace;
    private string? _quietNamespaceBefore;
    private string? _quietAttributeNamespace;

    // Shows the node that the wrapped reader has just read, or returns false when it takes the long way.
    private bool PassQuietNode(PlainXmlReader plain)
    {
        ref readonly PlainXmlNode node = ref plain.CurrentNode;
        if (node.Kind == PlainXmlKind.Element)
        {
            PlainXmlName name = plain.Document.Names[node.Name];
            if (_extensionDepth != 0
                || !(ReferenceEquals(name.NamespaceUri, _quietNamespace) || ReferenceEquals(name.NamespaceUri, _quietNamespaceBefore) || NoteQuietNamespace(name.NamespaceUri))
                || _contexts.Depth >= _maxDepth
                || string.Equals(name.LocalName, ExtensionList, StringComparison.Ordinal)
                || ((node.Flags & NamedAttributes) != 0 && !HasQuietAttributes(plain.Document, node)))
            {
                return false;
            }

            _contexts.Push(null, null);
            _popPending = (node.Flags & PlainXmlFlags.Empty) != 0;
            CountChild(_popPending);
            return true;
        }

        if (node.Kind == PlainXmlKind.EndElement)
        {
            if (_wrapperDepths.Count > 0 && _wrapperDepths[^1] == _contexts.Depth)
            {
                return false;
            }

            _popPending = true;
            EndChildren();
        }

        return true;
    }

    private bool HasQuietAttributes(PlainXmlDocument document, in PlainXmlNode node)
    {
        ReadOnlySpan<PlainXmlAttribute> attributes = document.AttributesOf(node);
        for (int i = 0; i < attributes.Length; i++)
        {
            PlainXmlName name = document.Names[attributes[i].Name];
            string namespaceUri = name.NamespaceUri;
            if (namespaceUri.Length == 0
                || ReferenceEquals(namespaceUri, _quietAttributeNamespace)
                || ReferenceEquals(namespaceUri, _quietNamespace)
                || ReferenceEquals(namespaceUri, _quietNamespaceBefore)
                || string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsQuiet(namespaceUri))
            {
                _quietAttributeNamespace = namespaceUri;
            }
            else if (_sink is null && IsIgnored(namespaceUri))
            {
                // The element says nothing about compatibility itself, or the long way is taken, so the scope around it decides.
                _hiddenAttributes.Add(new HiddenAttribute(i, name.QualifiedName, name.LocalName, namespaceUri));
            }
            else
            {
                _hiddenAttributes.Clear();
                return false;
            }
        }

        if (_hiddenAttributes.Count > 0)
        {
            BuildAttributeView(attributes.Length);
        }

        return true;
    }

    // Remembers the namespace of an element when it is quiet. Parts go to and fro between two, that of the format and that of the drawings.
    private bool NoteQuietNamespace(string namespaceUri)
    {
        if (!IsQuiet(namespaceUri))
        {
            return false;
        }

        (_quietNamespace, _quietNamespaceBefore) = (namespaceUri, _quietNamespace);
        return true;
    }

    private bool IsQuiet(string namespaceUri)
    {
        return namespaceUri.Length != 0
            && !MceNamespace.IsMce(namespaceUri)
            && !string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal)
            && _isUnderstood(namespaceUri);
    }
}
