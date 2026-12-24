// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI;

namespace XenoAtom.Terminal.UI.Scrolling;

/// <summary>
/// Represents scroll state for a scrollable surface (offset, viewport, and extent).
/// </summary>
/// <remarks>
/// <para>
/// This type is used by <see cref="XenoAtom.Terminal.UI.Controls.ScrollViewer"/> and by scrollable controls
/// (e.g. <c>TextArea</c>) that expose their own scroll model via <see cref="IScrollable"/>.
/// </para>
/// <para>
/// Each value is a dependency of its own: what reads <see cref="OffsetY"/> while it is laid out or rendered runs again when that offset
/// changes. An arrange can set the viewport, the extent and the offsets, then read the offsets that result and go on with them
/// (see <see cref="BindableAttribute.AllowReadThenWrite"/>).
/// </para>
/// </remarks>
public sealed partial class ScrollModel : IVisualElement, ITrackedElement
{
    private static readonly BindingAccessor<int> OffsetXAccessor = CreateAccessor(nameof(OffsetX), static model => ((ScrollModel)model).OffsetX);
    private static readonly BindingAccessor<int> OffsetYAccessor = CreateAccessor(nameof(OffsetY), static model => ((ScrollModel)model).OffsetY);
    private static readonly BindingAccessor<int> ViewportWidthAccessor = CreateAccessor(nameof(ViewportWidth), static model => ((ScrollModel)model).ViewportWidth);
    private static readonly BindingAccessor<int> ViewportHeightAccessor = CreateAccessor(nameof(ViewportHeight), static model => ((ScrollModel)model).ViewportHeight);
    private static readonly BindingAccessor<int> ExtentWidthAccessor = CreateAccessor(nameof(ExtentWidth), static model => ((ScrollModel)model).ExtentWidth);
    private static readonly BindingAccessor<int> ExtentHeightAccessor = CreateAccessor(nameof(ExtentHeight), static model => ((ScrollModel)model).ExtentHeight);

    private ScrollState _state;
    private bool _changedQueuedAfterTracking;

    /// <summary>
    /// Initializes a new instance of the ScrollModel class with the specified visual owner.
    /// </summary>
    /// <param name="owner">The Visual instance that owns this ScrollModel. Cannot be null.</param>
    public ScrollModel(Visual owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        Owner = owner;
    }
    
    /// <summary>
    /// Gets the owner of this scroll model.
    /// </summary>
    public Visual Owner { get; }

    TerminalApp? IVisualElement.App => Owner.App;

    CreationScope ITrackedElement.CreatedIn => ((ITrackedElement)Owner).CreatedIn;

    ITrackedElement? ITrackedElement.Container => Owner;

    /// <summary>
    /// Gets the horizontal scroll offset (in cells).
    /// </summary>
    public int OffsetX => Read(OffsetXAccessor, _state.OffsetX);

    /// <summary>
    /// Gets the vertical scroll offset (in rows).
    /// </summary>
    public int OffsetY => Read(OffsetYAccessor, _state.OffsetY);

    /// <summary>
    /// Gets the viewport width (in cells).
    /// </summary>
    public int ViewportWidth => Read(ViewportWidthAccessor, _state.ViewportWidth);

    /// <summary>
    /// Gets the viewport height (in rows).
    /// </summary>
    public int ViewportHeight => Read(ViewportHeightAccessor, _state.ViewportHeight);

    /// <summary>
    /// Gets the content extent width (in cells).
    /// </summary>
    public int ExtentWidth => Read(ExtentWidthAccessor, _state.ExtentWidth);

    /// <summary>
    /// Gets the content extent height (in rows).
    /// </summary>
    public int ExtentHeight => Read(ExtentHeightAccessor, _state.ExtentHeight);

    /// <summary>
    /// Occurs when the scroll model state changes (viewport, extent, or offset).
    /// </summary>
    /// <remarks>
    /// Changes made during a layout pass raise the event once, after the pass.
    /// </remarks>
    public event Action? Changed;

    /// <summary>
    /// Gets a number that changes with every change of the scroll model.
    /// </summary>
    [Bindable(AllowReadThenWrite = true)]
    public partial int Version { get; private set; }

    /// <summary>
    /// Updates the viewport size and clamps offsets if needed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scroll model is changed on another thread than the one of its app.</exception>
    public void SetViewport(int width, int height)
        => Update(_state with { ViewportWidth = Math.Max(0, width), ViewportHeight = Math.Max(0, height) });

