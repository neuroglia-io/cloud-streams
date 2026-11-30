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

using CloudStreams.Operator.Services;
using k8s.Models;

namespace CloudStreams.UnitTests.Cases.Operator;

/// <summary>
/// Covers the conditions the operator reports on the gateways and brokers it deploys (see #279)
/// </summary>
public class WorkloadStatusHelperTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    static ManagedResource Resource(params ResourceCondition[] conditions) => new() { Kind = WorkloadKind.Broker, Name = "orders", Namespace = "tenant-a", Uid = "uid", Generation = 4, Conditions = conditions };

    static V1Deployment Deployment(int desired, int available, int updated, long observedGeneration = 2, params V1DeploymentCondition[] conditions) => new()
    {
        Metadata = new() { Generation = 2 },
        Spec = new() { Replicas = desired },
        Status = new() { Replicas = desired, AvailableReplicas = available, UpdatedReplicas = updated, ObservedGeneration = observedGeneration, Conditions = conditions }
    };

    static string? Status(List<ResourceCondition> conditions, string type) => conditions.Single(c => c.Type == type).Status;

    static ManagedResource Resource(ulong generation, IReadOnlyList<ResourceCondition> conditions) => Resource([.. conditions]) with { Generation = generation };

    static List<string> Reasons(List<(string Type, string Reason, string Action, string Note)> events) => [.. events.Select(e => e.Reason)];

    [Fact]
    public void The_Events_Of_A_Workload_Should_Describe_Its_Rollout()
    {
        // arrange - a new workload rolls out, then becomes ready
        var rollingOut = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 0, 0), null, Now);
        var ready = WorkloadStatusHelper.GetConditions(Resource([.. rollingOut]), Deployment(2, 2, 2), null, Now);

        // act
        var started = WorkloadStatusHelper.GetEvents([], rollingOut, null);
        var rolledOut = WorkloadStatusHelper.GetEvents(rollingOut, ready, null);
        var unchanged = WorkloadStatusHelper.GetEvents(ready, ready, null);

        // assert
        Assert.Equal(["RollingOut"], Reasons(started));
        Assert.Equal("Rolling out the workload of generation 4", started[0].Note);
        Assert.Equal(["Ready"], Reasons(rolledOut));
        Assert.Equal((ResourceEventType.Normal, "Reconcile", "2/2 replicas available"), (rolledOut[0].Type, rolledOut[0].Action, rolledOut[0].Note));
        Assert.Empty(unchanged);
    }

    [Fact]
    public void A_Lost_Replica_Should_Be_Reported_As_Not_Ready_Rather_Than_As_A_Rollout()
    {
        // arrange
        var ready = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 2, 2), null, Now);
        var degraded = WorkloadStatusHelper.GetConditions(Resource([.. ready]), Deployment(2, 1, 2), null, Now);
        var changed = WorkloadStatusHelper.GetConditions(Resource(5, ready), Deployment(2, 2, 1), null, Now);

        // act
        var lost = WorkloadStatusHelper.GetEvents(ready, degraded, null);
        var updated = WorkloadStatusHelper.GetEvents(ready, changed, null);

        // assert - a new generation is a rollout, during which the workload is expectedly not ready
        Assert.Equal(["NotReady"], Reasons(lost));
        Assert.Equal(ResourceEventType.Warning, lost[0].Type);
        Assert.Equal(["RollingOut"], Reasons(updated));
    }

    [Fact]
    public void Every_Failure_To_Apply_A_Workload_Should_Be_Recorded()
    {
        // arrange
        var failed = WorkloadStatusHelper.GetConditions(Resource(), null, "the secret 'kurrentdb' does not exist", Now);

        // act
        var first = WorkloadStatusHelper.GetEvents([], failed, "the secret 'kurrentdb' does not exist");
        var again = WorkloadStatusHelper.GetEvents(failed, failed, "the secret 'kurrentdb' does not exist");

        // assert - its repeats are the same event, which the recorder counts
        Assert.Equal(first, again);
        var applyFailed = Assert.Single(first);
        Assert.Equal((ResourceEventType.Warning, "ApplyFailed", "the secret 'kurrentdb' does not exist"), (applyFailed.Type, applyFailed.Reason, applyFailed.Note));
    }

    [Fact]
    public void A_Stalled_Rollout_Should_Be_Recorded_Once()
    {
        // arrange
        var stalled = new V1DeploymentCondition("False", "Progressing", reason: "ProgressDeadlineExceeded", message: "ReplicaSet has timed out progressing");
        var ready = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 2, 2), null, Now);
        var degraded = WorkloadStatusHelper.GetConditions(Resource([.. ready]), Deployment(2, 0, 2, 2, stalled), null, Now);

        // act
        var first = WorkloadStatusHelper.GetEvents(ready, degraded, null);
        var again = WorkloadStatusHelper.GetEvents(degraded, degraded, null);

        // assert
        Assert.Equal(["NotReady", "ProgressDeadlineExceeded"], Reasons(first));
        Assert.Equal("ReplicaSet has timed out progressing", first[1].Note);
        Assert.Empty(again);
    }

    [Fact]
    public void A_Rolled_Out_Workload_Should_Be_Ready()
    {
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 2, 2), null, Now);
        Assert.Equal(("True", "False", "False"), (Status(conditions, "Ready"), Status(conditions, "Progressing"), Status(conditions, "Degraded")));
        Assert.All(conditions, c => Assert.Equal(4ul, c.ObservedGeneration));
    }

    [Fact]
    public void A_Rolling_Out_Workload_Should_Be_Progressing()
    {
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), Deployment(3, 1, 2), null, Now);
        Assert.Equal(("False", "True", "False"), (Status(conditions, "Ready"), Status(conditions, "Progressing"), Status(conditions, "Degraded")));
        Assert.Equal("PartiallyAvailable", conditions[0].Reason);
    }

    [Fact]
    public void A_Workload_Whose_Change_Is_Not_Observed_Yet_Should_Not_Be_Ready()
    {
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 2, 2, observedGeneration: 1), null, Now);
        Assert.Equal("False", Status(conditions, "Ready"));
    }

    [Fact]
    public void A_Stalled_Rollout_Should_Be_Degraded()
    {
        var stalled = new V1DeploymentCondition("False", "Progressing", reason: "ProgressDeadlineExceeded", message: "ReplicaSet has timed out progressing");
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 0, 2, 2, stalled), null, Now);
        Assert.Equal(("False", "False", "True"), (Status(conditions, "Ready"), Status(conditions, "Progressing"), Status(conditions, "Degraded")));
        Assert.Equal("ReplicaSet has timed out progressing", conditions.Single(c => c.Type == "Degraded").Message);
    }

    [Fact]
    public void A_Workload_That_Could_Not_Be_Applied_Should_Be_Degraded()
    {
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), null, "The secret 'x' does not exist", Now);
        Assert.Equal(("False", "True"), (Status(conditions, "Ready"), Status(conditions, "Degraded")));
        Assert.All(conditions, c => Assert.Equal("ApplyFailed", c.Reason));
    }

    [Fact]
    public void The_Transition_Time_Should_Only_Change_With_The_Status()
    {
        var before = Now.AddHours(-1);
        var resource = Resource(new ResourceCondition("Ready", "True", "Available", "2/2 replicas available", 3, before), new ResourceCondition("Degraded", "True", "ApplyFailed", null, 3, before));
        var conditions = WorkloadStatusHelper.GetConditions(resource, Deployment(2, 2, 2), null, Now);
        Assert.Equal(before, conditions.Single(c => c.Type == "Ready").LastTransitionTime);
        Assert.Equal(Now, conditions.Single(c => c.Type == "Degraded").LastTransitionTime);
    }

    [Fact]
    public void Unchanged_Conditions_Should_Not_Be_Written_Again()
    {
        var conditions = WorkloadStatusHelper.GetConditions(Resource(), Deployment(2, 2, 2), null, Now);
        var reported = Resource([.. conditions]) with { AvailableReplicas = 2 };
        Assert.False(WorkloadStatusHelper.HasChanged(reported, WorkloadStatusHelper.GetConditions(reported, Deployment(2, 2, 2), null, Now.AddMinutes(5)), 2));
        Assert.True(WorkloadStatusHelper.HasChanged(reported, WorkloadStatusHelper.GetConditions(reported, Deployment(2, 1, 2), null, Now), 1));
    }

    [Fact]
    public void A_New_Address_Should_Change_The_Status()
    {
        var reported = Resource() with { AvailableReplicas = 2, Address = "http://orders-gateway.tenant-a.svc.cluster.local/api/events/pub" };
        Assert.False(WorkloadStatusHelper.HasChanged(reported, [], 2, reported.Address));
        Assert.False(WorkloadStatusHelper.HasChanged(reported, [], 2));
        Assert.True(WorkloadStatusHelper.HasChanged(reported with { Address = null }, [], 2, "http://orders-gateway.tenant-a.svc.cluster.local/api/events/pub"));
    }

}
