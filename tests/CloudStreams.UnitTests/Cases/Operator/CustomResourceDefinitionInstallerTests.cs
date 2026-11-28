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

using CloudStreams.Core.Kubernetes;
using CloudStreams.Operator.Configuration;
using CloudStreams.Operator.Services;
using k8s;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Json.Nodes;

namespace CloudStreams.UnitTests.Cases.Operator;

public class CustomResourceDefinitionInstallerTests
{

    const string Name = "subscriptions.cloud-streams.io";

    static JsonObject Definition() => CustomResourceDefinitionGenerator.GenerateAllDefinitions().Single(d => d["metadata"]!["name"]!.GetValue<string>() == Name);

    [Fact]
    public async Task A_Missing_Definition_Should_Be_Applied_With_The_Version_That_Generated_It()
    {
        // arrange
        var api = new FakeApiServer(existing: null);
        var installer = new TestInstaller(api.Client);

        // act
        await installer.ApplyAsync(Definition(), "0.90.0");

        // assert
        var apply = Assert.Single(api.Requests, r => r.Method == HttpMethod.Patch);
        Assert.Contains($"customresourcedefinitions/{Name}", apply.Uri);
        Assert.Contains($"fieldManager={OperatorOptions.FieldManager}", apply.Uri);
        Assert.Contains("force=true", apply.Uri);
        Assert.Equal("application/apply-patch+yaml", apply.ContentType);
        Assert.Equal("0.90.0", JsonNode.Parse(apply.Body)!["metadata"]!["annotations"]![CustomResourceDefinitionInstaller.VersionAnnotation]!.GetValue<string>());
        // a new definition is only used once it's established
        Assert.Contains(api.Requests.SkipWhile(r => r.Method != HttpMethod.Patch), r => r.Method == HttpMethod.Get);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0.89.0")]
    [InlineData("0.90.0")]
    [InlineData("not-a-version")]
    public async Task A_Definition_Of_An_Older_Or_Unknown_Version_Should_Be_Updated(string? applied)
    {
        // arrange
        var api = new FakeApiServer(existing: applied ?? string.Empty);
        var installer = new TestInstaller(api.Client);

        // act
        await installer.ApplyAsync(Definition(), "0.90.0");

        // assert
        Assert.Single(api.Requests, r => r.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task A_Definition_Of_A_Newer_Version_Should_Be_Kept()
    {
        // arrange
        var api = new FakeApiServer(existing: "0.91.0");
        var installer = new TestInstaller(api.Client);

        // act
        await installer.ApplyAsync(Definition(), "0.90.0");

        // assert
        Assert.DoesNotContain(api.Requests, r => r.Method == HttpMethod.Patch);
    }

    [Theory]
    [InlineData("0.91.0", "0.90.0", true)]
    [InlineData("1.0.0", "0.99.0", true)]
    [InlineData("0.90.0", "0.90.0", false)]
    [InlineData("0.89.0", "0.90.0", false)]
    [InlineData(null, "0.90.0", false)]
    [InlineData("latest", "0.90.0", false)]
    public void IsNewer_Should_Compare_Versions(string? version, string other, bool expected) => Assert.Equal(expected, CustomResourceDefinitionInstaller.IsNewer(version, other));

    [Fact]
    public void The_Version_Should_Be_That_Of_The_Definitions()
    {
        // assert
        Assert.Matches(@"^\d+\.\d+\.\d+$", CustomResourceDefinitionGenerator.Version);
    }

    class TestInstaller(IKubernetes kubernetes)
        : CustomResourceDefinitionInstaller(NullLogger<CustomResourceDefinitionInstaller>.Instance, null!, kubernetes, Options.Create(new OperatorOptions()))
    {

        public Task ApplyAsync(JsonObject definition, string version) => base.ApplyAsync(definition, version, CancellationToken.None);

    }

    record RecordedRequest(HttpMethod Method, string Uri, string? ContentType, string Body);

    /// <summary>
    /// Answers the requests of the Kubernetes client about the definition, which exists with the specified version annotation, if not null
    /// </summary>
    class FakeApiServer
        : DelegatingHandler
    {

        readonly string? _existing;

        public FakeApiServer(string? existing)
        {
            this._existing = existing;
            this.Client = new Kubernetes(new KubernetesClientConfiguration() { Host = "http://kubernetes.test" }, this);
        }

        public IKubernetes Client { get; }

        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            this.Requests.Add(new(request.Method, request.RequestUri!.ToString(), request.Content?.Headers.ContentType?.MediaType, body));
            var applied = this.Requests.Any(r => r.Method == HttpMethod.Patch);
            if (request.Method == HttpMethod.Get && this._existing == null && !applied) return Json(request, HttpStatusCode.NotFound, """{"kind":"Status","apiVersion":"v1","status":"Failure","reason":"NotFound","code":404}""");
            var annotations = string.IsNullOrEmpty(this._existing) ? "{}" : $$"""{"{{CustomResourceDefinitionInstaller.VersionAnnotation}}":"{{this._existing}}"}""";
            var definition = new JsonObject()
            {
                ["apiVersion"] = "apiextensions.k8s.io/v1",
                ["kind"] = "CustomResourceDefinition",
                ["metadata"] = new JsonObject() { ["name"] = Name, ["annotations"] = JsonNode.Parse(annotations) },
                ["status"] = new JsonObject() { ["conditions"] = new JsonArray(new JsonObject() { ["type"] = "Established", ["status"] = "True" }) }
            };
            return Json(request, HttpStatusCode.OK, definition.ToJsonString());
        }

        static HttpResponseMessage Json(HttpRequestMessage request, HttpStatusCode status, string json) => new(status) { RequestMessage = request, Content = new StringContent(json, Encoding.UTF8, "application/json") };

    }

}
