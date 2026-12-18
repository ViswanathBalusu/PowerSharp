// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PowerSharp.Vba.Writer;

/// <summary>
/// Writes the <c>PROJECT</c> stream (the <c>name=value</c> text the host reads) and the <c>PROJECTwm</c> module name map of a project
/// (FR-VBA-063, FR-VBA-080, FR-VBA-082, FR-VBA-084, SR-VBA-003, SR-VBA-005; [MS-OVBA] 2.3.1 and 2.3.3).
/// </summary>
/// <remarks>
/// <para>
/// The <c>PROJECT</c> stream is written with CR LF line endings in the order of [MS-OVBA] 2.3.1: <c>ID</c>; one line per module in project
/// order (<c>Document=name/&amp;Hcookie</c>, <c>Module=</c>, <c>Class=</c> or, for a designer, <c>BaseClass=</c>); the <c>Package=</c> lines;
/// <c>HelpFile</c>, <c>ExeName32</c>, <c>Name</c>, <c>HelpContextID</c>, <c>Description</c> and <c>VersionCompatible32</c>; the protection values
/// <c>CMG</c>, <c>DPB</c> and <c>GC</c>; then a blank line and the sections.
/// </para>
/// <para>
/// A loaded project keeps the lines the model does not describe exactly as they were read: <c>ID</c>, <c>Package</c>, <c>ExeName32</c>,
/// <c>VersionCompatible32</c>, the protection values (never decoded, FR-VBA-061) and any line with a key this writer does not know, which
/// goes after <c>GC</c>. The module lines, <c>Name</c>, <c>HelpContextID</c>, <c>HelpFile</c> and <c>Description</c> come from the model, so
/// added and removed modules and edited properties show (FR-VBA-080, FR-VBA-082). The sections are written as the bytes they were read with
/// (FR-VBA-062), except that the lines of <c>[Workspace]</c> that name a module the project no longer has are left out. A project with no
/// section gets the <c>[Host Extender Info]</c> section of the VBA editor that [MS-OVBA] 2.3.1.18 requires.
/// </para>
/// <para>
/// A new project has the GUID of zeros as its <c>ID</c>, so the stream does not depend on chance (FR-VBA-089), <c>VersionCompatible32</c>
/// "393222000" and no protection values: it is not locked (SR-VBA-005).
/// </para>
/// <para>
/// Names were checked against the code page when the <c>dir</c> stream was written; the text is encoded leniently, so a description or a
/// preserved line with a character the code page cannot hold gets <c>?</c> instead of failing (the <c>dir</c> stream keeps the exact
/// description in its Unicode record).
/// </para>
/// </remarks>
internal static class ProjectStreamWriter
{
    /// <summary>The <c>ID</c> of a new project.</summary>
    internal const string NewProjectId = "{00000000-0000-0000-0000-000000000000}";

    /// <summary>The <c>VersionCompatible32</c> value of a new project ([MS-OVBA] 2.3.1.10).</summary>
    internal const string NewProjectVersionCompatible = "393222000";

    /// <summary>The <c>[Host Extender Info]</c> section of a new project: the VBA editor extender ([MS-OVBA] 2.3.1.18).</summary>
    internal const string DefaultHostExtenderSection = "[Host Extender Info]\r\n&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000\r\n";

    private const string NewLine = "\r\n";

