// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI.Controls;

/// <summary>
/// The selection of a control that shows a text without editing it.
/// </summary>
internal static class TextSelectionUtility
{
    /// <summary>
    /// Gets the selected range of a text.
    /// </summary>
    /// <param name="selection">The index where the selection starts and the one that follows the pointer, which can be before it.</param>
    /// <param name="textLength">The length of the text.</param>
    /// <param name="start">The start of the range.</param>
    /// <param name="end">The end of the range.</param>
    /// <returns><see langword="true"/> when at least one character of the text is selected.</returns>
    public static bool TryGetRange((int Anchor, int Active)? selection, int textLength, out int start, out int end)
    {
        var (anchor, active) = selection.GetValueOrDefault();
        start = Math.Clamp(Math.Min(anchor, active), 0, textLength);
        end = Math.Clamp(Math.Max(anchor, active), 0, textLength);
        return end > start;
    }
}
