// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>The decoded samples of a component: unsigned, at the resolution of the component.</summary>
/// <param name="Samples">The samples in rows.</param>
/// <param name="Area">The area in the coordinates of the component at the resolution that was decoded.</param>
/// <param name="Component">The component; a signed one has half its range added.</param>
internal sealed record JpxPlane(ushort[] Samples, JpxRectangle Area, JpxComponent Component);

/// <summary>A decoded image, whose components may have different resolutions.</summary>
/// <param name="Area">The area in pixels at the resolution that was decoded.</param>
/// <param name="GridStep">The distance of two pixels on the reference grid at the full resolution.</param>
/// <param name="ReducedBy">How many times smaller than the full resolution the image is: a power of 2.</param>
/// <param name="Planes">The components that were asked for.</param>
internal sealed record JpxImage(JpxRectangle Area, int GridStep, int ReducedBy, JpxPlane?[] Planes)
{
    /// <summary>Gets the number of pixels in a row.</summary>
    public int Width => (int)Area.Width;

    /// <summary>Gets the number of rows.</summary>
    public int Height => (int)Area.Height;

    /// <summary>Gets a row of a component at the resolution of the image. A sample of a sub-sampled component stands for all the pixels up to the next one.</summary>
    /// <param name="component">The index of the component.</param>
    /// <param name="y">The row.</param>
    /// <param name="row">Receives <see cref="Width"/> samples.</param>
    public void ReadRow(int component, int y, Span<ushort> row)
    {
        JpxPlane plane = Planes[component]!;
        if (plane.Area.IsEmpty)
        {
            row.Clear();
            return;
        }

        int stepX = plane.Component.StepX;
        int stepY = plane.Component.StepY;
        int stride = (int)plane.Area.Width;
        long line = Math.Clamp(((Area.Y0 + y) * GridStep / stepY) - plane.Area.Y0, 0, plane.Area.Height - 1);
        ReadOnlySpan<ushort> samples = plane.Samples.AsSpan((int)line * stride, stride);
        if (stepX == GridStep)
        {
            samples.CopyTo(row);
            return;
        }

        for (int x = 0; x < row.Length; x++)
        {
            row[x] = samples[(int)Math.Clamp(((Area.X0 + x) * GridStep / stepX) - plane.Area.X0, 0, stride - 1)];
        }
    }
}

/// <summary>
/// Decodes the components of a JPEG 2000 codestream (ITU-T T.800) tile by tile. An image with more pixels than the limit is decoded at a lower resolution
/// level.
/// </summary>
internal sealed class JpxDecoder
{
    private const int MaxPrecision = 16;

    // Up to four components count as one pixel.
    private const int ComponentsPerPixel = 4;

    private readonly CodestreamHeader _header;
    private readonly JpxWork _work;
    private readonly Tier1Decoder _blocks = new();
    private readonly int _reduction;
    private readonly JpxPlane?[] _planes;
    private bool _isDamaged;

    private JpxDecoder(CodestreamHeader header, JpxPlane?[] planes, int reduction, JpxWork work)
    {
        _header = header;
        _planes = planes;
        _reduction = reduction;
        _work = work;
    }

