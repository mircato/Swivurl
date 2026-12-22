using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Swivurl.Core.Tests;

/// <summary>A text as it stands in the source: the English shape translations are looked up by, and the Arabic beside it.</summary>
internal sealed record SourceText(string English, string? Arabic, string Where, bool Counted);

/// <summary>
/// Reads the texts out of the source code, so the checks see every call of T(...) and Counted(...) and a new
/// text cannot be forgotten.
/// </summary>
internal static class SourceTexts
{
    public static string Root { get; } = FindRoot();

    /// <summary>Texts of the app; their translations are in src/Swivurl.App/Languages.</summary>
    public static IReadOnlyList<SourceText> App { get; } = Read("src/Swivurl.App");

    /// <summary>Texts of the launcher's and the setup's message boxes; their translations are in DialogTexts.cs.</summary>
    public static IReadOnlyList<SourceText> Dialogs { get; } = [.. Read("src/Swivurl.Launcher"), .. Read("src/Swivurl.Setup")];

    private static string FindRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static List<SourceText> Read(string folder)
    {
        var texts = new List<SourceText>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root, folder), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(Root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                continue;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), new CSharpParseOptions(LanguageVersion.Preview));
            foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string name = call.Expression switch
                {
                    IdentifierNameSyntax id => id.Identifier.Text,
                    MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
                    _ => "",
                };
                var args = call.ArgumentList.Arguments;
                string where = $"{relative}:{tree.GetLineSpan(call.Span).StartLinePosition.Line + 1}";
                if (name == "T" && args.Count >= 2)
                {
                    // The two strings go to different overloads: values in the English one alone would be
                    // formatted before the lookup, and its translation never found.
                    if (IsFormat(args[0].Expression) && !IsFormat(args[1].Expression))
                        throw new InvalidOperationException($"{where}: the English text has values and the Arabic has none.");
                    texts.Add(new(Shape(args[0].Expression, where), TryShape(args[1].Expression, Holes(args[0].Expression)), where,
                        args.Any(a => a.NameColon?.Name.Identifier.Text == "count")));
                }
                else if (name == "Counted" && args.Count == 4)
                {
                    texts.Add(new("{0} " + Shape(args[2].Expression, where), CountForms(args[3].Expression), where, true));
                }
            }
        }
        return texts;
    }

    private static bool IsFormat(ExpressionSyntax e) => e switch
    {
        InterpolatedStringExpressionSyntax s => s.Contents.OfType<InterpolationSyntax>().Any(),
        BinaryExpressionSyntax b => IsFormat(b.Left) || IsFormat(b.Right),
        _ => false,
    };

    private static string Shape(ExpressionSyntax e, string where) =>
        TryShape(e) ?? throw new InvalidOperationException($"{where}: a text must be written out in the call, not computed: {e}");

    /// <summary>The words of Ar(n, one, two, few, many, single).</summary>
    private static string CountForms(ExpressionSyntax arabic) => arabic is InterpolatedStringExpressionSyntax
        ? TryShape(arabic)!
        : string.Join(" / ", arabic.DescendantNodes().OfType<LiteralExpressionSyntax>().Select(l => l.Token.Value).OfType<string>());

    private static List<string> Holes(ExpressionSyntax e) =>
        [.. e.DescendantNodesAndSelf(n => n is not InterpolationSyntax).OfType<InterpolationSyntax>().Select(h => h.Expression.ToString())];

    /// <param name="english">The values of the English text: the other language may use them in another order.</param>
    private static string? TryShape(ExpressionSyntax e, List<string>? english = null)
    {
        var shape = new StringBuilder();
        int holes = 0;
        return Append(e) ? shape.ToString() : null;

        bool Append(ExpressionSyntax part)
        {
            switch (part)
            {
                case LiteralExpressionSyntax literal when literal.Token.Value is string text:
                    shape.Append(text);
                    return true;
                case InterpolatedStringExpressionSyntax interpolated:
                    foreach (var content in interpolated.Contents)
                    {
                        if (content is InterpolatedStringTextSyntax plain)
                        {
                            shape.Append(plain.TextToken.ValueText);
                            continue;
                        }
                        var value = ((InterpolationSyntax)content).Expression;
                        if (value is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "Ltr" } or MemberAccessExpressionSyntax { Name.Identifier.Text: "Ltr" } } ltr)
                            value = ltr.ArgumentList.Arguments[0].Expression; // only sets the direction
                        if (value is LiteralExpressionSyntax { Token.Value: string fixedText })
                        {
                            shape.Append(fixedText);
                            continue;
                        }
                        int position = holes++;
                        // The same value twice in one text: the second one keeps its own number.
                        int index = english is not null && position < english.Count && english[position] == value.ToString() ? position
                            : english?.IndexOf(value.ToString()) is { } same and >= 0 ? same : position;
                        shape.Append('{').Append(index).Append('}');
                    }
                    return true;
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum:
                    return Append(sum.Left) && Append(sum.Right);
                default:
                    return false;
            }
        }
    }
}
