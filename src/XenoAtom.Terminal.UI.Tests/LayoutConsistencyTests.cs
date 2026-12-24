// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.DataGrid;
using XenoAtom.Terminal.UI.Scrolling;
using XenoAtom.Terminal.UI.Text;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests that after random changes the screen is the one that a layout from scratch gives.
/// </summary>
[TestClass]
public sealed class LayoutConsistencyTests
{
    private const int Steps = 25;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void MixedControls(int part)
    {
        for (var seed = part * 100; seed < part * 100 + 8; seed++)
        {
            var random = new Random(seed);
            var ui = new MixedUi();
            using var app = new LayoutTestApp(ui.Root, 50, 24);
            for (var step = 0; step < Steps; step++)
            {
                var actions = ui.Change(random);

                // In one part of two, more changes arrive before the layout has settled.
                for (var more = part % 2 == 0 ? random.Next(4) : 0; more > 0; more--)
                {
                    app.Driver.Tick(random.Next(3));
                    actions += ", " + ui.Change(random);
                }

                app.Settle();
                VerifyScreen(app, seed, step, actions);
            }
        }
    }

    [TestMethod]
    public void TreeView_InAScrollViewer()
    {
        var nodes = Enumerable.Range(0, 12).Select(static i =>
        {
            var node = new TreeNode(new TextBlock($"node {i:00}")) { IsExpanded = i % 3 == 0 };
            for (var j = 0; j < 4; j++)
            {
                node.Children.Add(new TreeNode(new TextBlock($"leaf {i:00}.{j} {new string('x', j * 9)}")));
            }

            return node;
        }).ToArray();
        var tree = new TreeView(nodes);
        VerifyControl(new ScrollViewer(tree), random =>
        {
            switch (random.Next(3))
            {
                case 0:
                    tree.Scroll.ScrollBy(random.Next(-3, 4), random.Next(-6, 7));
                    return "scroll";
                case 1:
                    var node = nodes[random.Next(nodes.Length)];
                    node.IsExpanded = !node.IsExpanded;
                    return "expand or collapse";
                default:
                    tree.SelectedIndex = random.Next(0, 20);
                    return "select";
            }
        });
    }

    [TestMethod]
    public void DataGrid_InAScrollViewer()
    {
        var document = new DataGridListDocument<State<string>>();
        document.AddColumn(new DataGridColumnInfo<string>("value", "Value", false, State<string>.Accessor.Value));
        for (var i = 0; i < 40; i++)
        {
            document.AddRow(new State<string>($"value {i:00}"));
        }

        var grid = new DataGridControl { Document = document };
        VerifyControl(new ScrollViewer(grid), random =>
        {
            switch (random.Next(3))
            {
                case 0:
                    grid.Scroll.ScrollBy(0, random.Next(-8, 9));
                    return "scroll";
                case 1:
                    document.Rows[random.Next(40)].Value = random.Next(3) == 0 ? "two\nlines" : $"changed {random.Next(100)}";
                    return "cell value";
                default:
                    grid.SelectedRow = random.Next(0, 40);
                    return "select";
            }
        });
    }

    [TestMethod]
    public void LogControl_WithWrappedText()
    {
        var log = new LogControl().WrapText(true);
        for (var i = 0; i < 30; i++)
        {
            log.AppendLine($"line {i:00} {CreateWords("word", i % 14)}");
        }

        var count = 0;
        VerifyControl(log, random =>
        {
            log.AppendLine($"appended {++count:00} {CreateWords("word", random.Next(0, 14))}");
            return "append";
        });
    }

