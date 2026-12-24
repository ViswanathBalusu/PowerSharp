// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Rendering.Export.Requests;

/// <summary>Makes the page layout of an export from its request (spec 27 section 12.2).</summary>
internal static class ExportLayoutMapper
{
    private static readonly string[] s_counts = ["1", "2", "3", "4", "6", "9"];

    /// <summary>Makes the page layout. What belongs to another kind of page is an error, so that nothing of a request is silently without effect.</summary>
    /// <param name="request">The request, or <see langword="null"/> for one slide on each page.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The layout; of no use when there are errors.</returns>
    public static PageLayoutOptions ToLayout(ExportLayoutRequest? request, ICollection<OpError> errors)
    {
        if (request is null)
        {
            return SlidePageLayout.Default;
        }

        ExportLayoutKind kind = request.Kind ?? ExportLayoutKind.Slides;
        if (request.Handout is not null && kind != ExportLayoutKind.Handout)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/layout/handout", "The member belongs to the kind handout.", ["kind: handout"]));
        }

        if (request.Notes is not null && kind != ExportLayoutKind.Notes)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/layout/notes", "The member belongs to the kind notes.", ["kind: notes"]));
        }

        CommentsPlacement comments = (request.Comments?.Position ?? ExportCommentsPosition.None) switch
        {
            ExportCommentsPosition.Bottom => CommentsPlacement.Bottom,
            ExportCommentsPosition.Right => CommentsPlacement.Right,
            _ => CommentsPlacement.None,
        };
        var area = new CommentsAreaOptions(ShowCommentsWithoutAuthor: request.Comments?.IncludeNoAuthor ?? true);
        switch (kind)
        {
            case ExportLayoutKind.Notes:
                return new NotesPageLayout
                {
                    Notes = (request.Notes?.Position ?? ExportNotesPosition.Full) switch
                    {
                        ExportNotesPosition.None => NotesPlacement.None,
                        ExportNotesPosition.Truncated => NotesPlacement.BelowTruncated,
                        _ => NotesPlacement.BelowFull,
                    },
                    Comments = comments,
                    CommentsArea = area,
                };

            case ExportLayoutKind.Handout:
                ExportHandoutRequest handout = request.Handout ?? new ExportHandoutRequest();
                if (HandoutOf(handout.SlidesPerPage ?? 6, handout.Order == ExportHandoutOrder.Vertical) is not { } slides)
                {
                    errors.Add(ExportRequestJson.Error(
                        PsaCodes.SchemaViolation, "/layout/handout/slidesPerPage", "No handout has that number of slides.", s_counts, handout.SlidesPerPage?.ToString(CultureInfo.InvariantCulture)));
                    slides = HandoutKind.SixHorizontal;
                }

                return new HandoutPageLayout
                {
                    Kind = slides,
                    FrameSlides = handout.FrameSlides ?? true,
                    PrintSlideNumbers = handout.SlideNumbers ?? false,
                    IncludeCommentPages = comments != CommentsPlacement.None,
                };

            default:
                return comments == CommentsPlacement.None ? SlidePageLayout.Default : new SlidePageLayout { Comments = comments, CommentsArea = area };
        }
    }

    private static HandoutKind? HandoutOf(int slides, bool vertical)
    {
        return slides switch
        {
            1 => HandoutKind.One,
            2 => HandoutKind.Two,
            3 => HandoutKind.Three,
            4 => vertical ? HandoutKind.FourVertical : HandoutKind.FourHorizontal,
            6 => vertical ? HandoutKind.SixVertical : HandoutKind.SixHorizontal,
            9 => vertical ? HandoutKind.NineVertical : HandoutKind.NineHorizontal,
            _ => null,
        };
    }
}
