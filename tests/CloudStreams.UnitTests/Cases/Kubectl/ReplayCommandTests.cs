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

/// <summary>
/// Covers the <c>replay</c> command, which requires a confirmation since it redelivers events
/// </summary>
public class ReplayCommandTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Replay_Should_Require_A_Confirmation_When_The_Input_Is_Not_A_Terminal()
    {
        // arrange
        var stub = new KubernetesApiStub();

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "replay", "orders");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Contains("pass --yes to confirm", error);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task Replay_Should_Replay_From_The_Start_Of_The_Stream_When_Confirmed()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/replay", HttpStatusCode.OK, KubectlTestHelper.Subscription("orders", "default", Now).ToJsonString());

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, "replay", "orders", "--yes");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Equal("subscription.cloud-streams.io/orders replayed from the start of the stream\n", output);
    }

    [Fact]
    public async Task Replay_Should_Send_The_Date_And_Time_To_Replay_From()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/replay?from=2026-11-01T08%3A30%3A00.0000000%2B00%3A00", HttpStatusCode.OK, "{}");

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "replay", "orders", "--from", "2026-11-01T08:30:00Z", "-y");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Equal("subscription.cloud-streams.io/orders replayed from 2026-11-01T08:30:00Z\n", output);
    }

}