    [TestMethod]
    public void DocumentFlow_WithWrappedText()
    {
        var flow = new DocumentFlow();
        for (var i = 0; i < 20; i++)
        {
            Add($"Paragraph {i:00}", i % 17);
        }

        var count = 0;
        VerifyControl(flow, random =>
        {
            if (random.Next(2) == 0)
            {
                flow.Scroll.ScrollBy(0, random.Next(-6, 7));
                return "scroll";
            }

            Add($"Added {++count:00}", random.Next(0, 25));
            return "append";
        });

        void Add(string name, int words)
            => flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().AddParagraph($"{name} {CreateWords("word", words)}") });
    }

    [TestMethod]
    [DataRow("ListBox")]
    [DataRow("OptionList")]
    [DataRow("RadioButtonList")]
    [DataRow("SelectionList")]
    public void List_InAScrollViewer(string control)
    {
        var rows = Enumerable.Range(0, 30).Select(static i => CreateRow(i)).ToArray();
        (Visual List, BindableList<string> Items, Action<int> Select) tested;
        switch (control)
        {
            case "ListBox":
                var listBox = new ListBox<string>(rows);
                tested = (listBox, listBox.Items, index => listBox.SelectedIndex = index);
                break;
            case "OptionList":
                var optionList = new OptionList<string>(rows);
                tested = (optionList, optionList.Items, index => optionList.SelectedIndex = index);
                break;
            case "RadioButtonList":
                var radioButtonList = new RadioButtonList<string>(rows);
                tested = (radioButtonList, radioButtonList.Items, index => radioButtonList.SelectedIndex = index);
                break;
            default:
                var selectionList = new SelectionList<string>(rows);
                tested = (selectionList, selectionList.Items, index => selectionList.SelectedIndex = index);
                break;
        }

        var (list, items, select) = tested;
        VerifyScrollable(list, random =>
        {
            switch (random.Next(4))
            {
                case 0:
                    select(random.Next(items.Count));
                    return "select";
                case 1:
                    items.Insert(random.Next(items.Count), CreateRow(random.Next(100)));
                    return "insert";
                case 2 when items.Count > 1:
                    items.RemoveRange(0, random.Next(1, Math.Min(12, items.Count)));
                    return "remove";
                default:
                    items.Add(CreateRow(random.Next(100)));
                    return "add";
            }
        });

        static string CreateRow(int i) => $"row {i:000} {new string('x', i % 60)}";
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TextEditor_InAScrollViewer(bool isCodeEditor)
    {
        TextEditorBase editor = isCodeEditor ? new CodeEditor(CreateLines(30)) : new TextArea(CreateLines(30));
        Action<string> setText = isCodeEditor ? text => ((CodeEditor)editor).Text = text : text => ((TextArea)editor).Text = text;
        VerifyScrollable(editor, random =>
        {
            switch (random.Next(3))
            {
                case 0:
                    editor.CaretIndex = random.Next(editor.TextDocument.CurrentSnapshot.Length + 1);
                    return "caret";
                case 1:
                    editor.WordWrap = !editor.WordWrap;
                    return "wrap";
                default:
                    setText(CreateLines(random.Next(1, 40)));
                    return "text";
            }
        });

        static string CreateLines(int count) => string.Join('\n', Enumerable.Range(0, count).Select(static i => $"line {i:000} {CreateWords("word", i % 17)}"));
    }

    /// <summary>
    /// Verifies a control with a scroll model, below a text that shows the values of the model.
    /// </summary>
    private static void VerifyScrollable(Visual control, Func<Random, string> change)
    {
        var scroll = ((IScrollable)control).Scroll;
        var status = new TextBlock(() => $"{scroll.OffsetX},{scroll.OffsetY} {scroll.ViewportWidth}x{scroll.ViewportHeight} of {scroll.ExtentWidth}x{scroll.ExtentHeight}");
        VerifyControl(new DockLayout().Bottom(status).Content(new ScrollViewer(control)), random =>
        {
            if (random.Next(2) == 0)
            {
                return change(random);
            }

            scroll.ScrollBy(random.Next(-9, 10), random.Next(-9, 10));
            return "scroll";
        });
    }

    private static void VerifyControl(Visual control, Func<Random, string> change)
    {
        const int Seed = 1;
        var random = new Random(Seed);
        var text = new State<string>("text");
        using var app = new LayoutTestApp(new DockLayout().Top(new TextBlock(() => text.Value) { Wrap = true }).Content(control), 46, 16);
        for (var step = 0; step < 150; step++)
        {
            string action;
            switch (random.Next(6))
            {
                case 0:
                    text.Value = CreateWords("text", random.Next(1, 20));
                    action = "text above";
                    break;
                case 1:
                    app.Resize(random.Next(30, 47), random.Next(10, 17));
                    action = "resize";
                    break;
                default:
                    action = change(random);
                    break;
            }

            app.Settle();
            VerifyScreen(app, Seed, step, action);
        }
    }

    private static void VerifyScreen(LayoutTestApp app, int seed, int step, string actions)
    {
        var screen = app.Screen;
        app.LayOutFromScratch();
        Assert.AreEqual(app.Screen, screen, $"Seed {seed}, step {step}, after: {actions}");
    }

    private static string CreateWords(string word, int count) => string.Join(' ', Enumerable.Repeat(word, count));

    private sealed class MixedUi
    {
        private readonly State<string> _title = new("title");
        private readonly State<string> _note = new("note");
        private readonly State<int> _barWidth = new(3);
        private readonly Header _header;
        private readonly StatusBar _status;
        private readonly VStack _rows;
        private readonly ScrollViewer _viewer;
        private readonly ListBox<string> _list;
        private readonly TextArea _area;
        private readonly Border _border;
        private int _count;

        public MixedUi()
        {
            _header = new Header { Left = new TextBlock(() => _title.Value) };
            _status = new StatusBar { LeftText = new TextBlock("status") };
            _rows = new VStack(Enumerable.Range(0, 30).Select(static i => (Visual)new TextBlock($"row {i:000}")).ToArray());
            _viewer = new ScrollViewer(_rows) { MaxHeight = 6 };
            _list = new ListBox<string>(Enumerable.Range(0, 20).Select(static i => $"item {i:000}")) { MaxHeight = 5 };
            _area = new TextArea(string.Join('\n', Enumerable.Range(0, 20).Select(static i => $"line {i:000}"))) { MaxHeight = 4 };
            _border = new Border(new TextBlock(() => _note.Value) { Wrap = true });
            Root = new VStack(
                _header,
                new TextBlock(() => new string('#', _barWidth.Value)),
                _border,
                _viewer,
                new ScrollViewer(_list) { MaxHeight = 5 },
                new ScrollViewer(_area) { MaxHeight = 4 },
                _status);
        }

        public Visual Root { get; }

        public string Change(Random random)
        {
            _count++;
            switch (random.Next(12))
            {
                case 0:
                    _title.Value = new string('t', random.Next(1, 30));
                    return "title";
                case 1:
                    _note.Value = CreateWords("note", random.Next(1, 25));
                    return "wrapped text";
                case 2:
                    _barWidth.Value = random.Next(0, 40);
                    return "bar width";
                case 3:
                    _header.Left = new TextBlock($"header {_count}");
                    return "replace a header slot";
                case 4:
                    _status.LeftText = new TextBlock($"status {_count}");
                    return "replace a status slot";
                case 5:
                    _viewer.VerticalOffset = random.Next(0, 25);
                    return "scroll the viewer";
                case 6:
                    _list.Scroll.ScrollBy(0, random.Next(-5, 6));
                    return "scroll the list";
                case 7:
                    _list.SelectedIndex = random.Next(0, _list.Items.Count);
                    return "select";
                case 8:
                    _rows.Children.Add(new TextBlock($"added {_count}"));
                    return "add a row";
                case 9:
                    if (_rows.Children.Count > 3)
                    {
                        _rows.Children.RemoveAt(random.Next(_rows.Children.Count));
                    }

                    return "remove a row";
                case 10:
                    _area.Scroll.ScrollBy(0, random.Next(-4, 5));
                    return "scroll the text";
                default:
                    _border.IsVisible = !_border.IsVisible;
                    return "toggle visibility";
            }
        }
    }
}
