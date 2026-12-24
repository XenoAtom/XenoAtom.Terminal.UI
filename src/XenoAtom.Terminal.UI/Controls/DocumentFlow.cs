// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Scrolling;
using XenoAtom.Terminal.UI.Styling;
using System.Text;

namespace XenoAtom.Terminal.UI.Controls;

/// <summary>
/// Represents a virtualized, scrollable feed of rich documents.
/// </summary>
public sealed partial class DocumentFlow : Visual, IScrollable
{
    private readonly ScrollViewer _scrollViewer;
    private readonly DocumentFlowContentVisual _content;
    private readonly BindableList<DocumentFlowItem> _items;

    private bool _pendingFollowTailScroll;
    private bool _resumeFollowTailAtTail;
    private bool _preserveFollowTailResumeState;
    private bool _applyingPendingScrollRequest;
    private int _pendingScrollToItemIndex = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentFlow"/> class.
    /// </summary>
    public DocumentFlow()
    {
        Focusable = true;
        HorizontalAlignment = Align.Stretch;
        VerticalAlignment = Align.Stretch;

        _items = new BindableList<DocumentFlowItem>(this, "DocumentFlow.Items", onAdding: OnItemAdded);
        _content = new DocumentFlowContentVisual(this);
        _scrollViewer = new ScrollViewer(_content, focusable: false)
        {
            AvoidSelfInducedContentScrollBars = true,
        };
        _scrollViewer.OffsetChangedRouted += OnScrollViewerOffsetChanged;
        _content.Scroll.Changed += OnContentScrollChanged;

        this.ItemPadding(new Thickness(1));
        this.ItemSpacing(1);
        this.HorizontalScrollEnabled(true);
        this.VerticalScrollEnabled(true);
        VerticalScrollStep = 1;
        FollowTail = true;

        AttachChild(_scrollViewer);
    }

    /// <inheritdoc />
    protected override int ChildrenCount => 1;

    /// <inheritdoc />
    protected override Visual GetChild(int index)
        => index == 0 ? _scrollViewer : throw new ArgumentOutOfRangeException(nameof(index));

    /// <summary>
    /// Gets the item collection.
    /// </summary>
    [Bindable]
    public BindableList<DocumentFlowItem> Items => _items;

    /// <inheritdoc />
    public ScrollModel Scroll => _content.Scroll;

    internal DocumentFlowRecyclePoolDiagnostics GetRecyclePoolDiagnostics()
        => _content.GetRecyclePoolDiagnostics();

    /// <summary>
    /// Gets or sets the maximum number of items retained in <see cref="Items"/>.
    /// </summary>
    /// <remarks>Set to 0 to disable trimming.</remarks>
    [Bindable]
    public partial int MaxCapacity { get; set; }

    /// <summary>
    /// Gets or sets the default padding applied to item bubbles.
    /// </summary>
    [Bindable]
    public partial Thickness ItemPadding { get; set; }

