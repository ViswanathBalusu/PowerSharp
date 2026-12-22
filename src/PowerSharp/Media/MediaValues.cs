// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Media;

/// <summary>What playback leaves out of a sound or video (<c>p14:trim</c>, FR-MED-023).</summary>
/// <param name="Start">The time skipped at the start (<c>@st</c>).</param>
/// <param name="End">The time left out at the end (<c>@end</c>), counted back from the end.</param>
public readonly record struct MediaTrim(TimeSpan Start, TimeSpan End);

/// <summary>How a sound or video fades (<c>p14:fade</c>, FR-MED-024).</summary>
/// <param name="In">The length of the fade at the start (<c>@in</c>).</param>
/// <param name="Out">The length of the fade at the end (<c>@out</c>).</param>
public readonly record struct MediaFade(TimeSpan In, TimeSpan Out);

/// <summary>A named time of a sound or video (<c>p14:bmk</c>, FR-MED-025).</summary>
/// <param name="Name">The name (<c>@name</c>).</param>
/// <param name="Time">The time from the start of the media (<c>@time</c>).</param>
public sealed record MediaBookmark(string Name, TimeSpan Time);

/// <summary>A range of an audio CD (<c>a:audioCd</c>, FR-MED-021).</summary>
/// <param name="StartTrack">The first track (<c>a:st@track</c>).</param>
/// <param name="StartTime">The time in the first track (<c>a:st@time</c>).</param>
/// <param name="EndTrack">The last track (<c>a:end@track</c>).</param>
/// <param name="EndTime">The time in the last track (<c>a:end@time</c>).</param>
public readonly record struct AudioCdRange(int StartTrack, TimeSpan StartTime, int EndTrack, TimeSpan EndTime);
