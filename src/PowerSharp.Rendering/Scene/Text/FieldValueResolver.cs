// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Gives text layout what the fields of a page show (FR-SCN-142), before it breaks lines: slide numbers of FR-SCN-023 and dates and times of
/// <see cref="RenderOptions.Time"/> in the language of the run. Fields of other types keep their cached text.
/// </summary>
internal static class FieldValueResolver
{
    /// <summary>Gets the context of a page. Content of the layout and master has the values of the page it is drawn on.</summary>
    internal static FieldContext Resolve(PageBuildRequest request)
    {
        var context = FieldContext.For(request.Source, request.Snapshot.Options.Time);

        // The number of a handout page is its own.
        return request.Page.Kind == ScenePageKind.HandoutPage ? context with { SlideNumber = request.Page.Index + 1 } : context;
    }
}
