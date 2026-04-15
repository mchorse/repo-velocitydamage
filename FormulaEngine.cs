using System;
using System.Collections.Generic;
using System.Globalization;

namespace VelocityDamage;

internal sealed class FormulaEngine
{
    private readonly Dictionary<string, VariableBinding> _variables = new(StringComparer.OrdinalIgnoreCase);
    private IFormulaNode _root = new ConstantNode(0f);

    internal FormulaEngine()
    {}

    internal static bool TryCreate(string expression, out FormulaEngine? engine, out string? error)
    {
        engine = new FormulaEngine();

        return engine.TryParse(expression, out error);
    }

    internal static FormulaEngine FromKnownValid(string expression)
    {
        if (!TryCreate(expression, out FormulaEngine? engine, out _))
        {
            throw new InvalidOperationException("Expected valid formula.");
        }

        return engine!;
    }

    internal void RegisterVariable(string name, float initialValue = 0f)
    {
        _variables[name] = new VariableBinding(initialValue);
    }

    internal void SetVariableValue(string name, float value)
    {
        if (_variables.TryGetValue(name, out VariableBinding? binding))
        {
            binding.Value = value;
        }
    }

    internal bool TryParse(string expression, out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "Expression is empty.";
            return false;
        }

        if (!Tokenize(expression, out List<Token>? tokens, out error) || tokens is null)
        {
            return false;
        }

        var parser = new Parser(tokens);

        if (!parser.TryParseExpression(_variables, out IFormulaNode? root, out error) || root is null)
        {
            return false;
        }

        if (!parser.IsAtEnd)
        {
            error = $"Unexpected token '{parser.Current.Text}'.";

            return false;
        }

        _root = root;

