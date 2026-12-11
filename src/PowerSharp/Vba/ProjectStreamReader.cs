// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba;

/// <summary>
/// Reads the <c>PROJECT</c> stream of a VBA project: the <c>name=value</c> properties, the module lists, the protection values
/// <c>CMG</c>, <c>DPB</c> and <c>GC</c>, and the <c>[Host Extender Info]</c> and <c>[Workspace]</c> sections (FR-VBA-060 to
/// FR-VBA-064; [MS-OVBA] 2.3.1).
/// </summary>
/// <remarks>
/// <para>
/// The stream is text in the project code page: <c>ID="{guid}"</c>, the lists (<c>Document=name/&amp;Hcookie</c>, <c>Module=</c>,
/// <c>Class=</c>, <c>BaseClass=</c>), then <c>Package=</c>, <c>HelpFile</c>, <c>ExeName32</c>, <c>Name</c>, <c>HelpContextID</c>,
/// <c>Description</c>, <c>VersionCompatible32</c>, <c>CMG</c>, <c>DPB</c> and <c>GC</c>, and finally the sections, each opened by a
/// line in square brackets. Lines end in CR LF; a lone CR or LF is accepted as well, and blank lines are skipped. The text is split
/// on the bytes, which is safe for every Windows MBCS page, because a trail byte is never 0x0D or 0x0A, and each line is decoded
/// on its own.
/// </para>
/// <para>
/// Nothing is interpreted or cracked: every line is kept as it was read in <see cref="ProjectStreamData.Lines"/>, with its key and its
/// value with the surrounding quotes removed, so that <c>CMG</c>, <c>DPB</c> and <c>GC</c> reach the writer verbatim (FR-VBA-061). The
/// sections keep their lines and their exact bytes (FR-VBA-062). A line that is not <c>name=value</c> is kept too and never fails
/// the read: the stream is a text file that hosts and users edit, and the specification defines no diagnostic for a damaged one, so
/// a stream that is odd is read as far as it makes sense.
/// </para>
/// <para>
/// The module lists are read by <see cref="ProjectModuleDeclarations"/>, which <see cref="ModuleReader"/> and
/// <see cref="ModuleKindResolver"/> already use; <see cref="ProjectStreamData.Declarations"/> hands the very same object to
/// <see cref="ModuleReader.Read"/>, which then gives each document module the cookie of its <c>Document=</c> line (FR-VBA-064).
/// </para>
/// <para>
/// The stream is read in one piece after its length is checked against <see cref="MaxBytes"/> (FR-VBA-181).
/// </para>
/// </remarks>
internal static class ProjectStreamReader
{
    /// <summary>The most bytes the <c>PROJECT</c> stream may have (spec 33 states no bound; see the report of T33.01.06). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const long MaxBytes = 16L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxBytes"/> in a limit failure.</summary>
    internal const string LimitName = "MaxVbaProjectStreamBytes";

    /// <summary>The part name that diagnostics of the stream carry.</summary>
    internal const string PartName = VbaProjectStorage.ProjectStreamName;

    /// <summary>The name of the section that the host extenders are listed in.</summary>
    internal const string HostExtenderSectionName = "[Host Extender Info]";

    /// <summary>The name of the section that the editor's window layout is listed in.</summary>
    internal const string WorkspaceSectionName = "[Workspace]";

    /// <summary>The name of the document module that stands for the presentation itself.</summary>
    internal const string PresentationModuleName = "ThisPresentation";

    /// <summary>
    /// Reads the <c>PROJECT</c> stream of an opened project.
    /// </summary>
    /// <param name="stream">The <c>PROJECT</c> stream, or <see langword="null"/> when the project has none, which gives no data.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="maxBytes">The most bytes accepted, <see cref="MaxBytes"/> by default.</param>
    /// <returns>The parsed stream, or <see langword="null"/> when <paramref name="stream"/> is <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not positive or is above <see cref="MaxBytes"/>.</exception>
    /// <exception cref="CorruptDocumentException">The stream's sector chain is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream is longer than <paramref name="maxBytes"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static ProjectStreamData? Read(CfbStreamEntry? stream, Encoding encoding, OperationScope scope, long maxBytes = MaxBytes)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBytes, MaxBytes);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (stream is null)
        {
            return null;
        }

