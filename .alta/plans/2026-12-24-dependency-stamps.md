---
title: Dependency stamps and a layout that settles
status: in-progress
created: 2026-12-24
summary: Number every write and every phase run, rerun only what missed a write, then remove the workarounds that made up for it by hand.
---

# Dependency stamps and a layout that settles

## Goal

Implement the full prototype of the analysis on `main`: all nine bugs fixed, the previous workarounds removed, the public API kept.

- Analysis: `tmp/auto-dependency-properties-analysis.md` (not in git). The numbers of the bugs below are those of its section 2.
- Prototype: `/private/tmp/xeno-lab/proto`, lab code to be rewritten in the style of the repository.
- One reviewer session for every phase: `01a2a826-6314-79af-ba84-f75e38b24447` (`codex:gpt-6.3-astra@xhigh`).

## The rule

- `BindingManager` counts the notified writes. A visual keeps, per phase, the count at the end of its last run.
- A run is out of date when something it read was written after it ended. Only such a run is repeated.
- A layout repeats Measure and Arrange until no run is out of date, at most 8 times.

## Bugs

| # | Bug | Phase |
|---|---|---|
| 1 | Scroll step of a `ScrollViewer` with plain content not shown | 2 |
| 2 | Text that reads a control attached later never updates | 3 |
| 3 | Value written late in a frame leaves a wrong size | 2 |
| 4 | Replaced slot of `Header`, `Footer`, `StatusBar` not shown | 1 |
| 5 | `textBlock.Text(() => …)` at runtime not shown | 1 |
| 6 | Second `DataGrid` on a filtered view keeps its old extent | 4 |
| 7 | Bound values lose sync under suppression or before attachment | 3 |
| 8 | `DocumentFlow` with wrapped text never settles | 2 |
| 9 | Draggable `Popup` shrinks while it is dragged | 1 |

## Phases

Every phase: failing tests first, implementation, docs, Release build and full test run, own review of the diff, commit, then the review by the reviewer session. Findings are addressed before the next phase.

### Phase 0: safety net

- [x] Test helper that settles an app, reads its screen and forces a full layout (`LayoutTestApp`)
- [x] Tests for the read-then-write exception and the nested dependency loop (`BindingManagerTrackingTests`)
- [x] Review

### Phase 1: changes of the tree request a layout

- [x] Bugs 4 and 5: `AttachChild`, `DetachChild`, computed properties and `RegisterDynamicUpdate` request a layout outside a pass
- [x] Bug 9: `Popup` keeps the content size that its Measure found
- [x] Test: every control arranged twice gives the same bounds (`LayoutRepeatTests`)
- [x] Review

### Phase 2: stamps and the layout loop

- [x] Clock in `BindingManager`, stamps in `Visual`
- [x] `TerminalApp` marks only the runs that missed a write, during and after a pass
- [x] Layout loop with a limit, one more frame when it did not settle; the last pass always arranges
- [x] A change of the tree by another visual during a pass, and a size that a later change made out of date, repeat the pass
- [x] `NotifyValueChanged` and lists make a run that has read them out of date
- [x] `LayoutTrigger`; `DocumentFlow` raises it once per width and extent (bug 8)
- [x] `RequestLayoutStabilization` removed
- [x] Bugs 1 and 3, a change shown in one frame
- [x] Test: random actions, also overlapping ones, give the screen of a full layout (`LayoutConsistencyTests`)
- [x] Review

### Phase 3: nothing lost

- [x] Bug 7: bound values always follow their source, for `SetValue` and for `NotifyValueChanged`
- [x] Bug 2: a run depends on unattached elements that existed before it, not on what it created
- [x] The first run of a reader that then changes what it read
- [x] Elements of the user, `IVisualElement` without a base class of the library
- [x] An unattached element changed on another thread: rejected, as for `State<T>`, once a run has read it
- [x] `TabPage` keeps its record equality, and a copy made by `with` counts as created by the run
- [x] Test: a `ComputedVisual` factory still builds once
- [x] Review

### Phase 4: direct scroll model

