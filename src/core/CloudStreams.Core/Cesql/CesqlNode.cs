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
using System.Text.RegularExpressions;

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Defines the fundamentals of the cloud events CloudEvents SQL expressions are evaluated against
/// </summary>
public interface ICesqlEvent
{

    /// <summary>
    /// Gets the value of the specified context attribute or extension
    /// </summary>
    /// <param name="name">The name of the attribute, in lower case</param>
    /// <param name="value">The value of the attribute, if the cloud event has it</param>
    /// <returns>A boolean indicating whether or not the cloud event has the attribute</returns>
    bool TryGetAttribute(string name, out CesqlValue value);

}

/// <summary>
/// Represents a cloud event, whose context attributes and extensions are those of a dictionary, which CloudEvents SQL expressions are evaluated against
/// </summary>
/// <param name="attributes">The context attributes and extensions of the cloud event</param>
public sealed class CesqlEvent(IEnumerable<KeyValuePair<string, object?>> attributes)
    : ICesqlEvent
{

    readonly Dictionary<string, object?> _attributes = attributes.GroupBy(a => a.Key.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Value);

    /// <summary>
    /// Creates a new <see cref="CesqlEvent"/> from the specified context attributes
    /// </summary>
    /// <param name="attributes">The context attributes and extensions of the cloud event</param>
    /// <returns>A new <see cref="CesqlEvent"/></returns>
    public static CesqlEvent From(IDictionary<string, object> attributes) => new(attributes.Select(a => new KeyValuePair<string, object?>(a.Key, a.Value)));

    /// <inheritdoc/>
    public bool TryGetAttribute(string name, out CesqlValue value)
    {
        value = CesqlValue.False;
        return this._attributes.TryGetValue(name, out var attribute) && CesqlValue.TryFromAttribute(attribute, out value);
    }

}

/// <summary>
/// Represents a node of the syntax tree of a CloudEvents SQL expression
/// </summary>
/// <remarks>
/// A node whose operand fails returns the zero value of its type, along with the operand's errors, rather than computing anything: <c>missing / 0</c> fails
/// because of the missing attribute, rather than because of the division by zero. A node that fails itself, e.g. a cast, computes its value nonetheless
/// </remarks>
abstract class CesqlNode
{

    /// <summary>
    /// Gets the type of the value the node evaluates to, if it can be determined statically
    /// </summary>
    public abstract CesqlType? Type { get; }

    /// <summary>
    /// Evaluates the node
    /// </summary>
    /// <param name="e">The cloud event to evaluate the node against</param>
    /// <param name="errors">The list the errors that occur are added to</param>
    /// <returns>The value the node evaluates to</returns>
    public abstract CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors);

    /// <summary>
    /// Enumerates the node and its descendants
    /// </summary>
    /// <returns>A new <see cref="IEnumerable{T}"/> containing the node and its descendants</returns>
    public virtual IEnumerable<CesqlNode> Descendants() { yield return this; }

    /// <summary>
    /// Evaluates the specified operand
    /// </summary>
    /// <param name="operand">The operand to evaluate</param>
    /// <param name="e">The cloud event to evaluate the operand against</param>
    /// <param name="errors">The list the errors that occur are added to</param>
    /// <param name="value">The value the operand evaluates to</param>
    /// <returns>A boolean indicating whether or not the operand has been evaluated without errors</returns>
    protected static bool TryEvaluate(CesqlNode operand, ICesqlEvent e, List<CesqlError> errors, out CesqlValue value)
    {
        var count = errors.Count;
        value = operand.Evaluate(e, errors);
        return errors.Count == count;
    }

    /// <summary>
    /// Casts the specified value, implicitly, and records the error if it cannot be
    /// </summary>
    protected static CesqlValue Cast(CesqlValue value, CesqlType type, List<CesqlError> errors)
    {
        if (!value.TryCast(type, out var cast)) errors.Add(new(CesqlErrorKind.Cast, $"Cannot cast {value} to {type.ToString().ToLowerInvariant()}"));
        return cast;
    }

}

/// <summary>
/// Represents a literal
/// </summary>
sealed class CesqlLiteral(CesqlValue value)
    : CesqlNode
{

    public CesqlValue Value { get; } = value;

    public override CesqlType? Type => this.Value.Type;

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors) => this.Value;

}

/// <summary>
/// Represents a reference to a context attribute or extension
/// </summary>
sealed class CesqlAttribute(string name)
    : CesqlNode
{

    public string Name { get; } = name;

    public override CesqlType? Type => null;

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (e.TryGetAttribute(this.Name, out var value)) return value;
        errors.Add(new(CesqlErrorKind.MissingAttribute, $"The cloud event has no '{this.Name}' attribute"));
        return CesqlValue.False;
    }

}

