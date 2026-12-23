// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary>The errors of the picture operations (spec 14 section 12.3).</summary>
internal static class PictureErrors
{
    internal const string Undecodable = "PSA1401";
    internal const string Unresolved = "PSA1402";
    internal const string TooLarge = "PSA1403";
    internal const string PlaceholderNotCapable = "PSA1404";
    internal const string CropSums = "PSA1405";
    internal const string FocalPointRange = "PSA1406";
    internal const string Conflicting = "PSA1407";
    internal const string UnknownImage = "PSA1408";
    internal const string Locked = "PSA1409";
    internal const string NoSvg = "PSA1410";
    internal const string MalformedDataUri = "PSA1411";
    internal const string CompressionRange = "PSA1412";
    internal const string NoService = "PSA1413";
    internal const string LinkNotAllowed = "PSA1414";
    internal const string AspectRatio = "PSA1415";

    internal static void Report(ValidationContext context, string code, string pointer, string? detail = null, string? target = null, IReadOnlyList<string>? expected = null, string? found = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected, found, PsaCodes.DefaultHint(code) ?? Hint(code));
    }

    internal static string Hint(string code)
    {
        return code switch
        {
            Undecodable => "Give a PNG, JPEG, GIF, BMP, TIFF, SVG, EMF or WMF image that is not damaged.",
            Unresolved => "Give a path that the resolver of the session reads, or send the bytes as a data URI.",
            TooLarge => "Scale the image down before it is added.",
            PlaceholderNotCapable => "Target an empty picture, content or text placeholder, or a slide with bounds.",
            CropSums => "Make left plus right and top plus bottom less than 1.",
            FocalPointRange => "Give x and y from 0 (left, top) to 1 (right, bottom).",
            Conflicting => "Keep exactly one of the alternatives.",
            UnknownImage => "Read the image refs from the images field of the deck at detail level full.",
            Locked => "Repeat with overrideLocks: true, or clear the lock with setPictureLocks.",
            MalformedDataUri => "Write data:image/png;base64, followed by the base64 data.",
            NoService => "Leave the option out, or run with the services of PowerSharp.Rendering.",
            NoSvg => "Target a picture that has an SVG image, or leave the scope out.",
            CompressionRange => "Give a value inside the range, or leave the parameter out for its default.",
            LinkNotAllowed => "Give a file, http or https URI or a relative path.",
            _ => "Give a ratio such as 16:9 or a number from 0.05 to 20.",
        };
    }
}

/// <summary>Agent operations honour picture locks and report <c>PSA1409</c> with the lock name (FR-IMG-669); typed APIs ignore them.</summary>
internal static class PictureLockGuard
{
    public static bool Allows(ValidationContext context, PictureFrame frame, bool locked, string lockName, bool? overrideLocks)
    {
        if (!locked || overrideLocks == true)
        {
            return true;
        }

        PictureErrors.Report(context, PictureErrors.Locked, "/target", "Repeat with overrideLocks: true if the change is intended.", ElementRef.Of(frame).ToString(), ["overrideLocks: true"], lockName);
        return false;
    }
}