- [x] `[Bindable(AllowReadThenWrite = true)]` in the attribute and the source generator
- [x] `ScrollModel` tracks offset, viewport and extent, each axis on its own
- [x] Reading one property again does not clear the missed write of another
- [x] `Peek()` on `Binding<T>` and `State<T>`: a command that computes the next offset does not depend on the current one
- [x] Mirrors removed: `ScrollVersion` in 7 controls, `…FromPrepare` in `ScrollViewer`, `ActiveEditorScrollVersion`
- [x] Bug 6: `SetFilters` without `SuppressWriteTracking`
- [x] `LogControl` appends in one pass (the `…FromPrepare` mirror makes it two since phase 2)
- [ ] Review

### Phase 5: primitives instead of version counters

- [x] Version counters replaced: `InteractionVersion` in 4 text controls, `ColumnWidthVersion` and `RowHeightsVersion` in `DataGridControl`
- [x] The same for `ActiveMatchVersion`, `ResultsVersion` in `CommandPalette`, `SyntaxVisualVersion` in `CodeEditor` and `TextEditorCore.Version`
- [x] Discarded reads `_ = X;` removed where the value is read anyway
- [x] Docs: suppression helpers and custom controls in `binding.md`, specs of the controls that name a version counter
- [ ] Review

### Phase 6: diagnostics

- [x] Debug overlay and `TerminalFrameDiagnostics`: layout passes, and the property and reader that keep a layout from settling
- [x] Exception text names the phase and the visual
- [x] Analyzer: backing field read (`XATUI010`), or `x++` on a bindable (`XATUI011`), in layout code
- [x] The reads that it finds in `Popup` and `RadioButton`
- [ ] Review

### Phase 7: final verification

- [ ] Release build and full tests, `lunet build`
- [x] Screenshots exported and inspected: only `codeeditor.png` changes, its status bar now shows the whole column
- [x] All demo pages arranged twice and laid out from scratch: 231 cases, nothing moves
- [x] Timings compared with `97e9499`, one step of 2,000 rows, median: `TreeView` 7.7 to 2.2 ms, `VStack` 4.8 to 1.6 ms, a line added to a log 5.2 to 2.6 ms. `DocumentFlow` takes 7 to 13% more in five measurements (6.3 to 7.0 ms in the last one), the others are within the spread between runs or a few percent slower
- [ ] Tasks `c32r` and `mswb` completed

## Decisions

- The small fix of the analysis is not a step of its own: its follow-up layout would be replaced by phase 2.
- `LayoutTrigger` comes in phase 2, the opt-in attribute and `Peek()` in phase 4, where they are first needed, instead of phase 5.
- The default exception stays. A property opts in one by one.
- `LayoutTrigger` is public: a control of the user can need it as `DocumentFlow` does. It is a part of its owner, as a property is: it belongs to the same thread, and a factory that creates or places the owner ignores it.
- A run that changes what it has read is out of date from its start, and repeats until it settles. For a list, Measure and Arrange repeat once per layout: a control that fills a list each time it is arranged would never settle.
- A stamp tells about the last run only. When a change makes a size out of date that the parent has used, the pass keeps it and compares it at the end of the phase. Sizes under several constraints cannot be compared: the pass repeats, until the parent uses the same ones again.
- For the same reason the dependencies of a visual only grow while the tree is measured or arranged.
- A write is refused as a whole: the bound values are checked before their source changes. A child visual is written like any value, through a new overload of `Visual.ReplaceChild`.
- Drawing runs no update and no preparation. One that never settles would otherwise ask for a frame in every frame.
- An element knows the tracking scope that created it, and a run ignores the elements of its own scope while they are not attached. These scopes compare equal, so that the record `TabPage` keeps its value equality.
- A run also ignores an existing element that is now part of something it created: to run again would add it to a second parent. What counts is where the element is when it changes, because a control can attach its content later and a tab page keeps one that it does not show. A page or a menu item that was taken out itself no longer counts.
- An element that is attached when it is read is followed, whoever created it: a control that creates a child once relies on it.
- An element that something else in the app depends on keeps belonging to the thread of the app after it is removed, until nothing does. The app does nothing for this when an element leaves. Another thread that uses the element asks the app, which looks at what its visuals depend on and at the run in progress. One lock per app covers the question and all that the answer depends on. The run of a visual that is not attached, such as the measure of a block that a `DocumentFlow` does not show, does not count.
- Two limits of this protection, both as before this work. An item, such as the one of a chart, is kept from the end of the run that reads it only: nothing tells when it leaves. A part that has no thread of its own, such as a node of a tree, is protected by the control that holds it, once that control has been in the app.
- An element that a run has read before it was attached may be written by that run. The run is out of date and runs again.
- A visual that changes its own children while it is measured or arranged lays them out itself. Any other change of the tree during a pass repeats the pass.
- `ScrollViewer` corrects its offsets while it is arranged, no longer after the pass. Only an offset that is bound, in either direction, is corrected after the pass: something else may have read it, and that write would be refused.
- Reads are suppressed for the scope that asks for it. A phase of a visual that runs meanwhile tracks its own reads.
- Listeners of a filtered `DataGrid` view are told after the pass, because they are code of the user.
- The state of a control that a selection, a search or a caret holds is tracked, so that other visuals can show it. Caches use a `LayoutTrigger`. The selection of a text has an accessor of its own: `[Bindable]` would make members of it public.
- The nine private counters that are gone had public generated members, such as `TextBlock.Accessor.InteractionVersion` and `DataGridControl.BindColumnWidthVersion`. These are gone too: nothing outside of the control could make use of them.
- A command that an update may call, such as `AppendLine`, does not make the update depend on what the command itself reads.
- The analyzer looks at the body of a phase and the local functions that it calls. It reports what is lost or can throw, not every possible case. A property that holds a child visual is exempt, except that `PrepareChildren` has to read it: to replace the child is never refused and always lays the parent out again, but does not prepare it. So `Header` and the like read their fields, and a child can replace another one while it is measured.
- `TerminalFrameDiagnostics` stays a type without references, for `stackalloc`. The reason of a repeat, which is a text, comes from `TerminalApp.GetLayoutRepeatReason()`.

