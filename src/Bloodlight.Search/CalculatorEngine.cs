using System.Globalization;

namespace Bloodlight.Search;

/// <summary>
/// Safe recursive-descent arithmetic evaluator (no dynamic code execution).
/// Supports +, -, *, /, %, ^, parentheses, unary +/-, pi, e.
/// </summary>
public static class CalculatorEngine
{
    public static bool TryEvaluate(string expression, out string formattedResult)
    {
        formattedResult = string.Empty;
        var s = expression.Trim();
        if (string.IsNullOrEmpty(s) || s.Length > 256)
            return false;

        // Normalize visual multiply/divide glyphs
        s = s.Replace('×', '*').Replace('÷', '/');

        var parser = new Parser(s);
        if (!parser.TryParseAdd(out var value))
            return false;

        parser.SkipWs();
        if (parser.Pos != s.Length || !parser.SawOperatorOrConst)
            return false;

        if (!double.IsFinite(value))
            return false;

        formattedResult = Format(value);
        return true;
    }

    private static string Format(double v)
    {
        if (Math.Abs(v) < 1e15 && Math.Abs(v - Math.Round(v)) < 1e-10)
            return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);

        return v.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private sealed class Parser(string src)
    {
        public int Pos;
        public bool SawOperatorOrConst;
        private int _depth;

        public void SkipWs()
        {
            while (Pos < src.Length && char.IsWhiteSpace(src[Pos]))
                Pos++;
        }

        private char Peek()
        {
            SkipWs();
            return Pos < src.Length ? src[Pos] : '\0';
        }

        public bool TryParseAdd(out double value)
        {
            if (!TryParseMul(out value)) return false;
            while (true)
            {
                var ch = Peek();
                if (ch is '+' or '-')
                {
                    Pos++;
                    SawOperatorOrConst = true;
                    if (!TryParseMul(out var right)) return false;
                    value = ch == '+' ? value + right : value - right;
                }
                else break;
            }
            return double.IsFinite(value);
        }

        private bool TryParseMul(out double value)
        {
            if (!TryParseUnary(out value)) return false;
            while (true)
            {
                var ch = Peek();
                if (ch is '*' or '/' or '%')
                {
                    Pos++;
                    SawOperatorOrConst = true;
                    if (!TryParseUnary(out var right)) return false;
                    if (ch == '*') value *= right;
                    else if (ch == '/')
                    {
                        if (right == 0) return false;
                        value /= right;
                    }
                    else
                    {
                        if (right == 0) return false;
                        value %= right;
                    }
                }
                else break;
            }
            return double.IsFinite(value);
        }

        private bool TryParseUnary(out double value)
        {
            var ch = Peek();
            if (ch == '+')
            {
                Pos++;
                SawOperatorOrConst = true;
                return TryParseUnary(out value);
            }
            if (ch == '-')
            {
                Pos++;
                SawOperatorOrConst = true;
                if (!TryParseUnary(out var inner)) { value = 0; return false; }
                value = -inner;
                return true;
            }
            return TryParsePower(out value);
        }

        private bool TryParsePower(out double value)
        {
            if (!TryParsePrimary(out value)) return false;
            if (Peek() == '^')
            {
                Pos++;
                SawOperatorOrConst = true;
                if (!TryParseUnary(out var exp)) return false;
                value = Math.Pow(value, exp);
                return double.IsFinite(value);
            }
            return true;
        }

        private bool TryParsePrimary(out double value)
        {
            value = 0;
            if (_depth > 32) return false;
            var ch = Peek();
            if (ch == '(')
            {
                Pos++;
                _depth++;
                SawOperatorOrConst = true;
                var ok = TryParseAdd(out value);
                _depth--;
                if (!ok || Peek() != ')') return false;
                Pos++;
                return true;
            }
            if (char.IsAsciiDigit(ch) || ch == '.')
            {
                var start = Pos;
                while (Pos < src.Length && (char.IsAsciiDigit(src[Pos]) || src[Pos] == '.'))
                    Pos++;
                return double.TryParse(src[start..Pos], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            }
            if (char.IsAsciiLetter(ch))
            {
                var start = Pos;
                while (Pos < src.Length && char.IsAsciiLetter(src[Pos]))
                    Pos++;
                var ident = src[start..Pos].ToLowerInvariant();
                if (ident == "pi") { SawOperatorOrConst = true; value = Math.PI; return true; }
                if (ident == "e") { SawOperatorOrConst = true; value = Math.E; return true; }
                return false;
            }
            return false;
        }
    }
}
