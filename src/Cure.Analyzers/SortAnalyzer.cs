using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Cure.Analyzers
{
    /// <summary>
    /// CURE5001: Array.Sort(array), span.Sort() and list.Sort() on plain numbers, without a comparer.
    /// NativeAOT calls a delegate for every comparison there. A suggestion only: the result is the same,
    /// and most programs do not sort enough to notice. Silent when CureSort is not part of the program.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class SortAnalyzer : DiagnosticAnalyzer
    {
        public const string SlowSortId = "CURE5001";

        private static readonly DiagnosticDescriptor SlowSort = new DiagnosticDescriptor(
            SlowSortId,
            "Numbers sorted through a delegate",
            "'{0}' calls a delegate for every comparison in a native program; 'CureSort.Sort' gives the same order faster",
            "Performance", DiagnosticSeverity.Info, isEnabledByDefault: true,
            description: "NativeAOT has no specialised sort for numbers, so Array.Sort compares through a delegate. CureSort compares directly and uses a radix sort for long data, which borrows a second buffer of the same size.",
            helpLinkUri: HelpLink.For(SlowSortId));

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(SlowSort);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                if (start.Compilation.Assembly.GetTypeByMetadataName("CureSort") == null) return;
                start.RegisterOperationAction(Analyze, OperationKind.Invocation);
            });
        }

        private static void Analyze(OperationAnalysisContext context)
        {
            var op = (IInvocationOperation)context.Operation;
            var method = op.TargetMethod;
            if (method.Name != "Sort" || !(method.ContainingType is INamedTypeSymbol owner)) return;

            string name;
            ITypeSymbol element;
            switch (owner.OriginalDefinition.ToDisplayString())
            {
                case "System.Array" when method.TypeArguments.Length == 1 && method.Parameters.Length == 1:
                    name = "Array.Sort";
                    element = method.TypeArguments[0];
                    break;
                // Seen as span.Sort(), or as MemoryExtensions.Sort(span).
                case "System.MemoryExtensions" when method.TypeArguments.Length == 1 && op.Arguments.Length == 1:
                    name = "Span.Sort";
                    element = method.TypeArguments[0];
                    break;
                case "System.Collections.Generic.List<T>" when method.Parameters.Length == 0:
                    name = "List.Sort";
                    element = owner.TypeArguments[0];
                    break;
                default:
                    return;
            }
            if (IsPlainNumber(element)) context.ReportDiagnostic(Diagnostic.Create(SlowSort, op.Syntax.GetLocation(), name));
        }

        /// <summary>The types CureSort supports. An enum is not one of them.</summary>
        private static bool IsPlainNumber(ITypeSymbol type)
        {
            switch (type.SpecialType)
            {
                case SpecialType.System_Byte:
                case SpecialType.System_SByte:
                case SpecialType.System_Int16:
                case SpecialType.System_UInt16:
                case SpecialType.System_Char:
                case SpecialType.System_Int32:
                case SpecialType.System_UInt32:
                case SpecialType.System_Int64:
                case SpecialType.System_UInt64:
                case SpecialType.System_Single:
                case SpecialType.System_Double:
                    return true;
                default:
                    return false;
            }
        }
    }
}
