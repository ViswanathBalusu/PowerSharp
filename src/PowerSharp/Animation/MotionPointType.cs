// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace PowerSharp.Animation;

/// <summary>
/// The editing type of one point of a motion path (<c>@ptsTypes</c> of <c>p:animMotion</c>, spec 20 sections 3.2 and 4.12,
/// FR-ANI-232): how the point behaves when the path is edited. The four kinds of point exist as the point of a straight segment and
/// as the point of a curve segment, which is the second group.
/// </summary>
/// <remarks>
/// The editing type does not change the shape of the path; the shape is in the segments. Letters are in <see cref="MotionPointTypes"/>.
/// </remarks>
public enum MotionPointType
{
    /// <summary>The editor chooses the handles of the point (<c>A</c>).</summary>
    Auto,

    /// <summary>The handles of the point are independent, so that the path has a corner (<c>F</c>).</summary>
    Corner,

    /// <summary>The handles of the point are in line and of independent length (<c>T</c>).</summary>
    Straight,

    /// <summary>The handles of the point are in line and of equal length (<c>S</c>).</summary>
    Smooth,

    /// <summary>An <see cref="Auto"/> point of a curve segment (<c>a</c>).</summary>
    CurveAuto,

    /// <summary>A <see cref="Corner"/> point of a curve segment (<c>f</c>).</summary>
    CurveCorner,

    /// <summary>A <see cref="Straight"/> point of a curve segment (<c>t</c>).</summary>
    CurveStraight,

    /// <summary>A <see cref="Smooth"/> point of a curve segment (<c>s</c>).</summary>
    CurveSmooth,
}

/// <summary>
/// The text form of the point types of a motion path (<c>@ptsTypes</c>, spec 20 FR-ANI-232): one letter per point of the path, in the
/// order of the points of the segments. The text is valid only when it has exactly as many letters as the path has points
/// (<see cref="MotionPath.PointCount"/>) and every letter is known; a behavior keeps a text that is not valid as it is and reports PS2005.
/// </summary>
/// <remarks>
/// The letters are <c>A</c>, <c>F</c>, <c>T</c> and <c>S</c> for <see cref="MotionPointType.Auto"/>, <see cref="MotionPointType.Corner"/>,
/// <see cref="MotionPointType.Straight"/> and <see cref="MotionPointType.Smooth"/>, and the same letters in lower case for the curve
/// variants. Chapter 20 does not list the letters; this assignment is an assumption that has to be verified on team files, and the
/// mapping is in this one place. A letter that is not one of these eight makes the text
/// invalid, whatever the producer meant by it.
/// </remarks>
public static class MotionPointTypes
{
    /// <summary>Gets the letter of a point type.</summary>
    /// <param name="type">The point type.</param>
    /// <returns>The letter, for example <c>A</c> for <see cref="MotionPointType.Auto"/> and <c>a</c> for <see cref="MotionPointType.CurveAuto"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a value of <see cref="MotionPointType"/>.</exception>
    public static char ToLetter(MotionPointType type)
    {
        return type switch
        {
            MotionPointType.Auto => 'A',
            MotionPointType.Corner => 'F',
            MotionPointType.Straight => 'T',
            MotionPointType.Smooth => 'S',
            MotionPointType.CurveAuto => 'a',
            MotionPointType.CurveCorner => 'f',
            MotionPointType.CurveStraight => 't',
            MotionPointType.CurveSmooth => 's',
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a motion point type."),
        };
    }

    /// <summary>Finds the point type of a letter. Letters are case-sensitive.</summary>
    /// <param name="letter">The letter.</param>
    /// <param name="type">The point type, or <see cref="MotionPointType.Auto"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the letter is one of the eight letters.</returns>
    public static bool TryFromLetter(char letter, out MotionPointType type)
    {
        switch (letter)
        {
            case 'A':
                type = MotionPointType.Auto;
                return true;
            case 'F':
                type = MotionPointType.Corner;
                return true;
            case 'T':
                type = MotionPointType.Straight;
                return true;
            case 'S':
                type = MotionPointType.Smooth;
                return true;
            case 'a':
                type = MotionPointType.CurveAuto;
                return true;
            case 'f':
                type = MotionPointType.CurveCorner;
                return true;
            case 't':
                type = MotionPointType.CurveStraight;
                return true;
            case 's':
                type = MotionPointType.CurveSmooth;
                return true;
            default:
                type = MotionPointType.Auto;
                return false;
        }
    }

    /// <summary>Validates the point types text against a number of points and maps its letters to point types.</summary>
    /// <param name="text">The <c>ptsTypes</c> text, one letter per point.</param>
    /// <param name="pointCount">The number of points of the path.</param>
    /// <param name="types">The point types in order, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="text"/> has exactly <paramref name="pointCount"/> letters and every letter is known; the
    /// empty text is valid for a path without points. <see langword="false"/> is the PS2005 case, in which the text is kept verbatim.
    /// </returns>
    public static bool TryParse([NotNullWhen(true)] string? text, int pointCount, [NotNullWhen(true)] out IReadOnlyList<MotionPointType>? types)
    {
        types = null;
        if (text is null || pointCount < 0 || text.Length != pointCount)
        {
            return false;
        }

        var result = new MotionPointType[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            if (!TryFromLetter(text[i], out result[i]))
            {
                return false;
            }
        }

        types = new ReadOnlyCollection<MotionPointType>(result);
        return true;
    }

    /// <summary>Validates the point types text against a path and maps its letters to point types.</summary>
    /// <param name="text">The <c>ptsTypes</c> text, one letter per point.</param>
    /// <param name="path">The path whose <see cref="MotionPath.PointCount"/> the text must match.</param>
    /// <param name="types">The point types in order, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is valid for the path (see <see cref="TryParse(string?, int, out IReadOnlyList{MotionPointType}?)"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static bool TryParse([NotNullWhen(true)] string? text, MotionPath path, [NotNullWhen(true)] out IReadOnlyList<MotionPointType>? types)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TryParse(text, path.PointCount, out types);
    }

    /// <summary>Formats point types as the <c>ptsTypes</c> text.</summary>
    /// <param name="types">The point types, in the order of the points of the path.</param>
    /// <returns>One letter per point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="types"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is not a <see cref="MotionPointType"/>.</exception>
    public static string Format(IEnumerable<MotionPointType> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var builder = new StringBuilder();
        foreach (MotionPointType type in types)
        {
            builder.Append(ToLetter(type));
        }

        return builder.ToString();
    }

    /// <summary>Creates the point types text of a path whose points all have the same type.</summary>
    /// <param name="path">The path.</param>
    /// <param name="type">The type of every point; <see cref="MotionPointType.Auto"/> is what a path drawn by code needs.</param>
    /// <returns>A text of <see cref="MotionPath.PointCount"/> equal letters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a <see cref="MotionPointType"/>.</exception>
    public static string ForPath(MotionPath path, MotionPointType type = MotionPointType.Auto)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new string(ToLetter(type), path.PointCount);
    }
}
