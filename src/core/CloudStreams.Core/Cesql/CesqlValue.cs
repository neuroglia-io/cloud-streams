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
using System.Text.Json;

namespace CloudStreams.Core.Cesql;

/// <summary>
/// Enumerates the primitive types of the CloudEvents SQL expression language
/// </summary>
public enum CesqlType
{
    /// <summary>
    /// A boolean, whose zero value is <c>false</c>
    /// </summary>
    Boolean,
    /// <summary>
    /// A 32 bit signed integer, whose zero value is <c>0</c>
    /// </summary>
    Integer,
    /// <summary>
    /// A string, whose zero value is the empty string. URIs, URI references and timestamps are strings
    /// </summary>
    String
}

/// <summary>
/// Represents a value of the CloudEvents SQL expression language
/// </summary>
public readonly record struct CesqlValue
{

    CesqlValue(CesqlType type, bool boolean, int integer, string? @string)
    {
        this.Type = type;
        this.BooleanValue = boolean;
        this.IntegerValue = integer;
        this.StringValue = @string;
    }

    /// <summary>
    /// Gets the type of the value
    /// </summary>
    public CesqlType Type { get; }

    /// <summary>
    /// Gets the value, if it is a boolean
    /// </summary>
    public bool BooleanValue { get; }

    /// <summary>
    /// Gets the value, if it is an integer
    /// </summary>
    public int IntegerValue { get; }

    /// <summary>
    /// Gets the value, if it is a string
    /// </summary>
    public string? StringValue { get; }

    /// <summary>
    /// Gets the value as a CLR object: a <see cref="bool"/>, an <see cref="int"/> or a <see cref="string"/>
    /// </summary>
    public object Value => this.Type switch
    {
        CesqlType.Boolean => this.BooleanValue,
        CesqlType.Integer => this.IntegerValue,
        _ => this.StringValue ?? string.Empty
    };

    /// <summary>
    /// Gets the <c>true</c> value
    /// </summary>
    public static readonly CesqlValue True = Boolean(true);

    /// <summary>
    /// Gets the <c>false</c> value
    /// </summary>
    public static readonly CesqlValue False = Boolean(false);

    /// <summary>
    /// Creates a new boolean value
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>A new <see cref="CesqlValue"/></returns>
    public static CesqlValue Boolean(bool value) => new(CesqlType.Boolean, value, 0, null);

    /// <summary>
    /// Creates a new integer value
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>A new <see cref="CesqlValue"/></returns>
    public static CesqlValue Integer(int value) => new(CesqlType.Integer, false, value, null);

    /// <summary>
    /// Creates a new string value
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>A new <see cref="CesqlValue"/></returns>
    public static CesqlValue String(string value) => new(CesqlType.String, false, 0, value ?? string.Empty);

    /// <summary>
    /// Gets the zero value of the specified type
    /// </summary>
    /// <param name="type">The type to get the zero value of. Defaults to <see cref="CesqlType.Boolean"/>, which is assumed when the type cannot be determined</param>
    /// <returns>The zero value of the specified type</returns>
    public static CesqlValue Zero(CesqlType? type) => type switch
    {
        CesqlType.Integer => Integer(0),
        CesqlType.String => String(string.Empty),
        _ => False
    };

    /// <summary>
    /// Converts the value of a context attribute into a <see cref="CesqlValue"/>: booleans and integers that fit in 32 bits keep their type, and anything else is
    /// represented as a string
    /// </summary>
    /// <param name="value">The value of the attribute</param>
    /// <param name="converted">The converted value</param>
    /// <returns>A boolean indicating whether or not the attribute has a value</returns>
    public static bool TryFromAttribute(object? value, out CesqlValue converted)
    {
        converted = False;
        switch (value)
        {
            case null:
                return false;
            case CesqlValue cesql:
                converted = cesql;
                return true;
            case bool boolean:
                converted = Boolean(boolean);
                return true;
            case string @string:
                converted = String(@string);
                return true;
            case int or short or byte or sbyte or ushort:
                converted = Integer(Convert.ToInt32(value, CultureInfo.InvariantCulture));
                return true;
            case long or uint or ulong:
                var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                converted = number is >= int.MinValue and <= int.MaxValue ? Integer((int)number) : String(number.ToString(CultureInfo.InvariantCulture));
                return true;
            case Uri uri:
                converted = String(uri.OriginalString);
                return true;
            case DateTimeOffset timestamp:
                converted = String(timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));
                return true;
            case DateTime timestamp:
                converted = String(new DateTimeOffset(timestamp).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture));
                return true;
            case JsonElement element:
                switch (element.ValueKind)
                {
                    case JsonValueKind.Null:
                    case JsonValueKind.Undefined:
                        return false;
                    case JsonValueKind.True:
                    case JsonValueKind.False:
                        converted = Boolean(element.GetBoolean());
                        return true;
                    case JsonValueKind.String:
                        converted = String(element.GetString()!);
                        return true;
                    case JsonValueKind.Number:
                        converted = element.TryGetInt32(out var integer) ? Integer(integer) : String(element.GetRawText());
                        return true;
                    default:
                        converted = String(element.GetRawText());
                        return true;
                }
            default:
                converted = String(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                return true;
        }
    }

    /// <summary>
    /// Casts the value to a string, which never fails
    /// </summary>
    /// <returns>The value, as a string</returns>
    public string AsString() => this.Type switch
    {
        CesqlType.Boolean => this.BooleanValue ? "true" : "false",
        CesqlType.Integer => this.IntegerValue.ToString(CultureInfo.InvariantCulture),
        _ => this.StringValue ?? string.Empty
    };

    /// <summary>
    /// Casts the value to an integer
    /// </summary>
    /// <param name="value">The value, as an integer, or <c>0</c> if it cannot be cast</param>
    /// <returns>A boolean indicating whether or not the value could be cast</returns>
    public bool TryAsInteger(out int value)
    {
        switch (this.Type)
        {
            case CesqlType.Integer:
                value = this.IntegerValue;
                return true;
            case CesqlType.Boolean:
                value = this.BooleanValue ? 1 : 0;
                return true;
            default:
                if (int.TryParse(this.StringValue, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)) return true;
                value = 0;
                return false;
        }
    }

    /// <summary>
    /// Casts the value to a boolean
    /// </summary>
    /// <param name="value">The value, as a boolean, or <c>false</c> if it cannot be cast</param>
    /// <param name="implicit">A boolean indicating whether or not the cast is implicit, in which case integers cannot be cast to booleans</param>
    /// <returns>A boolean indicating whether or not the value could be cast</returns>
    /// <remarks>
    /// The specification's conformance tests expect an implicit cast of an integer to a boolean, e.g. <c>NOT 10</c>, to fail, while <c>BOOL(10)</c> succeeds
    /// </remarks>
    public bool TryAsBoolean(out bool value, bool @implicit = true)
    {
        switch (this.Type)
        {
            case CesqlType.Boolean:
                value = this.BooleanValue;
                return true;
            case CesqlType.Integer:
                value = !@implicit && this.IntegerValue != 0;
                return !@implicit;
            default:
                var lower = (this.StringValue ?? string.Empty).ToLowerInvariant();
                value = lower == "true";
                return lower is "true" or "false";
        }
    }

    /// <summary>
    /// Casts the value to the specified type
    /// </summary>
    /// <param name="type">The type to cast the value to</param>
    /// <param name="value">The cast value, or the zero value of the type if the value cannot be cast</param>
    /// <param name="implicit">A boolean indicating whether or not the cast is implicit</param>
    /// <returns>A boolean indicating whether or not the value could be cast</returns>
    public bool TryCast(CesqlType type, out CesqlValue value, bool @implicit = true)
    {
        if (type == this.Type)
        {
            value = this;
            return true;
        }
        switch (type)
        {
            case CesqlType.String:
                value = String(this.AsString());
                return true;
            case CesqlType.Integer:
                var castInteger = this.TryAsInteger(out var integer);
                value = Integer(integer);
                return castInteger;
            default:
                var castBoolean = this.TryAsBoolean(out var boolean, @implicit);
                value = Boolean(boolean);
                return castBoolean;
        }
    }

    /// <inheritdoc/>
    public override string ToString() => this.Type == CesqlType.String ? $"'{this.AsString()}'" : this.AsString();

}
