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

using System.Text;

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Enumerates the kinds of tokens of the CloudEvents SQL expression language
/// </summary>
enum CesqlTokenKind
{
    End,
    LeftParenthesis,
    RightParenthesis,
    Comma,
    Star,
    Slash,
    Percent,
    Plus,
    Minus,
    Equal,
    NotEqual,
    LessGreater,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Integer,
    String,
    Word,
    And,
    Or,
    Xor,
    Not,
    Like,
    Exists,
    In,
    True,
    False
}

/// <summary>
/// Represents a token of the CloudEvents SQL expression language
/// </summary>
/// <param name="Kind">The kind of token</param>
/// <param name="Text">The text of the token: the value of a string literal, the digits of an integer literal, or the word of an identifier</param>
/// <param name="Position">The zero-based position of the token in the expression</param>
/// <param name="Adjacent">A boolean indicating whether or not the token immediately follows the previous one, without whitespace</param>
readonly record struct CesqlToken(CesqlTokenKind Kind, string Text, int Position, bool Adjacent);

/// <summary>
/// Splits CloudEvents SQL expressions into tokens
/// </summary>
static class CesqlLexer
{

    static readonly Dictionary<string, CesqlTokenKind> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AND"] = CesqlTokenKind.And,
        ["OR"] = CesqlTokenKind.Or,
        ["XOR"] = CesqlTokenKind.Xor,
        ["NOT"] = CesqlTokenKind.Not,
        ["LIKE"] = CesqlTokenKind.Like,
        ["EXISTS"] = CesqlTokenKind.Exists,
        ["IN"] = CesqlTokenKind.In,
        ["TRUE"] = CesqlTokenKind.True,
        ["FALSE"] = CesqlTokenKind.False
    };

    /// <summary>
    /// Splits the specified expression into tokens
    /// </summary>
    /// <param name="expression">The expression to split</param>
    /// <returns>The tokens of the expression, the last of which is <see cref="CesqlTokenKind.End"/></returns>
    /// <exception cref="CesqlParseException">The expression contains an invalid character or an unterminated string literal</exception>
    public static List<CesqlToken> Tokenize(string expression)
    {
        var tokens = new List<CesqlToken>();
        var position = 0;
        var adjacent = false;
        while (true)
        {
            var start = position;
            while (position < expression.Length && char.IsWhiteSpace(expression[position])) position++;
            if (position > start) adjacent = false;
            if (position >= expression.Length)
            {
                tokens.Add(new(CesqlTokenKind.End, string.Empty, position, adjacent));
                return tokens;
            }
            var c = expression[position];
            var next = position + 1 < expression.Length ? expression[position + 1] : '\0';
            CesqlToken token;
            switch (c)
            {
                case '(': token = new(CesqlTokenKind.LeftParenthesis, "(", position++, adjacent); break;
                case ')': token = new(CesqlTokenKind.RightParenthesis, ")", position++, adjacent); break;
                case ',': token = new(CesqlTokenKind.Comma, ",", position++, adjacent); break;
                case '*': token = new(CesqlTokenKind.Star, "*", position++, adjacent); break;
                case '/': token = new(CesqlTokenKind.Slash, "/", position++, adjacent); break;
                case '%': token = new(CesqlTokenKind.Percent, "%", position++, adjacent); break;
                case '+': token = new(CesqlTokenKind.Plus, "+", position++, adjacent); break;
                case '-': token = new(CesqlTokenKind.Minus, "-", position++, adjacent); break;
                case '=': token = new(CesqlTokenKind.Equal, "=", position++, adjacent); break;
                case '!' when next == '=':
                    token = new(CesqlTokenKind.NotEqual, "!=", position, adjacent);
                    position += 2;
                    break;
                case '<' when next == '>':
                    token = new(CesqlTokenKind.LessGreater, "<>", position, adjacent);
                    position += 2;
                    break;
                case '<' when next == '=':
                    token = new(CesqlTokenKind.LessOrEqual, "<=", position, adjacent);
                    position += 2;
                    break;
                case '<': token = new(CesqlTokenKind.Less, "<", position++, adjacent); break;
                case '>' when next == '=':
                    token = new(CesqlTokenKind.GreaterOrEqual, ">=", position, adjacent);
                    position += 2;
                    break;
                case '>': token = new(CesqlTokenKind.Greater, ">", position++, adjacent); break;
                case '\'':
                case '"':
                    var literalStart = position;
                    token = new(CesqlTokenKind.String, ReadString(expression, ref position), literalStart, adjacent);
                    break;
                default:
                    if (!char.IsAsciiLetterOrDigit(c) && c != '_') throw new CesqlParseException($"Unexpected character '{c}'", position);
                    var wordStart = position;
                    while (position < expression.Length && (char.IsAsciiLetterOrDigit(expression[position]) || expression[position] == '_')) position++;
                    var word = expression[wordStart..position];
                    if (word.All(char.IsAsciiDigit)) token = new(CesqlTokenKind.Integer, word, wordStart, adjacent);
                    else if (Keywords.TryGetValue(word, out var keyword)) token = new(keyword, word, wordStart, adjacent);
                    else token = new(CesqlTokenKind.Word, word, wordStart, adjacent);
                    break;
            }
            tokens.Add(token);
            adjacent = true;
        }
    }

    /// <summary>
    /// Reads the string literal that starts at the specified position
    /// </summary>
    /// <remarks>
    /// The delimiter is escaped with a backslash, or by doubling it. Any other backslash is kept as is, so that the patterns of <c>LIKE</c> can escape their wildcards
    /// </remarks>
    static string ReadString(string expression, ref int position)
    {
        var start = position;
        var quote = expression[position++];
        var value = new StringBuilder();
        while (position < expression.Length)
        {
            var c = expression[position];
            if (c == '\\' && position + 1 < expression.Length)
            {
                var escaped = expression[position + 1];
                if (escaped == quote) value.Append(quote);
                else value.Append(c).Append(escaped);
                position += 2;
                continue;
            }
            if (c == quote)
            {
                if (position + 1 < expression.Length && expression[position + 1] == quote)
                {
                    value.Append(quote);
                    position += 2;
                    continue;
                }
                position++;
                return value.ToString();
            }
            value.Append(c);
            position++;
        }
        throw new CesqlParseException("Unterminated string literal", start);
    }

}
