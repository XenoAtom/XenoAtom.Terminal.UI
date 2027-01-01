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
    // The page attached to the app. A change to Children can replace it without changing SelectedIndex.
    private Visual? _active;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentSwitcher"/> class.
    /// </summary>
    public ContentSwitcher()
    {
        this.SelectedIndex(0);
        Children.VerifyShift = VerifyPageShift;
        Children.ItemsChanged = UpdateActivePage;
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
    /// Gets or sets the index of the active child. Only the active page is attached to the running app.
    /// </summary>
    /// <exception cref="InvalidOperationException">The new page belongs to an app on another thread.</exception>
    [Bindable]
    public partial int SelectedIndex { get; set; }

    /// <inheritdoc />
    protected override int ChildrenCount
        => TryGetActiveChild(out _) ? 1 : 0;

    /// <inheritdoc />
    protected override Visual GetChild(int index)
        => index == 0 && TryGetActiveChild(out var child) ? child : throw new ArgumentOutOfRangeException(nameof(index));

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

    private Visual? GetPage(int index)
    {
        var count = Children.Count;
        return count == 0 ? null : Children[Math.Clamp(index, 0, count - 1)];
    }

    private bool TryGetActiveChild([NotNullWhen(true)] out Visual? child)
        => (child = GetPage(SelectedIndex)) is not null;

    internal override bool AttachChildrenImmediately => false;

    /// <inheritdoc />
    protected override void OnAttachedToApp(TerminalApp app) => _active = GetPage(SelectedIndex);

    /// <inheritdoc />
    protected override void OnDetachedFromApp(TerminalApp app) => _active = null;

    // Map the selected slot back to the original list so a failed access check leaves it intact.
    private void VerifyPageShift(int removeAt, int removeCount, int insertAt)
    {
        if (App is null)
        {
            return;
        }

        using var _ = BindingManager.Current.SuppressReadTracking();
        var count = Children.Count - removeCount + (insertAt >= 0 ? 1 : 0);
        if (count == 0)
        {
            return;
        }

        var index = Math.Clamp(SelectedIndex, 0, count - 1);
        if (index == insertAt)
        {
            // A new child is checked by AttachChild. Only a move reuses an existing child.
            if (removeCount != 0)
            {
                VerifyPage(Children[removeAt]);
            }
            return;
        }

        // Undo the insertion first, then the removal.
        if (insertAt >= 0 && index > insertAt)
        {
            index--;
        }

        VerifyPage(Children[index < removeAt ? index : index + removeCount]);
    }

    private void VerifyPage(Visual? page)
    {
        if (!ReferenceEquals(page, _active))
        {
            page?.VerifyAccessOfTree();
        }
    }

    partial void OnSelectedIndexChanging(ref int value)
    {
        if (App is not null)
        {
            // Refuse the change before the generated setter writes the index or we detach the old page.
            using var _ = BindingManager.Current.SuppressReadTracking();
            VerifyPage(GetPage(value));
        }
    }

    partial void OnSelectedIndexChanged(int value) => UpdateActivePage();

    private void UpdateActivePage()
    {
        if (App is not { } app)
        {
            return;
        }

        // Moving focus must not make a computed SelectedIndex depend on the focus flags it changes.
        using var _ = BindingManager.Current.SuppressReadTracking();
        var active = GetPage(SelectedIndex);
        if (ReferenceEquals(active, _active))
        {
            return;
        }

        var moveFocus = HasFocusWithin;
        if (_active?.App is not null)
        {
            _active.DetachFromApp();
        }

        _active = active;
        active?.AttachToApp(app);
        if (!moveFocus || active is null)
        {
            return;
        }

        var focusCandidate = active.Focusable
            ? active
            : active.EnumerateVisualsDepthFirst().FirstOrDefault(v => v.Focusable && v.IsVisible && v.IsEnabled);
        app.Focus(focusCandidate);
    }
}
