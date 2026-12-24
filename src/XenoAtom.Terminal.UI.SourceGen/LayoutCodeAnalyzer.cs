// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace XenoAtom.Terminal.UI.SourceGen;

/// <summary>
/// Finds, in the phases of a visual, the reads that make no dependency and the writes that are refused at run time.
/// </summary>
/// <remarks>
/// Only the body of an override such as <c>MeasureCore</c> is analyzed, with the local functions that it calls but without the
/// other methods. What is not certain is not reported.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LayoutCodeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor BackingFieldRead = new(
        id: "XATUI010",
        title: "Backing field of a bindable property read in a phase of a visual",
        messageFormat: "'{0}' does not run again when '{1}' changes, because it reads the field '{2}'; read the property instead",
        category: "XenoAtom.Terminal.UI.SourceGen",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ReadThenWrite = new(
        id: "XATUI011",
        title: "Bindable property read and then written in a phase of a visual",
        messageFormat: "'{0}' reads '{1}' and then writes it, which throws an exception; use a local variable, or set 'AllowReadThenWrite' on the property when the phase corrects its value",
        category: "XenoAtom.Terminal.UI.SourceGen",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(BackingFieldRead, ReadThenWrite);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(TerminalUiGenerator.VisualMetadataName) is { } visual
                && start.Compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.IVisualElement") is { } visualElement
                && start.Compilation.GetTypeByMetadataName(TerminalUiGenerator.BindableAttributeMetadataName) is { } bindable)
            {
                var types = new FrameworkTypes(visual, visualElement, bindable);
                start.RegisterOperationBlockAction(block => Analyze(block, types));
            }
        });
    }

    private static void Analyze(OperationBlockAnalysisContext context, FrameworkTypes types)
    {
        if (context.OwningSymbol is not IMethodSymbol { IsOverride: true } method || !IsPhase(method, types.Visual))
        {
            return;
        }

        var walker = new PhaseWalker(types, method, context.OperationBlocks);
        foreach (var block in context.OperationBlocks)
        {
            walker.Visit(block);
        }

        foreach (var (field, property) in walker.FieldReads)
        {
            // Read once through the property, it is a dependency.
            if (!walker.Reads.Contains(property.Name))
            {
                context.ReportDiagnostic(Diagnostic.Create(BackingFieldRead, field.Syntax.GetLocation(), method.Name, property.Name, field.Field.Name));
            }
        }

        foreach (var (operation, property) in walker.ReadThenWrites)
        {
            context.ReportDiagnostic(Diagnostic.Create(ReadThenWrite, operation.Syntax.GetLocation(), method.Name, property.Name));
        }
    }

    private static bool IsPhase(IMethodSymbol method, INamedTypeSymbol visual)
    {
        if (method.Name is not ("PrepareChildren" or "MeasureCore" or "PrepareArrangeBounds" or "ArrangeCore" or "RenderOverride"))
        {
            return false;
        }

        while (method.OverriddenMethod is { } overridden)
        {
            method = overridden;
        }

        return SymbolEqualityComparer.Default.Equals(method.ContainingType, visual);
    }

    private sealed class FrameworkTypes(INamedTypeSymbol visual, INamedTypeSymbol visualElement, INamedTypeSymbol bindable)
    {
        public INamedTypeSymbol Visual => visual;

        /// <summary>
        /// Gets a value indicating whether a type is a part of the visual tree. A phase may read and write what it has created of it.
        /// </summary>
        public bool IsVisualElement(ITypeSymbol? type)
            => type is not null && type.AllInterfaces.Contains(visualElement, SymbolEqualityComparer.Default);

        /// <summary>
        /// Gets a value indicating whether the reads and the writes of a property are tracked.
        /// </summary>
        /// <param name="property">The property.</param>
        /// <param name="isChild">Set to <see langword="true"/> when the property holds a child of its owner.</param>
        /// <param name="allowsReadThenWrite">Set to <see langword="true"/> when a phase may write the property after it has read it.</param>
        public bool IsTracked(IPropertySymbol property, out bool isChild, out bool allowsReadThenWrite)
        {
            (isChild, allowsReadThenWrite) = (false, false);
            foreach (var attribute in property.GetAttributes())
            {
                if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, bindable))
                {
                    continue;
                }

                isChild = !HasOption(attribute, "NoVisualAttach") && TerminalUiGenerator.IsVisualChildProperty(property, visual);

                // Replacing a child is never refused.
                allowsReadThenWrite = isChild || HasOption(attribute, "AllowReadThenWrite");

                // Only the source of a property tells whether its accessors are written by hand, and then need not be tracked. The
                // framework has no such property that others can write.
                return property.IsPartialDefinition
                       || (property.OriginalDefinition.DeclaringSyntaxReferences.IsEmpty
                           && SymbolEqualityComparer.Default.Equals(property.ContainingAssembly, visual.ContainingAssembly));
            }

            return false;
        }

        private static bool HasOption(AttributeData attribute, string name)
            => attribute.NamedArguments.Any(argument => argument.Key == name && argument.Value.Value is true);
    }

    private sealed class PhaseWalker : OperationWalker
    {
        private readonly FrameworkTypes _types;
        private readonly IMethodSymbol _phase;
        private readonly Dictionary<ISymbol, ILocalFunctionOperation> _localFunctions = new(SymbolEqualityComparer.Default);
        private readonly HashSet<(ILocalFunctionOperation Function, (bool Reads, bool Writes) Suppressed)> _calledFunctions = [];

        // The members of the visual that the phase has set to a new object.
        private readonly HashSet<ISymbol> _created = new(SymbolEqualityComparer.Default);

        // The reads of properties of any object, in the order of their evaluation.
        private readonly List<IPropertyReferenceOperation> _propertyReads = [];

        // What the scopes around the current operation do not track.
        private (bool Reads, bool Writes) _suppressed;

        public PhaseWalker(FrameworkTypes types, IMethodSymbol phase, ImmutableArray<IOperation> blocks)
        {
            _types = types;
            _phase = phase;
            foreach (var function in blocks.SelectMany(static block => block.Descendants()).OfType<ILocalFunctionOperation>())
            {
                _localFunctions[function.Symbol] = function;
            }
        }

        /// <summary>Gets the names of the properties of the visual itself that the phase depends on.</summary>
        public HashSet<string> Reads { get; } = [];

        public List<(IFieldReferenceOperation Field, IPropertySymbol Property)> FieldReads { get; } = [];

        public List<(IOperation Operation, IPropertySymbol Property)> ReadThenWrites { get; } = [];

        // It runs later, as a handler does, or in a scope of its own.
        public override void VisitAnonymousFunction(IAnonymousFunctionOperation operation)
        {
        }

        // It runs where it is called.
        public override void VisitLocalFunction(ILocalFunctionOperation operation)
        {
        }

        public override void VisitNameOf(INameOfOperation operation)
        {
        }

        public override void VisitInvocation(IInvocationOperation operation)
        {
            base.VisitInvocation(operation);
            if (_localFunctions.TryGetValue(operation.TargetMethod.OriginalDefinition, out var function))
            {
                if (_calledFunctions.Add((function, _suppressed)))
                {
                    VisitCall(function);
                }
            }
            else if (!_suppressed.Reads && GetPropertyReadByHand(operation) is { } property)
            {
                Reads.Add(property);
            }
        }

        private void VisitCall(ILocalFunctionOperation function)
        {
            if (function.Body is not { } body)
            {
                return;
            }

            if (body.Descendants().Any(static operation => operation.Kind is OperationKind.YieldReturn or OperationKind.YieldBreak))
            {
                // It runs when it is enumerated, if ever. The phase may depend on what it reads, and nothing else is certain.
                foreach (var read in body.Descendants().OfType<IPropertyReferenceOperation>())
                {
                    AddRead(read);
                }

                return;
            }

            var readCount = _propertyReads.Count;
            Visit(body);

            // A caller that assigns the result to a property may assign the value that was read.
            _propertyReads.RemoveRange(readCount, _propertyReads.Count - readCount);
        }

        public override void VisitUsing(IUsingOperation operation)
        {
            Visit(operation.Resources);
            var outer = _suppressed;
            Suppress(operation.Resources);
            Visit(operation.Body);
            _suppressed = outer;
        }

        public override void VisitBlock(IBlockOperation operation)
        {
            // A using declaration lasts until the end of its block.
            var outer = _suppressed;
            foreach (var child in operation.Operations)
            {
                Visit(child);
                if (child is IUsingDeclarationOperation)
                {
                    Suppress(child);
                }
            }

            _suppressed = outer;
        }

        public override void VisitFieldReference(IFieldReferenceOperation operation)
        {
            base.VisitFieldReference(operation);
            if (!_suppressed.Reads && IsThis(operation.Instance) && IsRead(operation) && GetPropertyOf(operation.Field) is { } property)
            {
                FieldReads.Add((operation, property));
            }
        }

        public override void VisitPropertyReference(IPropertyReferenceOperation operation)
        {
            base.VisitPropertyReference(operation);
            if (!_suppressed.Reads && IsRead(operation))
            {
                _propertyReads.Add(operation);
                AddRead(operation);
            }
        }

        private void AddRead(IPropertyReferenceOperation read)
        {
            // A pattern such as "this is { Count: > 0 }" does not tell here whose property it reads.
            if (read.Instance is IInstanceReferenceOperation { ReferenceKind: not InstanceReferenceKind.ImplicitReceiver })
            {
                Reads.Add(read.Property.Name);
            }
        }

        public override void VisitSimpleAssignment(ISimpleAssignmentOperation operation)
        {
            var readCount = _propertyReads.Count;
            base.VisitSimpleAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: _propertyReads.Skip(readCount).Any(read => IsSame(read, operation.Target) && !IsAssignedAsIs(read, operation)));

            if (operation is { Target: IMemberReferenceOperation { Instance: var instance, Member: var member }, Value: IObjectCreationOperation } && IsThis(instance))
            {
                _created.Add(member);
            }
        }

        public override void VisitIncrementOrDecrement(IIncrementOrDecrementOperation operation)
        {
            base.VisitIncrementOrDecrement(operation);
            VisitWrite(operation, operation.Target, readsTarget: !_suppressed.Reads);
        }

        public override void VisitCompoundAssignment(ICompoundAssignmentOperation operation)
        {
            base.VisitCompoundAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: !_suppressed.Reads);
        }

        public override void VisitCoalesceAssignment(ICoalesceAssignmentOperation operation)
        {
            base.VisitCoalesceAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: !_suppressed.Reads);
        }

        private void VisitWrite(IOperation operation, IOperation target, bool readsTarget)
        {
            // An earlier write of the phase does not make the read its own: a write of the current value is none.
            if (readsTarget && !_suppressed.Writes && target is IPropertyReferenceOperation { Property: var property, Instance: { } instance } && !MayBeCreatedHere(instance)
                && _types.IsTracked(property, out _, out var allowsReadThenWrite) && !allowsReadThenWrite)
            {
                ReadThenWrites.Add((operation, property));
            }
        }

        private bool MayBeCreatedHere(IOperation instance)
            => _types.IsVisualElement(instance.Type)
               && (instance is ILocalReferenceOperation or IObjectCreationOperation
                   || (instance is IMemberReferenceOperation reference && _created.Contains(reference.Member)));

        /// <summary>
        /// Gets the property whose generated implementation stores its value in a field, when a change of it has to run the phase again.
        /// </summary>
        private IPropertySymbol? GetPropertyOf(IFieldSymbol field)
        {
            foreach (var member in field.ContainingType.GetMembers())
            {
                if (member is IPropertySymbol { IsPartialDefinition: true } property
                    && field.Name == TerminalUiGenerator.GetBackingFieldName(property.Name)
                    && _types.IsTracked(property, out var isChild, out _))
                {
                    // Replacing a child lays its parent out again, whatever the parent has read, but does not prepare it again.
                    return isChild && _phase.Name != "PrepareChildren" ? null : property;
                }
            }

            return null;
        }

        private static bool IsRead(IOperation reference)
        {
            // Every element of a tuple on the left of a deconstruction is written.
            var target = reference;
            while (target.Parent is ITupleOperation tuple)
            {
                target = tuple;
            }

            return target.Parent switch
            {
                IAssignmentOperation assignment and (ISimpleAssignmentOperation or IDeconstructionAssignmentOperation) => assignment.Target != target,
                IArgumentOperation argument => argument.Parameter is not { RefKind: RefKind.Ref or RefKind.Out },
                _ => true,
            };
        }

        /// <summary>
        /// Gets a value indicating whether an assignment only assigns back a value that was read, as in
        /// <c>Count = isValid ? Count : 0</c>. That changes nothing, and is not a write.
        /// </summary>
        private static bool IsAssignedAsIs(IOperation read, ISimpleAssignmentOperation assignment)
        {
            while (read.Parent != assignment)
            {
                switch (read.Parent)
                {
                    case IConditionalOperation conditional when conditional.Condition != read:
                    case ISimpleAssignmentOperation inner when inner.Value == read:
                        read = read.Parent;
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Gets the property of the visual that is read by hand, as in <c>RegisterRead(this, Accessor.Count)</c>.
        /// </summary>
        private static string? GetPropertyReadByHand(IInvocationOperation operation)
        {
            if (operation.TargetMethod is not { Name: "RegisterRead", ContainingType.Name: "BindingManager" })
            {
                return null;
            }

            var isRead = false;
            string? property = null;
            foreach (var argument in operation.Arguments)
            {
                switch (argument.Value)
                {
                    case IConversionOperation { Operand: IInstanceReferenceOperation }:
                        isRead = true;
                        break;
                    case IConversionOperation { Operand: IMemberReferenceOperation accessor }:
                        property = accessor.Member.Name;
                        break;
                }
            }

            return isRead ? property : null;
        }

        private void Suppress(IOperation resources)
        {
            foreach (var operation in resources.DescendantsAndSelf())
            {
                if (operation is IInvocationOperation { TargetMethod: { ContainingType.Name: "BindingManager", Name: var name } })
                {
                    _suppressed.Reads |= name == "SuppressReadTracking";
                    _suppressed.Writes |= name == "SuppressWriteTracking";
                }
            }
        }

        // The receiver of an object initializer is an instance reference too.
        private static bool IsThis(IOperation? instance) => instance is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance };

        private static bool IsSame(IOperation? left, IOperation? right)
            => (left, right) switch
            {
                (IInstanceReferenceOperation, IInstanceReferenceOperation) => IsThis(left) && IsThis(right),
                (ILocalReferenceOperation x, ILocalReferenceOperation y) => SymbolEqualityComparer.Default.Equals(x.Local, y.Local),
                (IParameterReferenceOperation x, IParameterReferenceOperation y) => SymbolEqualityComparer.Default.Equals(x.Parameter, y.Parameter),
                (IMemberReferenceOperation x, IMemberReferenceOperation y) => SymbolEqualityComparer.Default.Equals(x.Member, y.Member) && IsSame(x.Instance, y.Instance),
                _ => false,
            };
    }
}