        return true;
    }

    internal bool TryEvaluate(out float value, out string? error) => _root.TryEvaluate(out value, out error);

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

                tokens.Add(new Token(TokenType.Number, numText, number));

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

                string name = expression[start..i];

                tokens.Add(new Token(TokenType.Variable, name, 0f));

                continue;
            }

            if (c is '+' or '-' or '*' or '/' or '%' or '^' or '(' or ')')
            {
                tokens.Add(new Token(TokenType.Symbol, c.ToString(), 0f));

                i++;

                continue;
            }

            error = $"Unexpected character '{c}'.";

            return false;
        }

        tokens.Add(new Token(TokenType.End, string.Empty, 0f));

        return true;
    }

    private interface IFormulaNode
    {
        bool TryEvaluate(out float value, out string? error);
    }

    private sealed class ConstantNode : IFormulaNode
    {
        private readonly float _value;
        internal ConstantNode(float value) => _value = value;

        public bool TryEvaluate(out float value, out string? error)
        {
            value = _value;
            error = null;

            return true;
        }
    }

    private sealed class VariableBinding
    {
        internal float Value { get; set; }
        internal VariableBinding(float value) => Value = value;
    }

    private sealed class VariableNode : IFormulaNode
    {
        private readonly string _name;
        private readonly VariableBinding _binding;

        internal VariableNode(string name, VariableBinding binding)
        {
            _name = name;
            _binding = binding;
        }

        public bool TryEvaluate(out float value, out string? error)
        {
            value = _binding.Value;
            error = null;

            return true;
        }
    }

    private sealed class UnaryNegateNode : IFormulaNode
    {
        private readonly IFormulaNode _inner;
        internal UnaryNegateNode(IFormulaNode inner) => _inner = inner;

        public bool TryEvaluate(out float value, out string? error)
        {
            if (!_inner.TryEvaluate(out float innerValue, out error))
            {
                value = 0f;
                return false;
            }

            value = -innerValue;

            return true;
        }
    }

    private sealed class BinaryOperatorNode : IFormulaNode
    {
        private readonly string _operator;
        private readonly IFormulaNode _left;
        private readonly IFormulaNode _right;

        internal BinaryOperatorNode(string @operator, IFormulaNode left, IFormulaNode right)
        {
            _operator = @operator;
            _left = left;
            _right = right;
        }

        public bool TryEvaluate(out float value, out string? error)
        {
            value = 0f;

            if (!_left.TryEvaluate(out float leftValue, out error))
            {
                return false;
            }

            if (!_right.TryEvaluate(out float rightValue, out error))
            {
                return false;
            }

            value = _operator switch
            {
                "+" => leftValue + rightValue,
                "-" => leftValue - rightValue,
                "*" => leftValue * rightValue,
                "/" => Math.Abs(rightValue) < 0.00001f ? 0f : leftValue / rightValue,
                "%" => Math.Abs(rightValue) < 0.00001f ? 0f : leftValue % rightValue,
                "^" => (float)Math.Pow(leftValue, rightValue),
                _ => throw new InvalidOperationException($"Unsupported operator '{_operator}'.")
            };

            error = null;

            return true;
        }
    }

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _index;

        internal Parser(List<Token> tokens)
        {
            _tokens = tokens;
            _index = 0;
        }

        internal Token Current => _tokens[_index];
        internal bool IsAtEnd => Current.Type == TokenType.End;

        internal bool TryParseExpression(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            return TryParseAddSub(variables, out node, out error);
        }

        private bool TryParseAddSub(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            if (!TryParseMulDiv(variables, out node, out error) || node is null)
            {
                return false;
            }

            while (Match("+") || Match("-"))
            {
                string op = Previous().Text;

                if (!TryParseMulDiv(variables, out IFormulaNode? right, out error) || right is null)
                {
                    return false;
                }

                node = new BinaryOperatorNode(op, node, right);
            }

            return true;
        }

        private bool TryParseMulDiv(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            if (!TryParsePowMod(variables, out node, out error) || node is null)
            {
                return false;
            }

            while (Match("*") || Match("/"))
            {
                string op = Previous().Text;

                if (!TryParsePowMod(variables, out IFormulaNode? right, out error) || right is null)
                {
                    return false;
                }

                node = new BinaryOperatorNode(op, node, right);
            }

            return true;
        }

        // User requested ^ and % with the same precedence level.
        private bool TryParsePowMod(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            if (!TryParseUnary(variables, out node, out error) || node is null)
            {
                return false;
            }

            while (Match("^") || Match("%"))
            {
                string op = Previous().Text;
                
                if (!TryParseUnary(variables, out IFormulaNode? right, out error) || right is null)
                {
                    return false;
                }

                node = new BinaryOperatorNode(op, node, right);
            }

            return true;
        }

        private bool TryParseUnary(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            error = null;

            if (Match("-"))
            {
                if (!TryParseUnary(variables, out IFormulaNode? inner, out error) || inner is null)
                {
                    node = null;
                    return false;
                }

                node = new UnaryNegateNode(inner);

                return true;
            }

            return TryParsePrimary(variables, out node, out error);
        }

        private bool TryParsePrimary(Dictionary<string, VariableBinding> variables, out IFormulaNode? node, out string? error)
        {
            error = null;

            if (MatchType(TokenType.Number))
            {
                node = new ConstantNode(Previous().NumberValue);

                return true;
            }

            if (MatchType(TokenType.Variable))
            {
                string variableName = Previous().Text;

                if (!variables.TryGetValue(variableName, out VariableBinding? binding))
                {
                    error = $"Unknown variable '{variableName}'. Register variables before parsing.";
                    node = null;

                    return false;
                }

                node = new VariableNode(variableName, binding);

                return true;
            }

            if (Match("("))
            {
                if (!TryParseExpression(variables, out node, out error) || node is null)
                {
                    return false;
                }

                if (!Match(")"))
                {
                    error = "Missing closing parenthesis.";

                    return false;
                }

                return true;
            }

            error = $"Unexpected token '{Current.Text}'.";
            node = null;

            return false;
        }

        private bool Match(string symbol)
        {
            if (Current.Type == TokenType.Symbol && Current.Text == symbol)
            {
                _index++;

                return true;
            }

            return false;
        }

        private bool MatchType(TokenType type)
        {
            if (Current.Type == type)
            {
                _index++;
                
                return true;
            }

            return false;
        }

        private Token Previous() => _tokens[_index - 1];
    }

    private enum TokenType
    {
        Number,
        Variable,
        Symbol,
        End
    }

    private readonly struct Token
    {
        internal readonly TokenType Type;
        internal readonly string Text;
        internal readonly float NumberValue;

        internal Token(TokenType type, string text, float numberValue)
        {
            Type = type;
            Text = text;
            NumberValue = numberValue;
        }
    }
}