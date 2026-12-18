// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The limits that keep a template from using unbounded time or memory (spec 30 FR-WEB-206): the size of the template text, the depth of
/// partials, the size of the output of one file, the number of loop iterations of one render, and two limits that FR-WEB-206 does not list (the
/// nesting of sections and the number of steps of a render). A template or a render that exceeds one of them fails with <c>PS3016</c>.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. <see cref="Validate"/> checks the values and names the property in
/// the <see cref="ArgumentException"/>; the web template pipeline calls it before it compiles or renders anything. The defaults are those of
/// FR-WEB-206: 1 MiB of template text, partials nested 16 deep, 256 MiB of output per file and 10,000,000 loop iterations per render.
/// </para>
/// <para>
/// <see cref="MaxTemplateBytes"/> counts UTF-8 bytes. <see cref="MaxLoopIterations"/> counts the iterations of every <c>{{#each}}</c> of a
/// render, partials included. <see cref="MaxSteps"/> counts every tag and text that a render visits, so it stops partials that render nothing but
/// are nested many times over (a template that includes a partial twice, nested 16 deep, visits 2<sup>16</sup> steps). <see cref="MaxNestingDepth"/>
/// is the deepest nesting of <c>{{#if}}</c>, <c>{{#each}}</c> and <c>{{#with}}</c> sections in one template.
/// </para>
/// </remarks>
public sealed record WebTemplateLimits
{
    /// <summary>Gets the most UTF-8 bytes of template text (1 MiB by default, 1 to 2,147,483,647).</summary>
    public int MaxTemplateBytes { get; init; } = TemplateParseLimits.DefaultMaxTemplateBytes;

    /// <summary>Gets the deepest nesting of sections in one template (64 by default, 1 to 256).</summary>
    public int MaxNestingDepth { get; init; } = TemplateParseLimits.DefaultMaxNestingDepth;

    /// <summary>Gets the deepest nesting of partials (16 by default; 0 forbids partials).</summary>
    public int MaxPartialDepth { get; init; } = TemplateRenderLimits.DefaultMaxPartialDepth;

    /// <summary>Gets the most UTF-8 bytes of output that one render writes (256 MiB by default, at least 1).</summary>
    public long MaxOutputBytes { get; init; } = TemplateRenderLimits.DefaultMaxOutputBytes;

    /// <summary>Gets the most <c>{{#each}}</c> iterations in one render, partials included (10,000,000 by default, at least 1).</summary>
    public long MaxLoopIterations { get; init; } = TemplateRenderLimits.DefaultMaxIterations;

    /// <summary>Gets the most tags and texts that one render visits (100,000,000 by default, at least 1).</summary>
    public long MaxSteps { get; init; } = TemplateRenderLimits.DefaultMaxSteps;

    /// <summary>Checks the limits.</summary>
    /// <exception cref="ArgumentException">
    /// A limit is out of range. <see cref="ArgumentException.ParamName"/> is the name of the property; the message states the range and the value.
    /// </exception>
    public void Validate()
    {
        WebOptionsValidation.RequireRange(MaxTemplateBytes, 1, int.MaxValue, "MaxTemplateBytes", nameof(MaxTemplateBytes));
        WebOptionsValidation.RequireRange(MaxNestingDepth, 1, TemplateParseLimits.AbsoluteMaxNestingDepth, "MaxNestingDepth", nameof(MaxNestingDepth));
        WebOptionsValidation.RequireRange(MaxPartialDepth, 0, int.MaxValue, "MaxPartialDepth", nameof(MaxPartialDepth));
        WebOptionsValidation.RequireRange(MaxOutputBytes, 1, long.MaxValue, "MaxOutputBytes", nameof(MaxOutputBytes));
        WebOptionsValidation.RequireRange(MaxLoopIterations, 1, long.MaxValue, "MaxLoopIterations", nameof(MaxLoopIterations));
        WebOptionsValidation.RequireRange(MaxSteps, 1, long.MaxValue, "MaxSteps", nameof(MaxSteps));
    }

    /// <summary>Gets the limits of a parse: the template size and the nesting.</summary>
    /// <returns>The parse limits.</returns>
    /// <exception cref="ArgumentException">A limit is out of range (<see cref="Validate"/>).</exception>
    internal TemplateParseLimits ToParseLimits()
    {
        Validate();
        return new TemplateParseLimits(MaxTemplateBytes, MaxNestingDepth);
    }

    /// <summary>Gets the limits of a render: the partial depth, the output size, the iterations and the steps.</summary>
    /// <returns>The render limits.</returns>
    /// <exception cref="ArgumentException">A limit is out of range (<see cref="Validate"/>).</exception>
    internal TemplateRenderLimits ToRenderLimits()
    {
        Validate();
        return new TemplateRenderLimits(MaxPartialDepth, MaxOutputBytes, MaxLoopIterations, MaxSteps);
    }
}
