// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using XenoAtom.Terminal.UI.SourceGen;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests the warnings about reads and writes of bindable properties in the phases of a visual.
/// </summary>
[TestClass]
public sealed class LayoutCodeAnalyzerTests
{
    private const string BackingFieldRead = "XATUI010";
    private const string ReadThenWrite = "XATUI011";

    [TestMethod]
    [DataRow("return SizeHints.Fixed(new Size(_count, 1));")]
    [DataRow("if (_title is null) { return default; } return default;")]
    [DataRow("return Fit(); SizeHints Fit() => SizeHints.Fixed(new Size(_count, 1));")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { _ = Count; } return SizeHints.Fixed(new Size(_count, 1));")]
    public async Task BackingFieldReadInMeasure_IsReported(string body) => await VerifyMeasureAsync(body, BackingFieldRead);

    [TestMethod]
    [DataRow("return SizeHints.Fixed(new Size(Count, 1));")]
    [DataRow("_ = Count; return SizeHints.Fixed(new Size(_count, 1));")]
    [DataRow("_count = 1; return default;")]
    [DataRow("_plain = _plain + 1; return default;")]
    [DataRow("_ = nameof(_count); return default;")]
    [DataRow("Later(() => _count.ToString()); return default;")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { _plain = _count; } return default;")]
    [DataRow("using var scope = BindingManager.Current.SuppressReadTracking(); _plain = _count; return default;")]
    public async Task OtherReadInMeasure_IsNotReported(string body) => await VerifyMeasureAsync(body);

    [TestMethod]
    [DataRow("Count++;")]
    [DataRow("--Count;")]
    [DataRow("Count += 2;")]
    [DataRow("Title ??= \"none\";")]
    [DataRow("Count = Math.Clamp(Count, 0, 10);")]
    [DataRow("_state.Value++;")]
    [DataRow("_state.Value = _state.Value + 1;")]
    public async Task ReadThenWriteInMeasure_IsReported(string statement) => await VerifyMeasureAsync($"{statement} return default;", ReadThenWrite);

    [TestMethod]
    [DataRow("Offset++;")]
    [DataRow("Offset = Math.Clamp(Offset, 0, 10);")]
    [DataRow("Count = 1; Count++;")]
    [DataRow("Count = _state.Value;")]
    [DataRow("_state.Value = _other.Value;")]
    [DataRow("_plain++;")]
    [DataRow("var state = new State<int>(0); state.Value++;")]
    [DataRow("Later(() => Count++);")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { Count++; }")]
    public async Task OtherWriteInMeasure_IsNotReported(string statement) => await VerifyMeasureAsync($"{statement} return default;");

    [TestMethod]
    [DataRow("protected override void PrepareChildren()")]
    [DataRow("protected override void ArrangeCore(in Rectangle finalRect)")]
    [DataRow("protected override void RenderOverride(CellBuffer buffer)")]
    public async Task EveryPhase_IsAnalyzed(string signature) => await VerifyAsync($"{signature} {{ _ = _title; Count++; }}", BackingFieldRead, ReadThenWrite);

    [TestMethod]
    [DataRow("protected override void OnKeyDown(KeyEventArgs e)")]
    [DataRow("public void Next()")]
    [DataRow("public void MeasureCore()")]
    public async Task OtherMethod_IsNotAnalyzed(string signature) => await VerifyAsync($"{signature} {{ _ = _title; Count++; }}");

    private static Task VerifyMeasureAsync(string body, params string[] expected)
        => VerifyAsync($"protected override SizeHints MeasureCore(in LayoutConstraints constraints) {{ {body} }}", expected);

    private static async Task VerifyAsync(string member, params string[] expected)
    {
        var source = $$"""
                       using System;
                       using XenoAtom.Terminal.UI;
                       using XenoAtom.Terminal.UI.Geometry;
                       using XenoAtom.Terminal.UI.Input;
                       using XenoAtom.Terminal.UI.Layout;
                       using XenoAtom.Terminal.UI.Rendering;

                       namespace Demo;

                       public partial class MyControl : Visual
                       {
                           private readonly State<int> _state = new(0);
                           private readonly State<int> _other = new(0);
                           private int _plain;

                           [Bindable]
                           public partial int Count { get; set; }

                           [Bindable]
                           public partial string? Title { get; set; }

                           [Bindable(AllowReadThenWrite = true)]
                           public partial int Offset { get; set; }

                           private static void Later(Action action) { }

                           {{member}}
                       }
                       """;
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new TerminalUiGenerator().AsSourceGenerator()], parseOptions: parseOptions);
        driver.RunGeneratorsAndUpdateCompilation(TerminalUiGeneratorTests.CreateCompilation(source, parseOptions), out var compilation, out _);
        Assert.IsEmpty(compilation.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var diagnostics = await compilation.WithAnalyzers([new LayoutCodeAnalyzer()]).GetAnalyzerDiagnosticsAsync();

        CollectionAssert.AreEquivalent(expected, diagnostics.Select(static diagnostic => diagnostic.Id).ToArray(), string.Join(Environment.NewLine, diagnostics));
    }
}
