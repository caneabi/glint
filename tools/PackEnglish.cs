using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

public sealed class PackEnglishText : Task
{
    [Required] public string[] Sources { get; set; }
    [Required] public string[] Destinations { get; set; }
    [Required] public string Defines { get; set; }
    [Required] public string Resource { get; set; }

    public override bool Execute()
    {
        var symbols = Defines.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var options = CSharpParseOptions.Default.WithPreprocessorSymbols(symbols);
        var keys = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Sources.Length; i++)
        {
            var source = SourceText.From(File.ReadAllText(Sources[i]));
            var root = CSharpSyntaxTree.ParseText(source, options).GetRoot();
            var changes = new List<TextChange>();
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                // Only replace the literal in L.T("..."). Dynamic keys still use T(string).
                if (call.Expression is not MemberAccessExpressionSyntax member ||
                    member.Expression is not IdentifierNameSyntax { Identifier.Text: "L" } ||
                    member.Name is not IdentifierNameSyntax { Identifier.Text: "T" } ||
                    call.ArgumentList.Arguments.Count != 1 ||
                    call.ArgumentList.Arguments[0] is not { NameColon: null, Expression: LiteralExpressionSyntax literal } ||
                    !literal.IsKind(SyntaxKind.StringLiteralExpression)) continue;

                string text = literal.Token.ValueText;
                if (!keys.TryGetValue(text, out int index))
                {
                    index = keys.Count;
                    keys.Add(text, index);
                }
                changes.Add(new TextChange(literal.Span, index.ToString(CultureInfo.InvariantCulture)));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Destinations[i]));
            string header = $"#define GLINT_PACKED_ENGLISH\n#line 1 \"{Path.GetFullPath(Sources[i])}\"\n";
            File.WriteAllText(Destinations[i], header + source.WithChanges(changes));
        }

        using var output = File.Create(Resource);
        using var packed = new DeflateStream(output, CompressionLevel.SmallestSize);
        using var writer = new BinaryWriter(packed, new UTF8Encoding(false, true));
        writer.Write(keys.Count);
        foreach (var key in keys.OrderBy(pair => pair.Value)) writer.Write(key.Key);
        return true;
    }
}
