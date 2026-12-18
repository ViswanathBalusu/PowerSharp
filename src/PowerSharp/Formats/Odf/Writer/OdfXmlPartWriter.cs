// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The four XML parts that every ODF package of a presentation has, and that a chart or other subdocument has in its own directory (FR-ODP-370).</summary>
internal enum OdfRootKind
{
    /// <summary><c>content.xml</c>, root <c>office:document-content</c>.</summary>
    Content,

    /// <summary><c>styles.xml</c>, root <c>office:document-styles</c>.</summary>
    Styles,

    /// <summary><c>meta.xml</c>, root <c>office:document-meta</c>.</summary>
    Meta,

    /// <summary><c>settings.xml</c>, root <c>office:document-settings</c>.</summary>
    Settings,
}

/// <summary>
/// Serializes one core XML part of an ODF package: the declaration, the root element with <c>office:version</c> of the target edition and the
/// namespaces that the part uses, and the children that the caller writes (OASIS ODF 1.4 Part 3 section 3.1; FR-ODP-370, FR-ODP-394).
/// </summary>
/// <remarks>
/// <para>
/// The caller writes only the children of the root, with the conventional prefixes of <see cref="OdfNamespaces"/>. They are first written into a
/// bounded buffer under a root that declares every namespace of the table, then read back once to find which of them the part uses (an element or
/// an attribute with the conventional prefix of a namespace), and finally copied under the real root, which declares <c>office:</c> and the used
/// namespaces in the fixed order of the table and nothing else. A namespace that the table does not know stays declared where the caller declared
/// it, and a namespace that a part uses only inside attribute values (a formula prefix, say) has to be named in <c>alsoDeclare</c>, because the
/// scan does not look into values. The buffer is limited by <c>MaxXmlPartBytes</c>, the limit that a reader applies to the same part, so a part
/// that this writer produces can be read back.
/// </para>
/// <para>
/// The output is that of <see cref="SafeXml.CreateWriter"/>: UTF-8 without a byte order mark, the declaration without <c>standalone</c> (ODF has
/// none) followed by CRLF, no indentation, so equal input gives equal bytes. The part is written in one go, so the callback may be called only
/// once per part and need not be repeatable.
/// </para>
/// </remarks>
internal static class OdfXmlPartWriter
{
    private const string OfficePrefix = "office";

    private static readonly SafeXmlWriterOptions s_bufferOptions = new(WriteDeclaration: false, Standalone: false);

    private static readonly SafeXmlWriterOptions s_partOptions = new(WriteDeclaration: true, Standalone: false);

    // The namespaces of the table that a part can declare, in the fixed order of the table; xml is bound by XML itself.
    private static readonly OdfNamespace[] s_declarable = BuildDeclarable();

