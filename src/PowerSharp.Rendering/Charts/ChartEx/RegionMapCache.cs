// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;

namespace PowerSharp.Rendering.Charts;

/// <summary>The outline of a country, a state or another region.</summary>
/// <param name="Id">The identifier that the map service gave it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Rings">The closed lines around its parts and the holes in them.</param>
internal sealed record MapRegion(string Id, string Name, ImmutableArray<MapPoint[]> Rings);

/// <summary>
/// The outlines in the readable form of <c>cx:geoCache</c>, <c>cx:clear</c> ([MS-ODRAWXML], CT_Clear). The other form, <c>cx:binary</c>, has no public description, so that it is not read (D-037). Nothing
/// is fetched: a region that the file does not have is not known.
/// </summary>
internal sealed class RegionMapCache
{
    private const string Cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";
    private const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";

    // A file has one entry for each region and place; more of them are no map.
    private const int MaxEntries = 100_000;

    private static readonly string[] s_queryNames = ["postalCode", "adminDistrict2", "adminDistrict1", "countryRegion"];

    private readonly Dictionary<string, MapRegion> _regions = new(StringComparer.Ordinal);
    private readonly List<MapRegion> _order = [];
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Type, double Latitude, double Longitude), string> _places = [];
    private readonly Dictionary<string, (string Type, double Latitude, double Longitude)> _queries = new(StringComparer.OrdinalIgnoreCase);

    private RegionMapCache()
    {
    }

    /// <summary>Gets the regions in the order of the file.</summary>
    internal IReadOnlyList<MapRegion> Regions => _order;

    /// <summary>Gets the number of points that were left out because of the limit.</summary>
    internal long CutPoints { get; private set; }

    /// <summary>Reads the outlines.</summary>
    /// <param name="markup">The content of <c>cx:geoCache</c> in UTF-8.</param>
    /// <param name="maxPoints">The most points of all outlines; a region that has more of them than are left is left out.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The outlines, or <see langword="null"/> when the content is damaged or has none.</returns>
    internal static RegionMapCache? Read(Stream markup, int maxPoints, CancellationToken ct)
    {
        var cache = new RegionMapCache();
        var settings = new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };
        try
        {
            using var reader = XmlReader.Create(markup, settings);
            cache.Read(reader, maxPoints, ct);
        }
        catch (XmlException)
        {
            return null;
        }

        return cache._order.Count == 0 ? null : cache;
    }

    /// <summary>Finds the region that a point of the data stands for.</summary>
    /// <param name="id">The identifier in the data, or <see langword="null"/>.</param>
    /// <param name="names">The names of the region and of those around it, the smallest one first.</param>
    /// <returns>The region, or <see langword="null"/> when the file has no outline of it.</returns>
    internal MapRegion? Find(string? id, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (id is not null && _regions.TryGetValue(id, out MapRegion? region))
        {
            return region;
        }

        if (names.Count == 0)
        {
            return null;
        }

        return _queries.TryGetValue(GetKey(names), out (string, double, double) place) && _places.TryGetValue(place, out string? entity) && _regions.TryGetValue(entity, out region) ? region
            : _names.TryGetValue(names[0], out string? known) ? _regions.GetValueOrDefault(known) : null;
    }

    /// <summary>Reads points that were compressed with the point compression algorithm of Bing Maps, which [MS-ODRAWXML] names for <c>pcaRings</c>.</summary>
    /// <returns>The points, or <see langword="null"/> when the text is damaged.</returns>
    internal static List<MapPoint>? Decode(ReadOnlySpan<char> text)
    {
        // Hundred-thousandths of a degree; each point is written as its distance from the one before.
        const long MostLatitude = 90 * 100_000;
        const long MostLongitude = 720 * 100_000;
        var points = new List<MapPoint>();
        (long latitude, long longitude, long number, int shift) = (0, 0, 0, 0);
        foreach (char character in text)
        {
            int digit = Digits.IndexOf(character, StringComparison.Ordinal);
            if (digit < 0 || shift > 50)
            {
                return null;
            }

            number |= (long)(digit & 31) << shift;
            if (digit > 31)
            {
                shift += 5;
                continue;
            }

            // The number counts pairs along the diagonals of a table; the root is right within 1.
            long diagonal = (long)((Math.Sqrt((8.0 * number) + 1) - 1) / 2);
            while (diagonal * (diagonal + 1) / 2 > number)
            {
                diagonal--;
            }

            while ((diagonal + 1) * (diagonal + 2) / 2 <= number)
            {
                diagonal++;
            }

            long down = number - (diagonal * (diagonal + 1) / 2);
            latitude += Unfold(down);
            longitude += Unfold(diagonal - down);
            if (Math.Abs(latitude) > MostLatitude || Math.Abs(longitude) > MostLongitude)
            {
                return null;
            }

            points.Add(new MapPoint(longitude / 100_000.0, latitude / 100_000.0));
            (number, shift) = (0, 0);
        }

        return shift == 0 ? points : null;

        static long Unfold(long value)
        {
            return (value >> 1) ^ -(value & 1);
        }
    }

    private static string GetKey(IEnumerable<string> names)
    {
        return string.Join('\n', names);
    }

    private static double ReadNumber(XmlReader reader, string name)
    {
        return double.TryParse(reader.GetAttribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : double.NaN;
    }

    private void Read(XmlReader reader, int maxPoints, CancellationToken ct)
    {
        string? query = null;
        (string Type, double Latitude, double Longitude)? place = null;
        (string Id, string Name)? region = null;
        List<MapPoint[]> rings = [];
        long left = maxPoints;
        while (reader.Read())
        {
            if (reader.NamespaceURI != Cx)
            {
                continue;
            }

            if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "geoData")
            {
                Add();
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            ct.ThrowIfCancellationRequested();
            switch (reader.LocalName)
            {
                case "geoLocationQueryResult" or "geoDataPointToEntityQueryResult":
                    (query, place) = (null, null);
                    break;
                case "geoLocationQuery":
                    // The names from the smallest region to the largest, as a point of the data has them.
                    string[] names = [.. s_queryNames.Select(reader.GetAttribute).OfType<string>().Where(static name => name.Length > 0)];
                    query = names.Length > 0 ? GetKey(names) : null;
                    break;
                case "geoLocation":
                    if (query is not null && _queries.Count < MaxEntries && GetPlace() is { } found)
                    {
                        _ = _queries.TryAdd(query, found);
                    }

                    break;
                case "geoDataPointQuery":
                    place = GetPlace();
                    break;
                case "geoDataPointToEntityQuery":
                    if (place is { } key && _places.Count < MaxEntries && reader.GetAttribute("entityId") is { Length: > 0 } entity)
                    {
                        _ = _places.TryAdd(key, entity);
                    }

                    break;
                case "geoData":
                    rings = [];
                    region = reader.GetAttribute("entityId") is { Length: > 0 } id && _order.Count < MaxEntries ? (id, reader.GetAttribute("entityName") ?? string.Empty) : null;
                    break;
                case "geoPolygon":
                    if (region is not null && reader.GetAttribute("pcaRings") is { } text && !Append(text))
                    {
                        // Half of a region would be a wrong map.
                        region = null;
                    }

                    break;
                default:
                    break;
            }
        }

        // Rings are separated by commas, and the number of the version of the format can be before them.
        bool Append(string text)
        {
            foreach (Range range in text.AsSpan().Split(','))
            {
                ReadOnlySpan<char> part = text.AsSpan(range).Trim();
                if (part.IsEmpty || (range.Start.Value == 0 && part is "1"))
                {
                    continue;
                }

                // A point has at least one character.
                if (Decode(part) is not { } points)
                {
                    return false;
                }

                if (points.Count > left)
                {
                    CutPoints += points.Count;
                    return false;
                }

                left -= points.Count;
                if (points.Count > 2)
                {
                    rings.Add([.. points]);
                }
            }

            return true;
        }

        void Add()
        {
            if (region is { } known && rings.Count > 0)
            {
                var added = new MapRegion(known.Id, known.Name, [.. rings]);
                if (_regions.TryAdd(known.Id, added))
                {
                    _order.Add(added);

                    // A name that two regions have tells neither.
                    if (!_names.TryAdd(known.Name, known.Id))
                    {
                        _names[known.Name] = string.Empty;
                    }
                }
            }

            region = null;
        }

        (string, double, double)? GetPlace()
        {
            (double latitude, double longitude) = (ReadNumber(reader, "latitude"), ReadNumber(reader, "longitude"));
            return double.IsNaN(latitude) || double.IsNaN(longitude) ? null : (reader.GetAttribute("entityType") ?? string.Empty, latitude, longitude);
        }
    }
}
