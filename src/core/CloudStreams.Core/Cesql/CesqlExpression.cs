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

using System.Collections.Concurrent;

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Represents a parsed <see href="https://github.com/cloudevents/spec/blob/main/cesql/spec.md">CloudEvents SQL</see> expression (CESQL), which cloud events can be
/// filtered with
/// </summary>
/// <remarks>
/// Expressions are evaluated completely: every error that occurs is reported, along with the value the expression evaluates to. A cloud event only passes a filter
/// if the expression evaluates to <c>true</c>, without any error
/// </remarks>
public sealed class CesqlExpression
{

    const int CacheCapacity = 1024;
    static readonly ConcurrentDictionary<string, CesqlExpression> Cache = new(StringComparer.Ordinal);

    readonly CesqlNode _root;

    CesqlExpression(string source, CesqlNode root)
    {
        this.Source = source;
        this._root = root;
    }

    /// <summary>
    /// Gets the expression, as written
    /// </summary>
    public string Source { get; }

    /// <summary>
    /// Gets the type of the value the expression evaluates to, if it can be determined without evaluating it, which is not the case of an attribute alone
    /// </summary>
    public CesqlType? Type => this._root.Type;

    /// <summary>
    /// Parses the specified expression
    /// </summary>
    /// <param name="expression">The expression to parse</param>
    /// <returns>A new <see cref="CesqlExpression"/></returns>
    /// <exception cref="CesqlParseException">The expression is not valid</exception>
    /// <remarks>Parsed expressions are cached, so that filters are only parsed once</remarks>
    public static CesqlExpression Parse(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (Cache.TryGetValue(expression, out var cached)) return cached;
        var parsed = new CesqlExpression(expression, CesqlParser.Parse(expression));
        if (Cache.Count >= CacheCapacity) Cache.Clear();
        Cache[expression] = parsed;
        return parsed;
    }

    /// <summary>
    /// Attempts to parse the specified expression
    /// </summary>
    /// <param name="expression">The expression to parse</param>
    /// <param name="parsed">The parsed expression, if it is valid</param>
    /// <param name="error">The error that explains why the expression is not valid, if it is not</param>
    /// <returns>A boolean indicating whether or not the expression is valid</returns>
    public static bool TryParse(string? expression, out CesqlExpression? parsed, out CesqlParseException? error)
    {
        parsed = null;
        error = null;
        try
        {
            parsed = Parse(expression ?? throw new CesqlParseException("The expression is empty", 0));
            return true;
        }
        catch (CesqlParseException ex)
        {
            error = ex;
            return false;
        }
    }

    /// <summary>
    /// Validates the specified expression as a filter: it must parse, evaluate to a boolean, and only invoke functions that exist
    /// </summary>
    /// <param name="expression">The expression to validate</param>
    /// <returns>Why the expression cannot be used as a filter, or null if it can</returns>
    public static string? ValidateFilter(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression)) return "The expression is empty";
        if (!TryParse(expression, out var parsed, out var error)) return error!.Message;
        return parsed!.GetFilterErrors().FirstOrDefault();
    }

    /// <summary>
    /// Gets the reasons why the expression cannot be used as a filter, which it could only fail at runtime: functions that don't exist, and a value that isn't a boolean
    /// </summary>
    /// <returns>A new <see cref="IEnumerable{T}"/> containing the reasons why the expression cannot be used as a filter, if any</returns>
    public IEnumerable<string> GetFilterErrors()
    {
        foreach (var invocation in this._root.Descendants().OfType<CesqlInvocation>().Where(i => i.Function == null))
        {
            var exists = CesqlFunction.Resolve(invocation.Name, 0) != null || Enumerable.Range(1, 8).Any(arity => CesqlFunction.Resolve(invocation.Name, arity) != null);
            yield return exists
                ? $"The function {invocation.Name.ToUpperInvariant()} does not take {invocation.Arguments.Count} argument(s)"
                : $"There is no function {invocation.Name.ToUpperInvariant()}: use one of LENGTH, CONCAT, CONCAT_WS, LOWER, UPPER, TRIM, LEFT, RIGHT, SUBSTRING, ABS, INT, BOOL or STRING";
        }
        if (this.Type is CesqlType type && type != CesqlType.Boolean) yield return $"A filter must evaluate to a boolean, but the expression evaluates to {(type == CesqlType.Integer ? "an integer" : "a string")}";
    }

    /// <summary>
    /// Evaluates the expression against the specified cloud event
    /// </summary>
    /// <param name="e">The cloud event to evaluate the expression against</param>
    /// <returns>The value the expression evaluates to, and the errors that occurred, if any</returns>
    public CesqlResult Evaluate(ICesqlEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var errors = new List<CesqlError>();
        var value = this._root.Evaluate(e, errors);
        return new(value, errors);
    }

    /// <summary>
    /// Evaluates the expression against the cloud event with the specified context attributes
    /// </summary>
    /// <param name="attributes">The context attributes and extensions of the cloud event</param>
    /// <returns>The value the expression evaluates to, and the errors that occurred, if any</returns>
    public CesqlResult Evaluate(IDictionary<string, object> attributes) => this.Evaluate(CesqlEvent.From(attributes));

    /// <inheritdoc/>
    public override string ToString() => this.Source;

}
