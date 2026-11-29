// Copyright © 2024-Present The Cloud Streams Authors
//
// Licensed under the Apache License, Version 2.0 (the "License"),
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System.Globalization;
using System.Text.RegularExpressions;

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Parses CloudEvents SQL expressions, following the precedence of the specification's grammar
/// </summary>
/// <remarks>
/// From the highest precedence to the lowest: function invocations, literals, attributes and subexpressions; <c>NOT</c>, unary <c>-</c> and <c>EXISTS</c>; <c>LIKE</c>
/// and <c>IN</c>; <c>*</c>, <c>/</c> and <c>%</c>; <c>+</c> and <c>-</c>; comparisons; and <c>AND</c>, <c>OR</c> and <c>XOR</c>, which share the same precedence and
/// associate to the right, as in the grammar the reference implementations are generated from
/// </remarks>
sealed partial class CesqlParser
{

    readonly List<CesqlToken> _tokens;
    int _index;

    CesqlParser(string expression) => this._tokens = CesqlLexer.Tokenize(expression);

    CesqlToken Current => this._tokens[this._index];

    /// <summary>
    /// Parses the specified expression
    /// </summary>
    /// <param name="expression">The expression to parse</param>
    /// <returns>The root of the expression's syntax tree</returns>
    /// <exception cref="CesqlParseException">The expression is not valid</exception>
    public static CesqlNode Parse(string expression)
    {
        var parser = new CesqlParser(expression);
        var root = parser.ParseLogic();
        if (parser.Current.Kind != CesqlTokenKind.End) throw Unexpected(parser.Current, "the end of the expression");
        return root;
    }

    CesqlToken Advance() => this._tokens[this._index++];

    bool Accept(CesqlTokenKind kind)
    {
        if (this.Current.Kind != kind) return false;
        this._index++;
        return true;
    }

    CesqlToken Expect(CesqlTokenKind kind, string expected) => this.Current.Kind == kind ? this.Advance() : throw Unexpected(this.Current, expected);

    static CesqlParseException Unexpected(CesqlToken token, string expected) => new(token.Kind == CesqlTokenKind.End
        ? $"Unexpected end of the expression: expected {expected}"
        : $"Unexpected '{token.Text}': expected {expected}", token.Position);

    CesqlNode ParseLogic()
    {
        var left = this.ParseComparison();
        var @operator = this.Current.Kind switch
        {
            CesqlTokenKind.And => CesqlBinaryOperator.And,
            CesqlTokenKind.Or => CesqlBinaryOperator.Or,
            CesqlTokenKind.Xor => CesqlBinaryOperator.Xor,
            _ => (CesqlBinaryOperator?)null
        };
        if (!@operator.HasValue) return left;
        this.Advance();
        return new CesqlBinary(@operator.Value, left, this.ParseLogic());
    }

    CesqlNode ParseComparison()
    {
        var left = this.ParseAdditive();
        while (true)
        {
            CesqlBinaryOperator? @operator = this.Current.Kind switch
            {
                CesqlTokenKind.Equal => CesqlBinaryOperator.Equal,
                CesqlTokenKind.NotEqual or CesqlTokenKind.LessGreater => CesqlBinaryOperator.NotEqual,
                CesqlTokenKind.Less => CesqlBinaryOperator.Less,
                CesqlTokenKind.LessOrEqual => CesqlBinaryOperator.LessOrEqual,
                CesqlTokenKind.Greater => CesqlBinaryOperator.Greater,
                CesqlTokenKind.GreaterOrEqual => CesqlBinaryOperator.GreaterOrEqual,
                _ => null
            };
            if (!@operator.HasValue) return left;
            this.Advance();
            left = new CesqlBinary(@operator.Value, left, this.ParseAdditive());
        }
    }

    CesqlNode ParseAdditive()
    {
        var left = this.ParseMultiplicative();
        while (this.Current.Kind is CesqlTokenKind.Plus or CesqlTokenKind.Minus)
        {
            var @operator = this.Advance().Kind == CesqlTokenKind.Plus ? CesqlBinaryOperator.Add : CesqlBinaryOperator.Subtract;
            left = new CesqlBinary(@operator, left, this.ParseMultiplicative());
        }
        return left;
    }

    CesqlNode ParseMultiplicative()
    {
        var left = this.ParsePostfix();
        while (this.Current.Kind is CesqlTokenKind.Star or CesqlTokenKind.Slash or CesqlTokenKind.Percent)
        {
            var @operator = this.Advance().Kind switch
            {
                CesqlTokenKind.Star => CesqlBinaryOperator.Multiply,
                CesqlTokenKind.Slash => CesqlBinaryOperator.Divide,
                _ => CesqlBinaryOperator.Modulo
            };
            left = new CesqlBinary(@operator, left, this.ParsePostfix());
        }
        return left;
    }

