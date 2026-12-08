using System.Globalization;

namespace FoxOffice.Core;

/// <summary>A bounded, deterministic spreadsheet formula evaluator. Raw formulas are never overwritten by results.</summary>
public static class FormulaEngine
{
    public static IReadOnlyList<IReadOnlyList<string>> Recalculate(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows); if (rows.Count > 1048576) throw new ArgumentException("Too many rows."); int width = rows.Count == 0 ? 0 : rows.Max(r => r.Count); if (width > 16384) throw new ArgumentException("Too many columns."); if ((long)rows.Count * Math.Max(width, 1) > 2_000_000) throw new ArgumentException("Formula worksheet exceeds two million cells.");
        var output = rows.Select(r => Enumerable.Range(0, width).Select(c => c < r.Count ? r[c] ?? "" : "").ToArray()).ToArray(); var cache = new Dictionary<(int Row, int Column), Value>(); var visiting = new HashSet<(int Row, int Column)>();
        Value Get(int row, int column)
        {
            if (row < 0 || column < 0 || row >= output.Length || column >= width) throw new FormulaError("#REF!"); var key = (row, column); if (cache.TryGetValue(key, out var cached)) return cached; if (!visiting.Add(key)) throw new FormulaError("#CYCLE!"); if (visiting.Count > 256) throw new FormulaError("#CYCLE!");
            try { string raw = output[row][column]; Value value = raw.Length > 1 && raw[0] == '=' && !raw.StartsWith("==", StringComparison.Ordinal) ? new Parser(raw[1..], Get).Parse() : Value.Parse(raw); cache[key] = value; output[row][column] = value.Display(); return value; }
            catch (FormulaError error) { var value = Value.ErrorValue(error.Code); cache[key] = value; output[row][column] = error.Code; return value; }
            finally { visiting.Remove(key); }
        }
        for (int r = 0; r < output.Length; r++) for (int c = 0; c < width; c++) if (output[r][c].StartsWith("=", StringComparison.Ordinal)) _ = Get(r, c); return output.Select(r => (IReadOnlyList<string>)r).ToList();
    }

    private readonly struct Value
    {
        public object? Data { get; } public string? Error { get; }
        public Value(object? data) { Data = data; Error = null; }
        private Value(string error, bool _) { Data = null; Error = error; }
        public static Value ErrorValue(string code) => new(code, true);
        public static Value Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? new Value(number) : text.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ? new Value(true) : text.Equals("FALSE", StringComparison.OrdinalIgnoreCase) ? new Value(false) : new Value(text);
        public void Throw() { if (Error is not null) throw new FormulaError(Error); }
        public double Number() { Throw(); return Data switch { null => 0, double n => n, bool b => b ? 1 : 0, string s when s.Length == 0 => 0, string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) => n, _ => throw new FormulaError("#VALUE!") }; }
        public string Text() { Throw(); return Data switch { null => "", double n => n.ToString("G15", CultureInfo.InvariantCulture), bool b => b ? "TRUE" : "FALSE", string s => s, _ => throw new FormulaError("#VALUE!") }; }
        public bool Boolean() { Throw(); return Data switch { bool b => b, double n => n != 0, null => false, string s when bool.TryParse(s, out bool b) => b, string s => Number() != 0, _ => throw new FormulaError("#VALUE!") }; }
        public string Display() { if (Error is not null) return Error; return Text(); }
        public IEnumerable<Value> Flatten() { Throw(); if (Data is IEnumerable<Value> values) { foreach (var value in values) yield return value; } else yield return this; }
    }

    private sealed class Parser
    {
        private readonly string text; private readonly Func<int, int, Value> get; private int position, steps;
        public Parser(string text, Func<int, int, Value> get) { if (text.Length > 8192) throw new FormulaError("#ERROR"); this.text = text; this.get = get; }
        public Value Parse() { Value result = Comparison(); Space(); if (position != text.Length) throw new FormulaError("#ERROR"); return result; }
        private Value Comparison()
        {
            Value left = Concat(); while (true) { Space(); string? op = Take("<=", ">=", "<>", "=", "<", ">"); if (op is null) return left; Value right = Concat(); left.Throw(); right.Throw(); int comparison; if (left.Data is double || right.Data is double) comparison = left.Number().CompareTo(right.Number()); else comparison = string.Compare(left.Text(), right.Text(), StringComparison.OrdinalIgnoreCase); return new Value(op switch { "=" => comparison == 0, "<>" => comparison != 0, "<" => comparison < 0, ">" => comparison > 0, "<=" => comparison <= 0, _ => comparison >= 0 }); }
        }
        private Value Concat() { Value left = Additive(); while (Take("&") is not null) { Value right = Additive(); left = new Value(left.Text() + right.Text()); } return left; }
        private Value Additive() { Value left = Multiplicative(); while (true) { string? op = Take("+", "-"); if (op is null) return left; Value right = Multiplicative(); double result = op == "+" ? left.Number() + right.Number() : left.Number() - right.Number(); left = Finite(result); } }
        private Value Multiplicative() { Value left = Power(); while (true) { string? op = Take("*", "/"); if (op is null) return left; Value right = Power(); double denominator = right.Number(); if (op == "/" && denominator == 0) throw new FormulaError("#DIV/0!"); left = Finite(op == "*" ? left.Number() * denominator : left.Number() / denominator); } }
        private Value Power() { Value left = Unary(); if (Take("^") is null) return left; Value right = Power(); return Finite(Math.Pow(left.Number(), right.Number())); }
        private Value Unary() { if (Take("+") is not null) return Unary(); if (Take("-") is not null) return Finite(-Unary().Number()); return Primary(); }
        private Value Primary()
        {
            Space(); Step(); if (position >= text.Length) throw new FormulaError("#ERROR"); char c = text[position];
            if (c == '(') { position++; Value value = Comparison(); Expect(")"); return value; }
            if (c == '"') { position++; var builder = new System.Text.StringBuilder(); while (position < text.Length) { char next = text[position++]; if (next == '"') { if (position < text.Length && text[position] == '"') { builder.Append('"'); position++; continue; } return new Value(builder.ToString()); } builder.Append(next); } throw new FormulaError("#ERROR"); }
            if (char.IsDigit(c) || c == '.') { int start = position; bool dot = false; while (position < text.Length && (char.IsDigit(text[position]) || text[position] == '.' && !dot)) { dot |= text[position] == '.'; position++; } if (position < text.Length && text[position] is 'E' or 'e') { position++; if (position < text.Length && text[position] is '+' or '-') position++; while (position < text.Length && char.IsDigit(text[position])) position++; } if (!double.TryParse(text[start..position], NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number)) throw new FormulaError("#VALUE!"); return new Value(number); }
            string identifier = Identifier(); if (identifier.Length == 0) throw new FormulaError("#ERROR"); Space();
            if (Take("(") is not null) { string function = identifier.ToUpperInvariant(); return function == "IF" ? IfFunction() : Function(function); }
            if (identifier.Equals("TRUE", StringComparison.OrdinalIgnoreCase)) return new Value(true); if (identifier.Equals("FALSE", StringComparison.OrdinalIgnoreCase)) return new Value(false);
            if (Take(":") is not null) { var end = Cell(identifier); string other = Identifier(); var last = Cell(other); var range = new List<Value>(); long count = (long)(Math.Abs(last.Row - end.Row) + 1) * (Math.Abs(last.Column - end.Column) + 1); if (count > 1_000_000) throw new FormulaError("#REF!"); for (int r = Math.Min(end.Row, last.Row); r <= Math.Max(end.Row, last.Row); r++) for (int column = Math.Min(end.Column, last.Column); column <= Math.Max(end.Column, last.Column); column++) range.Add(get(r, column)); return new Value(range); }
            var cell = Cell(identifier); return get(cell.Row, cell.Column);
        }
        private Value IfFunction()
        {
            Value condition = Comparison(); Expect(","); if (condition.Boolean()) { Value yes = Comparison(); Expect(","); SkipExpression(); Expect(")"); return yes; } SkipExpression(); Expect(","); Value no = Comparison(); Expect(")"); return no;
        }
        private void SkipExpression()
        {
            int depth = 0; bool quoted = false; Space(); int start = position;
            while (position < text.Length) { char c = text[position++]; if (c == '"') { if (quoted && position < text.Length && text[position] == '"') position++; else quoted = !quoted; continue; } if (quoted) continue; if (c == '(') depth++; else if (c == ')') { if (depth == 0) { position--; break; } depth--; } else if (c == ',' && depth == 0) { position--; break; } }
            if (quoted || depth != 0 || position == start) throw new FormulaError("#ERROR");
        }
        private Value Function(string name)
        {
            var args = new List<Value>(); Space(); if (Take(")") is null) { do { args.Add(Comparison()); } while (Take(",") is not null); Expect(")"); } Step(); if (args.Any(a => a.Error is not null)) throw new FormulaError(args.First(a => a.Error is not null).Error!);
            if (name == "IF") { Count(args, 3); return args[0].Boolean() ? args[1] : args[2]; }
            if (name == "CONCAT" || name == "TEXTJOIN") { if (args.Count == 0) throw new FormulaError("#VALUE!"); int skip = name == "TEXTJOIN" ? 2 : 0; if (args.Count < skip) throw new FormulaError("#VALUE!"); string separator = name == "TEXTJOIN" ? args[0].Text() : ""; bool ignoreEmpty = name != "TEXTJOIN" || args[1].Boolean(); var pieces = args.Skip(skip).SelectMany(a => a.Flatten()).Select(v => v.Text()).Where(s => !ignoreEmpty || s.Length > 0); return new Value(string.Join(separator, pieces)); }
            if (name is "LEN" or "UPPER" or "LOWER" or "ABS" or "SQRT" or "ROUND" or "POWER" or "MIN" or "MAX" or "SUM" or "AVERAGE" or "COUNT")
            {
                if (name is "LEN" or "UPPER" or "LOWER" or "ABS" or "SQRT") Count(args, 1);
                if (name == "ROUND" && args.Count is not (1 or 2)) throw new FormulaError("#VALUE!"); if (name == "POWER") Count(args, 2);
                if (name is "SUM" or "AVERAGE" or "COUNT" or "MIN" or "MAX" or "ROUND" or "POWER")
                {
                    if (args.Count == 0) throw new FormulaError("#VALUE!"); var values = args.SelectMany(a => a.Flatten()).ToList(); if (name == "COUNT") return new Value((double)values.Count(v => v.Data is double)); var numbers = values.Where(v => v.Data is not string s || s.Length > 0).Select(v => v.Number()).ToArray();
                    if (name == "SUM") return Finite(numbers.Sum()); if (name is "MIN" or "MAX" or "AVERAGE" && numbers.Length == 0) throw new FormulaError("#DIV/0!"); if (name == "ROUND" && (numbers.Length == 1 ? 0 : numbers[1]) is < -15 or > 15) throw new FormulaError("#NUM!");
                    return name switch { "AVERAGE" => Finite(numbers.Average()), "MIN" => new Value(numbers.Min()), "MAX" => new Value(numbers.Max()), "ROUND" => Finite(Math.Round(numbers[0], numbers.Length == 1 ? 0 : (int)numbers[1], MidpointRounding.AwayFromZero)), "POWER" => Finite(Math.Pow(numbers[0], numbers[1])), _ => throw new FormulaError("#NAME?") };
                }
                string value = args[0].Text(); return name switch { "LEN" => new Value((double)value.Length), "UPPER" => new Value(value.ToUpperInvariant()), "LOWER" => new Value(value.ToLowerInvariant()), "ABS" => Finite(Math.Abs(args[0].Number())), "SQRT" => Finite(Math.Sqrt(args[0].Number())), _ => throw new FormulaError("#NAME?") };
            }
            throw new FormulaError("#NAME?");
        }
        private string Identifier() { Space(); int start = position; if (position < text.Length && text[position] == '$') position++; while (position < text.Length && char.IsLetter(text[position])) position++; if (position < text.Length && text[position] == '$') position++; while (position < text.Length && char.IsDigit(text[position])) position++; return text[start..position]; }
        private static (int Row, int Column) Cell(string reference) { int i = reference.StartsWith('$') ? 1 : 0, column = 0; while (i < reference.Length && char.IsLetter(reference[i])) { int digit = char.ToUpperInvariant(reference[i++]) - 'A' + 1; if (digit is < 1 or > 26 || column > (16384 - digit) / 26) throw new FormulaError("#REF!"); column = column * 26 + digit; } if (column == 0) throw new FormulaError("#NAME?"); if (i < reference.Length && reference[i] == '$') i++; if (i >= reference.Length || !int.TryParse(reference[i..], NumberStyles.None, CultureInfo.InvariantCulture, out int row) || row < 1 || row > 1048576) throw new FormulaError("#NAME?"); return (row - 1, column - 1); }
        private static Value Finite(double value) => double.IsFinite(value) ? new Value(value) : throw new FormulaError("#NUM!"); private static void Count(List<Value> args, int count) { if (args.Count != count) throw new FormulaError("#VALUE!"); }
        private void Step() { if (++steps > 100_000) throw new FormulaError("#ERROR"); } private void Space() { while (position < text.Length && char.IsWhiteSpace(text[position])) position++; } private void Expect(string token) { if (Take(token) is null) throw new FormulaError("#ERROR"); } private string? Take(params string[] tokens) { Space(); foreach (string token in tokens) if (text.AsSpan(position).StartsWith(token, StringComparison.Ordinal)) { position += token.Length; Step(); return token; } return null; }
    }
    private sealed class FormulaError(string code) : Exception(code) { public string Code { get; } = code; }
}
