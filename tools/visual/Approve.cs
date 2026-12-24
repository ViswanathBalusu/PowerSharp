// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>What a maintainer approves.</summary>
/// <param name="Pages">The pages.</param>
/// <param name="Approver">The maintainer.</param>
/// <param name="Reason">What changed.</param>
/// <param name="Justification">The requirement, task, decision or issue that justifies the change.</param>
internal sealed record ApprovalRequest(IReadOnlyList<string> Pages, string? Approver, string? Reason, string? Justification);

/// <summary>Makes rendered images the regression baselines of their pages (FR-TST-147).</summary>
internal static class Approve
{
    /// <summary>Approves pages: all of them, or none when one cannot be approved.</summary>
    /// <returns>The exit code.</returns>
    public static int Run(VisualResults results, string folder, BaselineStore store, ApprovalRequest request, TimeProvider time, TextWriter output, TextWriter error)
    {
        if (request.Pages.Count == 0 || string.IsNullOrWhiteSpace(request.Approver) || string.IsNullOrWhiteSpace(request.Reason))
        {
            return Cli.Fail(error, "approve needs --page, --approver, --reason and --justification");
        }

        if (!BaselineManifest.IsJustification(request.Justification))
        {
            error.WriteLine("powersharp-visual: --justification must name a requirement (FR-TXT-042), a task (T11.24.01), a decision (D-112) or an issue (#123); nothing was approved");
            return Cli.Failed;
        }

        List<(PageResult Result, VisualPage Page, byte[] Png, string? DisplayList)> approved = [];
        foreach (string text in request.Pages.Distinct(StringComparer.Ordinal))
        {
            string? problem = null;
            byte[] png = [];
            PageResult? result = results.Pages.FirstOrDefault(page => page.Page == text);
            if (result is null)
            {
                problem = "the page is not in the results";
            }
            else if (result.Actual is null)
            {
                problem = result.Failed ? "the page was not rendered: " + result.Message : "the page passes, so there is nothing to approve";
            }
            else if (!result.Failed && result.Baselines.Any(static baseline => baseline.Kind == "regression"))
            {
                // The page differs from PowerPoint only. Approving would not change that, and the truth baseline is not ours to change.
                problem = "the page equals its regression baseline and differs from PowerPoint only; a truth baseline cannot be approved (FR-TST-173)";
            }
            else
            {
                png = File.ReadAllBytes(Path.Combine(folder, result.Actual));
                _ = TestPng.Read(png);
            }

            if (problem is not null)
            {
                error.WriteLine($"powersharp-visual: {text}: {problem}; nothing was approved");
                return Cli.Failed;
            }

            approved.Add((result!, VisualPage.Parse(text), png, result!.DisplayList is { } list ? File.ReadAllText(Path.Combine(folder, list)) : null));
        }

        string date = time.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach ((PageResult result, VisualPage page, byte[] png, string? displayList) in approved)
        {
            BaselineEntry? old = store.Find(page).Regression;
            BaselineEntry entry = new()
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerSharp,
                RendererVersion = results.RendererVersion,
                RendererBuild = results.RendererBuild,
                Settings = old?.Settings ?? result.Settings,
                Sha256 = store.PutImage(png),
                DisplayListSha256 = displayList is null ? null : store.PutDisplayList(displayList),
                Masks = old?.Masks,
                Approval = new BaselineApproval(request.Approver, date, request.Reason, request.Justification!),
            };
            store.Record(entry);
            output.WriteLine($"{page}: {old?.Sha256 ?? "no baseline"} -> {entry.Sha256}");
        }

        return Cli.Success;
    }
}
