using System.Globalization;

namespace ParaDraft.Expressions;

public enum TokenKind
{
    Number,
    Identifier,
    Plus,
    Minus,
    Star,
    Slash,
    Caret,
    LeftParen,
    RightParen,
    Comma,
    EndOfInput
}

public readonly record struct Token(TokenKind Kind, string Text, double NumericValue, int Position);

public static class Lexer
{
    public static IReadOnlyList<Token> Tokenize(string input)
    {
        if (input is null)
        {
            throw new ExpressionParseException("Expression cannot be null.", 0);
        }

        var tokens = new List<Token>();
        int i = 0;
        int len = input.Length;

        while (i < len)
        {
            char c = input[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (char.IsDigit(c) || (c == '.' && i + 1 < len && char.IsDigit(input[i + 1])))
            {
                int start = i;
                bool seenDot = false;
                while (i < len)
                {
                    char ch = input[i];
                    if (char.IsDigit(ch))
                    {
                        i++;
                    }
                    else if (ch == '.' && !seenDot)
                    {
                        seenDot = true;
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                // Scientific notation exponent (e.g., 1e-3, 2.5E+4)
                if (i < len && (input[i] == 'e' || input[i] == 'E'))
                {
                    int expPos = i;
                    int next = i + 1;
                    if (next < len && (input[next] == '+' || input[next] == '-'))
                    {
                        next++;
                    }
                    if (next < len && char.IsDigit(input[next]))
                    {
                        i = next;
                        while (i < len && char.IsDigit(input[i]))
                        {
                            i++;
                        }
                    }
                    else
                    {
                        i = expPos;
                    }
                }

                string raw = input[start..i];
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                {
                    throw new ExpressionParseException($"Invalid numeric literal '{raw}'.", start);
                }

                tokens.Add(new Token(TokenKind.Number, raw, value, start));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                i++;
                while (i < len && (char.IsLetterOrDigit(input[i]) || input[i] == '_'))
                {
                    i++;
                }
                string ident = input[start..i];
                tokens.Add(new Token(TokenKind.Identifier, ident, 0.0, start));
                continue;
            }

            switch (c)
            {
                case '+':
                    tokens.Add(new Token(TokenKind.Plus, "+", 0.0, i++));
                    break;
                case '-':
                    tokens.Add(new Token(TokenKind.Minus, "-", 0.0, i++));
                    break;
                case '*':
                    tokens.Add(new Token(TokenKind.Star, "*", 0.0, i++));
                    break;
                case '/':
                    tokens.Add(new Token(TokenKind.Slash, "/", 0.0, i++));
                    break;
                case '^':
                    tokens.Add(new Token(TokenKind.Caret, "^", 0.0, i++));
                    break;
                case '(':
                    tokens.Add(new Token(TokenKind.LeftParen, "(", 0.0, i++));
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.RightParen, ")", 0.0, i++));
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, ",", 0.0, i++));
                    break;
                default:
                    throw new ExpressionParseException($"Unexpected character '{c}'.", i);
            }
        }

        tokens.Add(new Token(TokenKind.EndOfInput, string.Empty, 0.0, len));
        return tokens;
    }
}
