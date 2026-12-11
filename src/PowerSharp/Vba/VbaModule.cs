// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>
/// A named code unit of a <see cref="VbaProject"/>. The kind is fixed by the sealed subclass:
/// <see cref="VbaStandardModule"/>, <see cref="VbaClassModule"/>, <see cref="VbaDocumentModule"/> or
/// <see cref="VbaDesignerModule"/>. Only the project's readers and <see cref="VbaModuleCollection"/> create modules.
/// </summary>
[ModelHierarchy]
public abstract class VbaModule
{
    private string _sourceCode;

    private protected VbaModule(string name, VbaModuleKind kind, string sourceCode)
    {
        Name = name;
        Kind = kind;
        _sourceCode = VbaSourceText.NormalizeLineEndings(sourceCode);
    }

    /// <summary>Gets the module name, which equals the <c>VB_Name</c> attribute of the source.</summary>
    public string Name { get; }

    /// <summary>Gets the kind of the module, which is also its sealed type.</summary>
    public VbaModuleKind Kind { get; }

    /// <summary>
    /// Gets or sets the full module text including the attribute lines. The value always uses CR LF line endings
    /// (IR-VBA-002): the setter accepts LF, CR LF or CR and stores CR LF. Changing the text marks the project
    /// as edited, so that it is written source-only (spec 33 section 6.3).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string SourceCode
    {
        get => _sourceCode;
        set
        {
            string normalized = VbaSourceText.NormalizeLineEndings(value);
            if (!string.Equals(normalized, _sourceCode, StringComparison.Ordinal))
            {
                _sourceCode = normalized;
                Project?.MarkEdited();
            }
        }
    }

    /// <summary>Gets the cookie of a document module (<c>Document=name/&amp;Hcookie</c>), or <see langword="null"/> for other kinds.</summary>
    public virtual int? DocumentModuleCookie => null;

    /// <summary>Gets a value indicating whether the module is private (the <c>MODULEPRIVATE</c> record).</summary>
    public bool IsPrivate { get; internal set; }

    /// <summary>Gets or sets the project that holds the module, or <see langword="null"/> while it is detached.</summary>
    internal VbaProject? Project { get; set; }
}
