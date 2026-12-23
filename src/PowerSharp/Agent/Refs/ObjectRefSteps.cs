// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Objects;

namespace PowerSharp.AgentInterface;

// The steps of the items of chapter 15 that are no shapes (spec 38 section 4.1): control: and zoomItem:.
internal static class ObjectRefSteps
{
    internal static IRefStepResolver[] All { get; } = [new ControlStep(), new ZoomItemStep()];

    // control:<n> under a slide: the n-th ActiveX control of the slide, from 1. The model keeps no shape ID of the fallback picture.
    private sealed class ControlStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Control;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not Slide slide)
            {
                return RefStepResult.NotApplicable;
            }

            int count = slide.ControlsOrNull?.Count ?? 0;
            return refStep.Id >= 1 && refStep.Id <= (uint)count
                ? RefStepResult.Found(slide.ControlsOrNull![(int)refStep.Id - 1])
                : RefStepResult.Failed(RefErrorReason.NotFound, "The slide has " + count.ToString(CultureInfo.InvariantCulture) + " controls; they are numbered from 1.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is Slide { ControlsOrNull: { } controls } && node is ActiveXControl control)
            {
                for (int i = 0; i < controls.Count; i++)
                {
                    if (ReferenceEquals(controls[i], control))
                    {
                        refStep = RefStep.WithId(RefStepKind.Control, (uint)i + 1);
                        return true;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }

    // zoomItem:<index> under a summary zoom: its item at the position, from 0.
    private sealed class ZoomItemStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.ZoomItem;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SummaryZoomFrame zoom)
            {
                return RefStepResult.NotApplicable;
            }

            return refStep.Index >= 0 && refStep.Index < zoom.Items.Count
                ? RefStepResult.Found(zoom.Items[refStep.Index])
                : RefStepResult.Failed(RefErrorReason.NotFound, "The summary zoom has " + zoom.Items.Count.ToString(CultureInfo.InvariantCulture) + " items; indices start at 0.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is SummaryZoomFrame zoom && node is SummaryZoomItem item)
            {
                for (int i = 0; i < zoom.Items.Count; i++)
                {
                    if (ReferenceEquals(zoom.Items[i], item))
                    {
                        refStep = RefStep.WithIndex(RefStepKind.ZoomItem, i);
                        return true;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }
}