    /// <summary>
    /// Updates the extent size and clamps offsets if needed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scroll model is changed on another thread than the one of its app.</exception>
    public void SetExtent(int width, int height)
        => Update(_state with { ExtentWidth = Math.Max(0, width), ExtentHeight = Math.Max(0, height) });

    /// <summary>
    /// Sets the scroll offsets, clamped to the valid range.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scroll model is changed on another thread than the one of its app.</exception>
    public void SetOffset(int x, int y) => Update(_state with { OffsetX = x, OffsetY = y });

    /// <summary>
    /// Scrolls by the specified delta (in cells/rows).
    /// </summary>
    /// <exception cref="InvalidOperationException">The scroll model is changed on another thread than the one of its app.</exception>
    public void ScrollBy(int dx, int dy) => SetOffset(_state.OffsetX + dx, _state.OffsetY + dy);

    /// <summary>
    /// Scrolls so that the specified cell position becomes visible within the viewport.
    /// </summary>
    /// <exception cref="InvalidOperationException">The scroll model is changed on another thread than the one of its app.</exception>
    public void ScrollToMakeVisible(int xCell, int yRow)
        => SetOffset(
            GetOffsetToMakeVisible(xCell, _state.OffsetX, _state.ViewportWidth),
            GetOffsetToMakeVisible(yRow, _state.OffsetY, _state.ViewportHeight));

    /// <summary>
    /// Gets the current values without a dependency on them, for code that computes the next offset from the current one.
    /// </summary>
    internal ScrollState Peek() => _state;

    private static int GetOffsetToMakeVisible(int position, int offset, int viewportSize)
    {
        if (position < offset)
        {
            return position;
        }

        return position >= offset + viewportSize ? position - Math.Max(0, viewportSize - 1) : offset;
    }

    private int Read(BindingAccessor<int> accessor, int value)
    {
        BindingManager.Current.RegisterRead(this, accessor);
        return value;
    }

    private void Update(ScrollState next)
    {
        var previous = _state;
        next = next.WithOffsetsInRange();
        if (next == previous)
        {
            return;
        }

        // Only a value that is bound to the version can refuse the change. Nothing has changed then, and no listener has run.
        var manager = BindingManager.Current;
        Owner.VerifyAccess();
        manager.VerifyWrite(this, __Version__BindingAccessor.Instance);
        _state = next;
        Version = _version + 1;

        Notify(manager, OffsetXAccessor, previous.OffsetX, next.OffsetX);
        Notify(manager, OffsetYAccessor, previous.OffsetY, next.OffsetY);
        Notify(manager, ViewportWidthAccessor, previous.ViewportWidth, next.ViewportWidth);
        Notify(manager, ViewportHeightAccessor, previous.ViewportHeight, next.ViewportHeight);
        Notify(manager, ExtentWidthAccessor, previous.ExtentWidth, next.ExtentWidth);
        Notify(manager, ExtentHeightAccessor, previous.ExtentHeight, next.ExtentHeight);

        if (_changedQueuedAfterTracking)
        {
            return;
        }

        // The handlers are code of the user, which may read and write anything: they do not run as part of a layout.
        _changedQueuedAfterTracking = true;
        manager.RunAfterTracking(() =>
        {
            _changedQueuedAfterTracking = false;
            Changed?.Invoke();
        });
    }

    private void Notify(BindingManager manager, BindingAccessor<int> accessor, int previous, int next)
    {
        if (previous != next)
        {
            manager.NotifyValueChanged(this, accessor);
        }
    }

    private static BindingAccessor<int> CreateAccessor(string name, Func<object, int> getter)
        => new(name, getter, setter: null) { AllowReadThenWrite = true };

    internal readonly record struct ScrollState(int OffsetX, int OffsetY, int ViewportWidth, int ViewportHeight, int ExtentWidth, int ExtentHeight)
    {
        public ScrollState WithOffsetsInRange() => this with
        {
            OffsetX = Math.Clamp(OffsetX, 0, Math.Max(0, ExtentWidth - ViewportWidth)),
            OffsetY = Math.Clamp(OffsetY, 0, Math.Max(0, ExtentHeight - ViewportHeight)),
        };
    }
}
