// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace XenoAtom.Terminal.UI.Controls;

/// <summary>
/// Represents a status bar with left and right aligned content.
/// </summary>
public sealed partial class StatusBar : Visual
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StatusBar"/> class.
    /// </summary>
    public StatusBar()
    {
        HorizontalAlignment = Align.Stretch;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StatusBar"/> class with left and right content.
    /// </summary>
    /// <param name="leftText">The left-aligned content.</param>
    /// <param name="rightText">The right-aligned content, or <see langword="null"/>.</param>
    public StatusBar(Visual leftText, Visual? rightText = null) : this()
    {
        this.LeftText(leftText);
        this.RightText(rightText);
    }

    /// <summary>
    /// Gets or sets the left-aligned content.
    /// </summary>
    [Bindable]
    public partial Visual? LeftText { get; set; }

    /// <summary>
    /// Gets or sets the right-aligned content.
    /// </summary>
    [Bindable]
    public partial Visual? RightText { get; set; }

    /// <inheritdoc />
    protected override int ChildrenCount
        => (_leftText is null ? 0 : 1) + (_rightText is null ? 0 : 1);

    /// <inheritdoc />
    protected override Visual GetChild(int index)
    {
        if (_leftText is not null)
        {
            if (index == 0)
            {
                return _leftText;
            }
            index--;
        }

        if (_rightText is not null)
        {
            if (index == 0)
            {
                return _rightText;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    /// <inheritdoc />
    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        var labelConstraints = new LayoutConstraints(0, LayoutConstants.Infinite, 0, 1);
        var left = LeftText;
        var right = RightText;
        left?.Measure(labelConstraints);
        right?.Measure(labelConstraints);

        var requiredWidth = (left?.DesiredSize.Width ?? 0) + (right?.DesiredSize.Width ?? 0);
        var natural = constraints.Clamp(new Size(requiredWidth, 1));
        return SizeHints.FlexX(min: new Size(0, 1), natural: natural, growX: 1, shrinkX: 1);
    }

    /// <inheritdoc />
    protected override void ArrangeCore(in Rectangle finalRect)
    {
        if (LeftText is { } left)
        {
            var w = Math.Min(finalRect.Width, left.DesiredSize.Width);
            left.Arrange(new Rectangle(finalRect.X, finalRect.Y, w, 1));
        }

        if (RightText is { } right)
        {
            var w = Math.Min(finalRect.Width, right.DesiredSize.Width);
            var x = finalRect.X + Math.Max(0, finalRect.Width - w);
            right.Arrange(new Rectangle(x, finalRect.Y, w, 1));
        }
    }

    /// <inheritdoc />
    protected override void RenderOverride(CellBuffer buffer)
    {
        var rect = Bounds;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var theme = GetTheme();
        var statusBarStyle = GetStyle<StatusBarStyle>();
        var style = statusBarStyle.Resolve(theme);

        for (var x = rect.X; x < rect.X + rect.Width; x++)
        {
            buffer.SetCell(x, rect.Y, new Rune(' '), style);
        }

        // Children render on top (inheriting the status bar style).
    }
}
