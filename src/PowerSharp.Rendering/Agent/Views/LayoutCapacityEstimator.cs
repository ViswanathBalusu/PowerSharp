// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Text;

/// <summary>
/// Estimates how much text a placeholder holds by laying out sample text in it, with its fonts, size, insets and spacing (FR-AIX-120). Pass it to
/// <see cref="TemplateViewBuilder.DescribeTemplate"/>.
/// </summary>
/// <param name="options">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
/// <example><code>TemplateView view = presentation.DescribeTemplate(new LayoutCapacityEstimator());</code></example>
public sealed class LayoutCapacityEstimator(MeasureOptions? options = null) : IPlaceholderCapacityEstimator
{
    /// <summary>The text that is laid out unless another one is given: English with words of usual length.</summary>
    public const string DefaultSampleText = "Our teams plan the next quarter with clear goals and share results every week. ";

    /// <summary>Gets the sample; use text in the language of the deck.</summary>
    public string SampleText { get; init; } = DefaultSampleText;

    /// <inheritdoc/>
    public PlaceholderCapacity? Estimate(Shape placeholder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(placeholder);
        if (placeholder is not ITextBodyOwner { TextBody: { } body })
        {
            return null;
        }

        (int characters, int lines) = body.EstimateCapacity(SampleText, options, cancellationToken);
        return new PlaceholderCapacity(characters, lines);
    }
}
