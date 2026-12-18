// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba.Writer;

/// <summary>
/// Writes the decompressed <c>dir</c> stream of a project: the PROJECTINFORMATION records, the references and the modules, each record an id,
/// a size and that many bytes, in the order of [MS-OVBA] 2.3.4.2 (FR-VBA-084, FR-VBA-087, SR-VBA-001 to SR-VBA-004). The caller compresses
/// the result.
/// </summary>
/// <remarks>
/// <para>
/// The values come from the model where it has them (name, code page, description, help files and context, version, references, modules,
/// the private flag) and otherwise from what the project was loaded with, or from the defaults of a new project: system kind 1 (32-bit
/// Windows), locales 0x409, library flags 0, cookies 0xFFFF, no <c>PROJECTCOMPATVERSION</c>. Records the reader did not recognise are put
/// back where their section ends, in the order they were read (FR-VBA-025).
/// </para>
/// <para>
/// Each string of a pair is written in the project code page (MBCS) and as UTF-16LE (SR-VBA-002). A string that is stored only in the code
/// page (the project and module names, the stream names, the help file paths and the type library identifiers) must be encodable in it
/// (PS3305, see <see cref="VbaTextEncoding"/>); the MBCS half of a pair whose Unicode half keeps the exact text (the descriptions, the
/// constants and the reference names) replaces what the code page cannot encode with <c>?</c>. Both paths of <c>PROJECTHELPFILEPATH</c> are
/// MBCS, as [MS-OVBA] 2.3.4.2.1.7 defines them.
/// </para>
/// <para>
/// <c>MODULEOFFSET</c> is 0 for every module, the length of the empty <c>PerformanceCache</c> the writer puts in front of the source
/// (SR-VBA-004), and <c>MODULETYPE</c> is 0x21 for a standard module and 0x22 for the other kinds (SR-VBA-003).
/// </para>
/// </remarks>
internal sealed class DirStreamWriter
{
    private const uint DefaultSysKind = 1;
    private const uint DefaultLcid = 0x0409;
    private const ushort DefaultCookie = 0xFFFF;
    private const int ReservedFourBytes = 4;
    private const int ReservedTwoBytes = 2;
    private const string DirPartName = DirStreamReader.DefaultPartName;

    private readonly ArrayBufferWriter<byte> _output = new();
    private readonly VbaTextEncoding _text;

    private DirStreamWriter(VbaTextEncoding text)
    {
        _text = text;
    }

    /// <summary>Writes the decompressed <c>dir</c> stream.</summary>
    /// <param name="project">The project.</param>
    /// <param name="loaded">What the project was loaded with, or <see langword="null"/> for a new project.</param>
    /// <param name="modules">The module streams in project order.</param>
    /// <param name="text">The encodings of the project code page.</param>
    /// <returns>The records.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="loaded"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">A string stored only in the code page cannot be encoded (PS3305).</exception>
    internal static byte[] Write(VbaProject project, VbaLoadedProject? loaded, IReadOnlyList<VbaModuleStreamPlan> modules, VbaTextEncoding text)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(text);

