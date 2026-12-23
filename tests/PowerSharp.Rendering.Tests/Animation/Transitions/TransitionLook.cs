// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>
/// What is seen in a frame at points 5 pixels apart: the page that leaves (O), the page that comes (I), black (K) or something else (-). The pages of <see cref="TransitionProbe"/> are told apart by the part of blue in
/// their colors, which a shade does not change.
/// </summary>
internal sealed class TransitionLook
{
    private const int Step = 5;
    private readonly char[,] _seen = new char[TransitionProbe.Width / Step, TransitionProbe.Height / Step];

    private TransitionLook(DisplayList frame)
    {
        using RasterImage image = TransitionProbe.Rasterize(frame);
        for (int row = 0; row < _seen.GetLength(1); row++)
        {
            Span<byte> pixels = image.GetRowSpan((row * Step) + (Step / 2));
            for (int column = 0; column < _seen.GetLength(0); column++)
            {
                Span<byte> pixel = pixels.Slice(((column * Step) + (Step / 2)) * 4, 4);
                int others = Math.Max(pixel[0], pixel[1]);
                _seen[column, row] = pixel[2] + others < 6 ? 'K' : pixel[2] >= 110 ? 'O' : pixel[2] <= 24 ? 'I' : '-';
            }
        }
    }

    public static TransitionLook Of(TransitionKind kind, TransitionOptions? options, double progress)
    {
        return new TransitionLook(TransitionComposer.Compose(kind, options ?? TransitionFamilies.DefaultOf(kind), progress, TransitionProbe.Outgoing, TransitionProbe.Incoming));
    }

    /// <summary>Gets what is seen at a place, given in parts of the frame.</summary>
    public char At(double x, double y)
    {
        return _seen[(int)(x * _seen.GetLength(0)), (int)(y * _seen.GetLength(1))];
    }

    /// <summary>Gets the part of a region in which something is seen.</summary>
    public double Share(char what, double left = 0, double top = 0, double right = 1, double bottom = 1)
    {
        int all = 0;
        int found = 0;
        for (int row = (int)(top * _seen.GetLength(1)); row < (int)(bottom * _seen.GetLength(1)); row++)
        {
            for (int column = (int)(left * _seen.GetLength(0)); column < (int)(right * _seen.GetLength(0)); column++)
            {
                all++;
                found += _seen[column, row] == what ? 1 : 0;
            }
        }

        return (double)found / all;
    }

    /// <summary>Asserts that this frame is another one with left and right or top and bottom changed; single points on the edges of the pages may differ.</summary>
    public void AssertMirrors(TransitionLook other, bool horizontally, bool vertically)
    {
        int differences = 0;
        for (int row = 0; row < _seen.GetLength(1); row++)
        {
            for (int column = 0; column < _seen.GetLength(0); column++)
            {
                char mirrored = other._seen[horizontally ? _seen.GetLength(0) - 1 - column : column, vertically ? _seen.GetLength(1) - 1 - row : row];
                differences += mirrored == _seen[column, row] ? 0 : 1;
            }
        }

        Assert.IsLessThanOrEqualTo(0.04 * _seen.Length, differences);
    }

    /// <summary>Asserts that the page that leaves goes and the page that comes takes its place.</summary>
    public static void AssertPassage(TransitionKind kind, TransitionOptions? options = null)
    {
        TransitionLook start = Of(kind, options, 0.02);
        TransitionLook end = Of(kind, options, 0.98);
        Assert.IsGreaterThan(0.7, start.Share('O'), $"{kind} {options} at the start");
        Assert.IsLessThan(0.1, start.Share('I'), $"{kind} {options} at the start");
        Assert.IsGreaterThan(0.7, end.Share('I'), $"{kind} {options} at the end");
        Assert.IsLessThan(0.1, end.Share('O'), $"{kind} {options} at the end");
    }
}