        long length = stream.Length;
        if (length > maxBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(LimitName), maxBytes, length, new DiagnosticLocation(PartName: PartName));
        }

        // length is at most maxBytes, so the array is sized from a checked value (FR-VBA-181).
        byte[] bytes = new byte[(int)length];
        using (Stream content = stream.OpenRead())
        {
            content.ReadExactly(bytes);
        }

        return Parse(bytes, encoding);
    }

    /// <summary>Parses the bytes of a <c>PROJECT</c> stream (FR-VBA-060 to FR-VBA-064). The caller has sized them against its limits.</summary>
    /// <param name="bytes">The bytes of the stream.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <returns>The parsed stream; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> is <see langword="null"/>.</exception>
    internal static ProjectStreamData Parse(ReadOnlySpan<byte> bytes, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);

        var lines = new List<ProjectStreamLine>();
        var sections = new List<ProjectStreamSection>();
        string? header = null;
        int sectionStart = 0;
        List<string> sectionLines = [];
        int position = 0;
        while (position < bytes.Length)
        {
            int lineStart = position;
            int relative = bytes[position..].IndexOfAny((byte)'\r', (byte)'\n');
            int lineEnd = relative < 0 ? bytes.Length : position + relative;
            position = lineEnd;
            if (position < bytes.Length)
            {
                bool crLf = bytes[position] == '\r' && position + 1 < bytes.Length && bytes[position + 1] == '\n';
                position += crLf ? 2 : 1;
            }

            string text = encoding.GetString(bytes[lineStart..lineEnd]);
            string trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed[0] == '[')
            {
                if (header is not null)
                {
                    sections.Add(new ProjectStreamSection(header, sectionLines, bytes[sectionStart..lineStart].ToArray()));
                }

                header = trimmed;
                sectionStart = lineStart;
                sectionLines = [];
            }
            else if (header is null)
            {
                lines.Add(ProjectStreamLine.Parse(text));
            }
            else
            {
                sectionLines.Add(text);
            }
        }

        if (header is not null)
        {
            sections.Add(new ProjectStreamSection(header, sectionLines, bytes[sectionStart..].ToArray()));
        }

        // The lists are read by the type the module reader already takes; it scans the same lines up to the first section.
        return new ProjectStreamData(lines, sections, ProjectModuleDeclarations.Parse(bytes, encoding));
    }
}

/// <summary>
/// One line of the property part of the <c>PROJECT</c> stream, as read: its text, and when it is <c>name=value</c> the key and the
/// value (FR-VBA-060, FR-VBA-061).
/// </summary>
/// <param name="Text">The line as decoded, without its line ending.</param>
/// <param name="Key">The key, trimmed, or <see langword="null"/> when the line is not <c>name=value</c>.</param>
/// <param name="Value">The value, trimmed and with one pair of surrounding double quotes removed, or <see langword="null"/> when the line is not <c>name=value</c>.</param>
internal sealed record ProjectStreamLine(string Text, string? Key, string? Value)
{
    /// <summary>Gets the text after the <c>=</c> exactly as it stands in the line (quotes and blanks included), or <see langword="null"/> when the line is not <c>name=value</c>.</summary>
    internal string? RawValue => Key is null ? null : Text[(Text.IndexOf('=', StringComparison.Ordinal) + 1)..];

    /// <summary>Splits a line at its first <c>=</c>; a line with no <c>=</c> or an empty key has no key and no value.</summary>
    /// <param name="text">The line without its line ending.</param>
    /// <returns>The line.</returns>
    internal static ProjectStreamLine Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int equals = text.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            return new ProjectStreamLine(text, null, null);
        }

        string key = text[..equals].Trim();
        if (key.Length == 0)
        {
            return new ProjectStreamLine(text, null, null);
        }

        return new ProjectStreamLine(text, key, Unquote(text[(equals + 1)..].Trim()));
    }

    private static string Unquote(string value)
    {
        return value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
    }
}

/// <summary>
/// A section of the <c>PROJECT</c> stream (<c>[Host Extender Info]</c>, <c>[Workspace]</c> or one the reader does not know): its
/// header, its lines and its exact bytes, kept verbatim (FR-VBA-062).
/// </summary>
/// <param name="Header">The header line, trimmed, with its square brackets.</param>
/// <param name="Lines">The lines after the header up to the next section, as decoded and without line endings; blank lines are left out.</param>
/// <param name="RawBytes">The bytes from the start of the header line to the start of the next section or the end of the stream, line endings included.</param>
internal sealed record ProjectStreamSection(string Header, IReadOnlyList<string> Lines, ReadOnlyMemory<byte> RawBytes);