        var writer = new DirStreamWriter(text);
        writer.WriteInformation(project, loaded);
        writer.WriteReferences(project, loaded);
        writer.WriteModules(modules, loaded);
        writer.WriteRecord(DirRecordIds.Terminator, []);
        return writer._output.WrittenSpan.ToArray();
    }

    // ---- PROJECTINFORMATION ([MS-OVBA] 2.3.4.2.1) ----

    private void WriteInformation(VbaProject project, VbaLoadedProject? loaded)
    {
        DirProjectInformation? information = loaded?.Information;
        WriteUInt32(DirRecordIds.SysKind, information?.SysKind ?? DefaultSysKind);
        if (information?.CompatVersion is { } compatVersion)
        {
            WriteUInt32(DirRecordIds.CompatVersion, compatVersion);
        }

        WriteUInt32(DirRecordIds.Lcid, information?.Lcid ?? DefaultLcid);
        WriteUInt32(DirRecordIds.LcidInvoke, information?.LcidInvoke ?? DefaultLcid);
        WriteUInt16(DirRecordIds.CodePage, unchecked((ushort)_text.CodePage));
        WriteRecord(DirRecordIds.Name, _text.EncodeStrict(project.Name, "project name", DirPartName));

        string description = project.Description ?? string.Empty;
        WriteRecord(DirRecordIds.DocString, _text.EncodeLenient(description));
        WriteRecord(DirRecordIds.DocStringUnicode, Encoding.Unicode.GetBytes(description));
        WriteRecord(DirRecordIds.HelpFile1, _text.EncodeStrict(project.HelpFile1 ?? string.Empty, "first help file path", DirPartName));
        WriteRecord(DirRecordIds.HelpFile2, _text.EncodeStrict(project.HelpFile2 ?? string.Empty, "second help file path", DirPartName));
        WriteUInt32(DirRecordIds.HelpContext, unchecked((uint)project.HelpContextId));
        WriteUInt32(DirRecordIds.LibFlags, information?.LibFlags ?? 0);

        // PROJECTVERSION: the size field is the fixed 4, then VersionMajor (4 bytes) and VersionMinor (2 bytes).
        WriteHeader(DirRecordIds.Version, sizeof(uint));
        WriteRaw32(project.Version.Major);
        WriteRaw16(project.Version.Minor);

        // The constants cannot be edited through the model, so a loaded project keeps the text it was read with.
        string constants = information is null ? FormatConstants(project.Constants) : information.Constants ?? information.ConstantsUnicode ?? string.Empty;
        string constantsUnicode = information is null ? constants : information.ConstantsUnicode ?? information.Constants ?? string.Empty;
        WriteRecord(DirRecordIds.Constants, _text.EncodeLenient(constants));
        WriteRecord(DirRecordIds.ConstantsUnicode, Encoding.Unicode.GetBytes(constantsUnicode));

        WriteUnknown(information?.UnknownRecords);
    }

    private static string FormatConstants(IReadOnlyList<VbaProjectConstant> constants)
    {
        var text = new StringBuilder();
        foreach (VbaProjectConstant constant in constants)
        {
            if (text.Length > 0)
            {
                text.Append(" : ");
            }

            text.Append(constant.Name).Append(" = ").Append(constant.Value);
        }

        return text.ToString();
    }

    // ---- PROJECTREFERENCES ([MS-OVBA] 2.3.4.2.2) ----

    private void WriteReferences(VbaProject project, VbaLoadedProject? loaded)
    {
        bool afterOriginal = false;
        foreach (VbaReference reference in project.References)
        {
            DirReference? stored = loaded is not null && loaded.References.TryGetValue(reference, out DirReference? found) ? found : null;
            string subject = "type library identifier of reference '" + MessageText.Sanitize(reference.Name) + "'";

            // A control without a name record that follows a lone REFERENCEORIGINAL would be read as part of it, so it gets an empty name record.
            if (reference.Name.Length > 0 || (afterOriginal && reference is VbaControlReference))
            {
                WriteName(reference.Name);
            }

            afterOriginal = false;
            switch (reference)
            {
                case VbaControlReference control:
                    WriteControl(control, stored, subject);
                    break;
                case VbaProjectReference other:
                    WriteProjectReference(other, stored, subject);
                    break;
                case VbaRegisteredReference registered when stored?.Kind == DirReferenceKind.Original:
                    // REFERENCEORIGINAL on its own: the record data is LibidOriginal.
                    WriteRecord(DirRecordIds.ReferenceOriginal, _text.EncodeStrict(registered.LibId, subject, DirPartName));
                    afterOriginal = true;
                    break;
                case VbaRegisteredReference registered:
                    // REFERENCEREGISTERED: SizeOfLibid, Libid, Reserved1 (4 bytes), Reserved2 (2 bytes).
                    WriteSizedStringRecord(DirRecordIds.ReferenceRegistered, _text.EncodeStrict(registered.LibId, subject, DirPartName));
                    break;
            }
        }

        WriteUnknown(loaded?.ReferenceUnknownRecords);
    }

    // REFERENCENAME: the MBCS name, then the Unicode companion (0x003E).
    private void WriteName(string name)
    {
        WriteRecord(DirRecordIds.ReferenceName, _text.EncodeLenient(name));
        WriteRecord(DirRecordIds.ReferenceNameUnicode, Encoding.Unicode.GetBytes(name));
    }

    private void WriteControl(VbaControlReference control, DirReference? stored, string subject)
    {
        if (stored?.LibIdOriginal is { } original)
        {
            WriteRecord(DirRecordIds.ReferenceOriginal, _text.EncodeStrict(original, subject, DirPartName));
        }

        // The twiddled half: SizeOfLibidTwiddled, LibidTwiddled, Reserved1 (4 bytes), Reserved2 (2 bytes).
        WriteSizedStringRecord(DirRecordIds.ReferenceControl, _text.EncodeStrict(control.LibIdTwiddled, subject, DirPartName));
        if (stored?.ExtendedName is { } extendedName)
        {
            WriteName(extendedName);
        }

        // The extended half: SizeOfLibidExtended, LibidExtended, Reserved4 (4 bytes), Reserved5 (2 bytes), OriginalTypeLib, Cookie.
        byte[] extended = _text.EncodeStrict(control.LibIdExtended, subject, DirPartName);
        WriteHeader(DirRecordIds.ReferenceControlExtended, sizeof(uint) + extended.Length + ReservedFourBytes + ReservedTwoBytes + 16 + sizeof(uint));
        WriteRaw32((uint)extended.Length);
        WriteRaw(extended);
        WriteRaw32(0);
        WriteRaw16(0);
        Span<byte> guid = stackalloc byte[16];
        control.OriginalTypeLib.TryWriteBytes(guid);
        WriteRaw(guid);
        WriteRaw32(control.Cookie);
    }

    // REFERENCEPROJECT: SizeOfLibidAbsolute, LibidAbsolute, SizeOfLibidRelative, LibidRelative, MajorVersion (4 bytes), MinorVersion (2 bytes).
    private void WriteProjectReference(VbaProjectReference reference, DirReference? stored, string subject)
    {
        byte[] absolute = _text.EncodeStrict(reference.LibIdAbsolute, subject, DirPartName);
        byte[] relative = _text.EncodeStrict(reference.LibIdRelative, subject, DirPartName);
        WriteHeader(DirRecordIds.ReferenceProject, sizeof(uint) + absolute.Length + sizeof(uint) + relative.Length + sizeof(uint) + sizeof(ushort));
        WriteRaw32((uint)absolute.Length);
        WriteRaw(absolute);
        WriteRaw32((uint)relative.Length);
        WriteRaw(relative);
        WriteRaw32(stored?.ProjectMajorVersion ?? 0);
        WriteRaw16(stored?.ProjectMinorVersion ?? 0);
    }

    // A record whose data is a 32-bit size, that many bytes and the six reserved zero bytes of REFERENCEREGISTERED and REFERENCECONTROL.
    private void WriteSizedStringRecord(ushort id, byte[] value)
    {
        WriteHeader(id, sizeof(uint) + value.Length + ReservedFourBytes + ReservedTwoBytes);
        WriteRaw32((uint)value.Length);
        WriteRaw(value);
        WriteRaw32(0);
        WriteRaw16(0);
    }

    // ---- PROJECTMODULES ([MS-OVBA] 2.3.4.2.3) ----

    private void WriteModules(IReadOnlyList<VbaModuleStreamPlan> modules, VbaLoadedProject? loaded)
    {
        WriteUInt16(DirRecordIds.Modules, checked((ushort)modules.Count));
        WriteUInt16(ModuleRecordIds.ProjectCookie, loaded?.ProjectCookie ?? DefaultCookie);
        WriteUnknown(loaded?.ModuleSectionUnknownRecords);
        foreach (VbaModuleStreamPlan plan in modules)
        {
            WriteModule(plan);
        }
    }

    private void WriteModule(VbaModuleStreamPlan plan)
    {
        VbaModule module = plan.Module;
        DirModuleRecord? stored = plan.Loaded;
        string partName = VbaProjectStorage.VbaStorageName + "/" + plan.StreamName;
        string sanitizedName = MessageText.Sanitize(module.Name);

        WriteRecord(ModuleRecordIds.Name, _text.EncodeStrict(module.Name, "name of module '" + sanitizedName + "'", partName));
        WriteRecord(ModuleRecordIds.NameUnicode, Encoding.Unicode.GetBytes(module.Name));
        WriteRecord(ModuleRecordIds.StreamName, _text.EncodeStrict(plan.StreamName, "stream name of module '" + sanitizedName + "'", partName));
        WriteRecord(ModuleRecordIds.StreamNameUnicode, Encoding.Unicode.GetBytes(plan.StreamName));

        string docString = stored?.DocStringUnicode ?? stored?.DocString ?? string.Empty;
        WriteRecord(ModuleRecordIds.DocString, _text.EncodeLenient(stored?.DocString ?? docString));
        WriteRecord(ModuleRecordIds.DocStringUnicode, Encoding.Unicode.GetBytes(docString));

        // The source starts right after an empty PerformanceCache (SR-VBA-004).
        WriteUInt32(ModuleRecordIds.Offset, 0);
        WriteUInt32(ModuleRecordIds.HelpContext, unchecked((uint)(stored?.HelpContext ?? 0)));
        WriteUInt16(ModuleRecordIds.Cookie, stored?.Cookie ?? DefaultCookie);
        WriteRecord(module.Kind == VbaModuleKind.Standard ? ModuleKindResolver.ProceduralModuleType : ModuleKindResolver.ClassModuleType, []);
        if (stored?.IsReadOnly == true)
        {
            WriteRecord(ModuleRecordIds.ReadOnly, []);
        }

        if (module.IsPrivate)
        {
            WriteRecord(ModuleRecordIds.Private, []);
        }

        WriteUnknown(stored?.UnknownRecords);
        WriteRecord(ModuleRecordIds.Terminator, []);
    }

    // ---- Records ----

    private void WriteUnknown(IReadOnlyList<DirRecord>? records)
    {
        if (records is null)
        {
            return;
        }

        foreach (DirRecord record in records)
        {
            WriteRecord(record.Id, record.Data.Span);
        }
    }

    private void WriteUInt32(ushort id, uint value)
    {
        WriteHeader(id, sizeof(uint));
        WriteRaw32(value);
    }

    private void WriteUInt16(ushort id, ushort value)
    {
        WriteHeader(id, sizeof(ushort));
        WriteRaw16(value);
    }

    private void WriteRecord(ushort id, ReadOnlySpan<byte> data)
    {
        WriteHeader(id, data.Length);
        WriteRaw(data);
    }

    private void WriteHeader(ushort id, int size)
    {
        WriteRaw16(id);
        WriteRaw32((uint)size);
    }

    private void WriteRaw16(ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(_output.GetSpan(sizeof(ushort)), value);
        _output.Advance(sizeof(ushort));
    }

    private void WriteRaw32(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_output.GetSpan(sizeof(uint)), value);
        _output.Advance(sizeof(uint));
    }

    private void WriteRaw(ReadOnlySpan<byte> data)
    {
        _output.Write(data);
    }
}
