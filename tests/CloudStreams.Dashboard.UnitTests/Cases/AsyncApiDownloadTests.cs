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

using Xunit;
using GatewayList = CloudStreams.Dashboard.Pages.Gateways.List.View;

namespace CloudStreams.Dashboard.UnitTests.Cases;

/// <summary>
/// Covers the names of the AsyncAPI documents the gateways page downloads
/// </summary>
public class AsyncApiDownloadTests
{

    [Theory]
    [InlineData("tenant-a", null, "asyncapi-tenant-a.yaml")]
    [InlineData("tenant-a", "orders", "asyncapi-tenant-a-orders.yaml")]
    [InlineData(null, null, "asyncapi-default.yaml")]
    public void The_Document_Should_Be_Named_After_The_Namespace_And_The_Gateway(string? @namespace, string? gateway, string expected)
    {
        Assert.Equal(expected, GatewayList.GetAsyncApiFileName(@namespace, gateway));
    }

}
