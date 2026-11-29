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

using CloudStreams.Core.Cesql;
using System.Diagnostics;
using System.Text.Json;

namespace CloudStreams.UnitTests.Cases.Core;

/// <summary>
/// Covers what the TCK does not: how the CESQL engine reads the attributes of records, reports parse errors, validates filters, and filters records
/// </summary>
public class CesqlExpressionTests
{

    static Dictionary<string, object> Attributes(params (string Name, object Value)[] extensions)
    {
        var attributes = new Dictionary<string, object>() { ["specversion"] = "1.0", ["id"] = "1", ["source"] = "https://orders.example.com", ["type"] = "order.placed" };
        foreach (var (name, value) in extensions) attributes[name] = value;
        return attributes;
    }

    [Fact]
    public void Attributes_Should_Keep_Their_Type_Or_Be_Represented_As_Strings()
    {
        // arrange - records hold attributes as JSON elements once read from the store
        var attributes = Attributes(
            ("sequence", JsonDocument.Parse("10").RootElement),
            ("priority", JsonDocument.Parse("\"high\"").RootElement),
            ("urgent", JsonDocument.Parse("true").RootElement),
            ("big", 10_000_000_000L),
            ("dataschema", new Uri("https://schemas.example.com/order")),
            ("time", new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero)));

        // act & assert
        Assert.True(CesqlExpression.Parse("sequence = 10 AND sequence + 1 = 11").Evaluate(attributes).IsMatch);
        Assert.True(CesqlExpression.Parse("priority = 'high' AND urgent").Evaluate(attributes).IsMatch);
        Assert.True(CesqlExpression.Parse("big = '10000000000'").Evaluate(attributes).IsMatch);
        Assert.True(CesqlExpression.Parse("dataschema LIKE 'https://schemas.example.com/%'").Evaluate(attributes).IsMatch);
        Assert.True(CesqlExpression.Parse("time LIKE '2026-11-29T10:00:00%'").Evaluate(attributes).IsMatch);
    }

    [Theory]
    [InlineData("type =", "Unexpected end of the expression", 7)]
    [InlineData("type = 'order", "Unterminated string literal", 8)]
    [InlineData("type LIKE subject", "pattern of LIKE", 11)]
    [InlineData("type IN ()", "an expression", 10)]
    [InlineData("2147483648 > 1", "not a 32 bit integer", 1)]
    [InlineData("type # 1", "Unexpected character '#'", 6)]
    [InlineData("my_attribute = 1", "not a valid attribute name", 1)]
    [InlineData("(type = 'a'", "')'", 12)]
    public void Invalid_Expressions_Should_Be_Reported_With_Their_Position(string expression, string reason, int position)
    {
        var exception = Assert.Throws<CesqlParseException>(() => CesqlExpression.Parse(expression));
        Assert.Contains(reason, exception.Message);
        Assert.Equal(position, exception.Position + 1);
        Assert.EndsWith($"at position {position}", exception.Message);
    }

    [Theory]
    [InlineData("type LIKE 'order.%'", null)]
    [InlineData("subject", null)]
    [InlineData("", "empty")]
    [InlineData("LENGTH(type)", "evaluate to a boolean")]
    [InlineData("'type'", "evaluate to a boolean")]
    [InlineData("UPPER(type, subject) = 'A'", "does not take 2 argument(s)")]
    [InlineData("REVERSE(type) = 'a'", "There is no function REVERSE")]
    public void Filters_Should_Be_Validated_Before_They_Are_Evaluated(string expression, string? error)
    {
        var result = CesqlExpression.ValidateFilter(expression);
        if (error == null) Assert.Null(result);
        else Assert.Contains(error, result);
    }

    [Fact]
    public void Only_True_Without_Errors_Should_Pass_A_Filter()
    {
        var attributes = Attributes(("subject", "eu/1"));
        Assert.True(CesqlExpression.Parse("subject LIKE 'eu/%'").Evaluate(attributes).IsMatch);
        Assert.False(CesqlExpression.Parse("subject LIKE 'us/%'").Evaluate(attributes).IsMatch);
        // an error fails the filter, even if the expression evaluates to true
        Assert.False(CesqlExpression.Parse("NOT 10").Evaluate(attributes).IsMatch);
        Assert.False(CesqlExpression.Parse("region = 'eu' OR TRUE").Evaluate(attributes).IsMatch);
        Assert.True(CesqlExpression.Parse("(EXISTS region AND region = 'eu') OR TRUE").Evaluate(attributes).IsMatch);
    }

    [Fact]
    public void Logic_Operators_Should_Associate_To_The_Right_As_In_The_Reference_Grammar()
    {
        // TRUE OR (FALSE AND FALSE), rather than (TRUE OR FALSE) AND FALSE
        Assert.True(CesqlExpression.Parse("TRUE OR FALSE AND FALSE").Evaluate(Attributes()).IsMatch);
    }

    [Fact]
    public void Like_Should_Not_Backtrack()
    {
        // arrange - a pattern a backtracking engine would take exponential time to fail on
        var attributes = Attributes(("subject", new string('a', 5000)));
        var stopwatch = Stopwatch.StartNew();

        // act
        var result = CesqlExpression.Parse("subject LIKE '%a%a%a%a%a%a%a%a%a%a%b'").Evaluate(attributes);

        // assert
        Assert.False(result.IsMatch);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"LIKE took {stopwatch.Elapsed}");
    }

    [Fact]
    public void Lengths_Should_Count_Characters_Rather_Than_Code_Units()
    {
        Assert.True(CesqlExpression.Parse("LENGTH(subject) = 3 AND LEFT(subject, 1) = '😀'").Evaluate(Attributes(("subject", "😀ab"))).IsMatch);
    }

    [Fact]
    public void Parsed_Expressions_Should_Be_Cached()
    {
        Assert.Same(CesqlExpression.Parse("type = 'cached'"), CesqlExpression.Parse("type = 'cached'"));
    }

    [Fact]
    public async Task A_Subscription_Should_Filter_Records_With_A_CloudEvents_Sql_Filter()
    {
        // arrange
        var pipeline = new SubscriptionEventPipeline(Substitute.For<Neuroglia.Data.Expressions.Services.IExpressionEvaluator>(), [], new HttpClient(), Neuroglia.Serialization.Json.JsonSerializer.Default);
        var subscription = new Subscription() { Metadata = new() { Name = "orders" }, Spec = new() { Subscriber = new() { Endpoint = new Uri("http://localhost") }, Filter = new() { Type = CloudEventFilterType.Sql, Sql = "type LIKE 'order.%' AND region IN ('eu', 'uk')" } } };
        CloudEventRecord Record(string? region) => new("orders", 0, new(region == null ? Attributes() : Attributes(("region", region))), null);

        // act & assert
        Assert.True(await pipeline.FiltersAsync(subscription, Record("eu")));
        Assert.False(await pipeline.FiltersAsync(subscription, Record("us")));
        Assert.False(await pipeline.FiltersAsync(subscription, Record(null)));
        Assert.Contains(pipeline.EvaluateSql(Record(null), subscription.Spec.Filter.Sql!).Errors, e => e.Kind == CesqlErrorKind.MissingAttribute);
    }

}
