using System;
using Acornima;
using Acornima.Ast;

namespace InventoryRuleSorter;

internal static class LegacyRuleSource
{
    // The canvas appended its layout after the executable, outside the old body's size limit.
    internal static bool IsRetired(string source)
    {
        try
        {
            int endOfBody = BlockGraphFile.Executable(source).Length;
            if (endOfBody < source.Length)
            {
                // Confirm the marker is a line comment. A JS template literal can contain the
                // same characters. Scanning through the // is enough, even for a large layout.
                int startOfComment = endOfBody + 1;
                bool marker = false;
                var tokenizer = new Tokenizer(source.Substring(0, startOfComment + 2), new TokenizerOptions
                {
                    OnComment = (in Comment comment) => marker = comment.Kind == CommentKind.Line && comment.Start == startOfComment
                });
                while (tokenizer.GetToken().Kind != TokenKind.EOF) { }
                return marker;
            }
            // Historical scriptFile loading dropped final line endings before checking the limit.
            if (source.Length > 16384)
            {
                source = source.TrimEnd('\r', '\n');
                if (source.Length > 16384) return false;
            }

            // A bare return (including one inside an if or a block) distinguishes a function body
            // from a JS program that happens to start with a comment or a top-level const/let.
            var parser = new Parser(new ParserOptions { EcmaVersion = EcmaVersion.ES2015, AllowReturnOutsideFunction = true });
            var program = parser.ParseScript(source, strict: true);
            bool hasReturn = false;
            foreach (var node in program.DescendantNodes())
            {
                if (node is IFunction) return false;
                if (node is Statement && node is not (ReturnStatement or BlockStatement or IfStatement or EmptyStatement or
                    VariableDeclaration { Kind: VariableDeclarationKind.Const or VariableDeclarationKind.Let })) return false;
                if (node is ReturnStatement) hasReturn = true;
            }
            return hasReturn;
        }
        catch (Exception error) when (error is ParseErrorException or InsufficientExecutionStackException)
        {
            // Leave diagnostics for malformed or newer syntax to the current JS compiler.
            return false;
        }
    }
}