/// <summary>
/// Represents the <c>EXISTS</c> operator
/// </summary>
sealed class CesqlExists(string name)
    : CesqlNode
{

    public string Name { get; } = name;

    public override CesqlType? Type => CesqlType.Boolean;

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors) => CesqlValue.Boolean(e.TryGetAttribute(this.Name, out _));

}

/// <summary>
/// Represents the <c>NOT</c> operator
/// </summary>
sealed class CesqlNot(CesqlNode operand)
    : CesqlNode
{

    public CesqlNode Operand { get; } = operand;

    public override CesqlType? Type => CesqlType.Boolean;

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (!TryEvaluate(this.Operand, e, errors, out var value)) return CesqlValue.False;
        return CesqlValue.Boolean(!Cast(value, CesqlType.Boolean, errors).BooleanValue);
    }

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Operand.Descendants()];

}

/// <summary>
/// Represents the unary <c>-</c> operator
/// </summary>
sealed class CesqlNegation(CesqlNode operand)
    : CesqlNode
{

    public CesqlNode Operand { get; } = operand;

    public override CesqlType? Type => CesqlType.Integer;

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (!TryEvaluate(this.Operand, e, errors, out var value)) return CesqlValue.Integer(0);
        var integer = Cast(value, CesqlType.Integer, errors).IntegerValue;
        if (integer == int.MinValue)
        {
            errors.Add(new(CesqlErrorKind.Math, $"-({integer}) overflows"));
            return CesqlValue.Integer(int.MaxValue);
        }
        return CesqlValue.Integer(-integer);
    }

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Operand.Descendants()];

}

/// <summary>
/// Enumerates the binary operators
/// </summary>
enum CesqlBinaryOperator
{
    Multiply,
    Divide,
    Modulo,
    Add,
    Subtract,
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    And,
    Or,
    Xor
}

/// <summary>
/// Represents a binary operator
/// </summary>
sealed class CesqlBinary(CesqlBinaryOperator @operator, CesqlNode left, CesqlNode right)
    : CesqlNode
{

    public CesqlBinaryOperator Operator { get; } = @operator;

    public CesqlNode Left { get; } = left;

    public CesqlNode Right { get; } = right;

    public override CesqlType? Type => this.Operator is CesqlBinaryOperator.Multiply or CesqlBinaryOperator.Divide or CesqlBinaryOperator.Modulo or CesqlBinaryOperator.Add or CesqlBinaryOperator.Subtract
        ? CesqlType.Integer
        : CesqlType.Boolean;

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Left.Descendants(), .. this.Right.Descendants()];

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        var zero = CesqlValue.Zero(this.Type);
        if (!TryEvaluate(this.Left, e, errors, out var left)) return zero;
        switch (this.Operator)
        {
            case CesqlBinaryOperator.And:
            case CesqlBinaryOperator.Or:
                // AND and OR are short-circuit evaluated
                var leftBoolean = Cast(left, CesqlType.Boolean, errors).BooleanValue;
                if (this.Operator == CesqlBinaryOperator.And && !leftBoolean) return CesqlValue.False;
                if (this.Operator == CesqlBinaryOperator.Or && leftBoolean) return CesqlValue.True;
                if (!TryEvaluate(this.Right, e, errors, out var right)) return zero;
                return CesqlValue.Boolean(Cast(right, CesqlType.Boolean, errors).BooleanValue);
        }
        if (!TryEvaluate(this.Right, e, errors, out var other)) return zero;
        switch (this.Operator)
        {
            case CesqlBinaryOperator.Xor:
                return CesqlValue.Boolean(Cast(left, CesqlType.Boolean, errors).BooleanValue ^ Cast(other, CesqlType.Boolean, errors).BooleanValue);
            case CesqlBinaryOperator.Equal:
                return CesqlValue.Boolean(AreEqual(left, other, errors));
            case CesqlBinaryOperator.NotEqual:
                return CesqlValue.Boolean(!AreEqual(left, other, errors));
        }
        var x = Cast(left, CesqlType.Integer, errors).IntegerValue;
        var y = Cast(other, CesqlType.Integer, errors).IntegerValue;
        switch (this.Operator)
        {
            case CesqlBinaryOperator.Less: return CesqlValue.Boolean(x < y);
            case CesqlBinaryOperator.LessOrEqual: return CesqlValue.Boolean(x <= y);
            case CesqlBinaryOperator.Greater: return CesqlValue.Boolean(x > y);
            case CesqlBinaryOperator.GreaterOrEqual: return CesqlValue.Boolean(x >= y);
        }
        long result;
        switch (this.Operator)
        {
            case CesqlBinaryOperator.Divide:
            case CesqlBinaryOperator.Modulo:
                if (y == 0)
                {
                    errors.Add(new(CesqlErrorKind.Math, this.Operator == CesqlBinaryOperator.Divide ? "Division by zero" : "Modulo by zero"));
                    return zero;
                }
                // division is rounded towards 0, and the remainder has the sign of the dividend
                result = this.Operator == CesqlBinaryOperator.Divide ? (long)x / y : (long)x % y;
                break;
            case CesqlBinaryOperator.Multiply: result = (long)x * y; break;
            case CesqlBinaryOperator.Add: result = (long)x + y; break;
            default: result = (long)x - y; break;
        }
        if (result is < int.MinValue or > int.MaxValue)
        {
            errors.Add(new(CesqlErrorKind.Math, $"The result of the operation overflows a 32 bit integer"));
            return zero;
        }
        return CesqlValue.Integer((int)result);
    }

    /// <summary>
    /// Compares the specified values: the left value is cast to the type of the right one, as the specification requires of ambiguous operators
    /// </summary>
    public static bool AreEqual(CesqlValue left, CesqlValue right, List<CesqlError> errors)
    {
        var cast = Cast(left, right.Type, errors);
        return cast.Type switch
        {
            CesqlType.Boolean => cast.BooleanValue == right.BooleanValue,
            CesqlType.Integer => cast.IntegerValue == right.IntegerValue,
            _ => string.Equals(cast.StringValue, right.StringValue, StringComparison.Ordinal)
        };
    }

}

