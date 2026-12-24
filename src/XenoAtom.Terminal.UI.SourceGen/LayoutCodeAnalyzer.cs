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
/// Only the body of an override such as <c>MeasureCore</c> is analyzed, without the methods that it calls.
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
                && start.Compilation.GetTypeByMetadataName(TerminalUiGenerator.BindableAttributeMetadataName) is { } bindable)
            {
                start.RegisterOperationBlockAction(block => Analyze(block, visual, bindable));
            }
        });
    }

    private static void Analyze(OperationBlockAnalysisContext context, INamedTypeSymbol visual, INamedTypeSymbol bindable)
    {
        if (context.OwningSymbol is not IMethodSymbol { IsOverride: true } method || !IsPhase(method, visual))
        {
            return;
        }

        var walker = new PhaseWalker(bindable);
        foreach (var block in context.OperationBlocks)
        {
            walker.Visit(block);
        }

        foreach (var (field, property) in walker.FieldReads)
        {
            // Read once through the property, it is a dependency.
            if (!walker.Reads.Contains(property))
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

    private sealed class PhaseWalker(INamedTypeSymbol bindable) : OperationWalker
    {
        // The properties of the visual itself that the phase has written so far: what it reads from them is its own.
        private readonly HashSet<ISymbol> _writes = new(SymbolEqualityComparer.Default);
        private bool _isReadTrackingSuppressed;

        /// <summary>Gets the tracked properties of the visual itself that the phase reads.</summary>
        public HashSet<ISymbol> Reads { get; } = new(SymbolEqualityComparer.Default);

        public List<(IFieldReferenceOperation Field, IPropertySymbol Property)> FieldReads { get; } = [];

        public List<(IOperation Operation, IPropertySymbol Property)> ReadThenWrites { get; } = [];

        // It runs later, as a handler does, or in a scope of its own.
        public override void VisitAnonymousFunction(IAnonymousFunctionOperation operation)
        {
        }

        public override void VisitNameOf(INameOfOperation operation)
        {
        }

        public override void VisitUsing(IUsingOperation operation)
        {
            var wasSuppressed = _isReadTrackingSuppressed;
            _isReadTrackingSuppressed |= SuppressesReadTracking(operation.Resources);
            Visit(operation.Body);
            _isReadTrackingSuppressed = wasSuppressed;
        }

        public override void VisitBlock(IBlockOperation operation)
        {
            // A using declaration lasts until the end of its block.
            var wasSuppressed = _isReadTrackingSuppressed;
            foreach (var child in operation.Operations)
            {
                Visit(child);
                _isReadTrackingSuppressed |= child is IUsingDeclarationOperation declaration && SuppressesReadTracking(declaration);
            }

            _isReadTrackingSuppressed = wasSuppressed;
        }

        public override void VisitFieldReference(IFieldReferenceOperation operation)
        {
            base.VisitFieldReference(operation);
            if (!_isReadTrackingSuppressed && operation.Instance is IInstanceReferenceOperation && IsRead(operation)
                && GetPropertyOf(operation.Field) is { } property)
            {
                FieldReads.Add((operation, property));
            }
        }

        public override void VisitPropertyReference(IPropertyReferenceOperation operation)
        {
            base.VisitPropertyReference(operation);
            if (!_isReadTrackingSuppressed && operation.Instance is IInstanceReferenceOperation && IsRead(operation))
            {
                Reads.Add(operation.Property);
            }
        }

        public override void VisitSimpleAssignment(ISimpleAssignmentOperation operation)
        {
            base.VisitSimpleAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: operation.Value.DescendantsAndSelf().Any(value => IsSame(value, operation.Target)));
        }

        public override void VisitIncrementOrDecrement(IIncrementOrDecrementOperation operation)
        {
            base.VisitIncrementOrDecrement(operation);
            VisitWrite(operation, operation.Target, readsTarget: true);
        }

        public override void VisitCompoundAssignment(ICompoundAssignmentOperation operation)
        {
            base.VisitCompoundAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: true);
        }

        public override void VisitCoalesceAssignment(ICoalesceAssignmentOperation operation)
        {
            base.VisitCoalesceAssignment(operation);
            VisitWrite(operation, operation.Target, readsTarget: true);
        }

        private void VisitWrite(IOperation operation, IOperation target, bool readsTarget)
        {
            if (target is not IPropertyReferenceOperation { Property: var property, Instance: var instance })
            {
                return;
            }

            // A local variable may hold what the phase has just created, which it may set up as it likes.
            if (readsTarget && !_isReadTrackingSuppressed && instance is not (null or ILocalReferenceOperation)
                && !_writes.Contains(property) && IsTracked(property, out var allowsReadThenWrite) && !allowsReadThenWrite)
            {
                ReadThenWrites.Add((operation, property));
            }

            if (instance is IInstanceReferenceOperation)
            {
                _writes.Add(property);
            }
        }

        /// <summary>
        /// Gets the property whose generated implementation stores its value in a field.
        /// </summary>
        private IPropertySymbol? GetPropertyOf(IFieldSymbol field)
        {
            foreach (var member in field.ContainingType.GetMembers())
            {
                if (member is IPropertySymbol { IsPartialDefinition: true } property
                    && field.Name == TerminalUiGenerator.GetBackingFieldName(property.Name)
                    && IsTracked(property, out _))
                {
                    return property;
                }
            }

            return null;
        }

        /// <summary>
        /// Gets a value indicating whether the reads and the writes of a property are tracked.
        /// </summary>
        private bool IsTracked(IPropertySymbol property, out bool allowsReadThenWrite)
        {
            allowsReadThenWrite = false;
            foreach (var attribute in property.GetAttributes())
            {
                if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, bindable))
                {
                    allowsReadThenWrite = attribute.NamedArguments.Any(static argument => argument is { Key: "AllowReadThenWrite", Value.Value: true });

                    // A property with accessors written by hand need not be tracked, which only its source tells.
                    return property.IsPartialDefinition || property.OriginalDefinition.DeclaringSyntaxReferences.IsEmpty;
                }
            }

            return false;
        }

        private static bool IsRead(IOperation reference)
            => reference.Parent switch
            {
                ISimpleAssignmentOperation assignment => assignment.Target != reference,
                IArgumentOperation argument => argument.Parameter is not { RefKind: RefKind.Ref or RefKind.Out },
                _ => true,
            };

        private static bool SuppressesReadTracking(IOperation resources)
            => resources.DescendantsAndSelf().Any(static operation => operation is IInvocationOperation { TargetMethod.Name: "SuppressReadTracking" });

        private static bool IsSame(IOperation? left, IOperation? right)
            => (left, right) switch
            {
                (IInstanceReferenceOperation, IInstanceReferenceOperation) => true,
                (IParameterReferenceOperation x, IParameterReferenceOperation y) => SymbolEqualityComparer.Default.Equals(x.Parameter, y.Parameter),
                (IMemberReferenceOperation x, IMemberReferenceOperation y) => SymbolEqualityComparer.Default.Equals(x.Member, y.Member) && IsSame(x.Instance, y.Instance),
                _ => false,
            };
    }
}