    /// <summary>
    /// Gets or sets the spacing, in rows, between item bubbles.
    /// </summary>
    [Bindable]
    public partial int ItemSpacing { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether appended items and tail content growth keep the view pinned to the tail.
    /// Set this to <see langword="false"/> to stop automatic tail following even when the viewport is already at the tail.
    /// </summary>
    [Bindable]
    public partial bool FollowTail { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether horizontal scrolling is enabled.
    /// </summary>
    [Bindable]
    public partial bool HorizontalScrollEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether vertical scrolling is enabled.
    /// </summary>
    [Bindable]
    public partial bool VerticalScrollEnabled { get; set; }

    /// <summary>
    /// Gets or sets the number of rows scrolled by an Up or Down key press. Values less than 1 are treated as 1.
    /// </summary>
    [Bindable]
    public partial int VerticalScrollStep { get; set; }

    /// <summary>
    /// Gets or sets the number of rows scrolled per mouse-wheel event.
    /// </summary>
    /// <remarks>
    /// Values less than 1 use <see cref="VerticalScrollStep"/>. The raw wheel delta determines direction only because
    /// terminal backends use different magnitudes for one wheel event.
    /// </remarks>
    [Bindable]
    public partial int WheelScrollStep { get; set; }

    /// <summary>
    /// Scrolls to the tail and enables follow-tail mode.
    /// </summary>
    public void ScrollToTail() => ScrollToTail(followTail: true);

    /// <summary>
    /// Enables or disables follow-tail mode.
    /// </summary>
    /// <param name="followTail">
    /// <see langword="true"/> to scroll to the tail and keep following appended items;
    /// <see langword="false"/> to disable follow-tail mode.
    /// </param>
    public void ScrollToTail(bool followTail)
    {
        VerifyAccess();

        _pendingScrollToItemIndex = -1;
        _pendingFollowTailScroll = false;
        _resumeFollowTailAtTail = false;
        FollowTail = followTail;
        if (!followTail)
        {
            return;
        }

        QueueFollowTailScroll();
    }

    /// <summary>
    /// Scrolls to a specific item by index.
    /// </summary>
    /// <param name="itemIndex">The zero-based index of the item to scroll to.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="itemIndex"/> is outside the bounds of <see cref="Items"/>.
    /// </exception>
    public void ScrollToItem(int itemIndex)
    {
        VerifyAccess();
        if (!TryScrollToItemCore(itemIndex))
        {
            throw new ArgumentOutOfRangeException(nameof(itemIndex), itemIndex, "The item index must refer to an existing item.");
        }
    }

    /// <summary>
    /// Tries to scroll to a specific item by index.
    /// </summary>
    /// <param name="itemIndex">The zero-based index of the item to scroll to.</param>
    /// <returns>
    /// <see langword="true"/> if the item exists and a scroll request was scheduled; otherwise, <see langword="false"/>.
    /// </returns>
    public bool TryScrollToItem(int itemIndex)
    {
        VerifyAccess();
        return TryScrollToItemCore(itemIndex);
    }

    partial void OnMaxCapacityChanging(ref int value) => ArgumentOutOfRangeException.ThrowIfNegative(value);

    partial void OnItemSpacingChanging(ref int value) => ArgumentOutOfRangeException.ThrowIfNegative(value);

    partial void OnHorizontalScrollEnabledChanged(bool value) => _scrollViewer.HorizontalScrollEnabled = value;

    partial void OnVerticalScrollEnabledChanged(bool value) => _scrollViewer.VerticalScrollEnabled = value;

    partial void OnFollowTailChanged(bool value)
    {
        if (!value)
        {
            _pendingFollowTailScroll = false;
            if (!_preserveFollowTailResumeState)
            {
                _resumeFollowTailAtTail = false;
            }
            return;
        }

        _pendingScrollToItemIndex = -1;
        _resumeFollowTailAtTail = false;
    }

    /// <inheritdoc />
    protected override void PrepareChildren()
    {
        TrimToCapacity();
    }

    /// <inheritdoc />
    protected override SizeHints MeasureCore(in LayoutConstraints constraints)
    {
        _scrollViewer.Measure(constraints);

        var min = constraints.Clamp(new Size(4, 1));
        var natural = constraints.Clamp(_scrollViewer.DesiredSize);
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

    /// <inheritdoc />
    protected override void ArrangeCore(in Rectangle finalRect)
    {
        _scrollViewer.Arrange(finalRect);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!VerticalScrollEnabled)
        {
            return;
        }

        var viewportHeight = Math.Max(1, Scroll.ViewportHeight);
        var maxVerticalOffset = Math.Max(0, Scroll.ExtentHeight - viewportHeight);
        var page = Math.Max(1, viewportHeight - 1);
        var step = Math.Max(1, VerticalScrollStep);

        switch (e.Key)
        {
            case TerminalKey.Up:
                ScrollVerticallyBy(-step, maxVerticalOffset);
                UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
                e.Handled = true;
                return;
            case TerminalKey.Down:
                ScrollVerticallyBy(step, maxVerticalOffset);
                UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
                e.Handled = true;
                return;
            case TerminalKey.PageUp:
                Scroll.ScrollBy(0, -page);
                UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
                e.Handled = true;
                return;
            case TerminalKey.PageDown:
                Scroll.ScrollBy(0, page);
                UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
                e.Handled = true;
                return;
            case TerminalKey.Home:
                Scroll.SetOffset(Scroll.OffsetX, 0);
                UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
                e.Handled = true;
                return;
            case TerminalKey.End:
                ScrollToTail();
                e.Handled = true;
                return;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerWheel(PointerEventArgs e)
    {
        if (!VerticalScrollEnabled || e.RoutingPhase != RoutingPhase.Preview || e.Kind != TerminalMouseKind.Wheel || e.WheelDelta == 0)
        {
            return;
        }

        var viewportHeight = Math.Max(1, Scroll.ViewportHeight);
        var maxVerticalOffset = Math.Max(0, Scroll.ExtentHeight - viewportHeight);
        if (maxVerticalOffset == 0)
        {
            return;
        }

        var wheelStep = WheelScrollStep > 0 ? WheelScrollStep : Math.Max(1, VerticalScrollStep);
        ScrollVerticallyBy(e.WheelDelta > 0 ? -wheelStep : wheelStep, maxVerticalOffset);
        UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
        e.Handled = true;
    }

    private void ScrollVerticallyBy(int delta, int maxVerticalOffset)
    {
        var offset = Math.Clamp((long)Scroll.OffsetY + delta, 0, maxVerticalOffset);
        Scroll.SetOffset(Scroll.OffsetX, (int)offset);
    }

    private void OnItemAdded(DocumentFlowItem item)
    {
        _ = item;
        QueueDeferredFollowTailScroll();
    }

    private void QueueDeferredFollowTailScroll()
    {
        if (!FollowTail)
        {
            return;
        }

        _pendingScrollToItemIndex = -1;
        _pendingFollowTailScroll = true;
    }

    private void QueueFollowTailScroll()
    {
        _pendingFollowTailScroll = true;
        TryApplyPendingScrollRequest();
    }

    private bool TryApplyPendingScrollRequest()
    {
        if (_applyingPendingScrollRequest)
        {
            return false;
        }

        if (_pendingScrollToItemIndex < 0 && (!_pendingFollowTailScroll || !FollowTail))
        {
            return false;
        }

        var scroll = Scroll.Peek();
        if (scroll.ViewportWidth <= 0 || scroll.ViewportHeight <= 0)
        {
            return false;
        }

        if (scroll.ExtentHeight != _content.ExtentHeight)
        {
            return false;
        }

        _applyingPendingScrollRequest = true;
        try
        {
            if (_pendingScrollToItemIndex >= 0)
            {
                var itemIndex = _pendingScrollToItemIndex;
                if ((uint)itemIndex >= (uint)_items.Count)
                {
                    _pendingScrollToItemIndex = -1;
                    return false;
                }

                if (!_content.TryGetItemRange(itemIndex, scroll.ViewportWidth, out var itemTop, out _))
                {
                    return false;
                }

                _pendingScrollToItemIndex = -1;
                Scroll.SetOffset(scroll.OffsetX, itemTop);
                return true;
            }

            if (!_pendingFollowTailScroll || !FollowTail)
            {
                return false;
            }

            _pendingFollowTailScroll = false;
            Scroll.SetOffset(scroll.OffsetX, int.MaxValue);
            return true;
        }
        finally
        {
            _applyingPendingScrollRequest = false;
        }
    }

    private bool TryScrollToItemCore(int itemIndex)
    {
        // An update that scrolls to an item must not depend on the layout of the items.
        using var _ = BindingManager.Current.SuppressReadTracking();

        if ((uint)itemIndex >= (uint)_items.Count)
        {
            return false;
        }

        _pendingFollowTailScroll = false;
        _pendingScrollToItemIndex = itemIndex;
        _resumeFollowTailAtTail = false;
        FollowTail = false;
        TryApplyPendingScrollRequest();
        return true;
    }

    private void OnContentScrollChanged()
    {
        TryApplyPendingScrollRequest();
    }

    private void OnScrollViewerOffsetChanged(object? sender, ScrollValueChangedEventArgs e)
    {
        _ = sender;
        if (e.Orientation != Orientation.Vertical)
        {
            return;
        }

        UpdateFollowTailFromViewportInteraction();
    }

    private void UpdateFollowTailFromViewportInteraction()
    {
        var viewportHeight = Math.Max(1, Scroll.ViewportHeight);
        var maxVerticalOffset = Math.Max(0, Scroll.ExtentHeight - viewportHeight);
        UpdateFollowTailFromViewportInteraction(maxVerticalOffset);
    }

    private void UpdateFollowTailFromViewportInteraction(int maxVerticalOffset)
    {
        if (Scroll.OffsetY >= maxVerticalOffset)
        {
            if (_resumeFollowTailAtTail)
            {
                _resumeFollowTailAtTail = false;
                FollowTail = true;
            }

            return;
        }

        if (!FollowTail)
        {
            return;
        }

        _pendingFollowTailScroll = false;
        _resumeFollowTailAtTail = true;
        _preserveFollowTailResumeState = true;
        try
        {
            FollowTail = false;
        }
        finally
        {
            _preserveFollowTailResumeState = false;
        }
    }

    private void TrimToCapacity()
    {
        var capacity = MaxCapacity;
        if (capacity <= 0 || _items.Count <= capacity)
        {
            return;
        }

        var removeCount = _items.Count - capacity;
        var preserveViewport = !FollowTail;
        var removedHeight = preserveViewport ? _content.GetHeadHeight(removeCount) : 0;

        for (var i = 0; i < removeCount; i++)
        {
            _items.RemoveAt(0);
        }

        if (preserveViewport && removedHeight > 0)
        {
            Scroll.ScrollBy(0, -removedHeight);
        }
    }

    private sealed partial class DocumentFlowContentVisual : Visual, IScrollable
    {
        private static readonly object DefaultReuseKey = new();

        // Realization acquires new visuals before recycling the previous viewport. Keeping up to a typical
        // screenful per reusable shape avoids churn while preventing a large historical viewport from being retained.
        private const int MaxRecycledVisualsPerKey = 64;
        private const int MaxRecycledVisuals = 256;

        // A scroll viewer arranges its content with and without the width of its scroll bar in every frame. A parent can measure the
        // flow with one more width.
        private const int MaxLayouts = 3;

        private readonly DocumentFlow _owner;
        private readonly ScrollModel _scroll;
        private readonly BindableList<Visual> _activeChildren;
        private readonly Dictionary<long, ActiveBlockVisual> _activeBlocks;
        private readonly Dictionary<object, Stack<Visual>> _recyclePool;
        private readonly List<long> _staleKeys;
        private readonly List<object> _staleReuseKeys;
        private readonly HashSet<object> _currentReuseKeys;

        // The last layouts for different widths, the current one first.
        private readonly List<FlowLayout> _layouts = [new FlowLayout()];
        private int _arrangeGeneration;
        private readonly Dictionary<int, int> _extentHeightsByWidth = new();
        private readonly LayoutTrigger _extentHeightChanged;
        private int _recycledVisualCount;

        public DocumentFlowContentVisual(DocumentFlow owner)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _owner = owner;
            _extentHeightChanged = new LayoutTrigger(this, "ExtentHeight");
            _scroll = new ScrollModel(this);
            _activeChildren = new BindableList<Visual>(
                this,
                "DocumentFlow.ActiveChildren",
                onAdding: AttachCollectionChild,
                onRemoving: DetachCollectionChild);
            _activeBlocks = new Dictionary<long, ActiveBlockVisual>();
            _recyclePool = new Dictionary<object, Stack<Visual>>();
            _staleKeys = new List<long>();
            _staleReuseKeys = new List<object>();
            _currentReuseKeys = new HashSet<object>();
        }

        public ScrollModel Scroll => _scroll;

        public int ExtentHeight => CurrentLayout.ExtentHeight;

        private FlowLayout CurrentLayout => _layouts[0];

        public DocumentFlowRecyclePoolDiagnostics GetRecyclePoolDiagnostics()
        {
            var maxVisualsPerKey = 0;
            foreach (var stack in _recyclePool.Values)
            {
                maxVisualsPerKey = Math.Max(maxVisualsPerKey, stack.Count);
            }

            return new DocumentFlowRecyclePoolDiagnostics(
                _recyclePool.Count,
                _recycledVisualCount,
                maxVisualsPerKey,
                MaxRecycledVisualsPerKey,
                MaxRecycledVisuals);
        }

        protected override int ChildrenCount => _activeChildren.Count;

        protected override Visual GetChild(int index) => _activeChildren[index];

        public int GetHeadHeight(int itemCount)
        {
            if (itemCount <= 0 || CurrentLayout.Documents.Count == 0)
            {
                return 0;
            }

            var maxCount = Math.Min(itemCount, CurrentLayout.Documents.Count);
            var height = 0;
            for (var i = 0; i < maxCount; i++)
            {
                height += CurrentLayout.Documents[i].TotalHeight;
                if (i + 1 < CurrentLayout.Documents.Count)
                {
                    height += Math.Max(0, _owner.ItemSpacing);
                }
            }

            return Math.Max(0, height);
        }

        public bool TryGetItemRange(int itemIndex, int viewportWidth, out int top, out int bottom)
        {
            top = 0;
            bottom = 0;

            if ((uint)itemIndex >= (uint)_owner._items.Count || viewportWidth <= 0)
            {
                return false;
            }

            EnsureLayouts(Math.Max(1, viewportWidth));
            if ((uint)itemIndex >= (uint)CurrentLayout.Documents.Count || itemIndex + 1 >= CurrentLayout.Offsets.Length)
            {
                return false;
            }

            top = CurrentLayout.Offsets[itemIndex];
            bottom = CurrentLayout.Offsets[itemIndex + 1];
            return true;
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var width = constraints.MaxWidth == LayoutConstants.Infinite ? LayoutConstants.MaxFinite : Math.Max(1, constraints.MaxWidth);
            var previousExtentHeight = CurrentLayout.ExtentHeight;
            EnsureLayouts(width);
            RefreshLayoutsForRealizedVisualSizeChanges();
            QueueFollowTailScrollIfExtentChanged(previousExtentHeight);
            _extentHeightChanged.Track();
            _extentHeightsByWidth[width] = CurrentLayout.ExtentHeight;

            var desired = constraints.Clamp(new Size(
                Math.Max(1, width),
                Math.Max(1, CurrentLayout.ExtentHeight)));

            return SizeHints.Flex(
                min: new Size(1, 1),
                natural: desired,
                max: new Size(LayoutConstants.Infinite, LayoutConstants.Infinite),
                growX: 1,
                growY: 1,
                shrinkX: 1,
                shrinkY: 1);
        }

        protected override void ArrangeCore(in Rectangle finalRect)
        {
            if (finalRect.Width <= 0 || finalRect.Height <= 0)
            {
                _scroll.SetViewport(0, 0);
                _scroll.SetExtent(0, 0);
                RecycleAllActiveBlocks();
                return;
            }

            var width = Math.Max(1, finalRect.Width);
            var previousExtentHeight = CurrentLayout.ExtentHeight;
            EnsureLayouts(width);
            _extentHeightsByWidth.TryAdd(width, CurrentLayout.ExtentHeight);
            RefreshLayoutsForRealizedVisualSizeChanges();
            QueueFollowTailScrollIfExtentChanged(previousExtentHeight);

            _scroll.SetViewport(finalRect.Width, finalRect.Height);
            _scroll.SetExtent(finalRect.Width, CurrentLayout.ExtentHeight);
            _owner.TryApplyPendingScrollRequest();

            RealizeVisibleBlocks(finalRect);

            // A realized block can have another height than the one measured before it was attached. Heights are compared for
            // one width only: a scroll viewer arranges its content with and without the width of its scroll bar, and wrapped
            // text has another height for each.
            if (!_extentHeightsByWidth.TryGetValue(width, out var measuredHeight) || measuredHeight != CurrentLayout.ExtentHeight)
            {
                _extentHeightsByWidth[width] = CurrentLayout.ExtentHeight;
                _extentHeightChanged.Raise();
            }
        }

        protected override void RenderOverride(CellBuffer buffer)
        {
            var rect = Bounds;
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            EnsureLayouts(Math.Max(1, rect.Width));
            if (CurrentLayout.Documents.Count == 0)
            {
                return;
            }

            var viewportTop = _scroll.OffsetY;
            var viewportBottom = viewportTop + rect.Height;
            var firstDocument = FindDocumentForRow(viewportTop);
            var lastDocument = FindDocumentForRow(Math.Max(viewportTop, viewportBottom - 1));
            if (firstDocument < 0 || lastDocument < firstDocument)
            {
                return;
            }

            var theme = GetTheme();
            var borderGlyphs = theme.Lines;

            for (var docIndex = firstDocument; docIndex <= lastDocument; docIndex++)
            {
                var layout = CurrentLayout.Documents[docIndex];
                var item = _owner._items[docIndex];

                var docTop = CurrentLayout.Offsets[docIndex];
                var docY = rect.Y + (docTop - _scroll.OffsetY);
                var bubbleRect = ResolveBubbleRect(rect, item, layout.BubbleWidth, layout.TotalHeight, docY);
                if (!buffer.ClipIntersects(bubbleRect))
                {
                    continue;
                }

                if (item.BackgroundStyle is { } backgroundStyle)
                {
                    FillRect(buffer, bubbleRect, backgroundStyle);
                }

                if (item.BorderStyle is { } borderStyle)
                {
                    DrawBorder(buffer, bubbleRect, borderGlyphs, borderStyle);
                }
            }
        }

        private void EnsureLayouts(int viewportWidth)
        {
            viewportWidth = Math.Max(1, viewportWidth);
            var isContentUnchanged = IsUpToDate(CurrentLayout);
            if (!isContentUnchanged || CurrentLayout.Width != viewportWidth)
            {
                ChangeCurrentLayout(viewportWidth, isContentUnchanged);
            }
        }

        private void ChangeCurrentLayout(int viewportWidth, bool isContentUnchanged)
        {
            if (!isContentUnchanged || _extentHeightsByWidth.Count > 8)
            {
                _extentHeightsByWidth.Clear();
            }

            // A block that is realized can change its document, which is then laid out again for the current width only.
            var layout = isContentUnchanged ? _layouts.Find(layout => layout.Width == viewportWidth) : null;
            if (layout is null || !IsUpToDate(layout))
            {
                RecycleActiveBlocksNoLongerMatchingItems(_owner._items);
                layout = BuildLayout(viewportWidth);
            }

            // The layouts of the previous content are of no use any more, and would keep its blocks alive.
            _layouts.RemoveAll(other => !isContentUnchanged || other.Width == viewportWidth);
            if (_layouts.Count == MaxLayouts)
            {
                _layouts.RemoveAt(MaxLayouts - 1);
            }

            _layouts.Insert(0, layout);
        }

        private void RefreshLayoutsForRealizedVisualSizeChanges()
        {
            var items = _owner._items;
            var flowLayout = CurrentLayout;
            if (_activeBlocks.Count == 0 || flowLayout.Documents.Count == 0)
            {
                return;
            }

            HashSet<int>? changedDocumentIndexes = null;
            var firstChangedDocumentIndex = int.MaxValue;

            foreach (var pair in _activeBlocks)
            {
                var documentIndex = (int)(pair.Key >> 32);
                var blockIndex = (int)(pair.Key & 0xFFFFFFFF);

                if ((uint)documentIndex >= (uint)flowLayout.Documents.Count)
                {
                    continue;
                }

                var layout = flowLayout.Documents[documentIndex];
                if ((uint)blockIndex >= (uint)layout.Blocks.Length)
                {
                    continue;
                }

                var item = items[documentIndex];
                var padding = item.Padding ?? flowLayout.DefaultPadding;
                var innerWidth = Math.Max(1, layout.BubbleWidth - padding.Horizontal);
                var active = pair.Value;
                active.Visual.Measure(new LayoutConstraints(0, innerWidth, 0, LayoutConstants.Infinite));

                if (Math.Max(1, active.Visual.DesiredSize.Height) == layout.Blocks[blockIndex].Height)
                {
                    continue;
                }

                changedDocumentIndexes ??= new HashSet<int>();
                if (changedDocumentIndexes.Add(documentIndex) && documentIndex < firstChangedDocumentIndex)
                {
                    firstChangedDocumentIndex = documentIndex;
                }
            }

            if (changedDocumentIndexes is null)
            {
                return;
            }

            foreach (var documentIndex in changedDocumentIndexes)
            {
                flowLayout.Documents[documentIndex] = BuildDocumentLayout(items[documentIndex], documentIndex, flowLayout.Width, flowLayout.DefaultPadding);
            }

            flowLayout.UpdateOffsets(firstChangedDocumentIndex);
        }

        private void QueueFollowTailScrollIfExtentChanged(int previousExtentHeight)
        {
            if (CurrentLayout.ExtentHeight != previousExtentHeight)
            {
                _owner.QueueDeferredFollowTailScroll();
            }
        }

        private bool IsUpToDate(FlowLayout layout)
        {
            var items = _owner._items;
            return layout.ItemsVersion == items.Version &&
                layout.ItemSpacing == _owner.ItemSpacing &&
                layout.DefaultPadding == _owner.ItemPadding &&
                !HasDocumentVersionChanges(items, layout);
        }

        private bool HasDocumentVersionChanges(BindableList<DocumentFlowItem> items, FlowLayout flowLayout)
        {
            if (flowLayout.Documents.Count != items.Count)
            {
                return true;
            }

            for (var index = 0; index < items.Count; index++)
            {
                var item = items[index];
                var content = item.Content;
                if (content is null)
                {
                    return true;
                }

                var layout = flowLayout.Documents[index];
                var bubbleWidth = ResolveBubbleWidth(item, flowLayout.Width);
                if (layout.ContentVersion != content.Version || layout.BubbleWidth != bubbleWidth || layout.Blocks.Length != content.BlockCount)
                {
                    return true;
                }

                for (var blockIndex = 0; blockIndex < layout.Blocks.Length; blockIndex++)
                {
                    var block = content.GetBlock(blockIndex);
                    var blockLayout = layout.Blocks[blockIndex];
                    if (!ReferenceEquals(blockLayout.Block, block) ||
                        blockLayout.Version != block.Version ||
                        blockLayout.MarginTop != Math.Max(0, block.MarginTop) ||
                        blockLayout.MarginBottom != Math.Max(0, block.MarginBottom))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private FlowLayout BuildLayout(int viewportWidth)
        {
            var items = _owner._items;
            var layout = new FlowLayout
            {
                Width = viewportWidth,
                ItemsVersion = items.Version,
                ItemSpacing = _owner.ItemSpacing,
                DefaultPadding = _owner.ItemPadding,
            };

            if (items.Count == 0)
            {
                RecycleAllActiveBlocks();
                ClearRecyclePool();
                return layout;
            }

            _currentReuseKeys.Clear();
            for (var docIndex = 0; docIndex < items.Count; docIndex++)
            {
                var item = items[docIndex];
                if (item.Content is null)
                {
                    throw new InvalidOperationException("DocumentFlowItem.Content cannot be null.");
                }

                layout.Documents.Add(BuildDocumentLayout(item, docIndex, viewportWidth, layout.DefaultPadding, _currentReuseKeys));
            }

            layout.UpdateOffsets(0);
            PruneRecyclePool(_currentReuseKeys);
            _currentReuseKeys.Clear();
            return layout;
        }

        private DocumentLayout BuildDocumentLayout(
            DocumentFlowItem item,
            int docIndex,
            int viewportWidth,
            Thickness defaultPadding,
            HashSet<object>? currentReuseKeys = null)
        {
            var content = item.Content;
            var bubbleWidth = ResolveBubbleWidth(item, viewportWidth);
            var padding = item.Padding ?? defaultPadding;
            var innerWidth = Math.Max(1, bubbleWidth - padding.Horizontal);
            var blockCount = content.BlockCount;
            var blocks = blockCount == 0 ? Array.Empty<BlockLayout>() : new BlockLayout[blockCount];

            var currentY = Math.Max(0, padding.Top);
            for (var blockIndex = 0; blockIndex < blockCount; blockIndex++)
            {
                var block = content.GetBlock(blockIndex);
                currentReuseKeys?.Add(NormalizeReuseKey(block.ReuseKey));
                var marginTop = Math.Max(0, block.MarginTop);
                var marginBottom = Math.Max(0, block.MarginBottom);
                currentY += marginTop;

                var blockHeight = MeasureBlockHeight(docIndex, blockIndex, block, innerWidth);
                var blockTop = currentY;
                currentY += blockHeight;
                var blockBottom = currentY;
                currentY += marginBottom;

                blocks[blockIndex] = new BlockLayout(
                    block,
                    block.Version,
                    Math.Max(1, blockHeight),
                    blockTop,
                    blockBottom,
                    marginTop,
                    marginBottom);
            }

            currentY += Math.Max(0, padding.Bottom);

            return new DocumentLayout
            {
                ContentVersion = content.Version,
                BubbleWidth = bubbleWidth,
                TotalHeight = Math.Max(1, currentY),
                Blocks = blocks,
            };
        }

        private int MeasureBlockHeight(int docIndex, int blockIndex, DocumentFlowBlock block, int width)
        {
            var key = MakeBlockKey(docIndex, blockIndex);
            if (_activeBlocks.TryGetValue(key, out var active) && ReferenceEquals(active.Block, block))
            {
                active.Visual.Measure(new LayoutConstraints(0, width, 0, LayoutConstants.Infinite));
                return Math.Max(1, active.Visual.DesiredSize.Height);
            }

            var reuseKey = NormalizeReuseKey(block.ReuseKey);
            var visual = AcquireRecycledOrCreate(block, reuseKey);
            visual.Measure(new LayoutConstraints(0, width, 0, LayoutConstants.Infinite));
            var measuredHeight = Math.Max(1, visual.DesiredSize.Height);
            block.Release(visual);
            StoreRecycledVisual(reuseKey, visual);
            return measuredHeight;
        }

        private void RealizeVisibleBlocks(in Rectangle rect)
        {
            if (CurrentLayout.Documents.Count == 0)
            {
                RecycleAllActiveBlocks();
                return;
            }

            var layoutRefreshCount = 0;

        RestartRealization:
            _arrangeGeneration++;

            var viewportTop = _scroll.OffsetY;
            var viewportBottom = viewportTop + rect.Height;
            var firstDocument = FindDocumentForRow(viewportTop);
            var lastDocument = FindDocumentForRow(Math.Max(viewportTop, viewportBottom - 1));
            if (firstDocument < 0 || lastDocument < firstDocument)
            {
                RecycleStaleActiveBlocks();
                return;
            }

            for (var docIndex = firstDocument; docIndex <= lastDocument; docIndex++)
            {
                var layout = CurrentLayout.Documents[docIndex];
                var item = _owner._items[docIndex];
                var padding = item.Padding ?? _owner.ItemPadding;

                var docTop = CurrentLayout.Offsets[docIndex];
                var docY = rect.Y + (docTop - _scroll.OffsetY);
                var bubbleRect = ResolveBubbleRect(rect, item, layout.BubbleWidth, layout.TotalHeight, docY);

                var innerX = bubbleRect.X + padding.Left;
                var innerWidth = Math.Max(1, bubbleRect.Width - padding.Horizontal);
                var localViewportTop = viewportTop - docTop;
                var localViewportBottom = viewportBottom - docTop;

                var firstBlock = FindFirstVisibleBlock(layout.Blocks, localViewportTop);
                var lastBlock = FindLastVisibleBlock(layout.Blocks, localViewportBottom);
                if (firstBlock < 0 || lastBlock < firstBlock)
                {
                    continue;
                }

                for (var blockIndex = firstBlock; blockIndex <= lastBlock; blockIndex++)
                {
                    var blockLayout = layout.Blocks[blockIndex];
                    var blockRect = new Rectangle(
                        innerX,
                        docY + blockLayout.Top,
                        innerWidth,
                        blockLayout.Height);

                    if (!IntersectsVertically(blockRect, rect))
                    {
                        continue;
                    }

                    var requiresMeasure = false;
                    var key = MakeBlockKey(docIndex, blockIndex);
                    if (!_activeBlocks.TryGetValue(key, out var active) || !ReferenceEquals(active.Block, blockLayout.Block))
                    {
                        if (active is not null)
                        {
                            RecycleActiveBlock(key, active);
                        }

                        var reuseKey = NormalizeReuseKey(blockLayout.Block.ReuseKey);
                        var visual = AcquireRecycledOrCreate(blockLayout.Block, reuseKey);
                        active = new ActiveBlockVisual(visual, blockLayout.Block, reuseKey, blockLayout.Version);
                        _activeBlocks[key] = active;
                        AddActiveChild(key, visual);
                        requiresMeasure = true;
                    }
                    else if (active.BlockVersion != blockLayout.Version)
                    {
                        if (!blockLayout.Block.TryUpdate(active.Visual))
                        {
                            RecycleActiveBlock(key, active);

                            var reuseKey = NormalizeReuseKey(blockLayout.Block.ReuseKey);
                            var visual = AcquireRecycledOrCreate(blockLayout.Block, reuseKey);
                            active = new ActiveBlockVisual(visual, blockLayout.Block, reuseKey, blockLayout.Version);
                            _activeBlocks[key] = active;
                            AddActiveChild(key, visual);
                            requiresMeasure = true;
                        }
                        else
                        {
                            active.BlockVersion = blockLayout.Version;
                            requiresMeasure = true;
                        }
                    }

                    if (requiresMeasure)
                    {
                        active.Visual.Measure(new LayoutConstraints(0, blockRect.Width, 0, LayoutConstants.Infinite));
                        var measuredHeight = Math.Max(1, active.Visual.DesiredSize.Height);
                        if (measuredHeight != blockLayout.Height && layoutRefreshCount < 4)
                        {
                            // Newly realized visuals can measure differently once attached (for example themed or nested
                            // scrollable content). Refresh the cached document layout before arranging into a stale height.
                            RefreshLayoutForRealizedVisualSizeChange(docIndex, rect.Width);
                            layoutRefreshCount++;
                            goto RestartRealization;
                        }
                    }

                    active.Generation = _arrangeGeneration;
                    active.Visual.Arrange(blockRect);
                }
            }

            RecycleStaleActiveBlocks();
        }

        private void RefreshLayoutForRealizedVisualSizeChange(int documentIndex, int viewportWidth)
        {
            if ((uint)documentIndex >= (uint)CurrentLayout.Documents.Count || (uint)documentIndex >= (uint)_owner._items.Count)
            {
                return;
            }

            var previousExtentHeight = CurrentLayout.ExtentHeight;
            CurrentLayout.Documents[documentIndex] = BuildDocumentLayout(_owner._items[documentIndex], documentIndex, viewportWidth, _owner.ItemPadding);
            CurrentLayout.UpdateOffsets(documentIndex);
            _scroll.SetExtent(viewportWidth, CurrentLayout.ExtentHeight);
            QueueFollowTailScrollIfExtentChanged(previousExtentHeight);
            _owner.TryApplyPendingScrollRequest();
        }

        private void RecycleActiveBlocksNoLongerMatchingItems(BindableList<DocumentFlowItem> items)
        {
            if (_activeBlocks.Count == 0)
            {
                return;
            }

            _staleKeys.Clear();
            foreach (var pair in _activeBlocks)
            {
                var documentIndex = (int)(pair.Key >> 32);
                var blockIndex = (int)(pair.Key & 0xFFFFFFFF);
                if ((uint)documentIndex >= (uint)items.Count)
                {
                    _staleKeys.Add(pair.Key);
                    continue;
                }

                var content = items[documentIndex].Content;
                if (content is null ||
                    (uint)blockIndex >= (uint)content.BlockCount ||
                    !ReferenceEquals(content.GetBlock(blockIndex), pair.Value.Block))
                {
                    _staleKeys.Add(pair.Key);
                }
            }

            for (var i = 0; i < _staleKeys.Count; i++)
            {
                var key = _staleKeys[i];
                if (_activeBlocks.TryGetValue(key, out var active))
                {
                    RecycleActiveBlock(key, active);
                }
            }
        }

        private void AddActiveChild(long key, Visual visual)
        {
            RecycleStaleActiveBlockOwningVisual(key, visual);
            _activeChildren.Add(visual);
        }

        private void RecycleStaleActiveBlockOwningVisual(long key, Visual visual)
        {
            if (!ReferenceEquals(visual.Parent, this))
            {
                return;
            }

            long staleKey = 0;
            ActiveBlockVisual? staleActive = null;
            foreach (var pair in _activeBlocks)
            {
                if (pair.Key != key &&
                    pair.Value.Generation != _arrangeGeneration &&
                    ReferenceEquals(pair.Value.Visual, visual))
                {
                    staleKey = pair.Key;
                    staleActive = pair.Value;
                    break;
                }
            }

            if (staleActive is not null)
            {
                RecycleActiveBlock(staleKey, staleActive, storeVisual: false);
            }
        }

        private static bool IntersectsVertically(in Rectangle a, in Rectangle b)
        {
            var top = Math.Max(a.Y, b.Y);
            var bottom = Math.Min(a.Bottom, b.Bottom);
            return top < bottom;
        }

        private void RecycleStaleActiveBlocks()
        {
            _staleKeys.Clear();
            foreach (var pair in _activeBlocks)
            {
                if (pair.Value.Generation != _arrangeGeneration)
                {
                    _staleKeys.Add(pair.Key);
                }
            }

            for (var i = 0; i < _staleKeys.Count; i++)
            {
                var key = _staleKeys[i];
                if (_activeBlocks.TryGetValue(key, out var active))
                {
                    RecycleActiveBlock(key, active);
                }
            }
        }

        private void RecycleAllActiveBlocks()
        {
            _staleKeys.Clear();
            foreach (var key in _activeBlocks.Keys)
            {
                _staleKeys.Add(key);
            }

            for (var i = 0; i < _staleKeys.Count; i++)
            {
                var key = _staleKeys[i];
                if (_activeBlocks.TryGetValue(key, out var active))
                {
                    RecycleActiveBlock(key, active);
                }
            }
        }

        private void RecycleActiveBlock(long key, ActiveBlockVisual active, bool storeVisual = true)
        {
            active.Block.Release(active.Visual);
            _activeChildren.Remove(active.Visual);
            _activeBlocks.Remove(key);
            if (storeVisual)
            {
                StoreRecycledVisual(active.ReuseKey, active.Visual);
            }
        }

        private Visual AcquireRecycledOrCreate(DocumentFlowBlock block, object reuseKey)
        {
            while (TryTakeRecycledVisual(reuseKey, out var recycled))
            {
                if (block.TryUpdate(recycled))
                {
                    return recycled;
                }
            }

            return block.CreateVisual();
        }

        private bool TryTakeRecycledVisual(object reuseKey, out Visual visual)
        {
            if (_recyclePool.TryGetValue(reuseKey, out var stack) && stack.Count > 0)
            {
                visual = stack.Pop();
                _recycledVisualCount--;
                if (stack.Count == 0)
                {
                    _recyclePool.Remove(reuseKey);
                }

                return true;
            }

            visual = null!;
            return false;
        }

        private void StoreRecycledVisual(object reuseKey, Visual visual)
        {
            if (_recycledVisualCount >= MaxRecycledVisuals)
            {
                return;
            }

            if (!_recyclePool.TryGetValue(reuseKey, out var stack))
            {
                stack = new Stack<Visual>();
                _recyclePool.Add(reuseKey, stack);
            }

            if (stack.Count >= MaxRecycledVisualsPerKey)
            {
                return;
            }

            stack.Push(visual);
            _recycledVisualCount++;
        }

        private void PruneRecyclePool(HashSet<object> currentReuseKeys)
        {
            _staleReuseKeys.Clear();
            foreach (var pair in _recyclePool)
            {
                if (!currentReuseKeys.Contains(pair.Key))
                {
                    _staleReuseKeys.Add(pair.Key);
                }
            }

            for (var index = 0; index < _staleReuseKeys.Count; index++)
            {
                if (_recyclePool.Remove(_staleReuseKeys[index], out var stack))
                {
                    _recycledVisualCount -= stack.Count;
                }
            }

            _staleReuseKeys.Clear();
        }

        private void ClearRecyclePool()
        {
            _recyclePool.Clear();
            _staleReuseKeys.Clear();
            _currentReuseKeys.Clear();
            _recycledVisualCount = 0;
        }

        private static object NormalizeReuseKey(object? reuseKey) => reuseKey ?? DefaultReuseKey;

        private static long MakeBlockKey(int documentIndex, int blockIndex)
            => ((long)documentIndex << 32) | (uint)blockIndex;

        private int ResolveBubbleWidth(DocumentFlowItem item, int viewportWidth)
        {
            viewportWidth = Math.Max(1, viewportWidth);
            if (item.Alignment == DocumentFlowAlignment.Stretch)
            {
                return viewportWidth;
            }

            var maxWidth = viewportWidth;
            if (TryResolveWidthFromPercent(item.MaxWidthPercent, viewportWidth, out var percentWidth))
            {
                maxWidth = Math.Min(maxWidth, percentWidth);
            }

            var absoluteMaxWidth = item.MaxWidth.GetValueOrDefault(viewportWidth);
            if (absoluteMaxWidth > 0)
            {
                maxWidth = Math.Min(maxWidth, absoluteMaxWidth);
            }

            return Math.Clamp(maxWidth, 1, viewportWidth);
        }

        private static bool TryResolveWidthFromPercent(double? maxWidthPercent, int viewportWidth, out int width)
        {
            width = viewportWidth;
            if (!maxWidthPercent.HasValue)
            {
                return false;
            }

            var percent = maxWidthPercent.Value;
            if (double.IsNaN(percent) || double.IsInfinity(percent) || percent <= 0d)
            {
                return false;
            }

            var clampedPercent = Math.Min(100d, percent);
            width = (int)Math.Floor(viewportWidth * (clampedPercent / 100d));
            width = Math.Clamp(width, 1, viewportWidth);
            return true;
        }

        private static Rectangle ResolveBubbleRect(in Rectangle viewportRect, DocumentFlowItem item, int bubbleWidth, int bubbleHeight, int y)
        {
            bubbleWidth = Math.Clamp(bubbleWidth, 1, Math.Max(1, viewportRect.Width));
            bubbleHeight = Math.Max(1, bubbleHeight);

            var x = viewportRect.X;
            switch (item.Alignment)
            {
                case DocumentFlowAlignment.Right:
                    x = viewportRect.Right - bubbleWidth;
                    break;
                case DocumentFlowAlignment.Center:
                    x = viewportRect.X + ((viewportRect.Width - bubbleWidth) / 2);
                    break;
                case DocumentFlowAlignment.Stretch:
                    x = viewportRect.X;
                    bubbleWidth = viewportRect.Width;
                    break;
            }

            return new Rectangle(x, y, bubbleWidth, bubbleHeight);
        }

        private int FindDocumentForRow(int row)
        {
            var count = CurrentLayout.Documents.Count;
            if (count == 0)
            {
                return -1;
            }

            if (row <= 0)
            {
                return 0;
            }

            if (row >= CurrentLayout.Offsets[count])
            {
                return count - 1;
            }

            var lo = 0;
            var hi = count;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (CurrentLayout.Offsets[mid] <= row)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return Math.Max(0, lo - 1);
        }

        private static int FindFirstVisibleBlock(BlockLayout[] blocks, int localViewportTop)
        {
            if (blocks.Length == 0)
            {
                return -1;
            }

            var lo = 0;
            var hi = blocks.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (blocks[mid].Bottom <= localViewportTop)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo < blocks.Length ? lo : -1;
        }

        private static int FindLastVisibleBlock(BlockLayout[] blocks, int localViewportBottom)
        {
            if (blocks.Length == 0)
            {
                return -1;
            }

            var lo = 0;
            var hi = blocks.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (blocks[mid].Top < localViewportBottom)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            var index = lo - 1;
            return index >= 0 ? index : -1;
        }

        private static void FillRect(CellBuffer buffer, in Rectangle rect, Style style)
        {
            if (!buffer.ClipIntersects(rect))
            {
                return;
            }

            for (var y = rect.Y; y < rect.Bottom; y++)
            {
                for (var x = rect.X; x < rect.Right; x++)
                {
                    buffer.SetCell(x, y, new Rune(' '), style);
                }
            }
        }

        private static void DrawBorder(CellBuffer buffer, in Rectangle rect, LineGlyphs glyphs, Style style)
        {
            if (rect.Width <= 0 || rect.Height <= 0 || !buffer.ClipIntersects(rect))
            {
                return;
            }

            var left = rect.X;
            var right = rect.Right - 1;
            var top = rect.Y;
            var bottom = rect.Bottom - 1;

            if (rect.Width == 1)
            {
                for (var y = top; y <= bottom; y++)
                {
                    buffer.SetCell(left, y, glyphs.Vertical, style);
                }

                return;
            }

            if (rect.Height == 1)
            {
                for (var x = left; x <= right; x++)
                {
                    buffer.SetCell(x, top, glyphs.Horizontal, style);
                }

                return;
            }

            buffer.SetCell(left, top, glyphs.TopLeft, style);
            buffer.SetCell(right, top, glyphs.TopRight, style);
            buffer.SetCell(left, bottom, glyphs.BottomLeft, style);
            buffer.SetCell(right, bottom, glyphs.BottomRight, style);

            for (var x = left + 1; x < right; x++)
            {
                buffer.SetCell(x, top, glyphs.Horizontal, style);
                buffer.SetCell(x, bottom, glyphs.Horizontal, style);
            }

            for (var y = top + 1; y < bottom; y++)
            {
                buffer.SetCell(left, y, glyphs.Vertical, style);
                buffer.SetCell(right, y, glyphs.Vertical, style);
            }
        }

        private sealed class ActiveBlockVisual
        {
            public ActiveBlockVisual(Visual visual, DocumentFlowBlock block, object reuseKey, int blockVersion)
            {
                Visual = visual;
                Block = block;
                ReuseKey = reuseKey;
                BlockVersion = blockVersion;
            }

            public Visual Visual { get; }

            public DocumentFlowBlock Block { get; }

            public object ReuseKey { get; }

            public int BlockVersion { get; set; }

            public int Generation { get; set; }
        }

        /// <summary>
        /// The heights and the positions of all documents for one width.
        /// </summary>
        private sealed class FlowLayout
        {
            public int Width { get; init; }

            public int ItemsVersion { get; init; }

            public int ItemSpacing { get; init; }

            public Thickness DefaultPadding { get; init; }

            public List<DocumentLayout> Documents { get; } = [];

            /// <summary>Gets the first row of each document, and the end of the last one.</summary>
            public int[] Offsets { get; private set; } = [];

            public int ExtentHeight { get; private set; }

            /// <summary>
            /// Computes the positions again after the heights of a document and of any that follow it have changed.
            /// </summary>
            public void UpdateOffsets(int firstChangedDocument)
            {
                if (Offsets.Length != Documents.Count + 1)
                {
                    Offsets = new int[Documents.Count + 1];
                    firstChangedDocument = 0;
                }

                var spacing = Math.Max(0, ItemSpacing);
                var offset = Offsets[firstChangedDocument];
                for (var index = firstChangedDocument; index < Documents.Count; index++)
                {
                    offset += Documents[index].TotalHeight;
                    if (index + 1 < Documents.Count)
                    {
                        offset += spacing;
                    }

                    Offsets[index + 1] = offset;
                }

                ExtentHeight = Math.Max(0, offset);
            }
        }

        private sealed class DocumentLayout
        {
            public int ContentVersion { get; init; }

            public int BubbleWidth { get; init; }

            public int TotalHeight { get; init; }

            public BlockLayout[] Blocks { get; init; } = Array.Empty<BlockLayout>();
        }

        private readonly record struct BlockLayout(
            DocumentFlowBlock Block,
            int Version,
            int Height,
            int Top,
            int Bottom,
            int MarginTop,
            int MarginBottom);
    }
}

internal readonly record struct DocumentFlowRecyclePoolDiagnostics(
    int KeyCount,
    int VisualCount,
    int MaxVisualsPerKey,
    int PerKeyLimit,
    int GlobalLimit);