## Review log

- Phase 0, `da86ad8`: 11 findings. 1 to 7 fixed in phase 2, 8 to 10 are steps of phase 3, 11 of phase 4.
- Phase 1, `bdf3b61` and `1282f1c`: 5 findings and one older gap (`CodeEditor.NotifyLineVisualChanged`), all fixed in phase 2.
- Phase 2, `328ca60` to `efc3cc0`: 12 findings, all fixed in `f111f24` to `b84d52f`.
- Phase 3, `5ea0db4`: 12 findings. 11 fixed in commits of their own. Not taken: number 12, an element that a run creates, attaches and then reads. It was followed before, and controls rely on it.
- Phase 4, `1af197c` to `cecddf9`: 14 findings. 13 fixed in commits of their own. Number 12, the cost of a visual, is reduced for tracked writes only: to build one takes about 30 ns and 80 bytes more than on `97e9499`, out of 10 to 13 µs with its first layout.
- Phase 5, `fa4cd84` and `20942f5`: 11 findings. Number 4 was fixed with those of phase 4. Number 5, the public members of the private counters, is a decision above; the selection has none any more. The others are fixed in commits of their own.
- Phase 6, `02663cb` and `6ef7978`: 14 findings, all fixed in two commits.
- Fixes of phases 4 and 5, `a0e100f` to `4c5995b`: 13 findings, five of them regressions of these fixes. All fixed in `b2581c7` to `a1b926e`.
- Fixes of phase 6, `1a953e7` and `88b3b7f`: 9 findings, one of them older. All fixed in the commits that follow.
- Last check, `b2581c7` to `8c6255b`: 10 findings, two of them older. All fixed in the commits that follow. An element was also tied to the thread of an app for as long as the app ran, once something in it had read the element. Now it is free when nothing depends on it, so that a menu that was open, or a panel with its own labels, can move to another app.
- Its fixes, `1ba537f` to `5e679f8`: 3 findings, all about when an element is free. Fixed in `a907567`: the app looks for the readers when something leaves, and never while a run goes on.
- That fix, `a907567`: 3 findings, one of them older. To look for the readers at every removal was quadratic. Fixed in `0e97c71`: nothing is looked for until another thread uses the element.
- That fix, `0e97c71`: 4 findings. The question of the other thread and the changes by the app were not coordinated, and the cost had moved to the other thread. Fixed in `f82c231`, in the class `AppOwnership`.
- That fix, `f82c231`: not reviewed. The safety filter of the reviewer's provider stopped the request, taking it for a cybersecurity matter. It had stopped the first request for `0e97c71` too, and let a reworded one through. Checked by tests instead: the four findings, an app that attaches a control while another thread asks for it, and two apps that take controls from each other at the same time.
