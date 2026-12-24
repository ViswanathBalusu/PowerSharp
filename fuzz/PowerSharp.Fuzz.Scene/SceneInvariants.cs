// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Scene;

/// <summary>What holds for every page that scene construction builds, whatever is in the file (T24.28.02, TR-SCN-018, FR-SCN-048, FR-SCN-510).</summary>
/// <remarks>The tests of PowerSharp.Rendering compile this file too and show that each check finds a page that breaks it.</remarks>
internal static class SceneInvariants
{
    private static volatile HashSet<string> s_codes = [];

    /// <summary>Checks a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="limits">The limits it was built with.</param>
    /// <param name="presentation">The presentation, for the groups around the shapes; <see langword="null"/> leaves the depth of groups out.</param>
    /// <exception cref="InvalidOperationException">The page breaks an invariant, which the message names.</exception>
    public static void Check(ScenePage page, SceneLimits limits, PowerSharp.Presentation? presentation = null)
    {
        CheckScopes(page.DisplayList);
        Require(page.DisplayList.CommandCount <= limits.MaxCommandsPerPage, $"The page has {page.DisplayList.CommandCount} commands; the limit is {limits.MaxCommandsPerPage}.");
        CheckNumbers(page.DisplayList);

        int shapes = page.Metrics.Elements.Count(static element => element.Kind != ElementKind.Part);
        Require(shapes <= limits.MaxShapesPerPage, $"The page has {shapes} shapes; the limit is {limits.MaxShapesPerPage}.");
        Require(page.ZoomDepth <= limits.MaxZoomDepth, $"The page draws slides {page.ZoomDepth} deep in zooms; the limit is {limits.MaxZoomDepth}.");
        foreach (ElementMetrics element in page.Metrics.Elements)
        {
            Require(element.GeometryBounds.IsFinite && element.VisualBounds.IsFinite, $"The bounds of {element.Ref} are not finite.");
            if (presentation is not null && element.Kind != ElementKind.Part && element.Ref.Resolve(presentation).Node is Shape shape)
            {
                CheckGroupDepth(GetGroupDepth(shape), limits);
            }
        }
    }

    /// <summary>Checks the groups around a drawn shape, itself included.</summary>
    /// <param name="depth">The number of groups.</param>
    /// <param name="limits">The limits.</param>
    /// <remarks>A group below the limit is left out with its content and has no metrics.</remarks>
    public static void CheckGroupDepth(int depth, SceneLimits limits)
    {
        Require(depth <= limits.MaxGroupDepth, $"A shape is drawn in groups that nest {depth} deep; the limit is {limits.MaxGroupDepth}.");
    }

    /// <summary>Checks how long a page took.</summary>
    /// <param name="elapsed">The time.</param>
    /// <param name="budget">The most it may be.</param>
    public static void CheckTime(TimeSpan elapsed, TimeSpan budget)
    {
        Require(elapsed <= budget, $"The page took {elapsed.TotalSeconds:0.000} s; the budget is {budget.TotalSeconds:0.000} s.");
    }

    /// <summary>Checks that the code of a diagnostic is that of a descriptor of a PowerSharp library, all of which are generated from the registry.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    public static void CheckCode(Diagnostic diagnostic)
    {
        string code = diagnostic.Code.ToString();
        if (!s_codes.Contains(code))
        {
            // A library can be loaded after the codes were read.
            s_codes = GetRegisteredCodes();
        }

        Require(s_codes.Contains(code), $"The code {code} is not registered.");
    }

    private static int GetGroupDepth(Shape shape)
    {
        int depth = shape is GroupShape ? 1 : 0;
        for (GroupShape? group = shape.ParentGroup; group is not null; group = group.ParentGroup)
        {
            depth++;
        }

        return depth;
    }

    private static void CheckScopes(DisplayList list)
    {
        Require(ScopeStack.Validate(list.Commands, out string? error), $"The page is not balanced: {error}");
        ReadOnlySpan<SubList> subLists = list.Resources.SubLists.AsSpan();
        for (int i = 0; i < subLists.Length; i++)
        {
            Require(ScopeStack.Validate(subLists[i].Commands, out error), $"The sub-list {i} is not balanced: {error}");
        }
    }

    // Paths, strokes, glyph runs, layers and paints check their numbers when they are created.
    private static void CheckNumbers(DisplayList list)
    {
        RequireFinite(list.Background is not { } background || IsFinite(background), "The background is not finite.");
        foreach (RectangleF bounds in list.CommandBounds)
        {
            RequireFinite(bounds.IsFinite, "The bounds of a command are not finite.");
        }

        CheckNumbers(list.Payloads);
        foreach (SubList subList in list.Resources.SubLists.AsSpan())
        {
            CheckNumbers(subList.Payloads);
        }

        foreach (Paint paint in list.Resources.Paints.AsSpan())
        {
            RequireFinite(paint is not SolidPaint solid || IsFinite(solid.Color), "A color is not finite.");
        }
    }

    private static void CheckNumbers(CommandPayloads payloads)
    {
        foreach (Matrix3x2 matrix in payloads.Matrices)
        {
            RequireFinite(IsFinite(matrix), "A transform is not finite.");
        }

        foreach (ImageDrawPayload image in payloads.ImageDraws)
        {
            RequireFinite(IsFinite(image.Transform) && image.SourceRect.IsFinite && float.IsFinite(image.Opacity), "The place of an image is not finite.");
        }
    }

    private static bool IsFinite(ColorF color)
    {
        return float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A);
    }

    private static bool IsFinite(Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    private static HashSet<string> GetRegisteredCodes()
    {
        return
        [
            .. AppDomain.CurrentDomain.GetAssemblies()
                .Where(static assembly => assembly.GetName().Name is { } name && (name == "PowerSharp" || name.StartsWith("PowerSharp.", StringComparison.Ordinal)))
                .SelectMany(static assembly => assembly.GetTypes().Where(static type => type.Name == "DiagnosticDescriptors"))
                .SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                .Select(static field => field.GetValue(null))
                .OfType<DiagnosticDescriptor>()
                .Select(static descriptor => descriptor.Code.ToString()),
        ];
    }

    private static void RequireFinite(bool holds, string message)
    {
        if (!holds)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Require(bool holds, FormattableString message)
    {
        if (!holds)
        {
            throw new InvalidOperationException(message.ToString(CultureInfo.InvariantCulture));
        }
    }
}
