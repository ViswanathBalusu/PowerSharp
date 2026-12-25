// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Enhancements;
using PowerSharp.Formats;

namespace PowerSharp.Binding;

/// <summary>How a bound picture fills the frame of the template (FR-ENH-044). The frame keeps its position and size.</summary>
public enum BindingPictureFit
{
    /// <summary>The whole image is visible, centred, with free space on two sides when its shape differs from the frame.</summary>
    Contain,

    /// <summary>The image fills the frame, and what stands out is cropped.</summary>
    Cover,

    /// <summary>The image is stretched to the frame.</summary>
    Stretch,
}

/// <summary>How a template is bound (spec 40 section 3, EN-03).</summary>
public sealed record BindOptions
{
    /// <summary>Gets the options that apply when none are given.</summary>
    public static BindOptions Default { get; } = new();

    /// <summary>Gets the culture of the filters (FR-ENH-046); the invariant culture when it is not set.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public CultureInfo Culture
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Culture));
            field = value;
        }
    } = CultureInfo.InvariantCulture;

    /// <summary>Gets what happens to paths without a value; they are kept as written when it is not set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public UnresolvedPolicy Unresolved
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)UnresolvedPolicy.Error, nameof(Unresolved));
            field = value;
        }
    }

    /// <summary>Gets how pictures fill their frame when the marker does not say it with <c>;fit=</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public BindingPictureFit PictureFit
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)BindingPictureFit.Stretch, nameof(PictureFit));
            field = value;
        }
    }

    /// <summary>Gets what gives the images of references that are not data URIs, or <see langword="null"/> for nothing.</summary>
    public IBindingImageResolver? ImageResolver { get; init; }

    /// <summary>Gets whether the template itself is bound; a copy is bound when it is not set, and the template stays as it is.</summary>
    public bool InPlace { get; init; }

    /// <summary>Gets the limits of generated paragraphs, generated slides and nesting (FR-ENH-400).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public EnhancementLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Limits));
            field = value;
        }
    } = EnhancementLimits.Default;

    /// <summary>Gets the layout services. With a text fit service the result says which texts overflow their shape.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public LayoutServices Layout
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Layout));
            field = value;
        }
    } = LayoutServices.None;

    /// <summary>
    /// Gets a JSON schema that the data must follow, such as the one of <see cref="TemplateBinding.ExtractBindingSchema"/>, or <see langword="null"/> for none. Data that breaks it
    /// fails with <c>PSA4003</c> before anything is bound, whatever <see cref="Unresolved"/> says; so a path that the schema requires must have a value.
    /// </summary>
    public JsonElement? Schema { get; init; }
}