    /// <summary>Gets the name of a core part in a package or subdocument directory.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <returns><c>content.xml</c>, <c>styles.xml</c>, <c>meta.xml</c> or <c>settings.xml</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfRootKind"/>.</exception>
    public static string PartName(OdfRootKind kind)
    {
        return kind switch
        {
            OdfRootKind.Content => "content.xml",
            OdfRootKind.Styles => "styles.xml",
            OdfRootKind.Meta => "meta.xml",
            OdfRootKind.Settings => "settings.xml",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>Gets the local name of the root element of a core part.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <returns>The local name in the <c>office:</c> namespace, for example <c>document-content</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="OdfRootKind"/>.</exception>
    public static string RootName(OdfRootKind kind)
    {
        return kind switch
        {
            OdfRootKind.Content => "document-content",
            OdfRootKind.Styles => "document-styles",
            OdfRootKind.Meta => "document-meta",
            OdfRootKind.Settings => "document-settings",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>Gets the text of <c>office:version</c> and <c>manifest:version</c> for an edition of ODF.</summary>
    /// <param name="version">The edition.</param>
    /// <returns><c>1.2</c>, <c>1.3</c> or <c>1.4</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a member of <see cref="OdfVersion"/>.</exception>
    public static string VersionText(OdfVersion version)
    {
        return version switch
        {
            OdfVersion.Odf12 => "1.2",
            OdfVersion.Odf13 => "1.3",
            OdfVersion.Odf14 => "1.4",
            _ => throw new ArgumentOutOfRangeException(nameof(version)),
        };
    }

    /// <summary>Writes a core XML part.</summary>
    /// <param name="output">The stream that receives the part. It is not closed.</param>
    /// <param name="kind">The kind of the part, which decides the root element.</param>
    /// <param name="version">The edition of ODF, written as <c>office:version</c>.</param>
    /// <param name="writeChildren">Writes the children of the root element into the writer it is given; it is called once.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="alsoDeclare">Namespaces to declare although no element or attribute name uses them, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="alsoDeclare"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> or <paramref name="version"/> is not a member of its enumeration.</exception>
    /// <exception cref="ArgumentException">The callback wrote a character that XML 1.0 forbids, or an invalid name.</exception>
    /// <exception cref="ResourceLimitExceededException">The part exceeds <c>MaxXmlPartBytes</c> or another XML limit (PS0511).</exception>
    public static void Write(
        Stream output,
        OdfRootKind kind,
        OdfVersion version,
        Action<XmlWriter> writeChildren,
        OperationScope scope,
        IReadOnlyCollection<OdfNamespace>? alsoDeclare = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(writeChildren);
        ArgumentNullException.ThrowIfNull(scope);
        string partName = PartName(kind);
        string rootName = RootName(kind);
        string versionText = VersionText(version);

        using var body = new BoundedBuffer(scope, partName);
        WriteBody(body, rootName, writeChildren);

        HashSet<OdfNamespace> used = Scan(body.ToReadOnlyStream(), scope, partName);
        _ = used.Add(OdfNamespace.Office);
        if (alsoDeclare is not null)
        {
            foreach (OdfNamespace ns in alsoDeclare)
            {
                if (OdfNamespaces.UriOf(ns) is not null && ns != OdfNamespace.Xml)
                {
                    _ = used.Add(ns);
                }
            }
        }

        Copy(body.ToReadOnlyStream(), output, rootName, versionText, used, scope, partName);
    }

    // The body is written under a root that declares every namespace of the table, so that nothing in it declares one again.
    private static void WriteBody(Stream buffer, string rootName, Action<XmlWriter> writeChildren)
    {
        using XmlWriter writer = SafeXml.CreateWriter(buffer, s_bufferOptions);
        writer.WriteStartElement(OfficePrefix, rootName, OdfNamespaces.OfficeUri);
        NamespaceDeclarations declarations = CreateDeclarations();
        foreach (OdfNamespace ns in s_declarable)
        {
            _ = declarations.Add(OdfNamespaces.PrefixOf(ns)!, OdfNamespaces.UriOf(ns)!);
        }

        declarations.WriteTo(writer);
        writeChildren(writer);
        writer.WriteEndElement();
        writer.Flush();
    }

    // The namespaces that an element or attribute name of the body uses with the conventional prefix; the root itself is skipped by the caller adding Office.
    private static HashSet<OdfNamespace> Scan(Stream body, OperationScope scope, string partName)
    {
        var used = new HashSet<OdfNamespace>();
        using XmlReader reader = OdfXmlReaderFactory.Create(body, scope, partName);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            Mark(used, reader.NamespaceURI, reader.Prefix);
            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    Mark(used, reader.NamespaceURI, reader.Prefix);
                }
                while (reader.MoveToNextAttribute());
                _ = reader.MoveToElement();
            }
        }

        return used;
    }

    private static void Mark(HashSet<OdfNamespace> used, string namespaceUri, string prefix)
    {
        OdfNamespace ns = OdfNamespaces.Identify(namespaceUri);
        if (ns is OdfNamespace.Unknown or OdfNamespace.LegacyOpenOffice or OdfNamespace.Xml)
        {
            return;
        }

        if (string.Equals(OdfNamespaces.PrefixOf(ns), prefix, StringComparison.Ordinal))
        {
            _ = used.Add(ns);
        }
    }

    private static void Copy(Stream body, Stream output, string rootName, string versionText, HashSet<OdfNamespace> used, OperationScope scope, string partName)
    {
        NamespaceDeclarations declarations = CreateDeclarations();
        foreach (OdfNamespace ns in s_declarable)
        {
            if (used.Contains(ns))
            {
                _ = declarations.Add(OdfNamespaces.PrefixOf(ns)!, OdfNamespaces.UriOf(ns)!);
            }
        }

        using XmlReader reader = OdfXmlReaderFactory.Create(body, scope, partName);
        using XmlWriter writer = SafeXml.CreateWriter(output, s_partOptions);
        writer.WriteStartElement(OfficePrefix, rootName, OdfNamespaces.OfficeUri);
        declarations.WriteTo(writer);
        writer.WriteAttributeString(OfficePrefix, "version", OdfNamespaces.OfficeUri, versionText);

        // The reader is on the root of the buffer; its children, with the declarations of the foreign namespaces that they carry, are copied.
        if (reader.MoveToContent() == XmlNodeType.Element)
        {
            int depth = reader.Depth;
            reader.Read();
            while (!reader.EOF && reader.Depth > depth)
            {
                writer.WriteNode(reader, defattr: true);
            }
        }

        writer.WriteEndElement();
        writer.Flush();
    }

    private static NamespaceDeclarations CreateDeclarations()
    {
        var prefixes = new List<string>(s_declarable.Length);
        foreach (OdfNamespace ns in s_declarable)
        {
            prefixes.Add(OdfNamespaces.PrefixOf(ns)!);
        }

        return new NamespaceDeclarations(prefixes);
    }

    private static OdfNamespace[] BuildDeclarable()
    {
        var list = new List<OdfNamespace>();
        foreach (OdfNamespace ns in Enum.GetValues<OdfNamespace>())
        {
            if (ns != OdfNamespace.Xml && OdfNamespaces.UriOf(ns) is not null)
            {
                list.Add(ns);
            }
        }

        return [.. list];
    }

    /// <summary>The memory behind the XML writer of a part: it grows by what is written and fails with PS0511 when the part passes <c>MaxXmlPartBytes</c>.</summary>
    private sealed class BoundedBuffer : MemoryStream
    {
        private readonly OperationScope _scope;
        private readonly long _limit;
        private readonly string _partName;

        public BoundedBuffer(OperationScope scope, string partName)
        {
            _scope = scope;
            _partName = partName;
            _limit = Math.Min(scope.Limits.MaxXmlPartBytes, Array.MaxLength);
        }

        public MemoryStream ToReadOnlyStream()
        {
            return new MemoryStream(GetBuffer(), 0, (int)Length, writable: false);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Charge(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Charge(buffer.Length);
            base.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            Charge(1);
            base.WriteByte(value);
        }

        private void Charge(int count)
        {
            long observed = Length + count;
            if (observed > _limit)
            {
                _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, _limit, observed, new DiagnosticLocation(PartName: _partName));
            }
        }
    }
}
