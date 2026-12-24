// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class DocumentFlowTests
{
    [TestMethod]
    public void DocumentFlow_Virtualizes_Attached_Block_Visuals_While_Scrolling()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 200; i++)
        {
            var content = new FlowDocument().Add(new ProbeBlock($"Entry {i}"));
            flow.Items.Add(new DocumentFlowItem
            {
                Content = content,
                Alignment = DocumentFlowAlignment.Left,
                MaxWidth = 30,
            });
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        var attachedBefore = flow.EnumerateVisualsDepthFirst().OfType<ProbeVisual>().Count();
        Assert.IsTrue(attachedBefore <= 20, $"Expected virtualization to keep active visuals bounded, got {attachedBefore}.");

        for (var i = 0; i < 6; i++)
        {
            driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageDown });
            driver.Tick();
        }

        var attachedAfter = flow.EnumerateVisualsDepthFirst().OfType<ProbeVisual>().Count();
        Assert.IsTrue(attachedAfter <= 20, $"Expected virtualization to keep active visuals bounded after scrolling, got {attachedAfter}.");
    }

    [TestMethod]
    public void DocumentFlow_FollowTail_And_ScrollToTail_Work()
    {
        var flow = new DocumentFlow();

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        for (var i = 0; i < 25; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        driver.Tick();
        flow.ScrollToTail();
        driver.Tick();
        var tailOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(tailOffset > 0);

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageUp });
        driver.Tick();
        Assert.IsFalse(flow.FollowTail);
        var detachedOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(detachedOffset < tailOffset);

        flow.Items.Add(CreateItem("Item 25"));
        driver.Tick();
        var offsetAfterAppend = flow.Scroll.OffsetY;
        Assert.AreEqual(detachedOffset, offsetAfterAppend, "Appending while detached should keep the viewport offset.");

        flow.ScrollToTail();
        driver.Tick();
        Assert.IsTrue(flow.Scroll.OffsetY >= tailOffset);
        Assert.IsTrue(flow.FollowTail);
    }

    [TestMethod]
    public void DocumentFlow_ScrollToTail_False_Disables_FollowTail_Without_Scrolling()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 40; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY);

        flow.ScrollToTail(false);
        driver.Tick();
        Assert.IsFalse(flow.FollowTail);
        Assert.AreEqual(0, flow.Scroll.OffsetY, "Disabling follow-tail should not force scrolling to the end.");

        flow.Items.Add(CreateItem("Item 40"));
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY, "Appending while follow-tail is disabled should keep the viewport position.");
        Assert.IsFalse(flow.FollowTail);
    }

    [TestMethod]
    public void DocumentFlow_FollowTail_Property_Can_Disable_And_Reenable_At_Tail()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 40; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        flow.ScrollToTail();
        driver.Tick();
        var pinnedOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(pinnedOffset > 0);

        flow.FollowTail = false;
        driver.Tick();
        Assert.IsFalse(flow.FollowTail);
        Assert.AreEqual(pinnedOffset, flow.Scroll.OffsetY, "Disabling follow-tail at the tail should keep the viewport where it is.");

        flow.Items.Add(CreateItem("Item 40"));
        driver.Tick();
        Assert.AreEqual(pinnedOffset, flow.Scroll.OffsetY, "Appending while FollowTail is false should not advance the viewport.");

        flow.FollowTail = true;
        Assert.IsTrue(flow.FollowTail);
        Assert.AreEqual(pinnedOffset, flow.Scroll.OffsetY, "Re-enabling FollowTail alone should not immediately jump the viewport.");

        flow.Items.Add(CreateItem("Item 41"));
        driver.Tick();
        Assert.AreEqual(Math.Max(0, flow.Scroll.ExtentHeight - flow.Scroll.ViewportHeight), flow.Scroll.OffsetY);
    }

    [TestMethod]
    public void DocumentFlow_ScrollBar_To_Tail_Reenables_FollowTail_After_User_Scroll()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 60; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageUp });
        driver.Tick();
        Assert.IsFalse(flow.FollowTail);

        var bar = flow.EnumerateVisualsDepthFirst().OfType<VScrollBar>().Single();
        var barX = bar.Bounds.X;
        var barY = bar.Bounds.Bottom - 1;
        Assert.AreEqual(nameof(VScrollBar), flow.HitTest(barX, barY)?.GetType().Name);

        for (var i = 0; i < 20 && !flow.FollowTail; i++)
        {
            driver.Backend.PushEvent(new TerminalMouseEvent
            {
                Kind = TerminalMouseKind.Down,
                Button = TerminalMouseButton.Left,
                X = barX,
                Y = barY,
            });
            driver.Backend.PushEvent(new TerminalMouseEvent
            {
                Kind = TerminalMouseKind.Up,
                Button = TerminalMouseButton.Left,
                X = barX,
                Y = barY,
            });
            driver.Tick();
        }

        Assert.IsTrue(flow.FollowTail, "Moving the vertical scrollbar to the bottom should resume follow-tail.");

        flow.Items.Add(CreateItem("AfterScrollBarTail"));
        driver.Tick();

        var screen = new AnsiTestScreen(40, 8);
        screen.Apply(driver.Backend.GetOutText());
        StringAssert.Contains(screen.GetText(), "AfterScrollBarTail");
    }

    [TestMethod]
    public void DocumentFlow_PageDown_To_Tail_Does_Not_Reenable_Disabled_FollowTail()
    {
        var flow = new DocumentFlow
        {
            FollowTail = false,
        };

        for (var i = 0; i < 60; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        var tailOffset = Math.Max(0, flow.Scroll.ExtentHeight - flow.Scroll.ViewportHeight);
        for (var i = 0; i < 100 && flow.Scroll.OffsetY < tailOffset; i++)
        {
            driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageDown });
            driver.Tick();
        }

        Assert.AreEqual(tailOffset, flow.Scroll.OffsetY);
        Assert.IsFalse(flow.FollowTail, "Paging down to the bottom should not silently re-enable follow-tail.");

        flow.Items.Add(CreateItem("Item 60"));
        driver.Tick();
        Assert.AreEqual(tailOffset, flow.Scroll.OffsetY, "Appending after paging to the bottom should keep the viewport stable while FollowTail is false.");
    }

    [TestMethod]
    public void DocumentFlow_ScrollToItem_Jumps_To_Item_Top_And_Disables_FollowTail()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 1,
        };

        for (var i = 0; i < 30; i++)
        {
            flow.Items.Add(new DocumentFlowItem
            {
                Content = new FlowDocument().Add(new FixedHeightBlock($"Item {i}", 1)),
                Alignment = DocumentFlowAlignment.Left,
                MaxWidth = 24,
                Padding = Thickness.Zero,
            });
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        flow.ScrollToItem(5);
        driver.Tick();

        Assert.AreEqual(10, flow.Scroll.OffsetY, "Expected index 5 to align to the viewport top when each item takes two rows.");
        Assert.IsFalse(flow.FollowTail, "Programmatic item navigation should detach follow-tail.");
    }

    [TestMethod]
    public void DocumentFlow_ScrollToItem_Clamps_To_Max_Offset_Near_Tail()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 1,
        };

        for (var i = 0; i < 30; i++)
        {
            flow.Items.Add(new DocumentFlowItem
            {
                Content = new FlowDocument().Add(new FixedHeightBlock($"Item {i}", 1)),
                Alignment = DocumentFlowAlignment.Left,
                MaxWidth = 24,
                Padding = Thickness.Zero,
            });
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        flow.ScrollToItem(29);
        driver.Tick();

        var maxOffset = Math.Max(0, flow.Scroll.ExtentHeight - flow.Scroll.ViewportHeight);
        Assert.AreEqual(maxOffset, flow.Scroll.OffsetY, "Scrolling to the last item should clamp to the maximum offset.");
    }

    [TestMethod]
    public void DocumentFlow_TryScrollToItem_Validates_Index_Range()
    {
        var flow = new DocumentFlow();
        flow.Items.Add(CreateItem("Item 0"));

        Assert.IsFalse(flow.TryScrollToItem(-1));
        Assert.IsFalse(flow.TryScrollToItem(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => flow.ScrollToItem(1));
    }

    [TestMethod]
    public void DocumentFlow_MaxCapacity_Trimming_Preserves_Viewport_When_Not_Pinned()
    {
        var flow = new DocumentFlow().MaxCapacity(0);

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(50, 10));
        driver.Tick();

        for (var i = 0; i < 10; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageDown });
        driver.Tick();
        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.PageDown });
        driver.Tick();
        Assert.IsFalse(flow.FollowTail);

        var beforeOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(beforeOffset > 0);
        var screen = new AnsiTestScreen(50, 10);
        screen.Apply(driver.Backend.GetOutText());

        flow.MaxCapacity = 8;
        flow.Items.Add(CreateItem("Item 10"));
        flow.Items.Add(CreateItem("Item 11"));
        driver.Tick();

        var afterOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(afterOffset < beforeOffset, "Expected viewport compensation after head trimming.");
        Assert.IsFalse(flow.FollowTail);
    }

    [TestMethod]
    public void DocumentFlow_Can_Render_Mixed_Content_Blocks()
    {
        var table = new Table()
            .Headers("Key", "Value")
            .AddRow("Mode", "Fast");

        var log = new LogControl().MaxHeight(3);
        log.AppendLine("code: Console.WriteLine(\"Hello\")");

        var document = new FlowDocument()
            .AddParagraph("Mixed content item")
            .Add(table)
            .Add(log);

        var flow = new DocumentFlow();
        flow.Items.Add(new DocumentFlowItem
        {
            Content = document,
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 48,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(60, 12));
        driver.Tick();

        var screen = new AnsiTestScreen(60, 12);
        screen.Apply(driver.Backend.GetOutText());
        var rendered = screen.GetText();
        StringAssert.Contains(rendered, "Mixed content item");
        StringAssert.Contains(rendered, "Mode");
        StringAssert.Contains(rendered, "code:");
    }

    [TestMethod]
    public void DocumentFlow_Recomputes_Extent_On_Width_Change()
    {
        var flow = new DocumentFlow();
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().AddParagraph("A long paragraph that wraps more when the viewport width becomes narrower."),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 40,
        });

        flow.Measure(new LayoutConstraints(0, 40, 0, 6));
        flow.Arrange(new Rectangle(0, 0, 40, 6));
        var extentWide = flow.Scroll.ExtentHeight;

        flow.Measure(new LayoutConstraints(0, 20, 0, 6));
        flow.Arrange(new Rectangle(0, 0, 20, 6));
        var extentNarrow = flow.Scroll.ExtentHeight;

        Assert.IsTrue(extentNarrow >= extentWide);
    }

    [TestMethod]
    public void DocumentFlow_Rebuilds_Layouts_When_ItemSpacing_Changes()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
        };

        for (var i = 0; i < 3; i++)
        {
            flow.Items.Add(new DocumentFlowItem
            {
                Content = new FlowDocument().Add(new FixedHeightBlock($"Item {i}", 1)),
                Alignment = DocumentFlowAlignment.Left,
                MaxWidth = 24,
            });
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(30, 8));
        driver.Tick();

        var extentWithNoSpacing = flow.Scroll.ExtentHeight;
        Assert.AreEqual(3, extentWithNoSpacing);

        flow.ItemSpacing = 2;
        driver.Tick();

        var extentWithSpacing = flow.Scroll.ExtentHeight;
        Assert.AreEqual(7, extentWithSpacing, "Expected spacing changes to invalidate cached document layouts.");
    }

    [TestMethod]
    public void DocumentFlow_Rebuilds_Layouts_When_Default_ItemPadding_Changes()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
        };

        for (var i = 0; i < 2; i++)
        {
            flow.Items.Add(new DocumentFlowItem
            {
                Content = new FlowDocument().Add(new FixedHeightBlock($"Item {i}", 1)),
                Alignment = DocumentFlowAlignment.Left,
                MaxWidth = 24,
            });
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(30, 8));
        driver.Tick();

        var extentWithoutPadding = flow.Scroll.ExtentHeight;
        Assert.AreEqual(2, extentWithoutPadding);

        flow.ItemPadding = new Thickness(0, 1, 0, 2);
        driver.Tick();

        var extentWithPadding = flow.Scroll.ExtentHeight;
        Assert.AreEqual(8, extentWithPadding, "Expected default item padding changes to invalidate cached document layouts.");
    }

    [TestMethod]
    public void DocumentFlow_MaxWidthPercent_Limits_Bubble_Width()
    {
        var flow = new DocumentFlow();
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().Add(new StretchProbeBlock()),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidthPercent = 50,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(80, 6));
        driver.Tick();

        var width = flow.EnumerateVisualsDepthFirst().OfType<StretchProbeVisual>().Single().Bounds.Width;
        Assert.AreEqual(40, width);
    }

    [TestMethod]
    public void DocumentFlow_MaxWidth_And_MaxWidthPercent_Use_Most_Restrictive_Constraint()
    {
        var flow = new DocumentFlow();
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().Add(new StretchProbeBlock()),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 24,
            MaxWidthPercent = 80,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(80, 6));
        driver.Tick();

        var width = flow.EnumerateVisualsDepthFirst().OfType<StretchProbeVisual>().Single().Bounds.Width;
        Assert.AreEqual(24, width);
    }

    [TestMethod]
    public void DocumentFlow_Keyboard_Scrolls_With_Arrow_Home_End()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 80; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY);

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Down });
        driver.Tick();
        Assert.IsTrue(flow.Scroll.OffsetY > 0, "Down key should scroll document flow.");

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.End });
        driver.Tick();
        var endOffset = flow.Scroll.OffsetY;
        Assert.IsTrue(endOffset > 0, "End key should jump to the tail.");

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY, "Home key should jump back to top.");
    }

    [TestMethod]
    public void DocumentFlow_MouseWheel_Scrolls_On_Content()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 80; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY);
        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Wheel,
            Button = TerminalMouseButton.Wheel,
            WheelDelta = -120,
            X = 2,
            Y = 2,
        });
        driver.Tick();

        Assert.AreEqual(1, flow.Scroll.OffsetY, "A wheel event should scroll by one row by default regardless of the raw delta magnitude.");
    }

    [TestMethod]
    public void DocumentFlow_UsesConfiguredKeyboardAndWheelScrollSteps()
    {
        var flow = new DocumentFlow
        {
            VerticalScrollStep = 3,
            WheelScrollStep = 5,
        };
        for (var i = 0; i < 80; i++)
        {
            flow.Items.Add(CreateItem($"Item {i}"));
        }

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Down });
        driver.Tick();
        Assert.AreEqual(3, flow.Scroll.OffsetY);

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Wheel,
            Button = TerminalMouseButton.Wheel,
            WheelDelta = -120,
            X = 2,
            Y = 2,
        });
        driver.Tick();
        Assert.AreEqual(5, flow.Scroll.OffsetY, "WheelScrollStep should be measured in rows per wheel event, not multiplied by the backend-specific raw delta.");

        flow.WheelScrollStep = 0;
        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Wheel,
            Button = TerminalMouseButton.Wheel,
            WheelDelta = -1,
            X = 2,
            Y = 2,
        });
        driver.Tick();
        Assert.AreEqual(3, flow.Scroll.OffsetY, "A zero wheel step should fall back to the keyboard step.");
    }

    [TestMethod]
    public void DocumentFlow_Scroll_Updates_Block_Visual_Arrangement()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
        };

        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().Add(new FixedHeightBlock("Scrolling block", 10)),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 30,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 6));
        driver.Tick();

        driver.Backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.Home });
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY);

        var probe = flow.EnumerateVisualsDepthFirst().OfType<ProbeVisual>().Single();
        var yBefore = probe.Bounds.Y;

        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Wheel,
            Button = TerminalMouseButton.Wheel,
            WheelDelta = -1,
            X = 2,
            Y = 2,
        });
        driver.Tick();

        Assert.AreEqual(1, flow.Scroll.OffsetY, "Expected scroll offset to advance.");
        var yAfter = probe.Bounds.Y;
        Assert.AreEqual(yBefore - 1, yAfter, "Expected arranged text visual to move with the scroll offset.");
    }

    [TestMethod]
    public void DocumentFlow_Updates_Extent_When_Content_Collapses()
    {
        var content = new ToggleContent(
            new FixedHeightBlock("Header", 1),
            new FixedHeightBlock("Body", 20));

        var flow = new DocumentFlow();
        flow.Items.Add(new DocumentFlowItem
        {
            Content = content,
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 24,
        });

        flow.Measure(new LayoutConstraints(0, 24, 0, 8));
        flow.Arrange(new Rectangle(0, 0, 24, 8));
        var expandedExtent = flow.Scroll.ExtentHeight;

        content.SetCollapsed(true);
        flow.Items[0] = flow.Items[0] with { Content = content };

        flow.Measure(new LayoutConstraints(0, 24, 0, 8));
        flow.Arrange(new Rectangle(0, 0, 24, 8));
        var collapsedExtent = flow.Scroll.ExtentHeight;

        Assert.IsTrue(collapsedExtent <= expandedExtent);
    }

    [TestMethod]
    public void DocumentFlow_Reflows_When_Visible_Block_Visual_Changes_Size_Without_Content_Version_Change()
    {
        var paragraph = new Paragraph("Short");
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
        };

        flow.Items.Add(new DocumentFlowItem
        {
            Content = new SingleBlockContent(new ExistingVisualBlock(paragraph)),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 12,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(20, 6));
        driver.Tick();

        var initialExtent = flow.Scroll.ExtentHeight;
        Assert.AreEqual(1, initialExtent, "Expected the initial paragraph to fit on a single row.");

        paragraph.Text = "A paragraph that should wrap across multiple rows once the visible block updates.";
        driver.Tick();

        var updatedExtent = flow.Scroll.ExtentHeight;
        Assert.IsTrue(updatedExtent > initialExtent, "Expected DocumentFlow to recompute the extent when a visible block changes its desired height.");
    }

    [TestMethod]
    public void DocumentFlow_Reflows_Before_First_Realization_When_Offscreen_Block_Measures_Differently_After_Attach()
    {
        var probe = new AttachmentSensitiveHeightVisual("Growing block", detachedHeight: 1, attachedHeight: 3);
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
            FollowTail = false,
        };

        for (var i = 0; i < 20; i++)
        {
            flow.Items.Add(new DocumentFlowItem
            {
                Content = new FlowDocument().AddParagraph($"History item {i:00}"),
                Alignment = DocumentFlowAlignment.Stretch,
                Padding = Thickness.Zero,
            });
        }

        flow.Items.Add(new DocumentFlowItem
        {
            Content = new SingleBlockContent(new ExistingVisualBlock(probe)),
            Alignment = DocumentFlowAlignment.Stretch,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(40, 8));
        driver.Tick();
        Assert.AreEqual(0, flow.Scroll.OffsetY);

        flow.ScrollToTail();
        driver.Tick();

        Assert.AreEqual(3, probe.Bounds.Height, "Expected the first realized frame to arrange the offscreen block using its attached desired height.");
    }

    [TestMethod]
    public void DocumentFlow_Reindexes_Visible_FixedVisual_Block_Without_Double_Attaching()
    {
        var sharedVisual = new ProbeVisual("Shared");
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
        };

        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().Add(new ProbeVisual("Before")),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 20,
            Padding = Thickness.Zero,
        });
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().Add(sharedVisual),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 20,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(30, 4));
        driver.Tick();

        Assert.IsNotNull(sharedVisual.Parent);
        Assert.AreEqual(1, flow.EnumerateVisualsDepthFirst().Count(visual => ReferenceEquals(visual, sharedVisual)));

        flow.Items.RemoveAt(0);
        driver.Tick();

        Assert.IsNotNull(sharedVisual.Parent);
        Assert.AreEqual(1, flow.EnumerateVisualsDepthFirst().Count(visual => ReferenceEquals(visual, sharedVisual)));
    }

    [TestMethod]
    public void DocumentFlow_Replacing_Unique_Blocks_Releases_Old_Visuals()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
            FollowTail = false,
        };

        var oldVisuals = ReplaceUniqueBlocks(flow, replacementCount: 100);
        ForceFullCollection();

        Assert.IsFalse(oldVisuals.Any(static weak => weak.TryGetTarget(out _)), "Expected visuals owned only by replaced blocks to become collectible.");
        var diagnostics = flow.GetRecyclePoolDiagnostics();
        Assert.AreEqual(0, diagnostics.VisualCount, "The active replacement should not leave stale unique visuals pooled.");
    }

    [TestMethod]
    public void DocumentFlow_Clearing_Items_Releases_Active_And_Pooled_Visuals()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
            FollowTail = false,
        };

        var oldVisual = AddThenClearUniqueBlock(flow);
        ForceFullCollection();

        Assert.IsFalse(oldVisual.TryGetTarget(out _), "Expected clearing all items to release the removed block visual.");
        var diagnostics = flow.GetRecyclePoolDiagnostics();
        Assert.AreEqual(0, diagnostics.KeyCount);
        Assert.AreEqual(0, diagnostics.VisualCount);
    }

    [TestMethod]
    public void DocumentFlow_RecyclePool_Is_Bounded_After_A_Large_Realized_Peak()
    {
        var reuseKey = new object();
        var document = new FlowDocument();
        for (var index = 0; index < 200; index++)
        {
            document.Add(new ReusableFixedHeightBlock(reuseKey));
        }

        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 0,
            FollowTail = false,
        };
        flow.Items.Add(new DocumentFlowItem
        {
            Content = document,
            Alignment = DocumentFlowAlignment.Stretch,
            Padding = Thickness.Zero,
        });

        Layout(flow, width: 40, height: 220);
        Layout(flow, width: 40, height: 4);

        var diagnostics = flow.GetRecyclePoolDiagnostics();
        Assert.IsGreaterThan(0, diagnostics.VisualCount, "Expected the shrunken viewport to recycle visuals from the previous peak.");
        Assert.IsLessThanOrEqualTo(diagnostics.PerKeyLimit, diagnostics.MaxVisualsPerKey);
        Assert.IsLessThanOrEqualTo(diagnostics.GlobalLimit, diagnostics.VisualCount);
    }

    [TestMethod]
    public void DocumentFlow_Block_Can_Change_Its_Document_And_Scroll_When_It_Is_Attached()
    {
        var flow = new DocumentFlow { ItemPadding = Thickness.Zero, ItemSpacing = 0, FollowTail = false };
        var document = new FlowDocument();
        document.Add(new AttachedActionVisual(() =>
        {
            document.AddParagraph("next");
            flow.ScrollToItem(0);
        }));
        flow.Items.Add(new DocumentFlowItem { Content = document });

        using var app = new LayoutTestApp(flow);

        Assert.AreEqual("next", app.Row(1));
    }

    [TestMethod]
    public void DocumentFlow_Scroll_Measures_No_Hidden_Block()
    {
        // Because of its scroll bar, the flow is arranged with two widths in every frame.
        var measures = 0;
        var flow = new DocumentFlow { ItemPadding = Thickness.Zero, ItemSpacing = 0, FollowTail = false };
        for (var i = 0; i < 200; i++)
        {
            flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().Add(new ProbeBlock($"Entry {i:000}", () => measures++)) });
        }

        using var app = new LayoutTestApp(flow, 40, 8);
        measures = 0;
        flow.Scroll.ScrollBy(0, 1);
        app.Settle();

        Assert.StartsWith("Entry 001", app.Row(0));
        Assert.IsLessThanOrEqualTo(20, measures, "Only the blocks that come into view are measured.");
    }

    [TestMethod]
    public void DocumentFlow_Block_That_Changes_Its_Document_Is_Laid_Out_For_Both_Widths()
    {
        // The flow is arranged with 40 columns, then beside its scroll bar. The block changes the document in the first case, where
        // it also gets another height.
        var flow = new DocumentFlow { ItemPadding = Thickness.Zero, ItemSpacing = 0, FollowTail = false };
        for (var i = 0; i < 20; i++)
        {
            flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().AddParagraph($"Entry {i:00}") });
        }

        var document = new FlowDocument();
        document.Add(new AttachedActionVisual(() => document.AddParagraph("next")) { AttachedHeightIn40Columns = 2 });
        flow.Items.Add(new DocumentFlowItem { Content = document });

        using var app = new LayoutTestApp(flow, 40, 8);
        flow.ScrollToTail();
        app.Settle();

        Assert.AreEqual(22, flow.Scroll.ExtentHeight);
        Assert.StartsWith("next", app.Row(7));
    }

    [TestMethod]
    public void DocumentFlow_Selection_IsExclusive_Across_Paragraph_Blocks()
    {
        var flow = new DocumentFlow
        {
            ItemPadding = Thickness.Zero,
            ItemSpacing = 1,
        };

        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().AddParagraph("first paragraph world"),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 40,
            Padding = Thickness.Zero,
        });
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new FlowDocument().AddParagraph("second paragraph value"),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 40,
            Padding = Thickness.Zero,
        });

        using var driver = new TerminalAppTestDriver(flow, TerminalHostKind.Fullscreen, new TerminalSize(50, 8));
        driver.Tick();

        var firstParagraph = FindRenderedParagraph(flow, "first paragraph world");
        var secondParagraph = FindRenderedParagraph(flow, "second paragraph value");

        DragSelectToken(driver, firstParagraph, "world");
        Assert.IsTrue(firstParagraph.HasSelection);

        DragSelectToken(driver, secondParagraph, "value");
        var firstAfter = FindRenderedParagraph(flow, "first paragraph world");
        var secondAfter = FindRenderedParagraph(flow, "second paragraph value");
        Assert.IsFalse(firstAfter.HasSelection, "Selecting text in a different document flow paragraph should clear previous selections.");
        Assert.IsTrue(secondAfter.HasSelection);
    }

    private static DocumentFlowItem CreateItem(string text)
        => new()
        {
            Content = new FlowDocument().AddParagraph(text),
            Alignment = DocumentFlowAlignment.Left,
            MaxWidth = 34,
        };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference<Visual>> ReplaceUniqueBlocks(DocumentFlow flow, int replacementCount)
    {
        var weakVisuals = new List<WeakReference<Visual>>(replacementCount);
        for (var index = 0; index < replacementCount; index++)
        {
            var block = new CollectibleBlock($"Unique {index}");
            var item = new DocumentFlowItem
            {
                Content = new SingleBlockContent(block),
                Alignment = DocumentFlowAlignment.Stretch,
                Padding = Thickness.Zero,
            };

            if (flow.Items.Count == 0)
            {
                flow.Items.Add(item);
            }
            else
            {
                flow.Items[0] = item;
            }

            Layout(flow, width: 30, height: 4);
            weakVisuals.Add(block.CreatedVisual!);
        }

        flow.Items[0] = new DocumentFlowItem
        {
            Content = new FlowDocument().AddParagraph("Current"),
            Alignment = DocumentFlowAlignment.Stretch,
            Padding = Thickness.Zero,
        };
        Layout(flow, width: 30, height: 4);
        return weakVisuals;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<Visual> AddThenClearUniqueBlock(DocumentFlow flow)
    {
        var block = new CollectibleBlock("Removed");
        flow.Items.Add(new DocumentFlowItem
        {
            Content = new SingleBlockContent(block),
            Alignment = DocumentFlowAlignment.Stretch,
            Padding = Thickness.Zero,
        });
        Layout(flow, width: 30, height: 4);
        var weakVisual = block.CreatedVisual!;

        flow.Items.Clear();
        Layout(flow, width: 30, height: 4);
        return weakVisual;
    }

    private static void Layout(DocumentFlow flow, int width, int height)
    {
        flow.Measure(new LayoutConstraints(0, width, 0, height));
        flow.Arrange(new Rectangle(0, 0, width, height));
    }

    private static void ForceFullCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static Paragraph FindRenderedParagraph(DocumentFlow flow, string text)
    {
        foreach (var paragraph in flow.EnumerateVisualsDepthFirst().OfType<Paragraph>())
        {
            if (string.Equals(paragraph.Text, text, StringComparison.Ordinal))
            {
                return paragraph;
            }
        }

        Assert.Fail($"Could not find rendered paragraph `{text}`.");
        return null!;
    }

    private static void DragSelectToken(TerminalAppTestDriver driver, Paragraph paragraph, string token)
    {
        var text = paragraph.Text ?? string.Empty;
        var start = text.IndexOf(token, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0, $"Token `{token}` was not found in paragraph text.");

        var bounds = paragraph.GetAbsoluteBounds();
        var y = bounds.Y;
        var startX = bounds.X + start;
        var endX = startX + token.Length;

        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Down,
            Button = TerminalMouseButton.Left,
            X = startX,
            Y = y,
        });
        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Drag,
            Button = TerminalMouseButton.Left,
            X = endX,
            Y = y,
        });
        driver.Backend.PushEvent(new TerminalMouseEvent
        {
            Kind = TerminalMouseKind.Up,
            Button = TerminalMouseButton.Left,
            X = endX,
            Y = y,
        });
        driver.Tick();
    }

    private sealed class ProbeBlock(string text, Action? onMeasure = null) : DocumentFlowBlock
    {
        public override Visual CreateVisual() => new ProbeVisual(text, onMeasure: onMeasure);
    }

    private sealed class CollectibleBlock : DocumentFlowBlock
    {
        private readonly string _text;
        private Visual? _visual;

        public CollectibleBlock(string text)
        {
            _text = text;
        }

        public WeakReference<Visual>? CreatedVisual { get; private set; }

        public override Visual CreateVisual()
        {
            _visual ??= new ProbeVisual(_text);
            CreatedVisual ??= new WeakReference<Visual>(_visual);
            return _visual;
        }
    }

    private sealed class ReusableFixedHeightBlock : DocumentFlowBlock
    {
        private readonly object _reuseKey;

        public ReusableFixedHeightBlock(object reuseKey)
        {
            _reuseKey = reuseKey;
        }

        public override object? ReuseKey => _reuseKey;

        public override Visual CreateVisual() => new ProbeVisual("Reusable");

        public override bool TryUpdate(Visual visual) => visual is ProbeVisual;
    }

    private sealed class ProbeVisual : Visual
    {
        private readonly string _text;
        private readonly int _height;
        private readonly Action? _onMeasure;

        public ProbeVisual(string text, int height = 1, Action? onMeasure = null)
        {
            _text = text;
            _height = Math.Max(1, height);
            _onMeasure = onMeasure;
            HorizontalAlignment = Align.Stretch;
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            _onMeasure?.Invoke();
            var width = Math.Max(1, Math.Min(constraints.MaxWidth, TerminalTextUtility.GetWidth(_text.AsSpan())));
            return SizeHints.Fixed(new Size(width, _height));
        }

        protected override void RenderOverride(CellBuffer buffer)
        {
            var rect = Bounds;
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            for (var y = rect.Y; y < rect.Bottom; y++)
            {
                if (_text.Length == 0)
                {
                    continue;
                }

                buffer.WriteText(rect.X, y, _text.AsSpan(), Style.None);
            }
        }
    }

    /// <summary>Runs an action the first time it is attached to an app.</summary>
    private sealed class AttachedActionVisual(Action action) : Visual
    {
        private Action? _action = action;

        public int AttachedHeightIn40Columns { get; init; } = 1;

        protected override void OnAttachedToApp(TerminalApp app)
        {
            var run = _action;
            _action = null;
            run?.Invoke();
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
            => SizeHints.Fixed(new Size(1, Parent is not null && constraints.MaxWidth == 40 ? AttachedHeightIn40Columns : 1));
    }

    private sealed class AttachmentSensitiveHeightVisual : Visual
    {
        private readonly string _text;
        private readonly int _detachedHeight;
        private readonly int _attachedHeight;

        public AttachmentSensitiveHeightVisual(string text, int detachedHeight, int attachedHeight)
        {
            _text = text;
            _detachedHeight = Math.Max(1, detachedHeight);
            _attachedHeight = Math.Max(1, attachedHeight);
            HorizontalAlignment = Align.Stretch;
        }

        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var width = Math.Max(1, Math.Min(constraints.MaxWidth, TerminalTextUtility.GetWidth(_text.AsSpan())));
            var height = Parent is null ? _detachedHeight : _attachedHeight;
            return SizeHints.Fixed(new Size(width, height));
        }

        protected override void RenderOverride(CellBuffer buffer)
        {
            var rect = Bounds;
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                return;
            }

            for (var y = rect.Y; y < rect.Bottom; y++)
            {
                buffer.WriteText(rect.X, y, _text.AsSpan(), Style.None);
            }
        }
    }

    private sealed class FixedHeightBlock : DocumentFlowBlock
    {
        private readonly string _text;
        private readonly int _height;

        public FixedHeightBlock(string text, int height)
        {
            _text = text;
            _height = height;
        }

        public override Visual CreateVisual() => new ProbeVisual(_text, _height);
    }

    private sealed class StretchProbeBlock : DocumentFlowBlock
    {
        public override Visual CreateVisual() => new StretchProbeVisual();
    }

    private sealed class StretchProbeVisual : Visual
    {
        protected override SizeHints MeasureCore(in LayoutConstraints constraints)
        {
            var width = constraints.MaxWidth == LayoutConstants.Infinite ? 1 : Math.Max(1, constraints.MaxWidth);
            return SizeHints.Fixed(new Size(width, 1));
        }
    }

    private sealed class ExistingVisualBlock : DocumentFlowBlock
    {
        private readonly Visual _visual;

        public ExistingVisualBlock(Visual visual)
        {
            _visual = visual;
        }

        public override Visual CreateVisual() => _visual;
    }

    private sealed class SingleBlockContent : IDocumentFlowContent
    {
        private readonly DocumentFlowBlock _block;

        public SingleBlockContent(DocumentFlowBlock block)
        {
            _block = block;
        }

        public int Version => 0;

        public int BlockCount => 1;

        public DocumentFlowBlock GetBlock(int index)
            => index == 0 ? _block : throw new ArgumentOutOfRangeException(nameof(index));
    }

    private sealed class ToggleContent : IDocumentFlowContent
    {
        private readonly DocumentFlowBlock _header;
        private readonly DocumentFlowBlock _body;
        private bool _collapsed;
        private int _version;

        public ToggleContent(DocumentFlowBlock header, DocumentFlowBlock body)
        {
            _header = header;
            _body = body;
        }

        public int Version => _version;

        public int BlockCount => _collapsed ? 1 : 2;

        public DocumentFlowBlock GetBlock(int index)
        {
            if (index == 0)
            {
                return _header;
            }

            if (!_collapsed && index == 1)
            {
                return _body;
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }

        public void SetCollapsed(bool collapsed)
        {
            if (_collapsed == collapsed)
            {
                return;
            }

            _collapsed = collapsed;
            _version++;
        }
    }
}
