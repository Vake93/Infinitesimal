using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Infinitesimal
{
    [Generator]
    public class InfinitesimalGenerator : ISourceGenerator
    {
        private static readonly string[] _attributeNames = new [] { "HttpGet", "HttpPost", "HttpPatch", "HttpPut", "HttpDelete" };

        private const string _defaultRoute = "\"/\"";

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

        private const string _templateEnd = @"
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
    }
}";

        private const string _globalUsing = @"
global using Microsoft.AspNetCore.Mvc;
global using Infinitesimal;";

        public void Execute(GeneratorExecutionContext context)
        {
            var syntaxContextReceiver = (SyntaxReceiver)context.SyntaxContextReceiver!;
            var usingDirectives = syntaxContextReceiver.UsingDirectives;
            var functions = syntaxContextReceiver.Functions;

            var codeBuilder = new StringBuilder(_templateStart);

            foreach (var function in functions)
            {
                var attributes = function.AttributeLists
                    .SelectMany(al => al.Attributes)
                    .Where(a => _attributeNames.Contains($"{a.Name}"))
                    .ToArray();

                foreach (var attribute in attributes)
                {
                    var methodName = function.Identifier.ValueText;
                    var httpMethodName = $"_{attribute.Name}";
                    var route = attribute.ArgumentList?.Arguments.Select(a => a.Expression).FirstOrDefault()?.ToString() ?? _defaultRoute;

                    codeBuilder.AppendLine($"app.MapMethods({route}, {httpMethodName}, {methodName});");
                }
            }

            codeBuilder.Append(_templateEnd);

            var compilationUnit = SyntaxFactory
                .ParseCompilationUnit(codeBuilder.ToString())
                .WithUsings(usingDirectives)
                .NormalizeWhitespace();

            var applicationClass = compilationUnit
                .DescendantNodes()
                .OfType<ClassDeclarationSyntax>()
                .First();

            // Inserted as text after formatting: reformatting the copies would break their line mapping.
            var code = compilationUnit
                .ToFullString()
                .Insert(applicationClass.CloseBraceToken.SpanStart, CopyFunctions(functions));

            // Generated files ignore the project's nullable setting. Only annotations are enabled,
            // as the compiler already reports nullable warnings on the original functions.
            if (context.Compilation.Options.NullableContextOptions.AnnotationsEnabled())
            {
                code = "#nullable enable annotations\n" + code;
            }

            context.AddSource("_infinitesimalWebApp", code);

            //if (Debugger.IsAttached)
            //{
            //    Debugger.Break();
            //}
            //else
            //{
            //    Debugger.Launch();
            //}
        }

        // The copies are what actually runs, so #line maps them back to the original source.
        // This makes breakpoints, stepping and stack traces use the developer's file.
        private static string CopyFunctions(IEnumerable<LocalFunctionStatementSyntax> functions)
        {
            var builder = new StringBuilder();

            foreach (var function in functions)
            {
                var start = function.GetLocation().GetLineSpan().StartLinePosition;

                builder.AppendLine();
                builder.AppendLine($"#line {start.Line + 1} \"{function.SyntaxTree.FilePath}\"");
                builder.Append(' ', start.Character).AppendLine(function.ToString());
                builder.AppendLine("#line default");
            }

            return builder.ToString();
        }

        public void Initialize(GeneratorInitializationContext context)
        {
            context.RegisterForPostInitialization(pi => pi.AddSource("_infinitesimalGlobalUsing", _globalUsing));

            context.RegisterForSyntaxNotifications(() => new SyntaxReceiver());
        }
    }
}
