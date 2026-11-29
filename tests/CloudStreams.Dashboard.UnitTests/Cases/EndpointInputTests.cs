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

using CloudStreams.Core.Resources;
using CloudStreams.Dashboard.Components.ResourceForms;
using Xunit;

namespace CloudStreams.Dashboard.UnitTests.Cases;

/// <summary>
/// Covers how the dashboard validates the endpoints that sign the deliveries made to them, as the server does
/// </summary>
public class EndpointInputTests
{

    static Endpoint Signed(string uri, SigningPolicy signing) => new(new Uri(uri)) { Signing = signing };

    [Fact]
    public void An_Endpoint_That_Signs_With_A_Secret_It_Reads_Or_Holds_Should_Be_Valid()
    {
        Assert.Null(EndpointInput.Validate(Signed("https://orders.example.com/events", new() { Use = new("orders-webhook") }), false));
        Assert.Null(EndpointInput.Validate(Signed("https://orders.example.com/events", new() { Secret = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw" }), false));
    }

    [Theory]
    [InlineData("kafka://kafka:9092/orders", null, false, "Only deliveries over HTTP")]
    [InlineData("kafka://kafka:9092/orders", null, true, "Only deliveries over HTTP")]
    [InlineData("https://orders.example.com/events", null, false, "Enter the signing secret")]
    [InlineData("https://orders.example.com/events", "whsec_c2hvcnQ=", false, "at least 24 random bytes")]
    [InlineData("https://orders.example.com/events", "not base64!", false, "at least 24 random bytes")]
    public void An_Endpoint_That_Cannot_Sign_Should_Be_Reported(string uri, string? secret, bool consume, string expected)
    {
        var error = EndpointInput.Validate(Signed(uri, new() { Secret = secret, Use = uri.StartsWith("kafka") || consume ? new("orders-webhook") : null }), consume);
        Assert.NotNull(error);
        Assert.Contains(expected, error);
    }

}
