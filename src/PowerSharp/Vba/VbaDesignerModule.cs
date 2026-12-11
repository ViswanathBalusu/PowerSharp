// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba;

/// <summary>
/// A designer module, <see cref="VbaModuleKind.Designer"/>: the code behind a <c>UserForm</c>. The form's storage (its
/// <c>\u0003VBFrame</c>, <c>f</c> and <c>o</c> streams and the embedded controls) is preserved verbatim by the reader and re-emitted
/// unchanged by the writer (FR-VBA-044); it is not edited or interpreted.
/// </summary>
public sealed class VbaDesignerModule : VbaModule
{
    internal VbaDesignerModule(string name, string sourceCode, VbaDesignerStorage? designerStorage = null)
        : base(name, VbaModuleKind.Designer, sourceCode)
    {
        DesignerStorage = designerStorage;
    }

    /// <summary>
    /// Gets the preserved storage of the form, or <see langword="null"/> when the module was not read from a project that had one.
    /// </summary>
    internal VbaDesignerStorage? DesignerStorage { get; }
}
