using System;
using System.Collections.Generic;
using System.Globalization;

namespace VelocityDamage;

internal sealed class FormulaEngine
{
    private readonly List<Token> _rpn;

    private FormulaEngine(List<Token> rpn)
    {
        _rpn = rpn;
    }

    internal static bool TryCreate(string expression, out FormulaEngine? engine, out string? error)
    {
        engine = null;
        error = null;

        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "Expression is empty.";
            return false;
        }

        if (!Tokenize(expression, out List<Token>? infix, out error) || infix is null)
        {
            return false;
        }

        if (!ToRpn(infix, out List<Token>? rpn, out error) || rpn is null)
        {
            return false;
        }

        engine = new FormulaEngine(rpn);

        return true;
    }

    internal static FormulaEngine FromKnownValid(string expression)
    {
        if (!TryCreate(expression, out FormulaEngine? engine, out _))
        {
            throw new InvalidOperationException("Expected valid formula.");
        }

        return engine!;
    }

    internal bool TryEvaluate(Dictionary<string, float> variables, out float value, out string? error)
    {
        value = 0f;
        error = null;
        var stack = new Stack<float>();

        foreach (Token token in _rpn)
        {
            if (token.Type == TokenType.Number)
            {
                stack.Push(token.NumberValue);

                continue;
            }

            if (token.Type == TokenType.Variable)
            {
                if (!variables.TryGetValue(token.Text, out float variableValue))
                {
                    error = $"Unknown variable '{token.Text}'.";

                    return false;
                }

                stack.Push(variableValue);

                continue;
            }

            if (stack.Count < 2)
            {
                error = "Malformed expression.";

                return false;
            }

            float right = stack.Pop();
            float left = stack.Pop();
            float result = token.Text switch
            {
                "+" => left + right,
                "-" => left - right,
                "*" => left * right,
                "/" => Math.Abs(right) < 0.00001f ? 0f : left / right,
                "%" => Math.Abs(right) < 0.00001f ? 0f : left % right,
                "^" => (float)Math.Pow(left, right),
                _ => throw new InvalidOperationException($"Unsupported operator '{token.Text}'.")
            };
            stack.Push(result);
        }

        if (stack.Count != 1)
        {
            error = "Malformed expression.";

            return false;
        }

        value = stack.Pop();

        return true;
    }

    private static bool Tokenize(string expression, out List<Token>? tokens, out string? error)
    {
        tokens = new List<Token>();
        error = null;

        int i = 0;

        while (i < expression.Length)
        {
            char c = expression[i];

            if (char.IsWhiteSpace(c))
            {
                i++;

                continue;
            }

            if (char.IsDigit(c) || c == '.')
            {
                int start = i;
                i++;

                while (i < expression.Length && (char.IsDigit(expression[i]) || expression[i] == '.'))
                {
                    i++;
                }

                string numText = expression[start..i];

                if (!float.TryParse(numText, NumberStyles.Float, CultureInfo.InvariantCulture, out float number))
                {
                    error = $"Invalid number '{numText}'.";

                    return false;
                }

                tokens.Add(Token.Number(number));

                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;

                i++;
                
                while (i < expression.Length && (char.IsLetterOrDigit(expression[i]) || expression[i] == '_'))
                {
                    i++;
                }

                tokens.Add(Token.Variable(expression[start..i]));
                
                continue;
            }

            if (c is '+' or '-' or '*' or '/' or '%' or '^' or '(' or ')')
            {
                tokens.Add(Token.Symbol(c.ToString()));

                i++;
                
                continue;
            }

            error = $"Unexpected character '{c}'.";

            return false;
        }

        return true;
    }

    private static bool ToRpn(List<Token> infix, out List<Token>? rpn, out string? error)
    {
        rpn = new List<Token>();
        error = null;
        var ops = new Stack<Token>();
        bool expectOperand = true;

        foreach (Token token in infix)
        {
            if (token.Type == TokenType.Number || token.Type == TokenType.Variable)
            {
                rpn.Add(token);

                expectOperand = false;

                continue;
            }

            if (token.Text == "(")
            {
                ops.Push(token);
                
                expectOperand = true;

                continue;
            }

            if (token.Text == ")")
            {
                bool foundLeftParen = false;

                while (ops.Count > 0)
                {
                    Token popped = ops.Pop();

                    if (popped.Text == "(")
                    {
                        foundLeftParen = true;

                        break;
                    }

                    rpn.Add(popped);
                }

                if (!foundLeftParen)
                {
                    error = "Mismatched parentheses.";

                    return false;
                }

                expectOperand = false;

                continue;
            }

            if (expectOperand && token.Text == "-")
            {
                rpn.Add(Token.Number(0f));
            }
            else if (expectOperand)
            {
                error = $"Operator '{token.Text}' cannot appear here.";

                return false;
            }

            while (ops.Count > 0 && IsOperator(ops.Peek()) && Precedence(ops.Peek()) >= Precedence(token))
            {
                rpn.Add(ops.Pop());
            }

            ops.Push(token);

            expectOperand = true;
        }

        while (ops.Count > 0)
        {
            Token popped = ops.Pop();

            if (popped.Text is "(" or ")")
            {
                error = "Mismatched parentheses.";

                return false;
            }

            rpn.Add(popped);
        }

        return true;
    }

    private static bool IsOperator(Token token) => token.Type == TokenType.Symbol && token.Text is "+" or "-" or "*" or "/" or "%" or "^";

    private static int Precedence(Token token) => token.Text switch
    {
        "^" or "%" => 3,
        "*" or "/" => 2,
        _ => 1
    };

    private enum TokenType
    {
        Number,
        Variable,
        Symbol
    }

    private readonly struct Token
    {
        internal readonly TokenType Type;
        internal readonly string Text;
        internal readonly float NumberValue;

        private Token(TokenType type, string text, float numberValue)
        {
            Type = type;
            Text = text;
            NumberValue = numberValue;
        }

        internal static Token Number(float value) => new(TokenType.Number, string.Empty, value);
        internal static Token Variable(string name) => new(TokenType.Variable, name, 0f);
        internal static Token Symbol(string symbol) => new(TokenType.Symbol, symbol, 0f);
    }
}