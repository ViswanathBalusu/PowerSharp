// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws picture fills of shapes and backgrounds; T24.05.03 implements it and registers it in <see cref="SceneComponents.PictureFill"/>.</summary>
internal interface IPictureFillEmitter
{
    /// <summary>Draws a picture fill.</summary>
    /// <param name="page">The page.</param>
    /// <param name="fill">The fill, which is that of <paramref name="area"/>.</param>
    /// <param name="area">Where it is drawn.</param>
    void Fill(PageBuildState page, PictureFill fill, FillArea area);
}