    private static readonly HashSet<string> s_writtenKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "ID", "Document", "Module", "Class", "BaseClass", "Package", "HelpFile", "ExeName32", "Name", "HelpContextID", "Description",
        "VersionCompatible32", "CMG", "DPB", "GC",
    };

    /// <summary>Writes the <c>PROJECT</c> stream.</summary>
    /// <param name="project">The project.</param>
    /// <param name="loaded">What the project was loaded with, or <see langword="null"/> for a new project.</param>
    /// <param name="text">The encodings of the project code page.</param>
    /// <returns>The bytes of the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    internal static byte[] WriteProject(VbaProject project, VbaLoadedProject? loaded, VbaTextEncoding text)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(text);

        ProjectStreamData? stored = loaded?.ProjectStream;
        var builder = new StringBuilder();
        AppendStoredOr(builder, stored, "ID", "ID=\"" + NewProjectId + "\"");
        foreach (VbaModule module in project.Modules)
        {
            builder.Append(ModuleLine(module)).Append(NewLine);
        }

        AppendStored(builder, stored, "Package");
        if (!string.IsNullOrEmpty(project.HelpFile1))
        {
            builder.Append("HelpFile=").Append(Quote(project.HelpFile1)).Append(NewLine);
        }

        AppendStored(builder, stored, "ExeName32");
        builder.Append("Name=").Append(Quote(project.Name)).Append(NewLine);
        builder.Append("HelpContextID=\"").Append(project.HelpContextId.ToString(CultureInfo.InvariantCulture)).Append('"').Append(NewLine);
        if (!string.IsNullOrEmpty(project.Description))
        {
            builder.Append("Description=").Append(Quote(project.Description)).Append(NewLine);
        }

        AppendStoredOr(builder, stored, "VersionCompatible32", "VersionCompatible32=\"" + NewProjectVersionCompatible + "\"");
        AppendStored(builder, stored, "CMG");
        AppendStored(builder, stored, "DPB");
        AppendStored(builder, stored, "GC");
        if (stored is not null)
        {
            foreach (ProjectStreamLine line in stored.Lines)
            {
                if (line.Key is null || !s_writtenKeys.Contains(line.Key))
                {
                    builder.Append(line.Text).Append(NewLine);
                }
            }
        }

        builder.Append(NewLine);
        using var output = new MemoryStream();
        output.Write(text.EncodeLenient(builder.ToString()));
        if (stored is null || stored.Sections.Count == 0)
        {
            output.Write(text.EncodeLenient(DefaultHostExtenderSection));
        }
        else
        {
            HashSet<string> removed = RemovedModules(project, loaded!);
            foreach (ProjectStreamSection section in stored.Sections)
            {
                WriteSection(output, section, removed, text);
            }
        }

        return output.ToArray();
    }

    /// <summary>
    /// Writes the <c>PROJECTwm</c> stream: for each module in project order its name in the code page and a zero byte, then its name in
    /// UTF-16 and a zero character, and finally the two zero bytes that end the map (FR-VBA-063, [MS-OVBA] 2.3.3).
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="text">The encodings of the project code page.</param>
    /// <returns>The bytes of the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    internal static byte[] WriteProjectWm(VbaProject project, VbaTextEncoding text)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(text);

        using var output = new MemoryStream();
        foreach (VbaModule module in project.Modules)
        {
            output.Write(text.EncodeLenient(module.Name));
            output.WriteByte(0);
            output.Write(Encoding.Unicode.GetBytes(module.Name));
            output.WriteByte(0);
            output.WriteByte(0);
        }

        output.WriteByte(0);
        output.WriteByte(0);
        return output.ToArray();
    }

    private static string ModuleLine(VbaModule module)
    {
        return module.Kind switch
        {
            VbaModuleKind.Document => string.Create(
                CultureInfo.InvariantCulture,
                $"Document={module.Name}/&H{unchecked((uint)(module.DocumentModuleCookie ?? 0)):X8}"),
            VbaModuleKind.Class => "Class=" + module.Name,
            VbaModuleKind.Designer => "BaseClass=" + module.Name,
            _ => "Module=" + module.Name,
        };
    }

    // A value in double quotes; a quote inside is doubled and a line break, which would end the line, becomes a space.
    private static string Quote(string value)
    {
        StringBuilder builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            if (c == '"')
            {
                builder.Append("\"\"");
            }
            else
            {
                builder.Append(c is '\r' or '\n' ? ' ' : c);
            }
        }

        return builder.Append('"').ToString();
    }

    // The lines of a key exactly as they were read.
    private static void AppendStored(StringBuilder builder, ProjectStreamData? stored, string key)
    {
        if (stored is null)
        {
            return;
        }

        foreach (ProjectStreamLine line in stored.Lines)
        {
            if (line.Key is not null && line.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                builder.Append(line.Text).Append(NewLine);
            }
        }
    }

    private static void AppendStoredOr(StringBuilder builder, ProjectStreamData? stored, string key, string fallback)
    {
        int length = builder.Length;
        AppendStored(builder, stored, key);
        if (builder.Length == length)
        {
            builder.Append(fallback).Append(NewLine);
        }
    }

    private static HashSet<string> RemovedModules(VbaProject project, VbaLoadedProject loaded)
    {
        var removed = new HashSet<string>(loaded.ModuleNames, StringComparer.OrdinalIgnoreCase);
        foreach (VbaModule module in project.Modules)
        {
            removed.Remove(module.Name);
        }

        return removed;
    }

    // The section as read; in [Workspace], the lines whose key is a module that was removed are left out.
    private static void WriteSection(MemoryStream output, ProjectStreamSection section, HashSet<string> removed, VbaTextEncoding text)
    {
        ReadOnlySpan<byte> raw = section.RawBytes.Span;
        if (removed.Count == 0 || !section.Header.Equals(ProjectStreamReader.WorkspaceSectionName, StringComparison.OrdinalIgnoreCase))
        {
            output.Write(raw);
            return;
        }

        int position = 0;
        while (position < raw.Length)
        {
            int newline = raw[position..].IndexOf((byte)'\n');
            int end = newline < 0 ? raw.Length : position + newline + 1;
            ReadOnlySpan<byte> line = raw[position..end];
            int equals = line.IndexOf((byte)'=');
            bool drop = position > 0
                && equals > 0
                && removed.Contains(text.Lenient.GetString(line[..equals]).Trim());
            if (!drop)
            {
                output.Write(line);
            }

            position = end;
        }
    }
}
