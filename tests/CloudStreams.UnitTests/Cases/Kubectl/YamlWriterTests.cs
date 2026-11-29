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

namespace CloudStreams.UnitTests.Cases.Kubectl;

using CloudStreams.Kubectl.Output;
using System.Text.Json.Nodes;

/// <summary>
/// Covers the YAML the kubectl plugin prints with <c>-o yaml</c>
/// </summary>
public class YamlWriterTests
{

    [Fact]
    public void Nested_Objects_And_Arrays_Should_Be_Written_In_Block_Style()
    {
        // arrange
        var node = JsonNode.Parse("""{"metadata":{"name":"orders","labels":{}},"spec":{"items":[{"a":1,"b":[true,null]},"x"],"empty":[]}}""");

        // act
        var yaml = YamlWriter.Serialize(node);

        // assert
        var expected = """
            metadata:
              name: orders
              labels: {}
            spec:
              items:
              - a: 1
                b:
                - true
                - null
              - x
              empty: []

            """;
        Assert.Equal(expected.ReplaceLineEndings("\n"), yaml);
    }

    [Theory]
    [InlineData("true", "\"true\"")]
    [InlineData("42", "\"42\"")]
    [InlineData("", "\"\"")]
    [InlineData("a: b", "\"a: b\"")]
    [InlineData("- item", "\"- item\"")]
    [InlineData("2026-11-29T12:00:00Z", "\"2026-11-29T12:00:00Z\"")]
    [InlineData("line\nbreak", "\"line\\nbreak\"")]
    [InlineData("https://orders.example.com", "https://orders.example.com")]
    [InlineData("com.example.order.placed.v1", "com.example.order.placed.v1")]
    public void Strings_Should_Be_Quoted_Only_When_Yaml_Would_Read_Them_As_Something_Else(string value, string expected)
    {
        // act
        var yaml = YamlWriter.Serialize(new JsonObject { ["value"] = value });

        // assert
        Assert.Equal($"value: {expected}\n", yaml);
    }

}
