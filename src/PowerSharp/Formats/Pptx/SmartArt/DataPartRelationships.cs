// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// What the relationships of a data or drawing part lead to: images of the presentation and hyperlink targets (SR-SMA-032, SR-SMA-106, FR-SMA-031).
/// A linked image stays a link; only <c>IResourceResolver</c> can load it later.
/// </summary>
/// <param name="images">Makes the image host of the relationships of a part.</param>
/// <param name="hyperlinks">Makes the hyperlink host of the relationships of a part.</param>
internal sealed class DataPartRelationships(Func<RelationshipCollection, IBlipReadHost> images, Func<RelationshipCollection, IHyperlinkReadHost> hyperlinks)
{
    /// <summary>Creates the image host of a part of a diagram. Every image that is found counts as used by the frame, because the frame keeps the part.</summary>
    /// <param name="part">The part.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The host.</returns>
    public IBlipReadHost CreateImageHost(OpcPart part, SmartArtFrame frame)
    {
        return new ImageHost(images(part.Relationships), part.Name.Value, frame);
    }

    /// <summary>Creates the hyperlink host of a part of a diagram.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The host.</returns>
    public IHyperlinkReadHost CreateHyperlinkHost(OpcPart part)
    {
        return hyperlinks(part.Relationships);
    }

    private sealed class ImageHost(IBlipReadHost inner, string partName, SmartArtFrame frame) : IBlipReadHost
    {
        public DiagnosticDescriptor MissingImageDescriptor => inner.MissingImageDescriptor;

        public bool HasRelationships => inner.HasRelationships;

        public Relationship? GetRelationship(string id)
        {
            return inner.GetRelationship(id);
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            if (!inner.TryGetImage(relationship, out image))
            {
                return false;
            }

            Record(image, relationship.Id);
            return true;
        }

        public void RecordPreservedImage(ImageReference image, ModelNode owner, string relationshipId)
        {
            Record(image, relationshipId);
        }

        // The data part and the drawing part can use the same ID for different images.
        private void Record(ImageReference image, string relationshipId)
        {
            inner.RecordPreservedImage(image, frame, partName + "#" + relationshipId);
        }
    }
}
