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
/// Represents a function of the CloudEvents SQL expression language
/// </summary>
/// <param name="Name">The name of the function, in upper case</param>
/// <param name="Parameters">The types of the fixed parameters of the function. A null type accepts any value, as is</param>
/// <param name="Variadic">The type of the variable parameters that follow the fixed ones, if the function is variadic</param>
/// <param name="ReturnType">The type of the value the function returns</param>
/// <param name="Body">The function's implementation, which adds its errors, if any, to the specified list</param>
sealed record CesqlFunction(string Name, CesqlType?[] Parameters, CesqlType? Variadic, CesqlType ReturnType, Func<CesqlValue[], List<CesqlError>, CesqlValue> Body)
{

    /// <summary>
    /// Gets a boolean indicating whether or not the function accepts the specified amount of arguments
    /// </summary>
    public bool Accepts(int arity) => this.Variadic.HasValue ? arity >= this.Parameters.Length : arity == this.Parameters.Length;

    /// <summary>
    /// Gets the type of the parameter at the specified index
    /// </summary>
    public CesqlType? GetParameterType(int index) => index < this.Parameters.Length ? this.Parameters[index] : this.Variadic;

    /// <summary>
    /// Invokes the function
    /// </summary>
    public CesqlValue Invoke(CesqlValue[] arguments, List<CesqlError> errors) => this.Body(arguments, errors);

    static readonly CesqlFunction[] BuiltIns =
    [
        new("LENGTH", [CesqlType.String], null, CesqlType.Integer, (a, _) => CesqlValue.Integer(Runes(a[0]).Length)),
        new("CONCAT", [], CesqlType.String, CesqlType.String, (a, _) => CesqlValue.String(string.Concat(a.Select(v => v.AsString())))),
        new("CONCAT_WS", [CesqlType.String], CesqlType.String, CesqlType.String, (a, _) => CesqlValue.String(string.Join(a[0].AsString(), a.Skip(1).Select(v => v.AsString())))),
        new("LOWER", [CesqlType.String], null, CesqlType.String, (a, _) => CesqlValue.String(a[0].AsString().ToLowerInvariant())),
        new("UPPER", [CesqlType.String], null, CesqlType.String, (a, _) => CesqlValue.String(a[0].AsString().ToUpperInvariant())),
        new("TRIM", [CesqlType.String], null, CesqlType.String, (a, _) => CesqlValue.String(a[0].AsString().Trim())),
        new("LEFT", [CesqlType.String, CesqlType.Integer], null, CesqlType.String, (a, e) => Take(a[0], a[1].IntegerValue, true, e)),
        new("RIGHT", [CesqlType.String, CesqlType.Integer], null, CesqlType.String, (a, e) => Take(a[0], a[1].IntegerValue, false, e)),
        new("SUBSTRING", [CesqlType.String, CesqlType.Integer], null, CesqlType.String, (a, e) => Substring(a[0], a[1].IntegerValue, null, e)),
        new("SUBSTRING", [CesqlType.String, CesqlType.Integer, CesqlType.Integer], null, CesqlType.String, (a, e) => Substring(a[0], a[1].IntegerValue, a[2].IntegerValue, e)),
        new("ABS", [CesqlType.Integer], null, CesqlType.Integer, (a, e) =>
        {
            var x = a[0].IntegerValue;
            if (x != int.MinValue) return CesqlValue.Integer(Math.Abs(x));
            e.Add(new(CesqlErrorKind.Math, $"ABS({x}) overflows"));
            return CesqlValue.Integer(int.MaxValue);
        }),
        new("INT", [null], null, CesqlType.Integer, (a, e) => Convert(a[0], CesqlType.Integer, e)),
        new("BOOL", [null], null, CesqlType.Boolean, (a, e) => Convert(a[0], CesqlType.Boolean, e)),
        new("STRING", [null], null, CesqlType.String, (a, e) => Convert(a[0], CesqlType.String, e))
    ];

    /// <summary>
    /// Resolves the built-in function with the specified name and arity
    /// </summary>
    /// <param name="name">The name of the function, which is case insensitive</param>
    /// <param name="arity">The amount of arguments the function is invoked with</param>
    /// <returns>The function, or null if there is none with the specified name and arity</returns>
    public static CesqlFunction? Resolve(string name, int arity)
    {
        var candidates = BuiltIns.Where(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        // a fixed arity takes precedence over a variadic one
        return candidates.FirstOrDefault(f => !f.Variadic.HasValue && f.Accepts(arity)) ?? candidates.FirstOrDefault(f => f.Accepts(arity));
    }

    static Rune[] Runes(CesqlValue value) => [.. value.AsString().EnumerateRunes()];

    static string Join(IEnumerable<Rune> runes)
    {
        var builder = new StringBuilder();
        foreach (var rune in runes) builder.Append(rune.ToString());
        return builder.ToString();
    }

    static CesqlValue Convert(CesqlValue value, CesqlType type, List<CesqlError> errors)
    {
        if (!value.TryCast(type, out var cast, false)) errors.Add(new(CesqlErrorKind.Cast, $"Cannot cast {value} to {type.ToString().ToLowerInvariant()}"));
        return cast;
    }

    static CesqlValue Take(CesqlValue value, int length, bool left, List<CesqlError> errors)
    {
        if (length < 0)
        {
            errors.Add(new(CesqlErrorKind.FunctionEvaluation, $"{(left ? "LEFT" : "RIGHT")} requires a length that is not negative, but got {length}"));
            return CesqlValue.String(value.AsString());
        }
        var runes = Runes(value);
        if (runes.Length <= length) return CesqlValue.String(value.AsString());
        return CesqlValue.String(Join(left ? runes.Take(length) : runes.Skip(runes.Length - length)));
    }

    static CesqlValue Substring(CesqlValue value, int position, int? length, List<CesqlError> errors)
    {
        var runes = Runes(value);
        if (position > runes.Length || position < -runes.Length)
        {
            errors.Add(new(CesqlErrorKind.FunctionEvaluation, $"SUBSTRING requires a position between -{runes.Length} and {runes.Length}, but got {position}"));
            return CesqlValue.String(string.Empty);
        }
        if (length < 0)
        {
            errors.Add(new(CesqlErrorKind.FunctionEvaluation, $"SUBSTRING requires a length that is not negative, but got {length}"));
            return CesqlValue.String(string.Empty);
        }
        if (position == 0) return CesqlValue.String(string.Empty);
        // positions start at 1, and negative ones count from the end
        var start = position > 0 ? position - 1 : runes.Length + position;
        var available = runes.Length - start;
        return CesqlValue.String(Join(runes.Skip(start).Take(length.HasValue ? Math.Min(length.Value, available) : available)));
    }

}
