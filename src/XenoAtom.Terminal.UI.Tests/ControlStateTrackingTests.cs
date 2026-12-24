// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// What a control tells about its state, such as whether it has a selection, can be shown by another visual.
/// </summary>
[TestClass]
public sealed class ControlStateTrackingTests
{
    public static IEnumerable<object[]> SelectionOwners()
    {
        yield return Owner("TextBlock", static () => new TextBlock("Hello world"));
        yield return Owner("Markup", static () => new Markup("Hello [bold]world[/]"));
        yield return Owner("Paragraph", static () => new Paragraph("Hello world"));
        yield return Owner("TextBox", static () => new TextBox("Hello world"));
        yield return Owner("TextArea", static () => new TextArea("Hello world"));
        yield return Owner("CodeEditor", static () => new CodeEditor("Hello world"));
        yield return Owner("LogControl", static () => CreateLog("Hello world"));

        static object[] Owner(string name, Func<Visual> create) => [name, create];
    }

    [TestMethod]
    [DynamicData(nameof(SelectionOwners))]
    public void HasSelection_IsFollowed(string name, Func<Visual> create)
    {
        var control = create();
        var owner = (ISelectionOwner)control;
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"selection={owner.HasSelection}"), control));
        Assert.AreEqual("selection=False", app.Row(0), name);

        SelectWithTheMouse(app, control, 1);
        Assert.AreEqual("selection=True", app.Row(0), name);

        owner.ClearSelection();
        app.Settle();
        Assert.AreEqual("selection=False", app.Row(0), name);
    }

    [TestMethod]
    [DynamicData(nameof(SelectionOwners))]
    public void SelectedText_IsFollowed(string name, Func<Visual> create)
    {
        var control = create();
        var owner = (ISelectionOwner)control;
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => owner.TryCopySelection(out var text) ? text : "none"), control));

        SelectWithTheMouse(app, control, 1);

        Assert.IsTrue(owner.TryCopySelection(out var selected), name);
        Assert.AreEqual(selected.TrimEnd(), app.Row(0), name);
    }

    [TestMethod]
    [DynamicData(nameof(SelectionOwners))]
    public void ControlCreatedByAFactory_KeepsItsSelection(string name, Func<Visual> create)
    {
        var builds = 0;
        Visual? control = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            control = create();
            _ = ((ISelectionOwner)control).HasSelection;
            return control;
        }));

        SelectWithTheMouse(app, control!, 0);

        Assert.AreEqual(1, builds, name);
        Assert.IsTrue(((ISelectionOwner)control!).HasSelection, name);
    }

    [TestMethod]
    public void EditorCreatedByAFactoryWithACaret_KeepsWhatIsTyped()
    {
        var builds = 0;
        CodeEditor? editor = null;
        using var app = new LayoutTestApp(new ComputedVisual(() =>
        {
            builds++;
            editor = new CodeEditor("abcdef") { CaretIndex = 3 };
            return editor;
        }));

        app.App.Focus(editor!);
        app.Driver.Backend.PushEvent(new TerminalTextEvent { Text = "X" });
        app.Settle();

        Assert.AreEqual(1, builds);
        Assert.Contains("abcXdef", app.Row(0));
    }

    [TestMethod]
    public void LogPlacedByAFactoryThatHasReadIt_CanBeSearched()
    {
        var log = CreateLog("hello hello");
        using var app = new LayoutTestApp(new ComputedVisual(() => new VStack($"{log.MatchCount} matches", log)));

        log.Search("hello");
        app.Settle();

        Assert.AreEqual(2, log.MatchCount);
        Assert.Contains("hello hello", app.Row(1));
    }

    [TestMethod]
    [DynamicData(nameof(ControlsWithState))]
    public void ControlRemovedFromAnApp_CanBeShownByAnAppOnAnotherThread(string name, Func<Visual> create)
    {
        var control = create();
        var parent = new VStack(control);
        using var app = new LayoutTestApp(parent);
        parent.Children.Remove(control);
        app.Settle();

        TestThreads.Run(() =>
        {
            using var other = new LayoutTestApp(control);
            Assert.AreSame(other.App, control.App, name);
        });
    }

    public static IEnumerable<object[]> ControlsWithState()
    {
        foreach (var owner in SelectionOwners())
        {
            yield return owner;
        }

        yield return ["DataGridControl", static () => new DataGridControl()];
        yield return ["CommandPalette", static () => new CommandPalette()];
        yield return ["DocumentFlow", static () => CreateFlow(1, static (document, text) => document.AddParagraph(text))];

        // Most of these blocks are measured without being attached.
        yield return ["DocumentFlow of 30 paragraphs", static () => CreateFlow(30, static (document, text) => document.AddParagraph(text))];
        yield return ["DocumentFlow of 30 controls", static () => CreateFlow(30, static (document, text) => document.Add(new TextBlock(text)))];

        static DocumentFlow CreateFlow(int count, Action<FlowDocument, string> addBlock)
        {
            var flow = new DocumentFlow();
            for (var i = 0; i < count; i++)
            {
                var document = new FlowDocument();
                addBlock(document, $"text {i}");
                flow.Items.Add(new DocumentFlowItem { Content = document });
            }

            return flow;
        }
    }

    [TestMethod]
    [DynamicData(nameof(SelectionOwners))]
    public void Selection_IsDrawnWithoutALayout(string name, Func<Visual> create)
    {
        var control = create();
        using var app = new LayoutTestApp(new VStack("header", control));
        app.SendMouse(TerminalMouseKind.Down, control.Bounds.X + 2, 1);
        var before = SelectedStyle();

        app.App.IsFrameDiagnosticsEnabled = true;
        app.SendMouse(TerminalMouseKind.Drag, control.Bounds.X + 6, 1);
        Assert.AreNotEqual(before, SelectedStyle(), $"{name}: the selection is drawn.");
        Assert.AreEqual(0, app.App.DebugOverlayMetrics!.Measure.Calls, $"{name}: calls of Measure.");

        Style SelectedStyle() => app.App.LastRenderBuffer!.GetCell(control.Bounds.X + 4, 1).Style;
    }

    [TestMethod]
    public void CaretOfAnEditor_IsFollowed()
    {
        var editor = new TextArea("Hello world");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"caret={editor.CaretIndex}"), editor));
        app.App.Focus(editor);
        editor.CaretIndex = 3;
        app.Settle();
        Assert.AreEqual("caret=3", app.Row(0));

        app.SendKey(TerminalKey.Right);
        Assert.AreEqual("caret=4", app.Row(0));
    }

    [TestMethod]
    public void CaretSetByAnUpdate_CanBeMovedByTheUser()
    {
        var editor = new CodeEditor("abcdef");
        var request = new State<int>(0);
        using var app = new LayoutTestApp(new VStack(new TextBlock("updater").Update(_ => editor.CaretIndex = request.Value), editor));
        app.App.Focus(editor);

        request.Value = 2;
        app.Settle();
        app.SendKey(TerminalKey.Right);

        Assert.AreEqual(3, editor.CaretIndex);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateThatSetsTheCaretWhereItIs_Settles(bool isCodeEditor)
    {
        TextEditorBase editor = isCodeEditor ? new CodeEditor("abcdef") : new TextBox("abcdef");
        var runs = 0;
        var updater = new TextBlock("updater").Update(_ =>
        {
            runs++;
            if (!editor.HasSelection)
            {
                editor.CaretIndex = 2;
            }
        });
        using var app = new LayoutTestApp(new VStack(updater, editor));

        Assert.IsLessThanOrEqualTo(2, runs);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StateReadByAnApp_IsNotChangedByAnotherThread(bool isLog)
    {
        var log = CreateLog("hello hello");
        var editor = new TextBox("hello hello");
        editor.Measure(new Size(20, 1));
        using var app = new LayoutTestApp(new TextBlock(() => $"{log.MatchCount} {editor.CaretIndex}"));

        TestThreads.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            if (isLog)
            {
                log.Search("hello");
            }
            else
            {
                editor.CaretIndex = 3;
            }
        }));

        Assert.AreEqual(0, log.MatchCount);
        Assert.IsNull(log.SearchText);
        Assert.AreEqual(0, editor.CaretIndex);
    }

    [TestMethod]
    public void LogShownByAnApp_IsNotChangedByAnotherThread()
    {
        var log = CreateLog("hello hello");
        log.Search("hello");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{log.HasSelection} {log.MatchCount}"), log));
        SelectWithTheMouse(app, log, 1);
        var options = log.SearchOptions;

        TestThreads.Run(() =>
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => ((ISelectionOwner)log).ClearSelection());
            Assert.ThrowsExactly<InvalidOperationException>(() => log.SearchOptions = options);
        });

        Assert.IsTrue(log.HasSelection);
        Assert.AreEqual(2, log.MatchCount);
    }

    [TestMethod]
    public void MatchesOfALog_AreFollowed()
    {
        var log = CreateLog("one", "two", "one");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"match {log.ActiveMatchIndex + 1} of {log.MatchCount}"), log));
        Assert.AreEqual("match 0 of 0", app.Row(0));

        log.Search("one");
        app.Settle();
        Assert.AreEqual("match 1 of 2", app.Row(0));

        log.GoToNextMatch();
        app.Settle();
        Assert.AreEqual("match 2 of 2", app.Row(0));

        log.AppendLine("one more");
        app.Settle();
        Assert.AreEqual("match 1 of 3", app.Row(0));
    }

    [TestMethod]
    public void MatchesOfALog_FollowEveryPropertyOfTheSearch()
    {
        var log = CreateLog("one two One", "someone");
        using var app = new LayoutTestApp(new VStack(new TextBlock(() => $"{log.MatchCount} matches"), log));

        Check(3, () => log.SearchText = "one");
        Check(2, () => log.SearchCaseSensitive = true);
        Check(1, () => log.SearchWholeWord = true);
        Check(0, () => log.SearchText = "o.e|two");
        Check(2, () => log.SearchRegex = true);
        Check(3, () => log.SearchOptions = LogSearchOptions.Regex | LogSearchOptions.WholeWord);
        Check(0, () => log.SearchText = null);

        void Check(int expected, Action change)
        {
            change();
            Assert.AreEqual(expected, log.MatchCount);
            app.Settle();
            Assert.AreEqual($"{expected} matches", app.Row(0));
        }
    }

    [TestMethod]
    public void UpdateThatSearchesWhatIsNotThere_Settles()
    {
        var log = CreateLog("one");
        var runs = 0;
        var updater = new TextBlock("updater").Update(_ =>
        {
            runs++;
            if (log.MatchCount == 0)
            {
                log.Search("missing");
            }
        });
        using var app = new LayoutTestApp(new VStack(updater, log));

        Assert.IsLessThanOrEqualTo(2, runs);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateThatGoesToTheOnlyMatch_Settles(bool isNext)
    {
        var log = CreateLog("one");
        log.Search("one");
        var runs = 0;
        var updater = new TextBlock("updater").Update(_ =>
        {
            runs++;
            if (log.MatchCount == 1)
            {
                (isNext ? (Action)log.GoToNextMatch : log.GoToPreviousMatch)();
            }
        });
        using var app = new LayoutTestApp(new VStack(updater, log));

        Assert.IsLessThanOrEqualTo(2, runs);
    }

    [TestMethod]
    [DynamicData(nameof(Commands))]
    public void Command_DoesNotSubscribeItsCaller(string name, Visual control, Action command)
    {
        using var app = new LayoutTestApp(control);
        using var scope = BindingManager.Current.StartTracking();

        command();

        Assert.IsEmpty(scope.Reads, name + ": " + string.Join(", ", scope.Reads.Select(static read => read.Accessor.Name)));
    }

    public static IEnumerable<object[]> Commands()
    {
        foreach (var (name, command) in new (string, Action<CodeEditor>)[]
        {
            ("GoToLine", static editor => editor.GoToLine(2)),
            ("GoToLine with a column", static editor => editor.GoToLine(2, 2)),
            ("GoToColumn", static editor => editor.GoToColumn(2)),
            ("GoToPosition", static editor => editor.GoToPosition(2)),
            ("SetLineVisual", static editor => editor.SetLineVisual(1, new TextBlock("line"))),
            ("Undo", static editor => editor.Undo()),
            ("Redo", static editor => editor.Redo()),
            ("ClearUndoHistory", static editor => editor.ClearUndoHistory()),
            ("OpenFind", static editor => editor.OpenFind()),
            ("OpenReplace", static editor => editor.OpenReplace("def")),
            ("OpenGoToLine", static editor => editor.OpenGoToLine()),
        })
        {
            var editor = new CodeEditor("abc\ndef\nghi");
            yield return ["CodeEditor." + name, editor, () => command(editor)];
        }

        foreach (var (name, command) in new (string, Action<LogControl>)[]
        {
            ("AppendLine", static log => log.AppendLine("one")),
            ("AppendMarkupLine", static log => log.AppendMarkupLine("[bold]one[/]")),
            ("ScrollToTail", static log => log.ScrollToTail()),
            ("Search", static log => log.Search("two")),
            ("GoToNextMatch", static log => log.GoToNextMatch()),
            ("GoToPreviousMatch", static log => log.GoToPreviousMatch()),
            ("OpenSearch", static log => log.OpenSearch()),
            ("CloseSearch", static log => log.CloseSearch()),
            ("Clear", static log => log.Clear()),
        })
        {
            var log = CreateLog("one two one");
            log.Search("one");
            yield return ["LogControl." + name, log, () => command(log)];
        }

        foreach (var (name, command) in new (string, Action<PromptEditor>)[]
        {
            ("Accept", static prompt => prompt.Accept()),
            ("Cancel", static prompt => prompt.Cancel()),
            ("InsertNewLine", static prompt => prompt.InsertNewLine()),
        })
        {
            var prompt = new PromptEditor("abc");
            yield return ["PromptEditor." + name, prompt, () => command(prompt)];
        }

        var flow = new DocumentFlow();
        for (var i = 0; i < 30; i++)
        {
            flow.Items.Add(new DocumentFlowItem { Content = new FlowDocument().AddParagraph($"item {i}") });
        }

        yield return ["DocumentFlow.ScrollToItem", flow, () => flow.ScrollToItem(20)];
    }

    [TestMethod]
    public void LogScrolledToItsTailByAnUpdate_KeepsALaterSelection()
    {
        var scroll = new State<bool>(false);
        var log = CreateLog("Hello world");
        log.FollowTail = false;
        var updater = new TextBlock("updater").Update(_ =>
        {
            if (scroll.Value)
            {
                log.ScrollToTail();
            }
        });
        using var app = new LayoutTestApp(new VStack(updater, log));

        scroll.Value = true;
        app.Settle();
        SelectWithTheMouse(app, log, 1);

        Assert.IsTrue(log.HasSelection);
    }

    [TestMethod]
    [DataRow("plain")]
    [DataRow("empty")]
    [DataRow("runs")]
    [DataRow("markup")]
    public void LineAppendedByAnUpdate_IsAppendedOnce(string kind)
    {
        var trigger = new State<int>(0);
        var log = CreateLog(Enumerable.Range(0, 20).Select(static i => $"line {i}").ToArray());
        log.Search("line");
        var runs = 0;
        var updater = new TextBlock("updater").Update(_ =>
        {
            if (trigger.Value == 0)
            {
                return;
            }

            runs++;
            switch (kind)
            {
                case "plain": log.AppendLine("appended line"); break;
                case "empty": log.AppendLine(string.Empty); break;
                case "runs": log.AppendLine("appended line", [new StyledRun(0, 8, Style.None | TextStyle.Bold)]); break;
                case "markup": log.AppendMarkupLine("[bold]appended[/] line"); break;
            }
        });
        using var app = new LayoutTestApp(new DockLayout().Top(updater).Content(log), height: 6);

        trigger.Value = 1;
        app.Settle();
        Assert.AreEqual(1, runs, "Runs of the update.");
        Assert.AreEqual(kind == "empty" ? string.Empty : "appended line", GetText(app.Row(5)), "The log follows its tail.");

        log.Clear();
        app.Settle();
        Assert.AreEqual(1, runs, "Runs of the update after another change of the log.");

        log.Style(Theme.DefaultLight);
        app.Settle();
        Assert.AreEqual(1, runs, "Runs of the update after a change of the theme.");
    }

    [TestMethod]
    public void LogClearedByAnUpdate_KeepsLaterLines()
    {
        var trigger = new State<int>(0);
        var log = CreateLog("before");
        var updater = new TextBlock("updater").Update(_ =>
        {
            if (trigger.Value > 0)
            {
                log.Clear();
            }
        });
        using var app = new LayoutTestApp(new DockLayout().Top(updater).Content(log));

        trigger.Value = 1;
        app.Settle();
        Assert.AreEqual(0, log.Count);

        log.AppendLine("after");
        app.Settle();
        Assert.AreEqual(1, log.Count);
    }

    [TestMethod]
    public void EmptyLines_CountForTheCapacityOfALog()
    {
        var log = new LogControl { MaxCapacity = 2 };
        log.AppendLine("first");
        log.AppendLine(string.Empty);
        log.AppendLine(string.Empty);
        Assert.AreEqual(2, log.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void QueryOfACommandPalette_CanBeSetByAnUpdate(bool isComputedProperty)
    {
        var query = new State<string?>("Al");
        var palette = new CommandPalette();
        foreach (var name in new[] { "Alpha", "Beta" })
        {
            palette.AddCommand(new Command { Id = name, LabelMarkup = name, Presentation = CommandPresentation.CommandPalette, Execute = _ => { } });
        }

        if (isComputedProperty)
        {
            palette.QueryText(() => query.Value);
        }
        else
        {
            palette.Update(p => p.QueryText = query.Value);
        }

        using var app = new LayoutTestApp(palette);
        StringAssert.Contains(app.Screen, "Alpha");
        Assert.IsFalse(app.Screen.Contains("Beta"), app.Screen);

        query.Value = "Be";
        app.Settle();
        StringAssert.Contains(app.Screen, "Beta");
        Assert.IsFalse(app.Screen.Contains("Alpha"), app.Screen);

        app.Driver.Backend.PushEvent(new TerminalTextEvent { Text = "x" });
        app.Settle();
        Assert.AreEqual("Bex", palette.QueryText, "The update does not take back what the user types.");
    }

    private static void SelectWithTheMouse(LayoutTestApp app, Visual control, int y)
    {
        // The margin of a code editor comes before its text.
        var x = control.Bounds.X + (control is CodeEditor ? 5 : 2);
        app.SendMouse(TerminalMouseKind.Down, x, y);
        app.SendMouse(TerminalMouseKind.Drag, x + 5, y);
        app.SendMouse(TerminalMouseKind.Up, x + 5, y);
    }

    private static string GetText(string row) => string.Concat(row.Where(static c => c == ' ' || char.IsAsciiLetterOrDigit(c))).Trim();

    private static LogControl CreateLog(params string[] lines)
    {
        var log = new LogControl();
        foreach (var line in lines)
        {
            log.AppendLine(line);
        }

        return log;
    }
}
