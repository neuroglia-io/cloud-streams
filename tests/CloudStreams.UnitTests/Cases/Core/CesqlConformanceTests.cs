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
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace CloudStreams.UnitTests.Cases.Core;

/// <summary>
/// Runs the conformance tests (TCK) of the CloudEvents SQL Expression Language, which Resources/Cesql vendors, against the CESQL engine
/// </summary>
public class CesqlConformanceTests
{

    static readonly string Directory = Path.Combine(AppContext.BaseDirectory, "Resources", "Cesql");

    /// <summary>
    /// Represents a test case of the TCK
    /// </summary>
    public sealed record TestCase(string Suite, string Name, string Expression, object? Result, string? Error, Dictionary<string, object?> Event)
    {
        /// <inheritdoc/>
        public override string ToString() => $"{this.Suite}: {this.Name}";
    }

    public static TheoryData<TestCase> TestCases()
    {
        var data = new TheoryData<TestCase>();
        foreach (var file in System.IO.Directory.GetFiles(Directory, "*.yaml").Order(StringComparer.Ordinal))
        {
            var yaml = new YamlStream();
            using (var reader = File.OpenText(file)) yaml.Load(reader);
            var root = (YamlMappingNode)yaml.Documents[0].RootNode;
            var suite = ((YamlScalarNode)root["name"]).Value!;
            foreach (var test in ((YamlSequenceNode)root["tests"]).Children.Cast<YamlMappingNode>())
            {
                string? Scalar(string key) => test.Children.TryGetValue(key, out var node) ? ((YamlScalarNode)node).Value : null;
                // the TCK lets the required attributes be any value when it does not define the event
                var e = new Dictionary<string, object?>()
                {
                    ["specversion"] = "1.0",
                    ["id"] = "tck",
                    ["source"] = "https://cloudevents.io/tck",
                    ["type"] = "io.cloudevents.tck"
                };
                if (test.Children.TryGetValue("event", out var defined))
                {
                    e.Clear();
                    foreach (var (key, value) in ((YamlMappingNode)defined).Children) e[((YamlScalarNode)key).Value!] = ToValue((YamlScalarNode)value);
                }
                if (test.Children.TryGetValue("eventOverrides", out var overrides))
                {
                    foreach (var (key, value) in ((YamlMappingNode)overrides).Children) e[((YamlScalarNode)key).Value!] = ToValue((YamlScalarNode)value);
                }
                var result = test.Children.TryGetValue("result", out var expected) ? ToValue((YamlScalarNode)expected) : null;
                data.Add(new(suite, Scalar("name")!, Scalar("expression")!, result, Scalar("error"), e));
            }
        }
        return data;
    }

    /// <summary>
    /// Converts the specified scalar into the value it represents: plain booleans and integers keep their type, and anything else, quoted values included, is a string
    /// </summary>
    static object? ToValue(YamlScalarNode node)
    {
        var value = node.Value ?? string.Empty;
        if (node.Style != ScalarStyle.Plain) return value;
        if (bool.TryParse(value, out var boolean)) return boolean;
        if (int.TryParse(value, out var integer)) return integer;
        return value;
    }

    static CesqlErrorKind ToErrorKind(string error) => error switch
    {
        "parse" => CesqlErrorKind.Parse,
        "math" => CesqlErrorKind.Math,
        "cast" => CesqlErrorKind.Cast,
        "missingFunction" => CesqlErrorKind.MissingFunction,
        "functionEvaluation" => CesqlErrorKind.FunctionEvaluation,
        "missingAttribute" => CesqlErrorKind.MissingAttribute,
        _ => CesqlErrorKind.Generic
    };

    [Fact]
    public void The_Tck_Should_Be_Vendored()
    {
        Assert.True(((System.Collections.IEnumerable)TestCases()).Cast<object>().Count() > 200, "Expected the TCK's test cases to be copied to the output directory");
    }

    [Theory]
    [MemberData(nameof(TestCases))]
    public void The_Engine_Should_Pass_The_Test_Case(TestCase test)
    {
        // act
        CesqlExpression expression;
        try { expression = CesqlExpression.Parse(test.Expression); }
        catch (CesqlParseException ex)
        {
            Assert.True(test.Error == "parse", $"Unexpected parse error: {ex.Message}");
            return;
        }
        Assert.NotEqual("parse", test.Error);
        var result = expression.Evaluate(new CesqlEvent(test.Event));

        // assert
        if (test.Error == null) Assert.True(result.Errors.Count == 0, $"Unexpected errors: {string.Join("; ", result.Errors)}");
        else Assert.Contains(result.Errors, e => e.Kind == ToErrorKind(test.Error));
        if (test.Result != null) Assert.Equal(test.Result, result.Value.Value);
    }

}
