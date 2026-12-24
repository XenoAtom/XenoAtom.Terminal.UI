// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI;

/// <summary>
/// An element that knows where it comes from, so that a run can tell the elements it depends on from those it has made.
/// </summary>
internal interface ITrackedElement
{
    /// <summary>Gets the tracking scope in which this element was created.</summary>
    CreationScope CreatedIn { get; }

    /// <summary>Gets the element that holds this one, or <see langword="null"/> when there is none.</summary>
    ITrackedElement? Container => null;
}
