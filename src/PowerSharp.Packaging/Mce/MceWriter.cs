// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The markup-compatibility side of writing a part (ECMA-376-3:2015, spec 06 sections 3.4 and 4.12, FR-PKG-280 to FR-PKG-285): the
/// <c>mc</c> declaration and the markup-compatibility attributes of the root element, preserved <c>mc:AlternateContent</c> blocks written
/// back as they were or around edited content, and new extension content wrapped in <c>mc:AlternateContent</c> or marked ignorable.
/// </summary>
/// <remarks>
/// <para>
/// <b>Planning the root.</b> A part's root element is written before its content, so a format writer first tells the writer which
/// namespaces the part will use: <see cref="UseIgnorable"/> for the content that is ignorable, and likewise
/// <see cref="UseProcessContent"/>, <see cref="UsePreserveElements"/>, <see cref="UsePreserveAttributes"/> and
/// <see cref="UseMustUnderstand"/> for the values that preserved content needs back (FR-PKG-240, FR-PKG-241; the lists come from the
/// payloads' markup-compatibility context). It then starts the root element and calls <see cref="WriteRootDeclarations"/>, which declares
/// <c>mc</c>, every prefix the values use and the owning chapter's own declarations, and writes the attributes. The tokens of each
/// attribute come in the order the part had them, which the <see cref="McePartContext"/> given to the constructor holds (FR-PKG-240),
/// followed by new tokens in ordinal alphabetical order (FR-PKG-280). A token that two uses name once is listed once.
/// </para>
/// <para>
/// <b>Prefixes.</b> A prefix keeps the namespace it has among the owning chapter's declarations. When it names another namespace there,
/// the token is written with the prefix followed by the first free number (<c>w14</c> becomes <c>w141</c>), which names the same
/// namespace and, as ignorability is a property of the namespace, has the same effect; the block and element payloads declare their own
/// prefixes inside their text.
/// </para>
/// <para>
/// <b>Blocks.</b> <see cref="WriteAlternateContent(XmlWriter, AlternateContentRecord)"/> copies <see cref="AlternateContentRecord.RawXml"/> as it
/// is, so that a block whose model content did not change is written back byte for byte, as the reader delivered it (FR-PKG-281,
/// SR-PPTX-041). That text repeats on its start tag the declarations in scope where the block stood, and <c>xml:space="preserve"</c> when
/// that was in scope; both are part of what is copied, and a consumer reads them as it read the input. Content inside a block that the
/// reader also delivered on its own (an ignored element or a block in the selected branch) is in that text already, so the format writer
/// writes it only when it rewrites the block. <see cref="WriteEditedAlternateContent"/> writes the block around content the owning chapter
/// wrote anew (FR-PKG-282, FR-PKG-283); <see cref="WriteNewAlternateContent"/> and <see cref="WriteIgnorable"/> write new extension content
/// (FR-PKG-285).
/// </para>
/// <para>
/// <b>MustUnderstand.</b> The writer writes <c>mc:MustUnderstand</c> only where the format writer names a token with
/// <see cref="UseMustUnderstand"/>, which is for content that carried it, and where the text of preserved content has it (FR-PKG-284).
/// </para>
/// <para>One writer serves one part and is not thread-safe.</para>
/// </remarks>
public sealed partial class MceWriter
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string XmlPrefix = "xml";
    private const string XmlnsPrefix = "xmlns";
    private const int KindCount = 5;

    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private readonly TokenSet[] _sets = new TokenSet[KindCount];
    private bool _needsMce;
    private bool _rootWritten;
    private int _editedBlocks;

    /// <summary>Initializes a new instance for one part.</summary>
    /// <param name="scope">The operation, which gives the diagnostics.</param>
    /// <param name="readContext">
    /// The markup-compatibility values the part had when it was read (<see cref="MceXmlReader.PartContext"/>), which give the order of the
    /// tokens, or <see langword="null"/> for a part that was not read, whose tokens are all in alphabetical order.
    /// </param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public MceWriter(OperationScope scope, McePartContext? readContext = null, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _diagnostics = scope.Diagnostics;
        _partName = partName;
        _sets[(int)MceAttributeKind.Ignorable] = new TokenSet(readContext?.Ignorable);
        _sets[(int)MceAttributeKind.ProcessContent] = new TokenSet(readContext?.ProcessContent);
        _sets[(int)MceAttributeKind.MustUnderstand] = new TokenSet(readContext?.MustUnderstand);
        _sets[(int)MceAttributeKind.PreserveElements] = new TokenSet(readContext?.PreserveElements);
        _sets[(int)MceAttributeKind.PreserveAttributes] = new TokenSet(readContext?.PreserveAttributes);
    }

    /// <summary>Gets a value indicating whether the root's attributes have been written; the writer takes no more tokens after that.</summary>
    public bool IsRootWritten => _rootWritten;

    /// <summary>
    /// Asks for the <c>mc</c> declaration on the root although no markup-compatibility attribute is written there, for a part that will
    /// hold edited or new <c>mc:AlternateContent</c> blocks (FR-PKG-280).
    /// </summary>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void RequireMceNamespace()
    {
        ThrowIfRootWritten();
        _needsMce = true;
    }

    /// <summary>Adds a prefix to the <c>mc:Ignorable</c> of the root: the namespace is ignorable in the part (FR-PKG-280, SR-PPTX-040).</summary>
    /// <param name="prefix">The prefix as the content uses it.</param>
    /// <param name="namespaceUri">The namespace it names.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is not a prefix or <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UseIgnorable(string prefix, string namespaceUri)
    {
        Add(MceAttributeKind.Ignorable, prefix, namespaceUri, nameof(prefix));
    }

    /// <summary>Adds a prefix to the <c>mc:MustUnderstand</c> of the root, for preserved content that carried it (FR-PKG-284).</summary>
    /// <param name="prefix">The prefix as the content uses it.</param>
    /// <param name="namespaceUri">The namespace it names.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is not a prefix or <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UseMustUnderstand(string prefix, string namespaceUri)
    {
        Add(MceAttributeKind.MustUnderstand, prefix, namespaceUri, nameof(prefix));
    }

    /// <summary>Adds a name to the <c>mc:ProcessContent</c> of the root, for the wrappers of preserved content (FR-PKG-233, FR-PKG-241).</summary>
    /// <param name="qualifiedName">A qualified element name or <c>prefix:*</c>, as the content uses it.</param>
    /// <param name="namespaceUri">The namespace its prefix names; empty for a name without a prefix in no namespace.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="qualifiedName"/> is not a name, or it has a prefix and <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UseProcessContent(string qualifiedName, string namespaceUri)
    {
        Add(MceAttributeKind.ProcessContent, qualifiedName, namespaceUri, nameof(qualifiedName));
    }

    /// <summary>Adds a name to the <c>mc:PreserveElements</c> of the root (FR-PKG-241).</summary>
    /// <param name="qualifiedName">A qualified element name or <c>prefix:*</c>, as the content uses it.</param>
    /// <param name="namespaceUri">The namespace its prefix names; empty for a name without a prefix in no namespace.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="qualifiedName"/> is not a name, or it has a prefix and <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UsePreserveElements(string qualifiedName, string namespaceUri)
    {
        Add(MceAttributeKind.PreserveElements, qualifiedName, namespaceUri, nameof(qualifiedName));
    }

    /// <summary>Adds a name to the <c>mc:PreserveAttributes</c> of the root (FR-PKG-241).</summary>
    /// <param name="qualifiedName">A qualified attribute name or <c>prefix:*</c>, as the content uses it.</param>
    /// <param name="namespaceUri">The namespace its prefix names; empty for an attribute name without a prefix.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="qualifiedName"/> is not a name, or it has a prefix and <paramref name="namespaceUri"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void UsePreserveAttributes(string qualifiedName, string namespaceUri)
    {
        Add(MceAttributeKind.PreserveAttributes, qualifiedName, namespaceUri, nameof(qualifiedName));
    }

    /// <summary>
    /// Writes the namespace declarations of the root, those of <paramref name="declarations"/> together with <c>mc</c> and the prefixes
    /// of the markup-compatibility values, and then the values as attributes (FR-PKG-280).
    /// </summary>
    /// <param name="writer">The writer, positioned in the start tag of the root element, right after <see cref="XmlWriter.WriteStartElement(string?, string, string?)"/>.</param>
    /// <param name="declarations">The root's declarations, in the order of the owning chapter; this method adds its own and writes them all, so the caller does not call <see cref="NamespaceDeclarations.WriteTo"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The <c>mc</c> prefix is bound to another namespace in <paramref name="declarations"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has been written already.</exception>
    /// <remarks>
    /// With nothing to write and no <see cref="RequireMceNamespace"/>, the method writes <paramref name="declarations"/> only. A caller
    /// writes the other attributes of the root after it.
    /// </remarks>
    public void WriteRootDeclarations(XmlWriter writer, NamespaceDeclarations declarations)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(declarations);
        ThrowIfRootWritten();
        _rootWritten = true;

        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> declaration in declarations.GetOrdered())
        {
            bindings[declaration.Key] = declaration.Value;
        }

        if (_needsMce)
        {
            _ = declarations.Add(MceNamespace.ConventionalPrefix, MceNamespace.Uri);
            bindings[MceNamespace.ConventionalPrefix] = MceNamespace.Uri;
        }

        var attributes = new List<KeyValuePair<string, string>>(KindCount);
        AddAttribute(attributes, MceNamespace.Ignorable, MceAttributeKind.Ignorable, bindings, declarations);
        AddAttribute(attributes, MceNamespace.MustUnderstand, MceAttributeKind.MustUnderstand, bindings, declarations);
        AddAttribute(attributes, MceNamespace.ProcessContent, MceAttributeKind.ProcessContent, bindings, declarations);
        AddAttribute(attributes, MceNamespace.PreserveElements, MceAttributeKind.PreserveElements, bindings, declarations);
        AddAttribute(attributes, MceNamespace.PreserveAttributes, MceAttributeKind.PreserveAttributes, bindings, declarations);

        declarations.WriteTo(writer);
        foreach (KeyValuePair<string, string> attribute in attributes)
        {
            writer.WriteAttributeString(MceNamespace.ConventionalPrefix, attribute.Key, MceNamespace.Uri, attribute.Value);
        }
    }

    // Resolves the tokens of one kind against the root's bindings, declares what they need, and adds the attribute when there are tokens.
    private void AddAttribute(
        List<KeyValuePair<string, string>> attributes,
        string name,
        MceAttributeKind kind,
        Dictionary<string, string> bindings,
        NamespaceDeclarations declarations)
    {
        List<Token> tokens = _sets[(int)kind].Ordered();
        if (tokens.Count == 0)
        {
            return;
        }

        bool prefixKind = IsPrefixKind(kind);
        var values = new List<string>(tokens.Count);
        foreach (Token token in tokens)
        {
            values.Add(Resolve(token, prefixKind, bindings, declarations));
        }

        attributes.Add(new KeyValuePair<string, string>(name, string.Join(' ', values)));
    }

    private static string Resolve(Token token, bool prefixKind, Dictionary<string, string> bindings, NamespaceDeclarations declarations)
    {
        if (token.NamespaceUri.Length == 0 || string.Equals(token.NamespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal))
        {
            // A name in no namespace, or one in the XML namespace, which XML binds to xml.
            return token.Text;
        }

        _ = TrySplit(token.Text, prefixKind, out string prefix, out string localName);
        string effective = Bind(prefix, token.NamespaceUri, bindings, declarations);
        if (prefixKind)
        {
            return effective;
        }

        return effective.Length == 0 ? localName : effective + ":" + localName;
    }

    // The prefix that names the namespace at the root: the one asked for when it is free or already names it, else the first free one of
    // the prefix followed by a number.
    private static string Bind(string prefix, string namespaceUri, Dictionary<string, string> bindings, NamespaceDeclarations declarations)
    {
        if (bindings.TryGetValue(prefix, out string? existing))
        {
            if (string.Equals(existing, namespaceUri, StringComparison.Ordinal))
            {
                return prefix;
            }

            string stem = prefix.Length == 0 ? "ns" : prefix;
            for (int number = 1; ; number++)
            {
                string candidate = stem + number.ToString(CultureInfo.InvariantCulture);
                if (!bindings.ContainsKey(candidate))
                {
                    return Declare(candidate, namespaceUri, bindings, declarations);
                }
            }
        }

        return Declare(prefix, namespaceUri, bindings, declarations);
    }

    private static string Declare(string prefix, string namespaceUri, Dictionary<string, string> bindings, NamespaceDeclarations declarations)
    {
        bindings[prefix] = namespaceUri;
        _ = declarations.Add(prefix, namespaceUri);
        return prefix;
    }

    private void Add(MceAttributeKind kind, string token, string namespaceUri, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(token, parameterName);
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ThrowIfRootWritten();
        if (!TrySplit(token, IsPrefixKind(kind), out string prefix, out _))
        {
            throw new ArgumentException("The token is not a valid " + (IsPrefixKind(kind) ? "prefix." : "qualified name."), parameterName);
        }

        if (string.Equals(prefix, XmlnsPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("The xmlns prefix cannot be used in markup-compatibility values.", parameterName);
        }

        if ((prefix.Length > 0 || IsPrefixKind(kind)) && namespaceUri.Length == 0)
        {
            throw new ArgumentException("A prefix needs the namespace it names.", nameof(namespaceUri));
        }

        if (string.Equals(prefix, XmlPrefix, StringComparison.Ordinal) && !string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal))
        {
            throw new ArgumentException("The xml prefix names only the XML namespace.", nameof(namespaceUri));
        }

        _sets[(int)kind].Add(new Token(token, namespaceUri));
        _needsMce = true;
    }

    private void ThrowIfRootWritten()
    {
        if (_rootWritten)
        {
            throw new InvalidOperationException("The root element has been written; markup-compatibility values can no longer be added.");
        }
    }

    private static bool IsPrefixKind(MceAttributeKind kind)
    {
        return kind is MceAttributeKind.Ignorable or MceAttributeKind.MustUnderstand;
    }

    // Splits a token of the kind into the prefix and the local part (empty for a prefix token, "*" for a wildcard); false when it is none.
    private static bool TrySplit(string token, bool prefixKind, out string prefix, out string localName)
    {
        prefix = string.Empty;
        localName = string.Empty;
        int colon = token.IndexOf(':', StringComparison.Ordinal);
        if (prefixKind)
        {
            prefix = token;
            return colon < 0 && IsNcName(token);
        }

        if (colon < 0)
        {
            localName = token;
            return IsNcName(token);
        }

        prefix = token[..colon];
        localName = token[(colon + 1)..];
        return IsNcName(prefix) && (string.Equals(localName, MceNamespace.Wildcard, StringComparison.Ordinal) || IsNcName(localName));
    }

    private static bool IsNcName(string name)
    {
        if (name.Length == 0 || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            if (!XmlConvert.IsNCNameChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }

    // A token and the namespace its prefix names.
    private readonly record struct Token(string Text, string NamespaceUri);

    // The distinct tokens of one kind that content uses, ordered as the part had them and then alphabetically.
    private sealed class TokenSet
    {
        private readonly Dictionary<Token, int> _rank = [];
        private readonly HashSet<Token> _seen = [];
        private readonly HashSet<string> _namespaces = new(StringComparer.Ordinal);
        private readonly List<Token> _items = [];

        public TokenSet(IReadOnlyList<KeyValuePair<string, string>>? read)
        {
            if (read is null)
            {
                return;
            }

            for (int i = 0; i < read.Count; i++)
            {
                _ = _rank.TryAdd(new Token(read[i].Key, read[i].Value), i);
            }
        }

        public void Add(Token token)
        {
            if (_seen.Add(token))
            {
                _items.Add(token);
                _ = _namespaces.Add(token.NamespaceUri);
            }
        }

        public bool Contains(string namespaceUri)
        {
            return _namespaces.Contains(namespaceUri);
        }

        public List<Token> Ordered()
        {
            var ordered = new List<Token>(_items);
            ordered.Sort(Compare);
            return ordered;
        }

        private int Compare(Token left, Token right)
        {
            bool leftRead = _rank.TryGetValue(left, out int leftRank);
            bool rightRead = _rank.TryGetValue(right, out int rightRank);
            if (leftRead && rightRead)
            {
                return leftRank.CompareTo(rightRank);
            }

            if (leftRead != rightRead)
            {
                return leftRead ? -1 : 1;
            }

            int byToken = string.CompareOrdinal(left.Text, right.Text);
            return byToken != 0 ? byToken : string.CompareOrdinal(left.NamespaceUri, right.NamespaceUri);
        }
    }
}
