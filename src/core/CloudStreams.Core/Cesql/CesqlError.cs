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

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Enumerates the kinds of errors of the CloudEvents SQL expression language
/// </summary>
public enum CesqlErrorKind
{
    /// <summary>
    /// An error that occurs during parsing
    /// </summary>
    Parse,
    /// <summary>
    /// An error that occurs during the evaluation of a mathematical operation
    /// </summary>
    Math,
    /// <summary>
    /// An error that occurs during an implicit or explicit type cast
    /// </summary>
    Cast,
    /// <summary>
    /// An error that occurs when addressing an attribute that the cloud event does not have
    /// </summary>
    MissingAttribute,
    /// <summary>
    /// An error that occurs when calling a function that does not exist
    /// </summary>
    MissingFunction,
    /// <summary>
    /// An error that occurs during the evaluation of a function
    /// </summary>
    FunctionEvaluation,
    /// <summary>
    /// Any other error
    /// </summary>
    Generic
}

/// <summary>
/// Represents an error of the CloudEvents SQL expression language
/// </summary>
/// <param name="Kind">The kind of error</param>
/// <param name="Message">A message that describes the error</param>
public sealed record CesqlError(CesqlErrorKind Kind, string Message)
{

    /// <inheritdoc/>
    public override string ToString() => this.Message;

}

/// <summary>
/// Represents the exception thrown when a CloudEvents SQL expression cannot be parsed
/// </summary>
/// <param name="message">A message that describes why the expression cannot be parsed</param>
/// <param name="position">The zero-based position, in the expression, of the error</param>
public sealed class CesqlParseException(string message, int position)
    : FormatException($"{message}, at position {position + 1}")
{

    /// <summary>
    /// Gets the zero-based position, in the expression, of the error
    /// </summary>
    public int Position { get; } = position;

}

/// <summary>
/// Represents the result of the evaluation of a CloudEvents SQL expression
/// </summary>
/// <param name="Value">The value the expression evaluates to</param>
/// <param name="Errors">The errors that occurred during the evaluation, if any</param>
public sealed record CesqlResult(CesqlValue Value, IReadOnlyList<CesqlError> Errors)
{

    /// <summary>
    /// Gets a boolean indicating whether or not the result is <c>true</c>, without any error, which is the only result that lets a cloud event pass a filter
    /// </summary>
    public bool IsMatch => this.Errors.Count == 0 && this.Value.Type == CesqlType.Boolean && this.Value.BooleanValue;

}
