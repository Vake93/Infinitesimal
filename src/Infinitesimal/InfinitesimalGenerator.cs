using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;

namespace Infinitesimal
{
    [Generator]
    public class InfinitesimalGenerator : IIncrementalGenerator
    {
        private const string _attributeNamespace = "Microsoft.AspNetCore.Mvc";

        private const string _defaultRoute = "/";

        private const string _templateStart = @"
namespace Infinitesimal
{
    public static class InfinitesimalWebApp
    {
        private static readonly IEnumerable<string> _HttpGet = new[] { ""GET"" };
        private static readonly IEnumerable<string> _HttpPost = new[] { ""POST"" };
        private static readonly IEnumerable<string> _HttpPatch = new[] { ""PATCH"" };
        private static readonly IEnumerable<string> _HttpPut = new[] { ""PUT"" };
        private static readonly IEnumerable<string> _HttpDelete = new[] { ""DELETE"" };

        public static WebApplication MapFunctions(this WebApplication app)
        {
            // Methods mapping
";

        private const string _templateMiddle = @"
            return app;
        }

        public static void Run(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();

            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            app.MapFunctions();
            app.Run();
        }
";

        private const string _templateEnd = @"    }
}
";

        private const string _globalUsing = @"
global using Microsoft.AspNetCore.Mvc;
global using Infinitesimal;";

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(pi => pi.AddSource("_infinitesimalGlobalUsing", _globalUsing));

            // Only strings flow through the pipeline, so unrelated edits compare equal and are skipped.
            var functions = context.SyntaxProvider
                .CreateSyntaxProvider(
                    (node, _) => IsStaticTopLevelFunction(node),
                    (syntaxContext, cancellationToken) => Transform(syntaxContext, cancellationToken))
                .Collect();

            var annotationsEnabled = context.CompilationProvider
                .Select((compilation, _) => compilation.Options.NullableContextOptions.AnnotationsEnabled());

            context.RegisterSourceOutput(
                functions.Combine(annotationsEnabled),
                (productionContext, source) => productionContext.AddSource(
                    "_infinitesimalWebApp",
                    GenerateCode(source.Left, source.Right)));
        }

        internal static bool IsStaticTopLevelFunction(SyntaxNode node) =>
            node is LocalFunctionStatementSyntax function &&
            function.Parent.IsKind(SyntaxKind.GlobalStatement) &&
            function.Modifiers.Any(SyntaxKind.StaticKeyword);

        // Functions without a HTTP attribute are copied too, as the handlers may call them.
        private static (string Usings, string Mappings, string Copy) Transform(
            GeneratorSyntaxContext context,
            CancellationToken cancellationToken)
        {
            var function = (LocalFunctionStatementSyntax)context.Node;

            return (
                GetUsings(function, cancellationToken),
                GetMappings(function, context.SemanticModel, cancellationToken),
                CopyFunction(function));
        }

        private static string GetUsings(LocalFunctionStatementSyntax function, CancellationToken cancellationToken)
        {
            var builder = new StringBuilder();
            var root = (CompilationUnitSyntax)function.SyntaxTree.GetRoot(cancellationToken);

            // Global usings already apply to the generated file.
            foreach (var usingDirective in root.Usings.Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None)))
            {
                builder.AppendLine(usingDirective.ToString());
            }

            return builder.ToString();
        }

        private static string GetMappings(
            LocalFunctionStatementSyntax function,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            var builder = new StringBuilder();
            var symbol = semanticModel.GetDeclaredSymbol(function, cancellationToken);

            if (symbol is null)
            {
                return string.Empty;
            }

            foreach (var attribute in symbol.GetAttributes())
            {
                var httpMethodName = GetHttpMethodName(attribute.AttributeClass);

                if (httpMethodName is null)
                {
                    continue;
                }

                // The route template is the only constructor argument. Name and Order are named arguments.
                var route = attribute.ConstructorArguments.FirstOrDefault().Value as string ?? _defaultRoute;
                var name = attribute.NamedArguments.FirstOrDefault(a => a.Key == "Name").Value.Value as string;
                var withName = name is null ? string.Empty : $".WithName({ToLiteral(name)})";

                builder.AppendLine($"            app.MapMethods({ToLiteral(route)}, {httpMethodName}, {function.Identifier.Text}){withName};");
            }

            return builder.ToString();
        }

        private static string ToLiteral(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

        internal static string? GetHttpMethodName(INamedTypeSymbol? attributeClass)
        {
            if (attributeClass?.ContainingNamespace.ToDisplayString() != _attributeNamespace)
            {
                return null;
            }

            return attributeClass.Name switch
            {
                "HttpGetAttribute" => "_HttpGet",
                "HttpPostAttribute" => "_HttpPost",
                "HttpPatchAttribute" => "_HttpPatch",
                "HttpPutAttribute" => "_HttpPut",
                "HttpDeleteAttribute" => "_HttpDelete",
                _ => null
            };
        }

        // The copies are what actually runs, so #line maps them back to the original source.
        // This makes breakpoints, stepping and stack traces use the developer's file.
        // The text must not be reformatted, as that would break the line mapping.
        private static string CopyFunction(LocalFunctionStatementSyntax function)
        {
            var start = function.GetLocation().GetLineSpan().StartLinePosition;

            return new StringBuilder()
                .AppendLine()
                .AppendLine($"#line {start.Line + 1} \"{function.SyntaxTree.FilePath}\"")
                .Append(' ', start.Character)
                .AppendLine(function.ToString())
                .AppendLine("#line default")
                .ToString();
        }

        private static string GenerateCode(
            ImmutableArray<(string Usings, string Mappings, string Copy)> functions,
            bool annotationsEnabled)
        {
            var builder = new StringBuilder();

            // Generated files ignore the project's nullable setting. Only annotations are enabled,
            // as the compiler already reports nullable warnings on the original functions.
            if (annotationsEnabled)
            {
                builder.AppendLine("#nullable enable annotations");
            }

            foreach (var usings in functions.Select(f => f.Usings).Distinct())
            {
                builder.Append(usings);
            }

            builder.Append(_templateStart);

            foreach (var function in functions)
            {
                builder.Append(function.Mappings);
            }

            builder.Append(_templateMiddle);

            foreach (var function in functions)
            {
                builder.Append(function.Copy);
            }

            return builder.Append(_templateEnd).ToString();
        }
    }
}
