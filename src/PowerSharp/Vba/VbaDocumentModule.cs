// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>
/// A document module, <see cref="VbaModuleKind.Document"/>: the code behind the presentation or a slide.
/// It cannot be added or removed through <see cref="VbaModuleCollection"/> (FR-VBA-082).
/// </summary>
public sealed class VbaDocumentModule : VbaModule
{
    private readonly int? _cookie;

    internal VbaDocumentModule(string name, string sourceCode, int? cookie)
        : base(name, VbaModuleKind.Document, sourceCode)
    {
        _cookie = cookie;
    }

    /// <inheritdoc />
    public override int? DocumentModuleCookie => _cookie;
}
