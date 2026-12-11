// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The picture layout of a photo album (<c>p:photoAlbum@layout</c>, <c>ST_PhotoAlbumLayout</c> of ECMA-376 part 1 section
/// 19.7, spec 07 FR-DOM-264, SR-DOM-008). The members map one to one to the schema tokens; the default is
/// <see cref="FitToSlide"/>.
/// </summary>
public enum PhotoAlbumLayout
{
    /// <summary>Each picture fills a slide (<c>fitToSlide</c>).</summary>
    FitToSlide = 0,

    /// <summary>One picture per slide (<c>1pic</c>).</summary>
    OnePicture = 1,

    /// <summary>Two pictures per slide (<c>2pic</c>).</summary>
    TwoPictures = 2,

    /// <summary>Four pictures per slide (<c>4pic</c>).</summary>
    FourPictures = 3,

    /// <summary>One picture and a title per slide (<c>1picTitle</c>).</summary>
    OnePictureWithTitle = 4,

    /// <summary>Two pictures and a title per slide (<c>2picTitle</c>).</summary>
    TwoPicturesWithTitle = 5,

    /// <summary>Four pictures and a title per slide (<c>4picTitle</c>).</summary>
    FourPicturesWithTitle = 6,
}
