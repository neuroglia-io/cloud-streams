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

using CloudStreams.Core.Application.Services;
using Neuroglia.Serialization;
using System.Text.Json.Nodes;

namespace CloudStreams.Core.Application.Queries.Gateways;

/// <summary>
/// Represents the query used to describe the gateways and the subscriptions of a namespace as an AsyncAPI document
/// </summary>
/// <param name="namespace">The namespace to describe. Defaults to the default namespace</param>
/// <param name="gateway">The name of the only gateway to describe, if any</param>
/// <param name="ingestionAuthenticated">A boolean indicating whether or not the cluster's ingestion authentication is enabled</param>
public class GetAsyncApiDocumentQuery(string? @namespace, string? gateway = null, bool ingestionAuthenticated = false)
    : Query<JsonObject>
{

    /// <summary>
    /// Gets the namespace to describe
    /// </summary>
    public string Namespace { get; } = string.IsNullOrWhiteSpace(@namespace) ? Neuroglia.Data.Infrastructure.ResourceOriented.Namespace.DefaultNamespaceName : @namespace;

    /// <summary>
    /// Gets the name of the only gateway to describe, if any
    /// </summary>
    public string? Gateway { get; } = string.IsNullOrWhiteSpace(gateway) ? null : gateway;

    /// <summary>
    /// Gets a boolean indicating whether or not the cluster's ingestion authentication is enabled, in which case publishers may present bearer tokens
    /// </summary>
    public bool IngestionAuthenticated { get; } = ingestionAuthenticated;

}

/// <summary>
/// Represents the service used to handle <see cref="GetAsyncApiDocumentQuery"/> instances
/// </summary>
/// <param name="resources">The service used to manage resources</param>
/// <param name="serializer">The service used to serialize resources</param>
public class GetAsyncApiDocumentQueryHandler(IResourceRepository resources, IJsonSerializer serializer)
    : IQueryHandler<GetAsyncApiDocumentQuery, JsonObject>
{

    /// <inheritdoc/>
    public virtual async Task<IOperationResult<JsonObject>> HandleAsync(GetAsyncApiDocumentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        List<Gateway> gateways;
        if (query.Gateway != null)
        {
            var gateway = await resources.GetAsync<Gateway>(query.Gateway, query.Namespace, cancellationToken).ConfigureAwait(false);
            if (gateway == null) return new OperationResult<JsonObject>((int)HttpStatusCode.NotFound, errors: [new Error(ProblemTypes.NotFound, "Not Found", (int)HttpStatusCode.NotFound, $"There is no gateway named '{query.Gateway}' in the namespace '{query.Namespace}'")]);
            gateways = [gateway];
        }
        else gateways = await resources.GetAllAsync<Gateway>(query.Namespace, cancellationToken: cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
        var subscriptions = await resources.GetAllAsync<Subscription>(query.Namespace, cancellationToken: cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
        // schemas are shared by every namespace: only those the gateways bind are read
        var schemas = new List<Schema>();
        foreach (var name in gateways.SelectMany(g => g.Spec.Events ?? []).Select(e => e.Schema?.Name).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var schema = await resources.GetAsync<Schema>(name, null, cancellationToken).ConfigureAwait(false);
            if (schema != null) schemas.Add(schema);
        }
        var document = new AsyncApiDocumentBuilder(serializer).Build(new(query.Namespace, gateways, subscriptions, schemas, query.IngestionAuthenticated));
        return this.Ok(document);
    }

}
