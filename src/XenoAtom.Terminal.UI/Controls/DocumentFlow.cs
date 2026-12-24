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
using System.Runtime.InteropServices;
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
        _scrollViewer = new ScrollViewer(_content, focusable: false);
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

    private bool HasPendingScrollRequest => _pendingScrollToItemIndex >= 0 || (_pendingFollowTailScroll && FollowTail);

    private bool TryApplyPendingScrollRequest()
    {
        if (_applyingPendingScrollRequest)
        {
            return false;
        }

        if (!HasPendingScrollRequest)
        {
            return false;
        }

        var scroll = Scroll.Peek();
        if (scroll.ViewportWidth <= 0 || scroll.ViewportHeight <= 0)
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

                if (!_content.TryGetItemTop(itemIndex, out var itemTop))
                {
                    return false;
                }

                _pendingScrollToItemIndex = -1;
                Scroll.SetOffset(scroll.OffsetX, itemTop);
                return true;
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

        for (var i = _items.Count - capacity; i > 0; i--)
        {
            _items.RemoveAt(0);
        }
    }

    private sealed class DocumentFlowContentVisual : Visual, IReflowingScrollable
    {
        private static readonly object DefaultReuseKey = new();

        // Realization acquires new visuals before recycling the previous viewport. Keeping up to a typical
        // screenful per reusable shape avoids churn while preventing a large historical viewport from being retained.
        private const int MaxRecycledVisualsPerKey = 64;
        private const int MaxRecycledVisuals = 256;

        // A scroll viewer measures its content without a limit when it scrolls horizontally, and needs the height with and without its
        // vertical bar. A parent can ask for one more width.
        private const int MaxWidths = 4;

        // A block can have another height once it is attached than before, for example because of a style, and move those that follow.
        private const int MaxRealizationAttempts = 5;

        private readonly DocumentFlow _owner;
        private readonly ScrollModel _scroll;
        private readonly BindableList<Visual> _activeChildren;
        private readonly Dictionary<object, Stack<Visual>> _recyclePool = new();
        private readonly Dictionary<object, int> _reuseKeyCounts = new();
        private readonly List<object> _unusedReuseKeys = [];
        private int _recycledVisualCount;

        // The items and their blocks as of the last update, with the heights measured since each block has changed.
        private readonly List<DocumentEntry> _documents = [];
        private int _itemsVersion = -1;
        private int _itemSpacing;
        private Thickness _itemPadding;

        // Differs once a height or the place of a document has changed.
        private int _version;
        private int _measuredVersion;

        // The last layouts for different widths, the current one first.
        private readonly List<FlowLayout> _layouts = [];

        // What is in the view, first to last, and the layout in which it is there. In another layout, the view scrolls to show the first
        // of it in the same row again.
        private readonly List<VisibleDocument> _visibleDocuments = [];
        private readonly List<VisibleBlock> _visibleBlocks = [];
        private int _viewVersion;
        private int _viewWidth;
        private int? _viewOffset;

        // The blocks in the view, which have a visual in the tree. The app tells when one of these changes.
        private readonly List<BlockEntry> _activeBlocks = [];
        private readonly List<BlockEntry> _staleBlocks = [];
        private int _arrangeGeneration;

        // The other blocks. The watcher tells when one of these changes.
        private readonly DetachedSizeWatcher<BlockEntry> _hiddenBlocks;
        private readonly HashSet<BlockEntry> _outdatedBlocks = new(ReferenceEqualityComparer.Instance);
        private readonly LayoutTrigger _blockHeightsChanged;
        private readonly Action<BlockEntry> _removeVisual;
        private BlockEntry? _updatedBlock;
        private bool _isUpdatingLayout;
        private bool _areHeightsUnknown;

        public DocumentFlowContentVisual(DocumentFlow owner)
        {
            ArgumentNullException.ThrowIfNull(owner);
            _owner = owner;
            _blockHeightsChanged = new LayoutTrigger(this, "BlockHeights");
            _hiddenBlocks = new DetachedSizeWatcher<BlockEntry>(this, OnHiddenBlockOutdated);
            _removeVisual = RemoveVisual;
            _scroll = new ScrollModel(this);
            _activeChildren = new BindableList<Visual>(
                this,
                "DocumentFlow.ActiveChildren",
                onAdding: AttachCollectionChild,
                onRemoving: DetachCollectionChild);
        }

        public ScrollModel Scroll => _scroll;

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

        /// <summary>
        /// Gets the first row of an item, once the scroll model covers the current height of the content.
        /// </summary>
        public bool TryGetItemTop(int itemIndex, out int top)
        {
            top = 0;
            var scroll = _scroll.Peek();
            if (_isUpdatingLayout || scroll.ViewportWidth <= 0)
            {
                return false;
            }

            var layout = PeekLayout(scroll.ViewportWidth);
            RaiseIfChanged();
            if (layout.ExtentHeight != scroll.ExtentHeight || (uint)itemIndex >= (uint)_documents.Count)
            {
                return false;
            }

            // The caller scrolls there, whatever the view has shown before.
            SetView(layout, offset: null);
            top = layout.Offsets[itemIndex];
            return true;
        }

        /// <inheritdoc />
        public int GetExtentHeight(int viewportWidth)
        {
            var layout = PeekLayout(Math.Max(1, viewportWidth));
            RaiseIfChanged();
            return layout.ExtentHeight;
        }

        protected override void OnAttachedToApp(TerminalApp app)
        {
            _hiddenBlocks.Start(app);
            _areHeightsUnknown = true;
        }

        protected override void OnDetachedFromApp(TerminalApp app) => _hiddenBlocks.Stop();

        internal override void CollectSizeReads(HashSet<Binding> reads)
        {
            base.CollectSizeReads(reads);
            _hiddenBlocks.CollectReads(reads);
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            // Without an app, nothing tells when a block has changed.
            _areHeightsUnknown |= App is null;

            var width = constraints.MaxWidth == LayoutConstants.Infinite ? LayoutConstants.MaxFinite : Math.Max(1, constraints.MaxWidth);
            _blockHeightsChanged.Track();
            var layout = GetLayout(width);
            _measuredVersion = _version;

            var desired = constraints.Clamp(new Size(width, Math.Max(1, layout.ExtentHeight)));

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
                ForgetView();
                _arrangeGeneration++;
                DeactivateStaleBlocks();
                return;
            }

            var attempts = 1;
            while (!TryRealizeView(finalRect, isLastAttempt: attempts == MaxRealizationAttempts) && attempts < MaxRealizationAttempts)
            {
                attempts++;
            }

            DeactivateStaleBlocks();
            RaiseIfChanged();
        }

        protected override void RenderOverride(CellBuffer buffer)
        {
            var borderGlyphs = GetTheme().Lines;
            foreach (var document in _visibleDocuments)
            {
                if (!buffer.ClipIntersects(document.Bounds))
                {
                    continue;
                }

                if (document.Item.BackgroundStyle is { } backgroundStyle)
                {
                    FillRect(buffer, document.Bounds, backgroundStyle);
                }

                if (document.Item.BorderStyle is { } borderStyle)
                {
                    DrawBorder(buffer, document.Bounds, borderGlyphs, borderStyle);
                }
            }
        }

        /// <summary>
        /// Gets the current layout for a width. Only blocks without a known height for it are measured.
        /// </summary>
        private FlowLayout GetLayout(int viewportWidth)
        {
            _isUpdatingLayout = true;
            try
            {
                UpdateDocuments();

                var layout = _layouts.Find(layout => layout.Width == viewportWidth);
                if (layout is not null)
                {
                    _layouts.Remove(layout);
                }
                else if (_layouts.Count == MaxWidths)
                {
                    _layouts.RemoveAt(MaxWidths - 1);
                }

                layout ??= new FlowLayout(viewportWidth);
                _layouts.Insert(0, layout);
                if (layout.Version != _version)
                {
                    UpdateLayout(layout);
                }

                return layout;
            }
            finally
            {
                _isUpdatingLayout = false;
            }
        }

        /// <summary>
        /// Gets the current layout for a width without a dependency on the documents. MeasureCore depends on them, and the rest runs after it.
        /// </summary>
        private FlowLayout PeekLayout(int viewportWidth)
        {
            using var _ = BindingManager.Current.SuppressReadTracking();
            return GetLayout(viewportWidth);
        }

        /// <summary>
        /// Repeats the layout when the parent has used other heights.
        /// </summary>
        private void RaiseIfChanged()
        {
            if (_version != _measuredVersion)
            {
                _measuredVersion = _version;
                _blockHeightsChanged.Raise();
            }
        }

        private void UpdateLayout(FlowLayout layout)
        {
            if (layout.Offsets.Length < _documents.Count)
            {
                layout.Offsets = new int[Math.Max(_documents.Count, layout.Offsets.Length * 2)];
            }

            var version = _version;
            var offset = 0;
            for (var index = 0; index < _documents.Count; index++)
            {
                offset += index > 0 ? _itemSpacing : 0;
                layout.Offsets[index] = offset;
                offset += GetDocumentLayout(_documents[index], layout.Width).TotalHeight;
            }

            layout.DocumentCount = _documents.Count;
            layout.ExtentHeight = offset;
            layout.Version = version;
        }

        private DocumentLayout GetDocumentLayout(DocumentEntry document, int viewportWidth)
        {
            var layout = document.GetOrAddLayout(viewportWidth);
            if (layout.Version == document.Version)
            {
                return layout;
            }

            var padding = document.Item.Padding ?? _itemPadding;
            var bubbleWidth = ResolveBubbleWidth(document.Item, viewportWidth);
            var innerWidth = Math.Max(1, bubbleWidth - padding.Horizontal);
            var blocks = document.Blocks;
            if (layout.Blocks.Length != blocks.Count)
            {
                layout.Blocks = new BlockPosition[blocks.Count];
            }

            var y = Math.Max(0, padding.Top);
            for (var index = 0; index < blocks.Count; index++)
            {
                var block = blocks[index];
                var top = y + block.MarginTop;
                var bottom = top + GetBlockHeight(block, innerWidth);
                layout.Blocks[index] = new BlockPosition(top, bottom);
                y = bottom + block.MarginBottom;
            }

            layout.BubbleWidth = bubbleWidth;
            layout.TotalHeight = Math.Max(1, y + Math.Max(0, padding.Bottom));
            layout.Version = document.Version;
            return layout;
        }

        private int GetBlockHeight(BlockEntry block, int width)
        {
            if (!block.TryGetHeight(width, out var height))
            {
                height = block.Visual is { } visual ? MeasureVisual(visual, width) : MeasureHiddenBlock(block, width);
                block.SetHeight(width, height);
            }

            return height;
        }

        private static int MeasureVisual(Visual visual, int width)
        {
            visual.Measure(new LayoutConstraints(0, width, 0, LayoutConstants.Infinite));
            return Math.Max(1, visual.DesiredSize.Height);
        }

        private int MeasureHiddenBlock(BlockEntry block, int width)
        {
            _updatedBlock = block;
            try
            {
                var visual = AcquireVisual(block);
                if (visual.Parent is not null)
                {
                    // Another block shows the same visual.
                    return MeasureVisual(visual, width);
                }

                var size = _hiddenBlocks.Measure(block, visual, new LayoutConstraints(0, width, 0, LayoutConstants.Infinite));
                block.Block.Release(visual);
                StoreRecycledVisual(block.ReuseKey, visual);
                return Math.Max(1, size.Height);
            }
            finally
            {
                _updatedBlock = null;
            }
        }

        /// <summary>
        /// Brings the entries up to date with the items, and forgets the heights of the blocks that have changed.
        /// </summary>
        private void UpdateDocuments()
        {
            var items = _owner._items;
            var itemSpacing = Math.Max(0, _owner.ItemSpacing);
            var itemPadding = _owner.ItemPadding;
            FollowScroll();

            if (_areHeightsUnknown)
            {
                ForgetAllHeights();
            }

            if (_itemsVersion != items.Version)
            {
                UpdateItems(items);
            }

            if (_itemSpacing != itemSpacing || _itemPadding != itemPadding)
            {
                _itemSpacing = itemSpacing;
                _itemPadding = itemPadding;
                foreach (var document in _documents)
                {
                    MarkChanged(document);
                }

                _version++;
            }

            foreach (var block in _activeBlocks)
            {
                if (block.Visual!.IsMeasureDirty)
                {
                    ForgetHeights(block);
                }
            }

            if (_outdatedBlocks.Count > 0)
            {
                foreach (var block in _outdatedBlocks)
                {
                    if (!block.IsRemoved)
                    {
                        ForgetHeights(block);
                    }
                }

                _outdatedBlocks.Clear();
            }

            for (var index = 0; index < _documents.Count; index++)
            {
                UpdateDocument(_documents[index]);
            }

            TrimRecyclePool();
        }

        private void UpdateItems(BindableList<DocumentFlowItem> items)
        {
            var version = items.Version;
            var change = EntryChange<DocumentEntry>.Find(
                _documents,
                items.Count,
                index => items[index].Content ?? throw new InvalidOperationException("DocumentFlowItem.Content cannot be null."),
                index => new DocumentEntry(items[index]));

            foreach (var document in change.GetRemoved(_documents))
            {
                foreach (var block in document.Blocks)
                {
                    block.IsRemoved = true;
                    RemoveBlock(block);
                }
            }

            RemoveFromView();
            change.Apply(_documents);
            for (var index = 0; index < _documents.Count; index++)
            {
                var item = items[index];
                if (_documents[index].Item != item)
                {
                    _documents[index].Item = item;
                    MarkChanged(_documents[index]);
                }
            }

            _itemsVersion = version;
            _version++;
        }

        private void UpdateDocument(DocumentEntry document)
        {
            var content = document.Item.Content;
            var contentVersion = content.Version;
            var blocks = document.Blocks;

            var hasSameBlocks = content.BlockCount == blocks.Count;
            for (var index = 0; hasSameBlocks && index < blocks.Count; index++)
            {
                hasSameBlocks = ReferenceEquals(blocks[index].Block, content.GetBlock(index));
            }

            if (!hasSameBlocks)
            {
                UpdateBlocks(document, content);
            }

            // The version of a content also stands for the data of its blocks. A flow document only adds blocks.
            var haveBlocksChanged = document.ContentVersion != contentVersion && content is not FlowDocument;
            document.ContentVersion = contentVersion;

            foreach (var block in blocks)
            {
                var hasChanged = block.UpdateVersion();
                if (hasChanged)
                {
                    UpdateBlock(block);
                }

                if (hasChanged || haveBlocksChanged)
                {
                    ForgetHeights(block);
                }

                if (block.UpdateMargins())
                {
                    MarkChanged(document);
                }
            }
        }

        private void UpdateBlocks(DocumentEntry document, IDocumentFlowContent content)
        {
            var blocks = document.Blocks;
            var change = EntryChange<BlockEntry>.Find(blocks, content.BlockCount, content.GetBlock, index => AddBlock(document, content.GetBlock(index)));
            foreach (var block in change.GetRemoved(blocks))
            {
                RemoveBlock(block);
            }

            RemoveFromView();
            change.Apply(blocks);
            MarkChanged(document);
        }

        private BlockEntry AddBlock(DocumentEntry document, DocumentFlowBlock block)
        {
            var entry = new BlockEntry(document, block);
            AddReuseKey(entry);
            return entry;
        }

        private void UpdateBlock(BlockEntry block)
        {
            var hasOtherReuseKey = !block.ReuseKey.Equals(block.Block.ReuseKey ?? DefaultReuseKey);
            if (block.Visual is { } visual && (hasOtherReuseKey || !block.Block.TryUpdate(visual)))
            {
                DeactivateBlock(block);
            }

            if (hasOtherReuseKey)
            {
                RemoveReuseKey(block);
                AddReuseKey(block);
            }
        }

        private void AddReuseKey(BlockEntry block)
        {
            block.ReuseKey = block.Block.ReuseKey ?? DefaultReuseKey;
            CollectionsMarshal.GetValueRefOrAddDefault(_reuseKeyCounts, block.ReuseKey, out _)++;
        }

        private void RemoveReuseKey(BlockEntry block)
        {
            if (--CollectionsMarshal.GetValueRefOrAddDefault(_reuseKeyCounts, block.ReuseKey, out _) == 0)
            {
                _unusedReuseKeys.Add(block.ReuseKey);
            }
        }

        private void RemoveBlock(BlockEntry block)
        {
            if (block.Visual is not null)
            {
                DeactivateBlock(block);
            }

            _hiddenBlocks.Forget(block);
            RemoveReuseKey(block);
        }

        /// <summary>
        /// Drops the recycled visuals that no block can take over any more.
        /// </summary>
        private void TrimRecyclePool()
        {
            foreach (var reuseKey in _unusedReuseKeys)
            {
                // A block that was added in the same update can have the key again.
                if (_reuseKeyCounts.TryGetValue(reuseKey, out var count) && count == 0)
                {
                    _reuseKeyCounts.Remove(reuseKey);
                    if (_recyclePool.Remove(reuseKey, out var stack))
                    {
                        _recycledVisualCount -= stack.Count;
                    }
                }
            }

            _unusedReuseKeys.Clear();
        }

        private void MarkChanged(DocumentEntry document)
        {
            document.Version++;
            _version++;
        }

        private void ForgetHeights(BlockEntry block)
        {
            block.ForgetHeights();
            if (block.Visual is null)
            {
                _hiddenBlocks.Forget(block);
            }

            MarkChanged(block.Document);
        }

        private void ForgetAllHeights()
        {
            _areHeightsUnknown = false;
            foreach (var document in _documents)
            {
                foreach (var block in document.Blocks)
                {
                    ForgetHeights(block);
                    if (App is null)
                    {
                        block.Visual?.ResetPhasesOfTree();
                    }
                }
            }
        }

        private void OnHiddenBlockOutdated(BlockEntry block)
        {
            // A block can change its visual itself when it is measured or removed from the view.
            if (block.Visual is null && !block.IsRemoved && !ReferenceEquals(block, _updatedBlock) && _outdatedBlocks.Add(block))
            {
                _blockHeightsChanged.Raise();
            }
        }

        private void ForgetView()
        {
            _visibleDocuments.Clear();
            _visibleBlocks.Clear();
        }

        private void SetView(FlowLayout layout, int? offset)
        {
            _viewVersion = _version;
            _viewWidth = layout.Width;
            _viewOffset = offset;
        }

        /// <summary>
        /// Lists what is in the view now when it has scrolled since. This has to happen before the documents change.
        /// </summary>
        private void FollowScroll()
        {
            var offset = _scroll.Peek().OffsetY;
            if (_viewVersion == _version
                && _viewOffset != offset
                && _layouts.Find(layout => layout.Width == _viewWidth) is { } layout
                && layout.Version == _version)
            {
                ListView(layout, offset, Bounds);
            }
        }

        /// <summary>
        /// Forgets what has been in the view and is not in the documents any more.
        /// </summary>
        private void RemoveFromView()
        {
            var last = _visibleDocuments.Count > 0 ? _visibleDocuments[^1].Entry : null;
            _visibleBlocks.RemoveAll(static block => block.Entry.IsRemoved);
            _visibleDocuments.RemoveAll(static document => document.Entry.IsRemoved);
            if (last is null || _visibleDocuments.Count > 0)
            {
                return;
            }

            // Nothing of the view is left: what comes next moves to its start.
            var next = _documents.FindIndex(_documents.IndexOf(last) + 1, static document => !document.IsRemoved);
            if (next >= 0)
            {
                _visibleDocuments.Add(new VisibleDocument(_documents[next], _scroll.Peek().OffsetY, Bounds: default));
            }
        }

        /// <summary>
        /// Updates the scroll model, scrolls as far as the first of what has been in the view has moved, and lists what is in the view now.
        /// </summary>
        private void UpdateView(FlowLayout layout, in Rectangle rect)
        {
            var previous = _scroll.Peek();
            _scroll.SetViewport(rect.Width, rect.Height);
            _scroll.SetExtent(rect.Width, layout.ExtentHeight);
            if (layout.ExtentHeight != previous.ExtentHeight || rect.Height != previous.ViewportHeight)
            {
                _owner.QueueDeferredFollowTailScroll();
            }

            // At its start, the view shows whatever comes first.
            var hasChanged = _viewVersion != _version || _viewWidth != rect.Width;
            if (hasChanged && previous.OffsetY > 0 && !_owner.FollowTail && !_owner.HasPendingScrollRequest)
            {
                var shift = GetViewShift(layout);
                if (shift != 0)
                {
                    _scroll.SetOffset(previous.OffsetX, previous.OffsetY + shift);
                }
            }

            _owner.TryApplyPendingScrollRequest();
            ListView(layout, _scroll.OffsetY, rect);
        }

        private void ListView(FlowLayout layout, int viewportTop, in Rectangle rect)
        {
            SetView(layout, viewportTop);
            ForgetView();
            for (var index = FindDocumentForRow(layout, viewportTop); index < layout.DocumentCount && layout.Offsets[index] < viewportTop + rect.Height; index++)
            {
                var document = _documents[index];
                var documentLayout = GetDocumentLayout(document, layout.Width);
                var top = layout.Offsets[index];
                var bounds = ResolveBubbleRect(rect, document.Item, documentLayout.BubbleWidth, documentLayout.TotalHeight, rect.Y + top - viewportTop);
                _visibleDocuments.Add(new VisibleDocument(document, top, bounds));

                var padding = document.Item.Padding ?? _itemPadding;
                var innerWidth = Math.Max(1, bounds.Width - padding.Horizontal);
                var positions = documentLayout.Blocks;
                for (var blockIndex = FindFirstVisibleBlock(positions, viewportTop - top);
                     (uint)blockIndex < (uint)positions.Length && top + positions[blockIndex].Top < viewportTop + rect.Height;
                     blockIndex++)
                {
                    var position = positions[blockIndex];
                    var blockBounds = new Rectangle(bounds.X + padding.Left, bounds.Y + position.Top, innerWidth, position.Bottom - position.Top);
                    _visibleBlocks.Add(new VisibleBlock(document.Blocks[blockIndex], top + position.Top, blockBounds));
                }
            }
        }

        private int GetViewShift(FlowLayout layout)
        {
            if (_visibleBlocks.Count > 0)
            {
                var (block, top, _) = _visibleBlocks[0];
                var blockIndex = block.Document.Blocks.IndexOf(block);
                return GetTop(block.Document) + GetDocumentLayout(block.Document, layout.Width).Blocks[blockIndex].Top - top;
            }

            return _visibleDocuments.Count > 0 ? GetTop(_visibleDocuments[0].Entry) - _visibleDocuments[0].Top : 0;

            int GetTop(DocumentEntry document) => layout.Offsets[_documents.IndexOf(document)];
        }

        /// <summary>
        /// Arranges the blocks in the view.
        /// </summary>
        /// <returns><see langword="false"/> when a block has another height than expected or has changed the documents: start again.</returns>
        private bool TryRealizeView(in Rectangle rect, bool isLastAttempt)
        {
            _arrangeGeneration++;
            UpdateView(PeekLayout(rect.Width), rect);

            // A visual can change the documents when it is attached or laid out, and with them the list.
            var version = _version;
            for (var index = 0; index < _visibleBlocks.Count && _version == version; index++)
            {
                var (block, _, bounds) = _visibleBlocks[index];
                if (block.Visual is null)
                {
                    ActivateBlock(block);
                    if (_version != version)
                    {
                        break;
                    }
                }

                block.Generation = _arrangeGeneration;
                var height = MeasureVisual(block.Visual!, bounds.Width);
                if (_version != version)
                {
                    break;
                }

                if (height != bounds.Height && !isLastAttempt)
                {
                    block.ForgetHeights();
                    block.SetHeight(bounds.Width, height);
                    MarkChanged(block.Document);
                    break;
                }

                block.Visual!.Arrange(bounds);
            }

            return _version == version;
        }

        private void ActivateBlock(BlockEntry block)
        {
            Visual visual;
            _updatedBlock = block;
            try
            {
                visual = AcquireVisual(block);
            }
            finally
            {
                _updatedBlock = null;
            }

            if (ReferenceEquals(visual.Parent, this))
            {
                // It still shows a block that has left the view.
                var previous = _activeBlocks.Find(other => ReferenceEquals(other.Visual, visual) && other.Generation != _arrangeGeneration);
                if (previous is not null)
                {
                    DeactivateBlock(previous, storeVisual: false);
                }
            }

            _hiddenBlocks.Forget(block);
            _activeChildren.Add(visual);
            block.Visual = visual;
            _activeBlocks.Add(block);
        }

        private void DeactivateBlock(BlockEntry block, bool storeVisual = true)
        {
            var visual = block.Visual!;
            var outerUpdatedBlock = _updatedBlock;
            _updatedBlock = block;
            var isUpToDate = true;
            try
            {
                if (block.IsRemoved)
                {
                    RemoveVisual(block);
                }
                else
                {
                    isUpToDate = _hiddenBlocks.TakeOver(block, visual, _removeVisual);
                }
            }
            finally
            {
                _updatedBlock = outerUpdatedBlock;
            }

            if (storeVisual)
            {
                StoreRecycledVisual(block.ReuseKey, visual);
            }

            if (!isUpToDate)
            {
                OnHiddenBlockOutdated(block);
            }
        }

        private void RemoveVisual(BlockEntry block)
        {
            var visual = block.Visual!;
            block.Block.Release(visual);
            block.Visual = null;
            _activeBlocks.Remove(block);
            _activeChildren.Remove(visual);
        }

        private void DeactivateStaleBlocks()
        {
            foreach (var block in _activeBlocks)
            {
                if (block.Generation != _arrangeGeneration)
                {
                    _staleBlocks.Add(block);
                }
            }

            foreach (var block in _staleBlocks)
            {
                if (block.Visual is not null)
                {
                    DeactivateBlock(block);
                }
            }

            _staleBlocks.Clear();
        }

        private Visual AcquireVisual(BlockEntry block)
        {
            while (TryTakeRecycledVisual(block.ReuseKey, out var recycled))
            {
                _hiddenBlocks.Reuse(block, recycled);
                if (block.Block.TryUpdate(recycled))
                {
                    return recycled;
                }
            }

            // A block can also return a visual that exists already and that others change.
            using (BindingManager.Current.StartTracking("DocumentFlow.CreateVisual"))
            {
                var visual = block.Block.CreateVisual();
                if (CreationScope.Current.HasCreated(visual))
                {
                    _hiddenBlocks.AddRecyclable(visual);
                }

                return visual;
            }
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
            // The last block with this key can be gone by now.
            if (_recycledVisualCount >= MaxRecycledVisuals || !_reuseKeyCounts.ContainsKey(reuseKey))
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

        private static int ResolveBubbleWidth(DocumentFlowItem item, int viewportWidth)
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

        private static int FindDocumentForRow(FlowLayout layout, int row)
        {
            // The last document that starts at the row or before.
            var index = layout.Offsets.AsSpan(0, layout.DocumentCount).BinarySearch(row);
            return Math.Max(0, index >= 0 ? index : ~index - 1);
        }

        private static int FindFirstVisibleBlock(BlockPosition[] blocks, int localViewportTop)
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

        /// <summary>
        /// What is known about an element of a list, for as long as the element is in the list.
        /// </summary>
        private abstract class Entry
        {
            /// <summary>Gets the element.</summary>
            public abstract object Key { get; }

            public bool IsRemoved { get; set; }
        }

        /// <summary>
        /// The change that brings a list of entries up to date.
        /// </summary>
        /// <param name="Start">The index of the first entry that is replaced.</param>
        /// <param name="ReplacedCount">The number of entries that are replaced.</param>
        /// <param name="Replacements">The entries that take their place, which can be some of them.</param>
        private readonly record struct EntryChange<TEntry>(int Start, int ReplacedCount, TEntry[] Replacements) where TEntry : Entry
        {
            /// <summary>
            /// Compares a list with its entries, and marks those whose element is gone as removed.
            /// </summary>
            public static EntryChange<TEntry> Find(List<TEntry> entries, int count, Func<int, object> getKey, Func<int, TEntry> create)
            {
                var start = 0;
                while (start < entries.Count && start < count && ReferenceEquals(entries[start].Key, getKey(start)))
                {
                    start++;
                }

                var end = 0;
                while (end < entries.Count - start && end < count - start && ReferenceEquals(entries[^(end + 1)].Key, getKey(count - 1 - end)))
                {
                    end++;
                }

                var replaced = entries.GetRange(start, entries.Count - start - end);
                var replacements = new TEntry[count - start - end];
                var entriesByKey = new Dictionary<object, TEntry>(replaced.Count, ReferenceEqualityComparer.Instance);
                foreach (var entry in replaced)
                {
                    entriesByKey.TryAdd(entry.Key, entry);
                }

                for (var index = 0; index < replacements.Length; index++)
                {
                    replacements[index] = entriesByKey.Remove(getKey(start + index), out var entry) ? entry : create(start + index);
                }

                foreach (var entry in replaced)
                {
                    entry.IsRemoved = true;
                }

                foreach (var entry in replacements)
                {
                    entry.IsRemoved = false;
                }

                return new EntryChange<TEntry>(start, replaced.Count, replacements);
            }

            /// <summary>
            /// Gets the entries whose element is gone.
            /// </summary>
            public IEnumerable<TEntry> GetRemoved(List<TEntry> entries)
                => entries.GetRange(Start, ReplacedCount).Where(static entry => entry.IsRemoved);

            public void Apply(List<TEntry> entries)
            {
                entries.RemoveRange(Start, ReplacedCount);
                entries.InsertRange(Start, Replacements);
            }
        }

        private sealed class DocumentEntry(DocumentFlowItem item) : Entry
        {
            // The last ones used, for different widths of the viewport.
            private readonly List<DocumentLayout> _layouts = new(2);

            public override object Key => Item.Content;

            public DocumentFlowItem Item { get; set; } = item;

            public int ContentVersion { get; set; } = item.Content.Version;

            public List<BlockEntry> Blocks { get; } = new(1);

            /// <summary>Gets or sets a number that differs once the document has to be laid out again.</summary>
            public int Version { get; set; } = 1;

            public DocumentLayout GetOrAddLayout(int viewportWidth)
            {
                foreach (var existing in _layouts)
                {
                    if (existing.Width == viewportWidth)
                    {
                        return existing;
                    }
                }

                if (_layouts.Count == MaxWidths)
                {
                    _layouts.RemoveAt(0);
                }

                var layout = new DocumentLayout(viewportWidth);
                _layouts.Add(layout);
                return layout;
            }
        }

        private sealed class BlockEntry(DocumentEntry document, DocumentFlowBlock block) : Entry
        {
            private readonly List<(int Width, int Height)> _heights = new(2);
            private int _version = block.Version;

            public override object Key => Block;

            public DocumentEntry Document { get; } = document;

            public DocumentFlowBlock Block { get; } = block;

            public object ReuseKey { get; set; } = DefaultReuseKey;

            public int MarginTop { get; private set; } = Math.Max(0, block.MarginTop);

            public int MarginBottom { get; private set; } = Math.Max(0, block.MarginBottom);

            /// <summary>Gets or sets the visual while the block is in the view.</summary>
            public Visual? Visual { get; set; }

            /// <summary>Gets or sets the number of the last arrange that has shown the block.</summary>
            public int Generation { get; set; }

            /// <summary>Takes over the version of the block.</summary>
            /// <returns><see langword="true"/> when it is another one.</returns>
            public bool UpdateVersion()
            {
                var version = Block.Version;
                var hasChanged = _version != version;
                _version = version;
                return hasChanged;
            }

            /// <summary>Takes over the margins of the block.</summary>
            /// <returns><see langword="true"/> when they have changed.</returns>
            public bool UpdateMargins()
            {
                var (top, bottom) = (Math.Max(0, Block.MarginTop), Math.Max(0, Block.MarginBottom));
                var haveChanged = (MarginTop, MarginBottom) != (top, bottom);
                (MarginTop, MarginBottom) = (top, bottom);
                return haveChanged;
            }

            public bool TryGetHeight(int width, out int height)
            {
                foreach (var known in _heights)
                {
                    if (known.Width == width)
                    {
                        height = known.Height;
                        return true;
                    }
                }

                height = 0;
                return false;
            }

            public void SetHeight(int width, int height)
            {
                if (_heights.Count == MaxWidths)
                {
                    _heights.RemoveAt(0);
                }

                _heights.Add((width, height));
            }

            public void ForgetHeights() => _heights.Clear();
        }

        /// <summary>
        /// The place of all documents for one width.
        /// </summary>
        private sealed class FlowLayout(int width)
        {
            public int Width { get; } = width;

            /// <summary>Gets or sets the version of the content that this layout is for.</summary>
            public int Version { get; set; }

            /// <summary>Gets or sets the first row of each document.</summary>
            public int[] Offsets { get; set; } = [];

            public int DocumentCount { get; set; }

            public int ExtentHeight { get; set; }
        }

        /// <summary>
        /// The place of the blocks in their document for one width.
        /// </summary>
        private sealed class DocumentLayout(int width)
        {
            public int Width { get; } = width;

            /// <summary>Gets or sets the version of the document that this layout is for.</summary>
            public int Version { get; set; }

            public int BubbleWidth { get; set; }

            public int TotalHeight { get; set; }

            public BlockPosition[] Blocks { get; set; } = [];
        }

        /// <summary>
        /// The rows of a block in its document.
        /// </summary>
        private readonly record struct BlockPosition(int Top, int Bottom);

        /// <summary>
        /// A document in the view.
        /// </summary>
        /// <param name="Entry">The document.</param>
        /// <param name="Top">Its first row in the content.</param>
        /// <param name="Bounds">Its place on the screen.</param>
        private readonly record struct VisibleDocument(DocumentEntry Entry, int Top, Rectangle Bounds)
        {
            public DocumentFlowItem Item { get; } = Entry.Item;
        }

        /// <summary>
        /// A block in the view.
        /// </summary>
        /// <param name="Entry">The block.</param>
        /// <param name="Top">Its first row in the content.</param>
        /// <param name="Bounds">Its place on the screen.</param>
        private readonly record struct VisibleBlock(BlockEntry Entry, int Top, Rectangle Bounds);
    }
}

internal readonly record struct DocumentFlowRecyclePoolDiagnostics(
    int KeyCount,
    int VisualCount,
    int MaxVisualsPerKey,
    int PerKeyLimit,
    int GlobalLimit);
