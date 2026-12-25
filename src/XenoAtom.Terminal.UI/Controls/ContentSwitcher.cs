// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Linq;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace XenoAtom.Terminal.UI.Controls;

/// <summary>
/// Displays a single child from <see cref="Panel.Children"/> based on <see cref="SelectedIndex"/>.
/// </summary>
public sealed partial class ContentSwitcher : Panel
{
    private Visual? _active;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentSwitcher"/> class.
    /// </summary>
    public ContentSwitcher()
    {
        this.SelectedIndex(0);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentSwitcher"/> class with children.
    /// </summary>
    /// <param name="children">The child visuals to switch between.</param>
    public ContentSwitcher(params Visual[] children) : this()
    {
        ArgumentNullException.ThrowIfNull(children);
        for (var i = 0; i < children.Length; i++)
        {
            Children.Add(children[i]);
        }
    }

    /// <summary>
    /// Gets or sets the index of the active child.
    /// </summary>
    [Bindable]
    public partial int SelectedIndex { get; set; }

    /// <inheritdoc />
    protected override int ChildrenCount
        => TryGetActiveChild(out _) ? 1 : 0;

    /// <inheritdoc />
    protected override Visual GetChild(int index)
        => index == 0 && TryGetActiveChild(out var child) ? child : throw new ArgumentOutOfRangeException(nameof(index));

    // The hidden pages belong to the app as well: nothing attaches them when they are selected.
    internal override int AttachedChildrenCount => Children.Count;

    internal override Visual GetAttachedChild(int index) => Children[index];

    /// <inheritdoc />
    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        if (!TryGetActiveChild(out var child))
        {
            return SizeHints.Fixed(Size.Zero);
        }

        return child.Measure(constraints);
    }

    /// <inheritdoc />
    protected override void ArrangeCore(in Rectangle finalRect)
    {
        if (!TryGetActiveChild(out var child))
        {
            return;
        }

        child.Arrange(finalRect);
    }

    private bool TryGetActiveChild([NotNullWhen(true)] out Visual? child)
    {
        var count = Children.Count;
        if (count == 0)
        {
            child = null;
            return false;
        }

        var index = Math.Clamp(SelectedIndex, 0, count - 1);
        child = Children[index];
        return true;
    }

    partial void OnSelectedIndexChanged(int value)
    {
        var count = Children.Count;
        var app = App;

        var newActive = count == 0 ? null : Children[Math.Clamp(value, 0, count - 1)];
        if (ReferenceEquals(_active, newActive))
        {
            return;
        }

        var oldActive = _active;
        _active = newActive;

        if (app is null)
        {
            return;
        }

        if (oldActive is not null && oldActive.HasFocusWithin)
        {
            var focusCandidate = newActive?.Focusable == true
                ? newActive
                : newActive?.EnumerateVisualsDepthFirst().FirstOrDefault(v => v.Focusable && v.IsVisible && v.IsEnabled);

            app.Focus(focusCandidate);
        }
    }

    private static bool IsDescendantOf(Visual visual, Visual ancestor)
    {
        for (var v = visual; v is not null; v = v.Parent)
        {
            if (ReferenceEquals(v, ancestor))
            {
                return true;
            }
        }

        return false;
    }
}
