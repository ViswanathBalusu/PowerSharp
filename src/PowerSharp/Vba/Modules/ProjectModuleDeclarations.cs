// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Vba.Modules;

/// <summary>
/// The module lists of the <c>PROJECT</c> stream that decide a module's kind: the names under <c>Document=</c>, <c>Module=</c>,
/// <c>Class=</c> and <c>BaseClass=</c>, and the cookies of <c>Document=name/&amp;Hcookie</c> lines (FR-VBA-024, FR-VBA-064; [MS-OVBA]
/// 2.3.1).
/// </summary>
/// <remarks>
/// <para>
/// This reads nothing but those four keys. The properties, the protection values and the host sections of the stream are the business
/// of T33.01.06 (FR-VBA-060 to FR-VBA-062), which can hand its own lists to <see cref="ModuleKindResolver"/> through the members below.
/// The scan stops at the first section header (a line that starts with <c>[</c>), because <c>[Host Extender Info]</c> and
/// <c>[Workspace]</c> use keys of their own that must not be mistaken for module lists.
/// </para>
/// <para>
/// Names compare case-insensitively, as VBA identifiers do. A line that has no <c>=</c>, an empty name or an unknown key is ignored.
/// The caller sizes the bytes it passes in against its limits before it reads the stream.
/// </para>
/// </remarks>
internal sealed class ProjectModuleDeclarations
{
    private readonly HashSet<string> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _baseClasses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _cookies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets declarations without any module, for a project that has no <c>PROJECT</c> stream.</summary>
    internal static ProjectModuleDeclarations Empty { get; } = new();

    /// <summary>Parses the bytes of a <c>PROJECT</c> stream.</summary>
    /// <param name="projectStream">The bytes of the stream.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <returns>The declarations; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> is <see langword="null"/>.</exception>
    internal static ProjectModuleDeclarations Parse(ReadOnlySpan<byte> projectStream, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        var declarations = new ProjectModuleDeclarations();
        string text = encoding.GetString(projectStream);
        int position = 0;
        while (position < text.Length)
        {
            int end = text.AsSpan(position).IndexOfAny('\r', '\n');
            ReadOnlySpan<char> line;
            if (end < 0)
            {
                line = text.AsSpan(position);
                position = text.Length;
            }
            else
            {
                line = text.AsSpan(position, end);
                position += end + 1;
            }

            line = line.Trim();
            if (line.Length > 0 && line[0] == '[')
            {
                break;
            }

            declarations.AddLine(line);
        }

        return declarations;
    }

    /// <summary>Returns whether the module is listed under <c>Document=</c>.</summary>
    /// <param name="name">The module name.</param>
    /// <returns><see langword="true"/> for a document module.</returns>
    internal bool IsDocument(string name)
    {
        return _documents.Contains(name);
    }

    /// <summary>Returns whether the module is listed under <c>Module=</c>.</summary>
    /// <param name="name">The module name.</param>
    /// <returns><see langword="true"/> for a standard module.</returns>
    internal bool IsStandard(string name)
    {
        return _modules.Contains(name);
    }

    /// <summary>Returns whether the module is listed under <c>Class=</c>.</summary>
    /// <param name="name">The module name.</param>
    /// <returns><see langword="true"/> for a class module.</returns>
    internal bool IsClass(string name)
    {
        return _classes.Contains(name);
    }

    /// <summary>Returns whether the module is listed under <c>BaseClass=</c>: the code behind a designer.</summary>
    /// <param name="name">The module name.</param>
    /// <returns><see langword="true"/> for a designer module.</returns>
    internal bool IsBaseClass(string name)
    {
        return _baseClasses.Contains(name);
    }

    /// <summary>Gets the cookie of a document module from its <c>Document=name/&amp;Hcookie</c> line.</summary>
    /// <param name="name">The module name.</param>
    /// <param name="cookie">The cookie, the 32 bits of the hexadecimal value read as a signed integer.</param>
    /// <returns><see langword="true"/> when the line carries a cookie.</returns>
    internal bool TryGetDocumentCookie(string name, out int cookie)
    {
        return _cookies.TryGetValue(name, out cookie);
    }

    private void AddLine(ReadOnlySpan<char> line)
    {
        int equals = line.IndexOf('=');
        if (equals <= 0)
        {
            return;
        }

        ReadOnlySpan<char> key = line[..equals].Trim();
        ReadOnlySpan<char> value = line[(equals + 1)..].Trim();
        if (key.Equals("Document", StringComparison.OrdinalIgnoreCase))
        {
            AddDocument(value);
        }
        else if (key.Equals("Module", StringComparison.OrdinalIgnoreCase))
        {
            AddName(_modules, value);
        }
        else if (key.Equals("Class", StringComparison.OrdinalIgnoreCase))
        {
            AddName(_classes, value);
        }
        else if (key.Equals("BaseClass", StringComparison.OrdinalIgnoreCase))
        {
            AddName(_baseClasses, value);
        }
    }

    // Document=Name/&H00000000: the name, a slash and the cookie as a VBA hexadecimal literal.
    private void AddDocument(ReadOnlySpan<char> value)
    {
        int slash = value.IndexOf('/');
        ReadOnlySpan<char> name = (slash < 0 ? value : value[..slash]).Trim();
        if (name.IsEmpty)
        {
            return;
        }

        string key = name.ToString();
        _documents.Add(key);
        if (slash < 0)
        {
            return;
        }

        ReadOnlySpan<char> cookie = value[(slash + 1)..].Trim();
        if (cookie.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
        {
            cookie = cookie[2..];
        }

        // A VBA literal may end in the long-integer suffix '&'.
        cookie = cookie.TrimEnd('&');
        if (cookie.Length is > 0 and <= 8
            && uint.TryParse(cookie, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint parsed))
        {
            _cookies[key] = unchecked((int)parsed);
        }
    }

    private static void AddName(HashSet<string> set, ReadOnlySpan<char> value)
    {
        if (!value.IsEmpty)
        {
            set.Add(value.ToString());
        }
    }
}