/// <summary>
/// Represents the <c>LIKE</c> operator
/// </summary>
sealed class CesqlLike(CesqlNode operand, string pattern, bool negated)
    : CesqlNode
{

    public CesqlNode Operand { get; } = operand;

    public string Pattern { get; } = pattern;

    public bool Negated { get; } = negated;

    // the pattern is matched without backtracking, so that no pattern can take more than linear time
    readonly Regex _regex = new(ToRegex(pattern), RegexOptions.NonBacktracking | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    public override CesqlType? Type => CesqlType.Boolean;

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Operand.Descendants()];

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (!TryEvaluate(this.Operand, e, errors, out var value)) return CesqlValue.False;
        return CesqlValue.Boolean(this._regex.IsMatch(value.AsString()) != this.Negated);
    }

    /// <summary>
    /// Converts the specified pattern into a regular expression: <c>%</c> matches any sequence of characters, <c>_</c> any character, and both can be escaped
    /// with a backslash. Any other character, a backslash that escapes neither included, matches itself
    /// </summary>
    static string ToRegex(string pattern)
    {
        var regex = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length && pattern[i + 1] is '%' or '_')
            {
                regex.Append(Regex.Escape(pattern[++i].ToString()));
                continue;
            }
            regex.Append(c switch
            {
                '%' => ".*",
                '_' => ".",
                _ => Regex.Escape(c.ToString())
            });
        }
        return regex.Append(@"\z").ToString();
    }

}

/// <summary>
/// Represents the <c>IN</c> operator
/// </summary>
sealed class CesqlIn(CesqlNode operand, IReadOnlyList<CesqlNode> set, bool negated)
    : CesqlNode
{

    public CesqlNode Operand { get; } = operand;

    public IReadOnlyList<CesqlNode> Set { get; } = set;

    public bool Negated { get; } = negated;

    public override CesqlType? Type => CesqlType.Boolean;

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Operand.Descendants(), .. this.Set.SelectMany(n => n.Descendants())];

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (!TryEvaluate(this.Operand, e, errors, out var value)) return CesqlValue.False;
        var found = false;
        foreach (var item in this.Set)
        {
            if (!TryEvaluate(item, e, errors, out var element)) return CesqlValue.False;
            // the elements of the set are cast to the type of the left operand
            if (!found && CesqlBinary.AreEqual(element, value, errors)) found = true;
        }
        return CesqlValue.Boolean(found != this.Negated);
    }

}

/// <summary>
/// Represents the invocation of a function
/// </summary>
sealed class CesqlInvocation(string name, CesqlFunction? function, IReadOnlyList<CesqlNode> arguments)
    : CesqlNode
{

    public string Name { get; } = name;

    public CesqlFunction? Function { get; } = function;

    public IReadOnlyList<CesqlNode> Arguments { get; } = arguments;

    public override CesqlType? Type => this.Function?.ReturnType ?? CesqlType.Boolean;

    public override IEnumerable<CesqlNode> Descendants() => [this, .. this.Arguments.SelectMany(n => n.Descendants())];

    public override CesqlValue Evaluate(ICesqlEvent e, List<CesqlError> errors)
    {
        if (this.Function == null)
        {
            errors.Add(new(CesqlErrorKind.MissingFunction, $"There is no function {this.Name.ToUpperInvariant()} that takes {this.Arguments.Count} argument(s)"));
            return CesqlValue.False;
        }
        var arguments = new CesqlValue[this.Arguments.Count];
        for (var i = 0; i < arguments.Length; i++)
        {
            if (!TryEvaluate(this.Arguments[i], e, errors, out var argument)) return CesqlValue.Zero(this.Function.ReturnType);
            var type = this.Function.GetParameterType(i);
            arguments[i] = type.HasValue ? Cast(argument, type.Value, errors) : argument;
        }
        return this.Function.Invoke(arguments, errors);
    }

}