    CesqlNode ParsePostfix()
    {
        var operand = this.ParseUnary();
        while (true)
        {
            var negated = false;
            if (this.Current.Kind == CesqlTokenKind.Not && this._tokens[this._index + 1].Kind is CesqlTokenKind.Like or CesqlTokenKind.In)
            {
                this.Advance();
                negated = true;
            }
            if (this.Accept(CesqlTokenKind.Like))
            {
                // the pattern must be a string literal, as is, without casting
                var pattern = this.Expect(CesqlTokenKind.String, "the pattern of LIKE, which must be a string literal");
                operand = new CesqlLike(operand, pattern.Text, negated);
                continue;
            }
            if (this.Accept(CesqlTokenKind.In))
            {
                this.Expect(CesqlTokenKind.LeftParenthesis, "the '(' that opens the set of IN");
                var set = new List<CesqlNode>() { this.ParseLogic() };
                while (this.Accept(CesqlTokenKind.Comma)) set.Add(this.ParseLogic());
                this.Expect(CesqlTokenKind.RightParenthesis, "',' or the ')' that closes the set of IN");
                operand = new CesqlIn(operand, set, negated);
                continue;
            }
            return operand;
        }
    }

    CesqlNode ParseUnary()
    {
        var token = this.Current;
        switch (token.Kind)
        {
            case CesqlTokenKind.Not:
                this.Advance();
                return new CesqlNot(this.ParseUnary());
            case CesqlTokenKind.Minus:
            case CesqlTokenKind.Plus:
                this.Advance();
                // a sign followed by digits is part of an integer literal, so that -2147483648 is a valid literal
                if (this.Current.Kind == CesqlTokenKind.Integer && this.Current.Adjacent) return this.ParseInteger(this.Advance(), token.Kind == CesqlTokenKind.Minus ? "-" : "+", token.Position);
                if (token.Kind == CesqlTokenKind.Plus) throw Unexpected(this.Current, "an integer literal after '+'");
                return new CesqlNegation(this.ParseUnary());
            case CesqlTokenKind.Exists:
                this.Advance();
                var name = this.Expect(CesqlTokenKind.Word, "the name of an attribute after EXISTS");
                return new CesqlExists(ToAttributeName(name));
            default:
                return this.ParsePrimary();
        }
    }

    CesqlNode ParsePrimary()
    {
        var token = this.Advance();
        switch (token.Kind)
        {
            case CesqlTokenKind.True: return new CesqlLiteral(CesqlValue.True);
            case CesqlTokenKind.False: return new CesqlLiteral(CesqlValue.False);
            case CesqlTokenKind.String: return new CesqlLiteral(CesqlValue.String(token.Text));
            case CesqlTokenKind.Integer: return this.ParseInteger(token, string.Empty, token.Position);
            case CesqlTokenKind.LeftParenthesis:
                var expression = this.ParseLogic();
                this.Expect(CesqlTokenKind.RightParenthesis, "')'");
                return expression;
            case CesqlTokenKind.Word when this.Current.Kind == CesqlTokenKind.LeftParenthesis:
                if (!FunctionNamePattern().IsMatch(token.Text)) throw new CesqlParseException($"'{token.Text}' is not a valid function name: it must be made of letters and underscores, starting with a letter", token.Position);
                this.Advance();
                var arguments = new List<CesqlNode>();
                if (!this.Accept(CesqlTokenKind.RightParenthesis))
                {
                    arguments.Add(this.ParseLogic());
                    while (this.Accept(CesqlTokenKind.Comma)) arguments.Add(this.ParseLogic());
                    this.Expect(CesqlTokenKind.RightParenthesis, $"',' or the ')' that closes the arguments of {token.Text.ToUpperInvariant()}");
                }
                return new CesqlInvocation(token.Text, CesqlFunction.Resolve(token.Text, arguments.Count), arguments);
            case CesqlTokenKind.Word:
                return new CesqlAttribute(ToAttributeName(token));
            default:
                this._index--;
                throw Unexpected(token, "an expression");
        }
    }

    CesqlLiteral ParseInteger(CesqlToken digits, string sign, int position)
    {
        if (!int.TryParse(sign + digits.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)) throw new CesqlParseException($"{sign}{digits.Text} is not a 32 bit integer", position);
        return new CesqlLiteral(CesqlValue.Integer(value));
    }

    static string ToAttributeName(CesqlToken token)
    {
        // attribute names are made of letters and digits: identifiers are case insensitive, as the names of attributes are lower case
        if (!AttributeNamePattern().IsMatch(token.Text)) throw new CesqlParseException($"'{token.Text}' is not a valid attribute name: it must be made of letters and digits", token.Position);
        return token.Text.ToLowerInvariant();
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z_]*$")]
    private static partial Regex FunctionNamePattern();

    [GeneratedRegex("^[A-Za-z0-9]+$")]
    private static partial Regex AttributeNamePattern();

}
