using ParaDraft.Core;

namespace ParaDraft.Expressions;

/// <summary>
/// Recursive-descent parser matching the ParaDraft2D expression grammar.
/// </summary>
public sealed class ExpressionParser
{
    private readonly IReadOnlyList<Token> _tokens;
    private int _index;

    private ExpressionParser(IReadOnlyList<Token> tokens)
    {
        _tokens = tokens;
    }

    public static ExprNode Parse(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            throw new ExpressionParseException("Expression cannot be empty.", 0);
        }

        IReadOnlyList<Token> tokens = Lexer.Tokenize(expression);
        var parser = new ExpressionParser(tokens);
        ExprNode root = parser.ParseAddExpr();
        Token end = parser.Current;
        if (end.Kind != TokenKind.EndOfInput)
        {
            throw new ExpressionParseException($"Unexpected token '{end.Text}'.", end.Position);
        }
        return root;
    }

    private Token Current => _tokens[_index];

    private Token Advance()
    {
        Token current = _tokens[_index];
        if (_index + 1 < _tokens.Count)
        {
            _index++;
        }
        return current;
    }

    private ExprNode ParseAddExpr()
    {
        ExprNode left = ParseMulExpr();
        while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            Token op = Advance();
            ExprNode right = ParseMulExpr();
            left = new BinaryNode(
                op.Kind == TokenKind.Plus ? BinaryOperator.Add : BinaryOperator.Subtract,
                left,
                right
            );
        }
        return left;
    }

    private ExprNode ParseMulExpr()
    {
        ExprNode left = ParsePowExpr();
        while (Current.Kind is TokenKind.Star or TokenKind.Slash)
        {
            Token op = Advance();
            ExprNode right = ParsePowExpr();
            left = new BinaryNode(
                op.Kind == TokenKind.Star ? BinaryOperator.Multiply : BinaryOperator.Divide,
                left,
                right
            );
        }
        return left;
    }

    private ExprNode ParsePowExpr()
    {
        ExprNode left = ParseUnaryExpr();
        if (Current.Kind == TokenKind.Caret)
        {
            Advance();
            ExprNode right = ParsePowExpr(); // Right-associative
            return new BinaryNode(BinaryOperator.Power, left, right);
        }
        return left;
    }

    private ExprNode ParseUnaryExpr()
    {
        if (Current.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            Token op = Advance();
            ExprNode operand = ParseUnaryExpr();
            return new UnaryNode(
                op.Kind == TokenKind.Plus ? UnaryOperator.Plus : UnaryOperator.Minus,
                operand
            );
        }
        return ParsePrimary();
    }

    private ExprNode ParsePrimary()
    {
        Token tok = Current;
        switch (tok.Kind)
        {
            case TokenKind.Number:
            {
                Advance();
                string? unitToken = null;
                if (Current.Kind == TokenKind.Identifier &&
                    UnitConverter.TryParseUnitToken(Current.Text, out _, out _))
                {
                    unitToken = Advance().Text;
                }
                return new NumberNode(tok.NumericValue, unitToken);
            }

            case TokenKind.Identifier:
            {
                Advance();
                if (Current.Kind == TokenKind.LeftParen)
                {
                    Advance(); // '('
                    var args = new List<ExprNode>();
                    if (Current.Kind != TokenKind.RightParen)
                    {
                        args.Add(ParseAddExpr());
                        while (Current.Kind == TokenKind.Comma)
                        {
                            Advance();
                            args.Add(ParseAddExpr());
                        }
                    }

                    if (Current.Kind != TokenKind.RightParen)
                    {
                        throw new ExpressionParseException("Expected ')'.", Current.Position);
                    }
                    Advance();
                    return new CallNode(tok.Text, args);
                }
                return new IdentifierNode(tok.Text);
            }

            case TokenKind.LeftParen:
            {
                Advance();
                ExprNode inner = ParseAddExpr();
                if (Current.Kind != TokenKind.RightParen)
                {
                    throw new ExpressionParseException("Expected ')'.", Current.Position);
                }
                Advance();
                return inner;
            }

            default:
                throw new ExpressionParseException(
                    $"Unexpected token '{(string.IsNullOrEmpty(tok.Text) ? "<end>" : tok.Text)}'.",
                    tok.Position
                );
        }
    }
}
