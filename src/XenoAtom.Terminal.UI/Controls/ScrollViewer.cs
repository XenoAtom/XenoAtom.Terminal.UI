// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Scrolling;
using XenoAtom.Terminal.UI.Styling;

namespace XenoAtom.Terminal.UI.Controls;

/// <summary>
/// Hosts a single content visual and provides horizontal/vertical scrolling with scroll bars.
/// </summary>
public sealed partial class ScrollViewer : Visual
{
    private readonly ContentViewportHost _contentHost;
    private readonly ScrollBar _verticalBar;
    private readonly ScrollBar _horizontalBar;
    private readonly ScrollCornerVisual _corner;
    private Visual? _appliedContent;
    private IScrollable? _contentScrollable;
    private ScrollModel? _contentScrollModel;
    private readonly Action _contentScrollModelChanged;

    private int _contentWidth;
    private int _contentHeight;
    private SizeHints _extentHints;

    private bool _showHorizontalBar;
    private bool _showVerticalBar;
    private ScrollBarStyle? _internalScrollBarStyle;
    private int _appliedVerticalBarValue;
    private int _appliedHorizontalBarValue;
    private int _oldHorizontalOffsetForEvent;
    private int _oldVerticalOffsetForEvent;

    /// <summary>
    /// Gets the width of the scroll viewer viewport (the visible content area excluding scroll bars).
    /// </summary>
    public int ViewportWidth => _contentHost.Bounds.Width;

    /// <summary>
    /// Gets the height of the scroll viewer viewport (the visible content area excluding scroll bars).
    /// </summary>
    public int ViewportHeight => _contentHost.Bounds.Height;

