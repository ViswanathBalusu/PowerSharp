// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

// The routes of connectors (spec 09 sections 4.11 and 6.9, S09.11).
public sealed partial class Connector
{
    /// <summary>
    /// Glues the connector to the connection sites of its two shapes that are nearest to each other and routes it between them, as the command Reroute Connectors of PowerPoint does (FR-SHP-185, IR-SHP-010).
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults: the connector stays straight, bent or curved.</param>
    /// <remarks>
    /// The distance is that of the straight line between the sites; the first sites in the order of the geometry win a tie. A free end keeps its point, and the other one takes the site nearest to it; PowerPoint refuses the
    /// command there. An end that names a missing shape or site counts as free, is kept and is reported (<c>PS0908</c>). A connector without an attached end stays as it is. Bends that were moved by hand go back to the
    /// places that PowerPoint gives them. It is one change of the presentation.
    /// </remarks>
    /// <exception cref="System.ArgumentOutOfRangeException">The route is outside the coordinates of the format. Nothing changes.</exception>
    public void Reroute(RerouteOptions? options = null)
    {
        using var batch = ChangeBatch.Begin(this);
        Rerouter.Reroute(this, options?.Routing);
    }
}