/// <summary>A <c>Document=name/&amp;Hcookie</c> line of the <c>PROJECT</c> stream (FR-VBA-064).</summary>
/// <param name="Name">The name of the document module.</param>
/// <param name="Cookie">The cookie, the 32 bits of the hexadecimal value read as a signed integer, or <see langword="null"/> when the line has none.</param>
internal readonly record struct ProjectDocumentDeclaration(string Name, int? Cookie);

/// <summary>
/// The parsed <c>PROJECT</c> stream (FR-VBA-060 to FR-VBA-064). The values are kept as read: the protection values are the text
/// between the quotes, never decoded.
/// </summary>
internal sealed class ProjectStreamData
{
    private readonly IReadOnlyList<ProjectStreamLine> _lines;
    private readonly IReadOnlyList<ProjectStreamSection> _sections;

    internal ProjectStreamData(IReadOnlyList<ProjectStreamLine> lines, IReadOnlyList<ProjectStreamSection> sections, ProjectModuleDeclarations declarations)
    {
        _lines = lines;
        _sections = sections;
        Declarations = declarations;

        var documents = new List<ProjectDocumentDeclaration>();
        var modules = new List<string>();
        var classes = new List<string>();
        var baseClasses = new List<string>();
        foreach (ProjectStreamLine line in lines)
        {
            if (line.Key is null || line.Value is null || line.Value.Length == 0)
            {
                continue;
            }

            if (line.Key.Equals("Document", StringComparison.OrdinalIgnoreCase))
            {
                int slash = line.Value.IndexOf('/', StringComparison.Ordinal);
                string name = (slash < 0 ? line.Value : line.Value[..slash]).Trim();
                if (name.Length > 0)
                {
                    documents.Add(new ProjectDocumentDeclaration(name, declarations.TryGetDocumentCookie(name, out int cookie) ? cookie : null));
                }
            }
            else if (line.Key.Equals("Module", StringComparison.OrdinalIgnoreCase))
            {
                modules.Add(line.Value);
            }
            else if (line.Key.Equals("Class", StringComparison.OrdinalIgnoreCase))
            {
                classes.Add(line.Value);
            }
            else if (line.Key.Equals("BaseClass", StringComparison.OrdinalIgnoreCase))
            {
                baseClasses.Add(line.Value);
            }
        }

        Documents = documents;
        Modules = modules;
        Classes = classes;
        BaseClasses = baseClasses;
        ProjectId = Guid.TryParse(Find("ID"), out Guid id) ? id : null;
        Cmg = Find("CMG");
        Dpb = Find("DPB");
        Gc = Find("GC");
        IsLocked = !string.IsNullOrWhiteSpace(Dpb);
        PresentationDocument = ChoosePresentationDocument(documents);
    }

    /// <summary>Gets every line of the property part in stream order, the lists and the protection values included, with the section lines left out.</summary>
    internal IReadOnlyList<ProjectStreamLine> Lines => _lines;

    /// <summary>Gets the sections in stream order: <c>[Host Extender Info]</c>, <c>[Workspace]</c> and any other, each kept verbatim (FR-VBA-062).</summary>
    internal IReadOnlyList<ProjectStreamSection> Sections => _sections;

    /// <summary>Gets the module lists, for <see cref="ModuleReader.Read"/> and <see cref="ModuleKindResolver"/>.</summary>
    internal ProjectModuleDeclarations Declarations { get; }

    /// <summary>Gets the <c>Document=</c> lines in stream order, with their cookies (FR-VBA-064).</summary>
    internal IReadOnlyList<ProjectDocumentDeclaration> Documents { get; }

    /// <summary>Gets the names under <c>Module=</c> in stream order: the standard modules.</summary>
    internal IReadOnlyList<string> Modules { get; }

    /// <summary>Gets the names under <c>Class=</c> in stream order: the class modules.</summary>
    internal IReadOnlyList<string> Classes { get; }

    /// <summary>Gets the names under <c>BaseClass=</c> in stream order: the code behind the designers.</summary>
    internal IReadOnlyList<string> BaseClasses { get; }

    /// <summary>Gets the project GUID of the <c>ID</c> line, or <see langword="null"/> when there is none or it is not a GUID.</summary>
    internal Guid? ProjectId { get; }