    /// <summary>
    /// Initializes a new instance of the ScrollViewer class with default settings, enabling content scrolling and
    /// displaying scroll bars as needed.
    /// </summary>
    /// <remarks>The ScrollViewer is configured to be focusable and stretches to fill its parent container by
    /// default. It automatically creates and attaches vertical and horizontal scroll bars, as well as a content host
    /// and scroll corner visual, to support scrolling functionality. After construction, you can add content to the
    /// ScrollViewer and customize its behavior as required.</remarks>
    public ScrollViewer() : this(focusable: true)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> class.
    /// </summary>
    /// <param name="focusable">Whether the control can receive focus.</param>
    public ScrollViewer(bool focusable)
    {
        Focusable = focusable;
        VerticalAlignment = Align.Stretch;
        HorizontalAlignment = Align.Stretch;
        this.HorizontalScrollEnabled(true);
        this.VerticalScrollEnabled(true);

        _contentHost = new ContentViewportHost(this);
        // Internal scrollbars may receive their Thickness style during Arrange (when ScrollViewerStyle is bridged to
        // ScrollBarStyle). Stretch the cross axis so they still fill the allocated slot even if their desired size
        // was measured with a different thickness.
        _verticalBar = new VScrollBar(focusable: false).HorizontalAlignment(Align.Stretch);
        _horizontalBar = new HScrollBar(focusable: false).VerticalAlignment(Align.Stretch);
        _corner = new ScrollCornerVisual(this);
        _contentScrollModelChanged = OnContentScrollModelChanged;

        _verticalBar.ValueChangedRouted += OnVerticalBarValueChanged;
        _horizontalBar.ValueChangedRouted += OnHorizontalBarValueChanged;

        AttachChild(_contentHost);
        AttachChild(_verticalBar);
        AttachChild(_horizontalBar);
        AttachChild(_corner);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with content.
    /// </summary>
    /// <param name="content">The content visual.</param>
    public ScrollViewer(Visual? content) : this()
    {
        Content = content;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with content.
    /// </summary>
    /// <param name="content">The content visual.</param>
    /// <param name="focusable">Whether the control can receive focus.</param>
    public ScrollViewer(Visual? content, bool focusable) : this(focusable)
    {
        Content = content;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with dynamic content.
    /// </summary>
    /// <param name="contentFactory">A factory that produces the content visual.</param>
    public ScrollViewer(Func<Visual?> contentFactory) : this()
    {
        this.Content(contentFactory);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with bound content.
    /// </summary>
    /// <param name="content">A binding that supplies the content visual.</param>
    public ScrollViewer(Binding<Visual?> content) : this()
    {
        this.Content(content);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with dynamic content.
    /// </summary>
    /// <param name="contentFactory">A factory that produces the content visual.</param>
    /// <param name="focusable">Whether the control can receive focus.</param>
    public ScrollViewer(Func<Visual?> contentFactory, bool focusable) : this(focusable)
    {
        this.Content(contentFactory);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollViewer"/> with bound content.
    /// </summary>
    /// <param name="content">A binding that supplies the content visual.</param>
    /// <param name="focusable">Whether the control can receive focus.</param>
    public ScrollViewer(Binding<Visual?> content, bool focusable) : this(focusable)
    {
        this.Content(content);
    }

    /// <inheritdoc/>
    protected override int ChildrenCount => 4;

    /// <inheritdoc/>
    protected override Visual GetChild(int index)
        => index switch
        {
            0 => _contentHost,
            1 => _verticalBar,
            2 => _horizontalBar,
            3 => _corner,
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };

    /// <summary>
    /// Gets or sets the content visual.
    /// </summary>
    [Bindable(NoVisualAttach = true)]
    public partial Visual? Content { get; set; }

    /// <inheritdoc />
    protected override void PrepareChildren()
    {
        // The scroll viewer hosts its content through an internal ContentViewportHost. The Content property is a
        // template-like input and must not auto-attach to this visual.
        var content = Content;
        if (!ReferenceEquals(_appliedContent, content))
        {
            _appliedContent = content;
            _contentHost.SetContent(content);
            UpdateContentScrollable(content as IScrollable);
        }
    }

    /// <summary>
    /// Gets the content scroll interface when the content implements <see cref="IScrollable"/>.
    /// </summary>
    public IScrollable? ContentScrollable => _contentScrollable;

    /// <summary>
    /// Gets or sets a value indicating whether horizontal scrolling is enabled.
    /// </summary>
    /// <remarks>
    /// When disabled, the horizontal scroll bar is never shown and the effective horizontal offset is treated as <c>0</c>.
    /// This is commonly used for document-like content that should wrap to the viewport width.
    /// </remarks>
    [Bindable]
    public partial bool HorizontalScrollEnabled { get; set; }

    /// <summary>
    /// Gets or sets when the horizontal scroll bar is displayed.
    /// </summary>
    /// <remarks>
    /// This property controls scroll bar presentation independently of scrolling. When
    /// <see cref="HorizontalScrollEnabled"/> is <see langword="false"/>, the horizontal scroll bar is always hidden.
    /// </remarks>
    [Bindable]
    public partial ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether vertical scrolling is enabled.
    /// </summary>
    /// <remarks>
    /// When disabled, the vertical scroll bar is never shown and the effective vertical offset is treated as <c>0</c>.
    /// </remarks>
    [Bindable]
    public partial bool VerticalScrollEnabled { get; set; }

    /// <summary>
    /// Gets or sets when the vertical scroll bar is displayed.
    /// </summary>
    /// <remarks>
    /// This property controls scroll bar presentation independently of scrolling. When
    /// <see cref="VerticalScrollEnabled"/> is <see langword="false"/>, the vertical scroll bar is always hidden.
    /// </remarks>
    [Bindable]
    public partial ScrollBarVisibility VerticalScrollBarVisibility { get; set; }

    /// <summary>
    /// Gets or sets the vertical scroll offset.
    /// </summary>
    /// <remarks>
    /// An offset out of the range of the content is brought back into it when the viewer is arranged.
    /// </remarks>
    [Bindable(AllowReadThenWrite = true)]
    public partial int VerticalOffset { get; set; }

    /// <summary>
    /// Gets or sets the horizontal scroll offset.
    /// </summary>
    /// <remarks>
    /// An offset out of the range of the content is brought back into it when the viewer is arranged.
    /// </remarks>
    [Bindable(AllowReadThenWrite = true)]
    public partial int HorizontalOffset { get; set; }

    [RoutedEvent(RoutingStrategy.Bubble)]
    private void OnOffsetChanged(ScrollValueChangedEventArgs e) { }

    partial void OnHorizontalScrollEnabledChanged(bool value)
    {
        _ = value;
    }

    partial void OnHorizontalOffsetChanging(ref int value) => _oldHorizontalOffsetForEvent = _horizontalOffset;

    partial void OnVerticalScrollEnabledChanged(bool value)
    {
        _ = value;
    }

    partial void OnVerticalOffsetChanging(ref int value) => _oldVerticalOffsetForEvent = _verticalOffset;

    partial void OnVerticalOffsetChanged(int value)
    {
        var oldValue = _oldVerticalOffsetForEvent;
        if (VerticalScrollEnabled && _contentScrollModel is not null)
        {
            _contentScrollModel.SetOffset(_contentScrollModel.Peek().OffsetX, value);
        }

        // A handler of the content may have scrolled again. The event of that change has been raised.
        if (oldValue != value && _verticalOffset == value)
        {
            RaiseEvent(OffsetChangedEvent, new ScrollValueChangedEventArgs
            {
                Orientation = Orientation.Vertical,
                OldValue = oldValue,
                NewValue = value,
            });
        }
    }

    partial void OnHorizontalOffsetChanged(int value)
    {
        var oldValue = _oldHorizontalOffsetForEvent;
        if (HorizontalScrollEnabled && _contentScrollModel is not null)
        {
            _contentScrollModel.SetOffset(value, _contentScrollModel.Peek().OffsetY);
        }

        // A handler of the content may have scrolled again. The event of that change has been raised.
        if (oldValue != value && _horizontalOffset == value)
        {
            RaiseEvent(OffsetChangedEvent, new ScrollValueChangedEventArgs
            {
                Orientation = Orientation.Horizontal,
                OldValue = oldValue,
                NewValue = value,
            });
        }
    }

    /// <inheritdoc/>
    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        var content = Content;
        if (content is not null)
        {
            SizeHints hints;
            if (_contentScrollModel is not null)
            {
                hints = content.Measure(constraints);
            }
            else
            {
                var maxWidth = HorizontalScrollEnabled ? LayoutConstants.Infinite : constraints.MaxWidth;
                var maxHeight = VerticalScrollEnabled ? LayoutConstants.Infinite : constraints.MaxHeight;
                var childConstraints = new LayoutConstraints(0, maxWidth, 0, maxHeight);
                hints = content.Measure(childConstraints);
            }

            _contentWidth = hints.Natural.Width;
            _contentHeight = hints.Natural.Height;
            _extentHints = hints;
        }
        else
        {
            _contentWidth = 0;
            _contentHeight = 0;
            _extentHints = SizeHints.Fixed(Size.Zero);
        }

        var desiredWidth = constraints.IsWidthBounded ? Math.Min(_contentWidth, constraints.MaxWidth) : _contentWidth;
        var desiredHeight = constraints.IsHeightBounded ? Math.Min(_contentHeight, constraints.MaxHeight) : _contentHeight;

        if (content is not null)
        {
            desiredWidth = Math.Max(1, desiredWidth);
            desiredHeight = Math.Max(1, desiredHeight);
        }

        var min = content is null ? Size.Zero : new Size(1, 1);
        var natural = new Size(desiredWidth, desiredHeight);
        var max = new Size(LayoutConstants.Infinite, LayoutConstants.Infinite);
        return SizeHints.Flex(
            min,
            natural,
            max,
            growX: HorizontalAlignment == Align.Stretch ? 1 : 0,
            growY: VerticalAlignment == Align.Stretch ? 1 : 0,
            shrinkX: 1,
            shrinkY: 1);
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(in Rectangle finalRect)
    {
        if (Content is null)
        {
            return;
        }

        var verticalScrollEnabled = VerticalScrollEnabled;
        var horizontalScrollEnabled = HorizontalScrollEnabled;
        var verticalScrollBarVisibility = VerticalScrollBarVisibility;
        var horizontalScrollBarVisibility = HorizontalScrollBarVisibility;

        var style = GetStyle<ScrollViewerStyle>();
        var thickness = Math.Max(1, style.ScrollBarThickness);
        var viewportWidth = Math.Max(1, finalRect.Width);
        var viewportHeight = Math.Max(1, finalRect.Height);

        var useContentScroll = _contentScrollModel is not null;
        var extentHints = _extentHints;
        var extentWidth = 0;
        var extentHeight = 0;

        bool CanShrinkToWidth(int width)
            => !useContentScroll && extentHints.FlexShrinkX > 0 && extentHints.Min.Width <= Math.Max(0, width);

        // Automatic bars start from their previous visibility state to avoid oscillating between "no bars" and
        // "bars" on every Arrange() call for content-provided scroll models. Fixed policies resolve immediately.
        var showV = ResolveScrollBarVisibility(verticalScrollEnabled, verticalScrollBarVisibility, _showVerticalBar);
        var showH = ResolveScrollBarVisibility(horizontalScrollEnabled, horizontalScrollBarVisibility, _showHorizontalBar);
        var contentViewportWidth = viewportWidth;
        var contentViewportHeight = viewportHeight;

        var modelViewportWidth = 0;
        var modelViewportHeight = 0;

        var v = 0;
        var hOffset = 0;

        if (useContentScroll)
        {
            var scrollModel = _contentScrollModel;
            if (scrollModel is null)
            {
                return;
            }

            // When a content provides a ScrollModel (e.g. TextArea), the content owns its viewport size
            // (it depends on padding/borders and any internal chrome). ScrollViewer must not call
            // ScrollModel.SetViewport(), otherwise it will fight with the content and cause oscillations
            // that can pin the caret and prevent scrolling.
            var reflowingContent = Content as IReflowingScrollable;
            if (reflowingContent is not null)
            {
                showV = ResolveScrollBarVisibility(verticalScrollEnabled, verticalScrollBarVisibility, NeedsVerticalBar(viewportHeight));
                showH = ResolveScrollBarVisibility(horizontalScrollEnabled, horizontalScrollBarVisibility, automaticVisibility: false);
            }

            for (var pass = 0; pass < 3; pass++)
            {
                contentViewportWidth = Math.Max(1, viewportWidth - (showV ? thickness : 0));
                contentViewportHeight = Math.Max(1, viewportHeight - (showH ? thickness : 0));

                _contentHost.UpdateLayout(contentViewportWidth, contentViewportHeight, 0, 0);
                _contentHost.Arrange(new Rectangle(finalRect.X, finalRect.Y, contentViewportWidth, contentViewportHeight));

                extentWidth = Math.Max(0, scrollModel.ExtentWidth);
                extentHeight = Math.Max(0, scrollModel.ExtentHeight);
                modelViewportWidth = Math.Max(0, scrollModel.ViewportWidth);
                modelViewportHeight = Math.Max(0, scrollModel.ViewportHeight);

                var nextShowV = ResolveScrollBarVisibility(
                    verticalScrollEnabled,
                    verticalScrollBarVisibility,
                    reflowingContent is null ? extentHeight > modelViewportHeight : NeedsVerticalBar(modelViewportHeight));
                var nextShowH = ResolveScrollBarVisibility(
                    horizontalScrollEnabled,
                    horizontalScrollBarVisibility,
                    extentWidth > modelViewportWidth);
                if (nextShowV == showV && nextShowH == showH)
                {
                    break;
                }

                showV = nextShowV;
                showH = nextShowH;
            }

            // Whether the content fits without the bar. The bar itself can make it higher.
            bool NeedsVerticalBar(int height)
                => verticalScrollEnabled
                   && verticalScrollBarVisibility == ScrollBarVisibility.Auto
                   && reflowingContent.GetExtentHeight(viewportWidth) > height;

            _showVerticalBar = showV;
            _showHorizontalBar = showH;

            var maxVerticalOffset = Math.Max(0, extentHeight - modelViewportHeight);
            var maxHorizontalOffset = Math.Max(0, extentWidth - modelViewportWidth);

            // Read both, also for a disabled axis: the content must not scroll along it.
            (hOffset, v) = (scrollModel.OffsetX, scrollModel.OffsetY);
            scrollModel.SetOffset(horizontalScrollEnabled ? hOffset : 0, verticalScrollEnabled ? v : 0);
            (hOffset, v) = (scrollModel.OffsetX, scrollModel.OffsetY);
            CorrectOffsets(hOffset, v);

            _verticalBar.Minimum = 0;
            _verticalBar.Maximum = maxVerticalOffset;
            _verticalBar.ViewportSize = modelViewportHeight;
            if (!_verticalBar.IsDragging)
            {
                _verticalBar.Value = _appliedVerticalBarValue = v;
            }
            _verticalBar.IsVisible = _showVerticalBar;

            _horizontalBar.Minimum = 0;
            _horizontalBar.Maximum = maxHorizontalOffset;
            _horizontalBar.ViewportSize = modelViewportWidth;
            if (!_horizontalBar.IsDragging)
            {
                _horizontalBar.Value = _appliedHorizontalBarValue = hOffset;
            }
            _horizontalBar.IsVisible = _showHorizontalBar;
        }
        else
        {
            extentWidth = extentHints.Natural.Width;
            extentHeight = extentHints.Natural.Height;

            var lastMeasuredViewportWidth = -1;
            var needsVerticalScroll = false;
            var needsHorizontalScroll = false;

            // Determine which bars to show. If horizontal scrolling isn't needed, re-measure the content
            // using the final viewport width so width-dependent layout (e.g. wrapping) can report a correct height.
            for (var pass = 0; pass < 4; pass++)
            {
                // Account for bars and re-evaluate automatic visibility. Fixed visibility policies converge on the
                // first iteration because their viewport contribution is known before content layout.
                for (var i = 0; i < 3; i++)
                {
                    contentViewportWidth = Math.Max(1, viewportWidth - (showV ? thickness : 0));
                    contentViewportHeight = Math.Max(1, viewportHeight - (showH ? thickness : 0));

                    needsVerticalScroll = verticalScrollEnabled && extentHeight > contentViewportHeight;
                    needsHorizontalScroll = horizontalScrollEnabled &&
                                            extentWidth > contentViewportWidth &&
                                            !CanShrinkToWidth(contentViewportWidth);

                    var nextShowV = ResolveScrollBarVisibility(
                        verticalScrollEnabled,
                        verticalScrollBarVisibility,
                        needsVerticalScroll);
                    var nextShowH = ResolveScrollBarVisibility(
                        horizontalScrollEnabled,
                        horizontalScrollBarVisibility,
                        needsHorizontalScroll);
                    if (nextShowV == showV && nextShowH == showH)
                    {
                        break;
                    }

                    showV = nextShowV;
                    showH = nextShowH;
                }

                contentViewportWidth = Math.Max(1, viewportWidth - (showV ? thickness : 0));
                contentViewportHeight = Math.Max(1, viewportHeight - (showH ? thickness : 0));
                needsVerticalScroll = verticalScrollEnabled && extentHeight > contentViewportHeight;
                needsHorizontalScroll = horizontalScrollEnabled &&
                                        extentWidth > contentViewportWidth &&
                                        !CanShrinkToWidth(contentViewportWidth);

                if (needsHorizontalScroll)
                {
                    break;
                }

                if (lastMeasuredViewportWidth == contentViewportWidth)
                {
                    break;
                }

                lastMeasuredViewportWidth = contentViewportWidth;

                var content = Content;
                if (content is null)
                {
                    break;
                }

                var forWidthHints = content.Measure(new LayoutConstraints(0, contentViewportWidth, 0, LayoutConstants.Infinite));
                extentWidth = forWidthHints.Natural.Width;
                extentHeight = forWidthHints.Natural.Height;

                _contentWidth = extentWidth;
                _contentHeight = extentHeight;
            }

            _showVerticalBar = showV;
            _showHorizontalBar = showH;

            var maxVerticalOffset = Math.Max(0, extentHeight - contentViewportHeight);
            var maxHorizontalOffset = Math.Max(0, extentWidth - contentViewportWidth);

            v = verticalScrollEnabled ? Math.Clamp(VerticalOffset, 0, maxVerticalOffset) : 0;
            hOffset = horizontalScrollEnabled ? Math.Clamp(HorizontalOffset, 0, maxHorizontalOffset) : 0;
            CorrectOffsets(hOffset, v);

            _verticalBar.Minimum = 0;
            _verticalBar.Maximum = maxVerticalOffset;
            _verticalBar.ViewportSize = contentViewportHeight;
            _verticalBar.Value = _appliedVerticalBarValue = v;
            _verticalBar.IsVisible = _showVerticalBar;

            _horizontalBar.Minimum = 0;
            _horizontalBar.Maximum = maxHorizontalOffset;
            _horizontalBar.ViewportSize = contentViewportWidth;
            _horizontalBar.Value = _appliedHorizontalBarValue = hOffset;
            _horizontalBar.IsVisible = _showHorizontalBar;

            var contentArrangeWidth = needsHorizontalScroll ? extentWidth : contentViewportWidth;
            var contentArrangeHeight = needsVerticalScroll ? extentHeight : contentViewportHeight;
            _contentHost.UpdateLayout(contentArrangeWidth, contentArrangeHeight, hOffset, v);
            _contentHost.Arrange(new Rectangle(finalRect.X, finalRect.Y, contentViewportWidth, contentViewportHeight));
        }

        // Bridge ScrollViewerStyle to ScrollBarStyle for internal bars.
        var scrollBarStyle = new ScrollBarStyle
        {
            Thickness = thickness,
            TrackStyle = style.TrackStyle,
            ThumbStyle = style.ThumbStyle,
        };
        if (!Equals(_internalScrollBarStyle, scrollBarStyle))
        {
            _internalScrollBarStyle = scrollBarStyle;
            _verticalBar.Style(scrollBarStyle);
            _horizontalBar.Style(scrollBarStyle);
        }

        if (_showVerticalBar)
        {
            _verticalBar.Arrange(new Rectangle(finalRect.X + finalRect.Width - thickness, finalRect.Y, thickness, contentViewportHeight));
        }
        else
        {
            _verticalBar.Arrange(new Rectangle(finalRect.X + finalRect.Width, finalRect.Y, 0, 0));
        }

        if (_showHorizontalBar)
        {
            _horizontalBar.Arrange(new Rectangle(finalRect.X, finalRect.Y + finalRect.Height - thickness, contentViewportWidth, thickness));
        }
        else
        {
            _horizontalBar.Arrange(new Rectangle(finalRect.X, finalRect.Y + finalRect.Height, 0, 0));
        }

        if (_showVerticalBar && _showHorizontalBar)
        {
            _corner.Arrange(new Rectangle(finalRect.X + finalRect.Width - thickness, finalRect.Y + finalRect.Height - thickness, thickness, thickness));
        }
        else
        {
            _corner.Arrange(new Rectangle(finalRect.X + finalRect.Width, finalRect.Y + finalRect.Height, 0, 0));
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!VerticalScrollEnabled && !HorizontalScrollEnabled)
        {
            return;
        }

        var useContentScroll = _contentScrollModel is not null;
        var viewportWidth = useContentScroll ? Math.Max(1, _contentScrollModel!.ViewportWidth) : Math.Max(1, _contentHost.Bounds.Width);
        var viewportHeight = useContentScroll ? Math.Max(1, _contentScrollModel!.ViewportHeight) : Math.Max(1, _contentHost.Bounds.Height);
        var extentHeight = useContentScroll ? _contentScrollModel!.ExtentHeight : _contentHeight;
        var extentWidth = useContentScroll ? _contentScrollModel!.ExtentWidth : _contentWidth;

        var maxVerticalOffset = Math.Max(0, extentHeight - viewportHeight);
        var maxHorizontalOffset = Math.Max(0, extentWidth - viewportWidth);

        switch (e.Key)
        {
            case TerminalKey.Up:
            {
                if (!VerticalScrollEnabled) return;
                var currentVerticalOffset = VerticalOffset;
                ApplyOffsetIfChanged(
                    currentVerticalOffset,
                    Math.Max(0, currentVerticalOffset - 1),
                    static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            }
            case TerminalKey.Down:
            {
                if (!VerticalScrollEnabled) return;
                var currentVerticalOffset = VerticalOffset;
                ApplyOffsetIfChanged(
                    currentVerticalOffset,
                    Math.Min(maxVerticalOffset, currentVerticalOffset + 1),
                    static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            }
            case TerminalKey.PageUp:
            {
                if (!VerticalScrollEnabled) return;
                var currentVerticalOffset = VerticalOffset;
                ApplyOffsetIfChanged(
                    currentVerticalOffset,
                    Math.Max(0, currentVerticalOffset - viewportHeight),
                    static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            }
            case TerminalKey.PageDown:
            {
                if (!VerticalScrollEnabled) return;
                var currentVerticalOffset = VerticalOffset;
                ApplyOffsetIfChanged(
                    currentVerticalOffset,
                    Math.Min(maxVerticalOffset, currentVerticalOffset + viewportHeight),
                    static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            }
            case TerminalKey.Home:
                if (!VerticalScrollEnabled) return;
                ApplyOffsetIfChanged(VerticalOffset, 0, static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            case TerminalKey.End:
                if (!VerticalScrollEnabled) return;
                ApplyOffsetIfChanged(VerticalOffset, maxVerticalOffset, static (owner, value) => owner.VerticalOffset = value);
                e.Handled = true;
                return;
            case TerminalKey.Left:
            {
                if (!HorizontalScrollEnabled) return;
                var currentHorizontalOffset = HorizontalOffset;
                ApplyOffsetIfChanged(
                    currentHorizontalOffset,
                    Math.Max(0, currentHorizontalOffset - 1),
                    static (owner, value) => owner.HorizontalOffset = value);
                e.Handled = true;
                return;
            }
            case TerminalKey.Right:
            {
                if (!HorizontalScrollEnabled) return;
                var currentHorizontalOffset = HorizontalOffset;
                ApplyOffsetIfChanged(
                    currentHorizontalOffset,
                    Math.Min(maxHorizontalOffset, currentHorizontalOffset + 1),
                    static (owner, value) => owner.HorizontalOffset = value);
                e.Handled = true;
                return;
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerWheel(PointerEventArgs e)
    {
        if (e.RoutingPhase != RoutingPhase.Bubble)
        {
            return;
        }

        if (e.WheelDelta == 0)
        {
            return;
        }

        var useContentScroll = _contentScrollModel is not null;

        if ((e.Modifiers & TerminalModifiers.Shift) != 0)
        {
            if (!HorizontalScrollEnabled) return;
            var viewportWidth = useContentScroll ? Math.Max(1, _contentScrollModel!.ViewportWidth) : Math.Max(1, _contentHost.Bounds.Width);
            var extentWidth = useContentScroll ? _contentScrollModel!.ExtentWidth : _contentWidth;
            var maxOffset = Math.Max(0, extentWidth - viewportWidth);
            if (maxOffset == 0)
            {
                return;
            }

            var oldOffset = HorizontalOffset;
            var nextOffset = e.WheelDelta > 0 ? Math.Max(0, oldOffset - 1) : Math.Min(maxOffset, oldOffset + 1);
            ApplyOffsetIfChanged(oldOffset, nextOffset, static (owner, value) => owner.HorizontalOffset = value);
        }
        else
        {
            if (!VerticalScrollEnabled) return;
            var viewportHeight = useContentScroll ? Math.Max(1, _contentScrollModel!.ViewportHeight) : Math.Max(1, _contentHost.Bounds.Height);
            var extentHeight = useContentScroll ? _contentScrollModel!.ExtentHeight : _contentHeight;
            var maxOffset = Math.Max(0, extentHeight - viewportHeight);
            if (maxOffset == 0)
            {
                return;
            }

            var oldOffset = VerticalOffset;
            var nextOffset = e.WheelDelta > 0 ? Math.Max(0, oldOffset - 1) : Math.Min(maxOffset, oldOffset + 1);
            ApplyOffsetIfChanged(oldOffset, nextOffset, static (owner, value) => owner.VerticalOffset = value);
        }

        e.Handled = true;
    }

    private static bool ResolveScrollBarVisibility(
        bool scrollEnabled,
        ScrollBarVisibility visibility,
        bool automaticVisibility)
        => scrollEnabled && visibility switch
        {
            ScrollBarVisibility.Auto => automaticVisibility,
            ScrollBarVisibility.Hidden => false,
            ScrollBarVisibility.Always => true,
            _ => automaticVisibility,
        };

    private void UpdateContentScrollable(IScrollable? scrollable)
    {
        if (_contentScrollModel is not null)
        {
            _contentScrollModel.Changed -= _contentScrollModelChanged;
        }

        _contentScrollable = scrollable;
        _contentScrollModel = scrollable?.Scroll;

        if (_contentScrollModel is not null)
        {
            _contentScrollModel.Changed += _contentScrollModelChanged;

            // The offsets of the content replace those of the viewer. The preparation of the viewer does not depend on them.
            using (BindingManager.Current.SuppressReadTracking())
            {
                CorrectOffsets(GetHorizontalOffset(_contentScrollModel), GetVerticalOffset(_contentScrollModel));
            }
        }
    }

    private void OnContentScrollModelChanged()
    {
        if (_contentScrollModel is not { } scrollModel)
        {
            return;
        }

        // A handler of the first change may scroll again: each offset is read when it is its turn.
        ApplyOffsetIfChanged(HorizontalOffset, GetHorizontalOffset(scrollModel), static (owner, value) => owner.HorizontalOffset = value);
        ApplyOffsetIfChanged(VerticalOffset, GetVerticalOffset(scrollModel), static (owner, value) => owner.VerticalOffset = value);
    }

    // The content stays at the start of an axis that does not scroll.
    private int GetHorizontalOffset(ScrollModel contentScrollModel) => HorizontalScrollEnabled ? contentScrollModel.Peek().OffsetX : 0;

    private int GetVerticalOffset(ScrollModel contentScrollModel) => VerticalScrollEnabled ? contentScrollModel.Peek().OffsetY : 0;

    private void OnVerticalBarValueChanged(object? sender, ScrollValueChangedEventArgs e)
    {
        if (TakeBarValue(_verticalBar, ref _appliedVerticalBarValue))
        {
            VerticalOffset = _appliedVerticalBarValue;
        }
    }

    private void OnHorizontalBarValueChanged(object? sender, ScrollValueChangedEventArgs e)
    {
        if (TakeBarValue(_horizontalBar, ref _appliedHorizontalBarValue))
        {
            HorizontalOffset = _appliedHorizontalBarValue;
        }
    }

    /// <summary>
    /// Takes the value of a bar that the user has moved.
    /// </summary>
    /// <remarks>
    /// A bar that is given a value while the viewer is arranged raises its event after the layout. The offset may have changed since.
    /// </remarks>
    /// <returns><see langword="false"/> when the bar has the value that the viewer gave it.</returns>
    private static bool TakeBarValue(ScrollBar bar, ref int appliedValue)
    {
        if (bar.Value == appliedValue)
        {
            return false;
        }

        appliedValue = bar.Value;
        return true;
    }

    private void ApplyOffsetIfChanged(int oldValue, int newValue, Action<ScrollViewer, int> applyValue)
    {
        if (oldValue == newValue)
        {
            return;
        }

        applyValue(this, newValue);
    }

    /// <summary>
    /// Sets the offsets to those that the content is arranged with.
    /// </summary>
    private void CorrectOffsets(int horizontalOffset, int verticalOffset)
    {
        CorrectOffset(Accessor.HorizontalOffset, !_horizontalOffsetBound.IsEmpty, horizontalOffset, GetHorizontalOffset);
        CorrectOffset(Accessor.VerticalOffset, !_verticalOffsetBound.IsEmpty, verticalOffset, GetVerticalOffset);
    }

    private void CorrectOffset(BindingAccessor<int> accessor, bool isBound, int corrected, Func<ScrollModel, int> getContentOffset)
    {
        var offset = new Binding<int>(this, accessor);
        var current = offset.GetValue();
        if (current == corrected)
        {
            return;
        }

        if (!isBound && !BindingManager.HasBoundValues(this, accessor))
        {
            offset.SetValue(corrected);

            // This arrange goes on with the new value: it has not missed the write.
            _ = offset.GetValue();
            return;
        }

        // The value belongs to someone else as well, who may have read it in this layout. Its write repeats the layout.
        BindingManager.Current.RunAfterTracking(() =>
        {
            // The content may have been scrolled since, also back to the value.
            var latest = _contentScrollModel is { } scrollModel ? getContentOffset(scrollModel) : corrected;
            if (latest != current && offset.GetValue() == current)
            {
                offset.SetValue(latest);
            }
        });
    }

    private sealed partial class ContentViewportHost : Visual
    {
        private readonly ScrollViewer _owner;
        private Visual? _child;

        [Bindable]
        private partial int ContentWidth {get; set;}
        [Bindable]
        private partial int ContentHeight {get; set;}
        [Bindable]
        private partial int HorizontalOffset {get; set;}
        [Bindable]
        private partial int VerticalOffset { get; set; }

        public ContentViewportHost(ScrollViewer owner)
        {
            _owner = owner;
            this.HorizontalAlignment(Align.Stretch);
            this.VerticalAlignment(Align.Stretch);
        }

        public void SetContent(Visual? child)
        {
            if (_child is not null)
            {
                DetachChild(_child);
            }
            _child = child;
            if (child is not null)
            {
                AttachChild(child);
            }
        }

        protected override int ChildrenCount => _child is null ? 0 : 1;

        protected override Visual GetChild(int index)
            => index == 0 && _child is not null ? _child : throw new ArgumentOutOfRangeException(nameof(index));

        public void UpdateLayout(int contentWidth, int contentHeight, int horizontalOffset, int verticalOffset)
        {
            ContentWidth = contentWidth;
            ContentHeight = contentHeight;
            HorizontalOffset = horizontalOffset;
            VerticalOffset = verticalOffset;
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            if (_child is null)
            {
                return;
            }

            _child.Arrange(new Rectangle(finalRect.X - HorizontalOffset, finalRect.Y - VerticalOffset, ContentWidth, ContentHeight));
        }
    }

    private sealed class ScrollCornerVisual : Visual
    {
        private readonly ScrollViewer _owner;

        public ScrollCornerVisual(ScrollViewer owner)
        {
            _owner = owner;
            this.HorizontalAlignment(Align.Stretch);
            this.VerticalAlignment(Align.Stretch);
        }

        protected override void RenderOverride(CellBuffer buffer)
        {
            var rect = Bounds;
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            var theme = GetTheme();
            var style = _owner.GetStyle<ScrollViewerStyle>();
            var trackStyle = style.ResolveTrackStyle(theme);
            var glyphs = theme.ScrollBars;

            for (var y = 0; y < rect.Height; y++)
            {
                for (var x = 0; x < rect.Width; x++)
                {
                    buffer.SetCell(rect.X + x, rect.Y + y, glyphs.Track, trackStyle);
                }
            }
        }
    }
}
