---
title: Terminal User Guide
---

# Terminal User Guide

XenoAtom.Terminal.UI is a modern retained-mode terminal UI framework built on top of XenoAtom.Terminal.
It supports both:

- Inline widgets that render as part of normal terminal output (`Terminal.Write`, `Terminal.Live`)
- Fullscreen applications (alternate screen, focus navigation with configurable tab stops, routed input, dialogs, etc.)

This guide documents the concepts, features, and controls of the library, including interactive controls such as
`DataGridControl` with sorting, filtering, search, resizing, inline editing, and direct cell activation for toggle/action cells,
and `TabControl` with closable, overflow-aware, reorderable tab headers.

![Fullscreen demo screenshot](../img/fullscreen.png){.terminal}

## Requirements (.NET 10 / C# 14)

XenoAtom.Terminal.UI targets `net10.0` and requires the .NET 10 SDK (C# 14).

Rationale: the library integrates into `XenoAtom.Terminal` using **C# 14 extension members**, so the hosting APIs are
available as `Terminal.Write(...)`, `Terminal.Live(...)`, and `Terminal.Run(...)` on the `Terminal` type coming from
the `XenoAtom.Terminal` package.

## Quick start

- [Getting Started](getting-started.md)

## Ecosystem

Terminal.UI is built on:

- [XenoAtom.Terminal](terminal.md) - terminal I/O, input events, hosting (inline + fullscreen)
- [XenoAtom.Ansi](ansi.md) - ANSI/VT primitives and markup used by the `Markup` control and parsers

See also:

- [Ecosystem & Foundations](foundations.md)

## Hosting & integration

- [Hosting](hosting.md) (inline vs fullscreen, update loops, several apps on several threads)
- [Async & Await](async-await.md) (dispatcher context, async host updates, app-run ownership and thread-affinity guidance)
- [Prompts](prompts.md) (inline prompts built on top of `Terminal.Live`)
- [Testing](testing.md) (`TerminalAppDriver`: frame-by-frame runs, input injection, `TimeProvider`, reading the rendered screen)

## Core concepts

- [Visual Tree](visual-tree.md) (Visuals, fluent API, dynamic composition)
- [Binding](binding.md) (`State<T>`, pure-read bindable properties, push bindings, computed visual configuration)
- [Data Templating](data-templating.md) (DataTemplates, DataPresenter<T>, item templates)
- [Culture](culture.md) (culture-aware value formatting)
- [Layout](layout.md) (layout protocol, alignment, margin/padding)
- [Input](input.md) (keyboard/mouse, focus scopes, overlay focus restore, routed events, capture)
- [Commands](commands.md) (commands, typed names, key sequences, key hints with CommandBar)
- [Styling](styling.md) (Theme, styles, environment, brushes/gradients)
- [Rendering](rendering.md) (cell buffer, diff renderer, performance)
- [Image](controls/image.md) (optional terminal graphics control for fullscreen, inline/live, and one-shot flow output)
- [Scrolling](scrolling.md) (ScrollViewer, scroll models, scrollbars)
- [Text Editing](text-editing.md) (TextBox/TextArea/CodeEditor/PromptEditor/MaskedInput and the text subsystem)
- [Undo/Redo](undo-redo.md) (undo/redo for text editors)
- [Markup](markup.md) (markup syntax, semantic tokens, `MarkupTextParser`)
- [Overlays](controls/dialog.md) (dialogs, popups, backdrops, tooltips, toasts)
- [Nerd Font icons](controls/nerdfont.md) (generated `Rune` helpers for official Nerd Fonts glyphs)
- [Debugging](debugging.md) (debug overlay, performance metrics, frame diagnostics and reading the rendered frame from code)

## Controls reference

- [Controls Reference](controls/readme.md)
- [CodeEditor](controls/codeeditor.md) (code-oriented editor with line numbers, pluggable margins, retained line visuals, and syntax highlighting)
- [MarkdownControl](controls/markdowncontrol.md) (Markdig-powered document rendering with configurable fenced-code rendering)
- [NerdFont](controls/nerdfont.md) (generated icon helpers for use with text controls)
- [Image](controls/image.md) (optional terminal graphics package)

## Samples

The `samples` folder contains end-to-end demos:

- [Demos](demos.md) (screenshots, videos, and GitHub links)
- `samples/FullscreenDemo`: fullscreen UI showcase.
- `samples/ControlsDemo`: catalog-style demo.
- `samples/InlineLiveDemo`: inline/live example (interactive), including one-shot image output.

## Specs and design notes

The `site/docs/specs` folder contains deeper design documents and implementation notes used during development:

- [Layout Protocol Specs](specs/layout_protocol_specs.md)
- [Code Editor Specs](specs/code_editor_specs.md)
- [Text Editor Specs](specs/text_editor_specs.md)
- [UI Loop & Frame Pacing Specs](specs/ui_loop_specs.md)
- [Specs Index](specs/specs.md)
- [Original Specs](specs/original_specs.md)

### Designer metadata

`XenoAtom.Terminal.UI.Design.DesignerControlCatalog.Find` exposes generated metadata for built-in visuals, including supported generic constructions. A descriptor can provide a default factory, editable properties, and conventional child attachment operations. Complex composition such as grid cells, tabs, trees, and document items uses the corresponding control APIs. Typed value access avoids boxing through `DesignerProperty<T>`. The catalog uses generated code and direct type references rather than reflection. Calling `Find` can retain all registered controls and their factories in trimmed applications.
