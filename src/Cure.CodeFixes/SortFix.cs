using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cure.CodeFixes
{
    /// <summary>
    /// CURE5001: Array.Sort(a), a.AsSpan().Sort() and list.Sort() become CureSort.Sort(...).
    /// Not offered for 'list?.Sort()': an argument cannot be skipped when it is null.
    /// </summary>
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SortCodeFix)), Shared]
    public sealed class SortCodeFix : CodeFixProvider
    {
        public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("CURE5001");
        public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

        public override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
            if (root is null) return;
            var call = root.FindNode(context.Span, getInnermostNodeForTie: true).AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(c => c.Span == context.Span);
            if (call is null) return;

            // Array.Sort(a) and MemoryExtensions.Sort(s) carry the data as the argument, the others in front of the dot.
            ArgumentSyntax data;
            if (call.ArgumentList.Arguments.Count == 1) data = call.ArgumentList.Arguments[0].WithNameColon(null);
            else if (call.Expression is MemberAccessExpressionSyntax access) data = SyntaxFactory.Argument(access.Expression.WithoutTrivia());
            else return;

            var replacement = SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("CureSort.Sort"),
                SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(data))).WithTriviaFrom(call);
            context.RegisterCodeFix(CodeAction.Create("Use CureSort", _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(call, replacement))), nameof(SortCodeFix)), context.Diagnostics);
        }
    }
}
