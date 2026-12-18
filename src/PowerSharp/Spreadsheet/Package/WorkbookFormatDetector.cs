// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Packaging.Cfb;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>What a compound file that holds a workbook contains (spec 16 FR-CHM-270).</summary>
internal enum CompoundWorkbookKind
{
    /// <summary>Nothing that a workbook reader knows.</summary>
    Other = 0,

    /// <summary>A <c>Package</c> stream, the OOXML workbook of an OLE embedding.</summary>
    OoxmlPackage = 1,

    /// <summary>A <c>Workbook</c> or <c>Book</c> stream: BIFF8 or an earlier BIFF version.</summary>
    LegacyBiff = 2,

    /// <summary>An <c>EncryptedPackage</c> stream: an encrypted OOXML workbook, which is not read.</summary>
    Encrypted = 3,
}

/// <summary>
/// Classifies the workbook container: the content type of the workbook part gives the OOXML format, and the streams of a compound file say what
/// it holds (spec 16 FR-CHM-270, SR-CHM-120, section 5.13.1).
/// </summary>
internal static class WorkbookFormatDetector
{
    /// <summary>The content type of the workbook part of an Xlsx workbook.</summary>
    internal const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    /// <summary>The content type of the workbook part of an Xltx template.</summary>
    internal const string XltxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml";

    /// <summary>The content type of the workbook part of an Xlsm workbook.</summary>
    internal const string XlsmContentType = "application/vnd.ms-excel.sheet.macroEnabled.main+xml";

    /// <summary>The content type of the workbook part of an Xltm template.</summary>
    internal const string XltmContentType = "application/vnd.ms-excel.template.macroEnabled.main+xml";

    /// <summary>The content type of the workbook part of an Xlsb workbook.</summary>
    internal const string XlsbContentType = "application/vnd.ms-excel.sheet.binary.macroEnabled.main";

    /// <summary>The name of the stream of an OLE embedding that holds an OOXML package.</summary>
    internal const string PackageStreamName = "Package";

    /// <summary>The name of the stream of an encrypted OOXML package in a compound file.</summary>
    internal const string EncryptedPackageStreamName = "EncryptedPackage";

    /// <summary>The names of the stream that holds a BIFF workbook: BIFF8 and later, and BIFF5 and earlier.</summary>
    private static readonly string[] s_biffStreamNames = ["Workbook", "Book"];

    private static readonly byte[] s_compoundSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Gets the number of leading bytes that <see cref="IsCompoundFile"/> needs.</summary>
    internal static int SignatureLength => s_compoundSignature.Length;

    /// <summary>Classifies the workbook part of an OOXML package by its content type, which is compared without regard to case and parameters.</summary>
    /// <param name="contentType">The content type of the part that the <c>officeDocument</c> relationship names.</param>
    /// <returns>The format, or <see cref="WorkbookFormat.Unknown"/> when the content type is not one of a workbook.</returns>
    internal static WorkbookFormat Classify(string? contentType)
    {
        if (string.IsNullOrEmpty(contentType))
        {
            return WorkbookFormat.Unknown;
        }

        ReadOnlySpan<char> type = contentType.AsSpan();
        int parameters = type.IndexOf(';');
        if (parameters >= 0)
        {
            type = type[..parameters];
        }

        type = type.Trim();
        if (type.Equals(XlsxContentType, StringComparison.OrdinalIgnoreCase))
        {
            return WorkbookFormat.Xlsx;
        }

        if (type.Equals(XlsmContentType, StringComparison.OrdinalIgnoreCase))
        {
            return WorkbookFormat.Xlsm;
        }

        if (type.Equals(XltxContentType, StringComparison.OrdinalIgnoreCase))
        {
            return WorkbookFormat.Xltx;
        }

        if (type.Equals(XltmContentType, StringComparison.OrdinalIgnoreCase))
        {
            return WorkbookFormat.Xltm;
        }

        return type.Equals(XlsbContentType, StringComparison.OrdinalIgnoreCase) ? WorkbookFormat.Xlsb : WorkbookFormat.Unknown;
    }

    /// <summary>Tells whether bytes start with the signature of a compound file (MS-CFB section 2.2).</summary>
    /// <param name="prefix">The first bytes of the input.</param>
    /// <returns><see langword="true"/> when the first eight bytes are the signature.</returns>
    internal static bool IsCompoundFile(ReadOnlySpan<byte> prefix)
    {
        return prefix.StartsWith(s_compoundSignature);
    }

    /// <summary>
    /// Says what a compound file holds. A <c>Package</c> stream wins over a <c>Workbook</c> stream, because an OLE embedding of an OOXML workbook
    /// can carry both; the encrypted form is reported as such so that it is not mistaken for a damaged file.
    /// </summary>
    /// <param name="file">The compound file.</param>
    /// <returns>The kind.</returns>
    internal static CompoundWorkbookKind Classify(CompoundFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        CfbStorage root = file.Root;
        if (root.GetStream(PackageStreamName) is not null)
        {
            return CompoundWorkbookKind.OoxmlPackage;
        }

        if (root.GetStream(EncryptedPackageStreamName) is not null)
        {
            return CompoundWorkbookKind.Encrypted;
        }

        foreach (string name in s_biffStreamNames)
        {
            if (root.GetStream(name) is not null)
            {
                return CompoundWorkbookKind.LegacyBiff;
            }
        }

        return CompoundWorkbookKind.Other;
    }
}