    /// <summary>Decodes an image.</summary>
    /// <param name="header">The headers.</param>
    /// <param name="needed">The indices of the components that are wanted, each once.</param>
    /// <param name="work">The limits, which also say whether the image was reduced.</param>
    /// <param name="damaged">Whether data was invalid or missing.</param>
    /// <returns>The image, or <see langword="null"/> when a component has more than 16 bits or the image is too large at the lowest resolution too.</returns>
    public static JpxImage? Decode(CodestreamHeader header, int[] needed, JpxWork work, out bool damaged)
    {
        damaged = false;
        if (needed.Any(index => header.Components[index].Precision > MaxPrecision))
        {
            return null;
        }

        // Equations I-1 and I-2: the pixels lie as close as the samples of all the components together need.
        int step = 0;
        foreach (JpxComponent component in header.Components)
        {
            step = (int)Gcd(Gcd(step, component.StepX), component.StepY);
        }

        JpxRectangle full = header.Image.Divide(step, step);
        int most = LeastLevels(header, needed);
        long share = Math.Max(1, (needed.Length + ComponentsPerPixel - 1L) / ComponentsPerPixel);
        int planeCount = header.Components.Count;
        int reduction = 0;
        while (!Fits(full.Reduce(reduction)))
        {
            work.Refuse();
            if (++reduction > most)
            {
                return null;
            }
        }

        JpxRectangle area = full.Reduce(reduction);
        if (area.IsEmpty)
        {
            return null;
        }

        work.Restrict(full.Width > long.MaxValue / full.Height / planeCount ? long.MaxValue : full.Width * full.Height * planeCount);
        var planes = new JpxPlane?[planeCount];
        foreach (int index in needed)
        {
            JpxComponent component = header.Components[index];
            JpxRectangle samples = header.Image.Divide(component.StepX, component.StepY).Reduce(reduction);
            planes[index] = new JpxPlane(samples.IsEmpty ? [] : new ushort[samples.Width * samples.Height], samples, component);
        }

        var decoder = new JpxDecoder(header, planes, reduction, work);
        decoder.DecodeTiles();
        damaged = header.IsDamaged || decoder._isDamaged;
        return new JpxImage(area, step, 1 << reduction, planes);

        bool Fits(JpxRectangle size)
        {
            return size.IsEmpty || (size.Width <= int.MaxValue && size.Height <= Math.Min(work.MaxPixels / share, Array.MaxLength / 2) / size.Width);
        }
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }

    // The most levels that every tile can leave out.
    private static int LeastLevels(CodestreamHeader header, int[] needed)
    {
        int levels = needed.Min(index => header.StyleOf(null, index).Levels);
        foreach (JpxTile tile in header.Tiles)
        {
            if (tile.Parameters.Default is not null || tile.Parameters.Styles.Count > 0)
            {
                levels = Math.Min(levels, needed.Min(index => header.StyleOf(tile, index).Levels));
            }
        }

        // The size of the image is below 2^32.
        return Math.Min(levels, 30);
    }

    private void DecodeTiles()
    {
        // A tile without data stays black.
        _isDamaged |= _header.Tiles.Count < _header.TilesWide * _header.TilesHigh;
        foreach (JpxTile tile in _header.Tiles)
        {
            _work.Guard.Tick();
            if (TileLayout.Create(_header, tile, _work) is not { } layout)
            {
                _isDamaged = true;
                continue;
            }

            _isDamaged |= !Tier2Decoder.Read(layout, tile, Progression.VolumesOf(_header, tile), _reduction, _work);
            int first = layout.HasComponentTransform ? DecodeTransformed(layout) : 0;
            for (int i = first; i < layout.Components.Length; i++)
            {
                if (_planes[i] is { } plane)
                {
                    Store(plane, Samples.Decode(this, layout.Components[i]));
                }
            }
        }
    }

    // Returns the number of components that are done.
    private int DecodeTransformed(TileLayout layout)
    {
        const int Transformed = 3;
        if (layout.Components.Length < Transformed || (_planes[0] ?? _planes[1] ?? _planes[2]) is null)
        {
            _isDamaged |= layout.Components.Length < Transformed;
            return 0;
        }

        // All three must have the same samples and the same transformation (section G.1), and enough levels when only some of them were asked for.
        JpxTileComponent[] components = layout.Components[..Transformed];
        if (components.Any(component => component.Target(_reduction) < 0
            || component.Component.StepX != components[0].Component.StepX
            || component.Component.StepY != components[0].Component.StepY
            || component.Style.IsReversible != components[0].Style.IsReversible))
        {
            _isDamaged = true;
            return 0;
        }

        Samples[] samples = [.. components.Select(component => Samples.Decode(this, component))];
        if (samples[0].Reversible is { } integers)
        {
            ComponentTransforms.InverseReversible(integers, samples[1].Reversible, samples[2].Reversible);
        }
        else
        {
            ComponentTransforms.InverseIrreversible(samples[0].Irreversible, samples[1].Irreversible, samples[2].Irreversible);
        }

        for (int i = 0; i < Transformed; i++)
        {
            if (_planes[i] is { } plane)
            {
                Store(plane, samples[i]);
            }
        }

        return Transformed;
    }