    /// <summary>Gets the value of <c>Name</c>, or <see langword="null"/>.</summary>
    internal string? Name => Find("Name");

    /// <summary>Gets the value of <c>Description</c>, or <see langword="null"/>.</summary>
    internal string? Description => Find("Description");

    /// <summary>Gets the value of <c>HelpFile</c>, or <see langword="null"/>.</summary>
    internal string? HelpFile => Find("HelpFile");

    /// <summary>Gets the value of <c>HelpContextID</c> as written, or <see langword="null"/>.</summary>
    internal string? HelpContextId => Find("HelpContextID");

    /// <summary>Gets the value of <c>ExeName32</c>, or <see langword="null"/>.</summary>
    internal string? ExeName32 => Find("ExeName32");

    /// <summary>Gets the value of <c>Package</c>, or <see langword="null"/>.</summary>
    internal string? Package => Find("Package");

    /// <summary>Gets the value of <c>VersionCompatible32</c>, or <see langword="null"/>.</summary>
    internal string? VersionCompatible32 => Find("VersionCompatible32");

    /// <summary>Gets the encrypted protection state (<c>CMG</c>) as written between the quotes, or <see langword="null"/> when the line is absent.</summary>
    internal string? Cmg { get; }

    /// <summary>Gets the encrypted password (<c>DPB</c>) as written between the quotes, or <see langword="null"/> when the line is absent.</summary>
    internal string? Dpb { get; }

    /// <summary>Gets the encrypted visibility state (<c>GC</c>) as written between the quotes, or <see langword="null"/> when the line is absent.</summary>
    internal string? Gc { get; }

    /// <summary>Gets a value indicating whether the project is locked: a <c>DPB</c> value that is not empty is present (FR-VBA-061).</summary>
    internal bool IsLocked { get; }

    /// <summary>
    /// Gets the document module that stands for the presentation itself, or <see langword="null"/> when it cannot be told (FR-VBA-064).
    /// </summary>
    internal ProjectDocumentDeclaration? PresentationDocument { get; }

    /// <summary>Gets the <c>[Host Extender Info]</c> section, or <see langword="null"/> when the stream has none.</summary>
    internal ProjectStreamSection? HostExtenderInfo => FindSection(ProjectStreamReader.HostExtenderSectionName);

    /// <summary>Gets the <c>[Workspace]</c> section, or <see langword="null"/> when the stream has none.</summary>
    internal ProjectStreamSection? Workspace => FindSection(ProjectStreamReader.WorkspaceSectionName);

    /// <summary>Gets the cookie of a document module from its <c>Document=name/&amp;Hcookie</c> line.</summary>
    /// <param name="name">The module name; names compare case-insensitively.</param>
    /// <param name="cookie">The cookie.</param>
    /// <returns><see langword="true"/> when the line carries a cookie.</returns>
    internal bool TryGetDocumentCookie(string name, out int cookie)
    {
        return Declarations.TryGetDocumentCookie(name, out cookie);
    }

    /// <summary>Records what the stream says about the project on the model: whether it is locked (FR-VBA-061).</summary>
    /// <param name="project">The project.</param>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is <see langword="null"/>.</exception>
    internal void ApplyTo(VbaProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.IsLocked = IsLocked;
    }

    // The presentation's own module is the one named ThisPresentation, as ThisDocument and ThisWorkbook are in the other hosts. The
    // stream marks no document module as the host's, so a project without that name has none that can be told from a slide module.
    private static ProjectDocumentDeclaration? ChoosePresentationDocument(List<ProjectDocumentDeclaration> documents)
    {
        foreach (ProjectDocumentDeclaration document in documents)
        {
            if (document.Name.Equals(ProjectStreamReader.PresentationModuleName, StringComparison.OrdinalIgnoreCase))
            {
                return document;
            }
        }

        return null;
    }

    private string? Find(string key)
    {
        foreach (ProjectStreamLine line in _lines)
        {
            if (line.Key is not null && line.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return line.Value;
            }
        }

        return null;
    }

    private ProjectStreamSection? FindSection(string header)
    {
        foreach (ProjectStreamSection section in _sections)
        {
            if (section.Header.Equals(header, StringComparison.OrdinalIgnoreCase))
            {
                return section;
            }
        }

        return null;
    }
}
