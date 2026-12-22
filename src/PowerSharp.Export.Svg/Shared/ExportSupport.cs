// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Shared;

// The pieces that the SVG and the XPS exporters share; this file is compiled into both assemblies.
internal static class ExportSupport
{
    // The sink of one export: it collects what ExportSummary reports and forwards to the sinks of the caller.
    public static IDiagnosticsSink Sink(CollectingDiagnosticsSink collector, IDiagnosticsSink? runtime, IDiagnosticsSink? rendering)
    {
        List<IDiagnosticsSink> sinks = [collector];
        if (runtime is not null)
        {
            sinks.Add(runtime);
        }

        if (rendering is not null && !ReferenceEquals(rendering, runtime))
        {
            sinks.Add(rendering);
        }

        return sinks.Count == 1 ? collector : DiagnosticsSinks.Composite([.. sinks]);
    }

    // Builds the pages in order. With a degree above 1 up to that many pages are built ahead on the thread pool; the pages come out in the
    // order of the list, and at most `degree` display lists are alive beside the one the caller holds (spec 27 section 3.3).
    public static IEnumerable<ScenePage> BuildPages(RenderSession session, IReadOnlyList<PageRef> pages, int degree, CancellationToken ct)
    {
        if (degree <= 1 || pages.Count <= 1)
        {
            foreach (PageRef page in pages)
            {
                yield return session.BuildPage(page, ct);
            }

            yield break;
        }

        var pending = new Queue<Task<ScenePage>>();
        try
        {
            int next = 0;
            while (next < pages.Count || pending.Count > 0)
            {
                while (next < pages.Count && pending.Count < degree)
                {
                    PageRef page = pages[next++];
                    pending.Enqueue(Task.Run(() => session.BuildPage(page, ct), ct));
                }

                yield return pending.Dequeue().GetAwaiter().GetResult();
            }
        }
        finally
        {
            // Builds that are still running end before the session is disposed; their results and failures are not wanted.
            if (pending.Count > 0)
            {
                Task all = Task.WhenAll(pending);
                ((IAsyncResult)all).AsyncWaitHandle.WaitOne();
                _ = all.Exception;
            }
        }
    }

    // Scene construction lists handout pages but does not draw them, and draws no comment areas: such a layout is refused rather than
    // exported as blank pages or without its comments (T24.10). Notes pages are refused by the session itself.
    public static void ThrowIfLayoutNotDrawn(PageLayoutOptions layout)
    {
        if (layout is HandoutPageLayout or SlidePageLayout { Comments: not CommentsPlacement.None })
        {
            throw new NotSupportedException("Handout pages and comment areas cannot be drawn yet; they need the page layouts of T24.10.");
        }
    }

    // The 0-based positions of the selection, as the selection of the render session.
    public static IReadOnlyList<PageRef> GetPages(RenderSession session, Presentation presentation, ExportPageSelection selection, bool includeHidden)
    {
        IReadOnlyList<int> positions = (includeHidden ? selection with { IncludeHidden = true } : selection).Resolve(presentation);
        if (positions.Count == 0)
        {
            return [];
        }

        int[] indices = new int[positions.Count];
        for (int i = 0; i < indices.Length; i++)
        {
            indices[i] = positions[i] - 1;
        }

        return session.GetPages(PageSelection.Slides(indices) with { IncludeHidden = true });
    }
}

// Counts what is written to a stream that need not be seekable; it does not own the stream.
internal sealed class CountingStream(Stream inner) : Stream
{
    public long Written { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Written;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
        inner.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count);
        Written += count;
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        Written += buffer.Length;
    }
}