    // The level shift of section G.1.2. The samples of a signed component are not shifted by the standard, but the planes are unsigned.
    private static void Store(JpxPlane plane, Samples samples)
    {
        int half = 1 << (plane.Component.Precision - 1);
        int maximum = (2 * half) - 1;
        int width = (int)samples.Area.Width;
        for (long y = 0; y < samples.Area.Height && width > 0; y++)
        {
            Span<ushort> row = plane.Samples.AsSpan((int)(((samples.Area.Y0 - plane.Area.Y0 + y) * plane.Area.Width) + samples.Area.X0 - plane.Area.X0), width);
            int source = (int)y * width;
            if (samples.Reversible is { } integers)
            {
                for (int x = 0; x < width; x++)
                {
                    row[x] = (ushort)Math.Clamp((long)integers[source + x] + half, 0, maximum);
                }
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    row[x] = (ushort)Math.Clamp(MathF.Floor(samples.Irreversible![source + x] + 0.5f) + half, 0, maximum);
                }
            }
        }
    }

    // The samples of a tile-component before the level shift: integers from the reversible transformation, or numbers from the irreversible one.
    private sealed record Samples(JpxRectangle Area, int[]? Reversible, float[]? Irreversible)
    {
        public static Samples Decode(JpxDecoder decoder, JpxTileComponent component)
        {
            JpxResolution[] resolutions = component.Resolutions[..(component.Target(decoder._reduction) + 1)];
            JpxRectangle[] levels = [.. resolutions.Select(static resolution => resolution.Area)];
            JpxRectangle area = levels[^1];
            int length = area.IsEmpty ? 0 : (int)(area.Width * area.Height);
            Samples samples = component.Style.IsReversible ? new Samples(area, new int[length], null) : new Samples(area, null, new float[length]);
            foreach (JpxResolution resolution in resolutions)
            {
                foreach (JpxBand band in resolution.Bands)
                {
                    // The sub-bands lie to the right of and below the level that they are added to.
                    long left = ((int)band.Kind & 1) == 0 ? 0 : levels[resolution.Index - 1].Width;
                    long top = ((int)band.Kind & 2) == 0 ? 0 : levels[resolution.Index - 1].Height;
                    foreach (JpxPrecinctBand precinct in band.Precincts)
                    {
                        foreach (JpxCodeBlock block in precinct.Blocks)
                        {
                            if (block.Segments.Count > 0)
                            {
                                decoder._work.Guard.Tick();
                                decoder._isDamaged |= !decoder._blocks.Decode(block, band.Kind, band.BitPlanes + component.RegionShift, component.Style.Style);
                                samples.Add(
                                    decoder._blocks,
                                    block,
                                    band.StepSize,
                                    component.RegionShift,
                                    (int)(((top + block.Area.Y0 - band.Area.Y0) * area.Width) + left + block.Area.X0 - band.Area.X0));
                            }
                        }
                    }
                }
            }

            if (samples.Reversible is { } integers)
            {
                Wavelet.ReconstructReversible(integers, levels);
            }
            else
            {
                Wavelet.ReconstructIrreversible(samples.Irreversible!, levels);
            }

            return samples;
        }

        // Section H.1 for regions of interest and section E.1 for the reconstruction with r = 1/2.
        private void Add(Tier1Decoder decoder, JpxCodeBlock block, float step, int regionShift, int start)
        {
            int stride = (int)Area.Width;
            for (int y = 0; y < block.Area.Height; y++)
            {
                for (int x = 0; x < block.Area.Width; x++)
                {
                    long value = decoder.Coefficient(x, y, out int missing);
                    if (value == 0)
                    {
                        continue;
                    }

                    long magnitude = Math.Abs(value);
                    if (magnitude >> regionShift != 0)
                    {
                        // The bit-planes of a region are above all those of the background.
                        magnitude >>= regionShift;
                        missing = Math.Max(0, missing - regionShift);
                    }

                    int index = start + (y * stride) + x;
                    if (Reversible is not null)
                    {
                        magnitude = Math.Min(magnitude + ((1L << missing) >> 1), int.MaxValue);
                        Reversible[index] = (int)(value < 0 ? -magnitude : magnitude);
                    }
                    else
                    {
                        float reconstructed = (magnitude + MathF.ScaleB(0.5f, missing)) * step;
                        Irreversible![index] = value < 0 ? -reconstructed : reconstructed;
                    }
                }
            }
        }
    }
}
