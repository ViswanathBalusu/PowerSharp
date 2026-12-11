// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>
/// A designer module, <see cref="VbaModuleKind.Designer"/>: the code behind a <c>UserForm</c>. The form storage
/// is preserved by the reader and writer (FR-VBA-044); it is not part of this model yet.
/// </summary>
public sealed class VbaDesignerModule : VbaModule
{
    internal VbaDesignerModule(string name, string sourceCode)
        : base(name, VbaModuleKind.Designer, sourceCode)
    {
    }
}
