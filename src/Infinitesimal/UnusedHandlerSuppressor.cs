using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using System.Linq;

namespace Infinitesimal
{
    // The compiler can't see that the generated code uses the handlers, so it reports them as unused.
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class UnusedHandlerSuppressor : DiagnosticSuppressor
    {
        private static readonly SuppressionDescriptor _descriptor = new(
            id: "INFSPR001",
            suppressedDiagnosticId: "CS8321",
            justification: "The function is mapped to a route by Infinitesimal.");

        public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => ImmutableArray.Create(_descriptor);

        public override void ReportSuppressions(SuppressionAnalysisContext context)
        {
            foreach (var diagnostic in context.ReportedDiagnostics)
            {
                var syntaxTree = diagnostic.Location.SourceTree;

                if (syntaxTree is null)
                {
                    continue;
                }

                // A top-level function has the same span as the global statement around it.
                var node = syntaxTree
                    .GetRoot(context.CancellationToken)
                    .FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);

                if (!InfinitesimalGenerator.IsStaticTopLevelFunction(node))
                {
                    continue;
                }

                var symbol = context
                    .GetSemanticModel(syntaxTree)
                    .GetDeclaredSymbol(node, context.CancellationToken);

                if (symbol is not null &&
                    symbol.GetAttributes().Any(a => InfinitesimalGenerator.GetHttpMethodName(a.AttributeClass) is not null))
                {
                    context.ReportSuppression(Suppression.Create(_descriptor, diagnostic));
                }
            }
        }
    }
}
