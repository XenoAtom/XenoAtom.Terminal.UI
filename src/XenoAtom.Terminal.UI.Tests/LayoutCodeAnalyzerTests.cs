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
    [DataRow("using (Open(_count)) { } return default;")]
    [DataRow("(_plain, _) = (_count, 1); return default;")]
    [DataRow("using (BindingManager.Current.SuppressWriteTracking()) { _plain = _count; } return default;")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { BindingManager.Current.RegisterRead(this, Accessor.Count); } _plain = _count; return default;")]
    [DataRow("BindingManager.Current.RegisterRead(_child, TextBlock.Accessor.Text); _plain = _count; return default;")]
    public async Task BackingFieldReadInMeasure_IsReported(string body) => await VerifyMeasureAsync(body, BackingFieldRead);

    [TestMethod]
    [DataRow("return SizeHints.Fixed(new Size(Count, 1));")]
    [DataRow("_ = Count; return SizeHints.Fixed(new Size(_count, 1));")]
    [DataRow("_count = 1; return default;")]
    [DataRow("_plain = _plain + 1; return default;")]
    [DataRow("(_count, _plain) = (1, 2); return default;")]
    [DataRow("BindingManager.Current.RegisterRead(this, Accessor.Count); _plain = _count; return default;")]
    [DataRow("BindingManager.Current.RegisterRead(accessor: Accessor.Count, owner: this); _plain = _count; return default;")]
    [DataRow("using (BindingManager.Current.SuppressWriteTracking()) { _ = Count; } _plain = _count; return default;")]
    [DataRow("foreach (var value in Read()) { _plain = value + _count; } return default; IEnumerable<int> Read() { yield return Count; }")]
    [DataRow("_ = Read(); return default; IEnumerable<int> Read() { yield return _count; }")]
    [DataRow("if (this is { Count: > 0 }) { _plain = _count; } return default;")]
    [DataRow("_slot?.Measure(constraints); return default;")]
    [DataRow("_ = nameof(_count); return default;")]
    [DataRow("Later(() => _count.ToString()); return default;")]
    [DataRow("void Next() => _plain = _count; Later(Next); return default;")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { _plain = _count; } return default;")]
    [DataRow("using var scope = BindingManager.Current.SuppressReadTracking(); _plain = _count; return default;")]
    public async Task OtherReadInMeasure_IsNotReported(string body) => await VerifyMeasureAsync(body);

    [TestMethod]
    [DataRow("Count++;")]
    [DataRow("--Count;")]
    [DataRow("Count += 2;")]
    [DataRow("Title ??= \"none\";")]
    [DataRow("Count = Math.Clamp(Count, 0, 10);")]
    [DataRow("Count = Count > 5 ? 5 : Count;")]
    [DataRow("Title = Title ?? \"none\";")]
    [DataRow("Count = (_plain = Count) + 1;")]
    [DataRow("Count = 1; Count++;")]
    [DataRow("if (IsEnabled) { Count = 2; } else { Count++; }")]
    [DataRow("_child = new TextBlock { MinWidth = 3 }; MinWidth++;")]
    [DataRow("_child.MinWidth++;")]
    [DataRow("void Next() => Count++; Next(); Next();")]
    [DataRow("_state.Value++;")]
    [DataRow("_state.Value = _state.Value + 1;")]
    [DataRow("var state = new State<int>(0); state.Value++;")]
    public async Task ReadThenWriteInMeasure_IsReported(string statement) => await VerifyMeasureAsync($"{statement} return default;", ReadThenWrite);

    [TestMethod]
    [DataRow("Offset++;")]
    [DataRow("Offset = Math.Clamp(Offset, 0, 10);")]
    [DataRow("Count = _state.Value;")]
    [DataRow("Count = IsEnabled ? Count : 0;")]
    [DataRow("Count = _plain = Count;")]
    [DataRow("int Read() => Count; Count = Read();")]
    [DataRow("IEnumerable<int> Read() { yield return Count++; } _ = Read();")]
    [DataRow("Title = nameof(Title);")]
    [DataRow("Title = Later(() => _ = Title);")]
    [DataRow("_state.Value = _other.Value;")]
    [DataRow("_plain++;")]
    [DataRow("Slot ??= new TextBlock();")]
    [DataRow("var child = new TextBlock(); child.MinWidth++;")]
    [DataRow("_child = new TextBlock(); _child.MinWidth++;")]
    [DataRow("_child = new TextBlock { MinWidth = MinWidth };")]
    [DataRow("Later(() => Count++);")]
    [DataRow("void Next() => Count++; BindingManager.Current.RunAfterTracking(Next);")]
    [DataRow("void Next() => Count++;")]
    [DataRow("using (BindingManager.Current.SuppressReadTracking()) { Count++; }")]
    [DataRow("using (BindingManager.Current.SuppressWriteTracking()) { Count++; }")]
    public async Task OtherWriteInMeasure_IsNotReported(string statement) => await VerifyMeasureAsync($"{statement} return default;");

    [TestMethod]
    [DataRow("protected override void PrepareChildren()")]
    [DataRow("protected override void ArrangeCore(in Rectangle finalRect)")]
    [DataRow("protected override void RenderOverride(CellBuffer buffer)")]
    public async Task EveryPhase_IsAnalyzed(string signature) => await VerifyAsync($"{signature} {{ _ = _title; Count++; }}", BackingFieldRead, ReadThenWrite);

    [TestMethod]
    [DataRow("protected override void PrepareChildren()", BackingFieldRead)]
    [DataRow("protected override void RenderOverride(CellBuffer buffer)")]
    [DataRow("protected override void ArrangeCore(in Rectangle finalRect)")]
    public async Task FieldOfAChild_IsReportedWhereReplacingTheChildDoesNotRunThePhaseAgain(string signature, params string[] expected)
        => await VerifyAsync($"{signature} {{ if (_slot is TextBlock text) {{ text.Text = \"prepared\"; }} }}", expected);

    [TestMethod]
    [DataRow("protected override void OnKeyDown(KeyEventArgs e)")]
    [DataRow("public void Next()")]
    [DataRow("public void MeasureCore()")]
    public async Task OtherMethod_IsNotAnalyzed(string signature) => await VerifyAsync($"{signature} {{ _ = _title; Count++; }}");

    [TestMethod]
    [DataRow("private int _value; [Bindable] public int Value { get => _value; set => _value = value; }")]
    [DataRow("[Bindable] public partial int Value { get; set; }")]
    public async Task PropertyOfAnotherAssembly_IsNotReported(string property)
    {
        // Its metadata does not tell whether its accessors are written by hand, and then are not tracked.
        var library = Compile($"using XenoAtom.Terminal.UI; namespace Demo; public partial class Model {{ {property} }}", "Library");
        using var image = new MemoryStream();
        Assert.IsTrue(library.Emit(image).Success);

        var control = Compile(
            """
            using XenoAtom.Terminal.UI;
            namespace Demo;
            public class MyControl(Model model) : Visual { protected override void PrepareChildren() => model.Value++; }
            """,
            references: MetadataReference.CreateFromImage(image.ToArray()));

        await VerifyAsync(control);
    }

    private static Task VerifyMeasureAsync(string body, params string[] expected)
        => VerifyAsync($"protected override SizeHints MeasureCore(in LayoutConstraints constraints) {{ {body} }}", expected);

    private static Task VerifyAsync(string member, params string[] expected)
        => VerifyAsync(
            Compile($$"""
                       using System;
                       using System.Collections.Generic;
                       using XenoAtom.Terminal.UI;
                       using XenoAtom.Terminal.UI.Controls;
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
                           private TextBlock _child = new();

                           [Bindable]
                           public partial int Count { get; set; }

                           [Bindable]
                           public partial string? Title { get; set; }

                           [Bindable(AllowReadThenWrite = true)]
                           public partial int Offset { get; set; }

                           [Bindable]
                           public partial Visual? Slot { get; set; }

                           private static string Later(Action action) => "";

                           private static IDisposable Open(int value) => new System.IO.MemoryStream(value);

                           {{member}}
                       }
                       """),
            expected);

    private static Compilation Compile(string source, string assemblyName = "Demo", params MetadataReference[] references)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new TerminalUiGenerator().AsSourceGenerator()], parseOptions: parseOptions);
        var input = TerminalUiGeneratorTests.CreateCompilation(source, parseOptions).WithAssemblyName(assemblyName).AddReferences(references);
        driver.RunGeneratorsAndUpdateCompilation(input, out var compilation, out _);
        Assert.AreEqual("", string.Join(Environment.NewLine, compilation.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        return compilation;
    }

    private static async Task VerifyAsync(Compilation compilation, params string[] expected)
    {
        var diagnostics = await compilation.WithAnalyzers([new LayoutCodeAnalyzer()]).GetAnalyzerDiagnosticsAsync();

        CollectionAssert.AreEquivalent(expected, diagnostics.Select(static diagnostic => diagnostic.Id).ToArray(), string.Join(Environment.NewLine, diagnostics));
    }
}
