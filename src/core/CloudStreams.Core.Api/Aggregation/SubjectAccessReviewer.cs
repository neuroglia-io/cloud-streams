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

using k8s;
using k8s.Models;

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Represents the outcome of a review of a user's access to a resource of the aggregated API
/// </summary>
/// <param name="Allowed">A boolean indicating whether or not the user may access the resource</param>
/// <param name="Reason">The reason why, if any</param>
public sealed record AccessReview(bool Allowed, string? Reason);

/// <summary>
/// Defines the fundamentals of a service used to review whether users may access the resources of the aggregated API
/// </summary>
public interface IAccessReviewer
{

    /// <summary>
    /// Reviews whether the specified user may access the specified resource
    /// </summary>
    /// <param name="user">The user to review the access of</param>
    /// <param name="resource">The resource to access</param>
    /// <param name="namespace">The Kubernetes namespace of the resource</param>
    /// <param name="name">The name of the resource, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The outcome of the review</returns>
    Task<AccessReview> ReviewAsync(KubernetesUser user, AggregatedApiResource resource, string @namespace, string? name, CancellationToken cancellationToken = default);

}

/// <summary>
/// Represents the <see cref="IAccessReviewer"/> that asks the Kubernetes API server, with a SubjectAccessReview, so that the resources of the aggregated API are
/// authorized by Kubernetes RBAC, as any other resource
/// </summary>
/// <param name="kubernetes">The service used to interact with the Kubernetes API</param>
public class SubjectAccessReviewer(IKubernetes kubernetes)
    : IAccessReviewer
{

    /// <inheritdoc/>
    public virtual async Task<AccessReview> ReviewAsync(KubernetesUser user, AggregatedApiResource resource, string @namespace, string? name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(resource);
        var review = await kubernetes.AuthorizationV1.CreateSubjectAccessReviewAsync(CreateReview(user, resource, @namespace, name), cancellationToken: cancellationToken).ConfigureAwait(false);
        return new(review.Status?.Allowed == true && review.Status.Denied != true, string.IsNullOrWhiteSpace(review.Status?.Reason) ? review.Status?.EvaluationError : review.Status.Reason);
    }

    /// <summary>
    /// Creates the SubjectAccessReview that asks whether the specified user may access the specified resource
    /// </summary>
    /// <param name="user">The user to review the access of</param>
    /// <param name="resource">The resource to access</param>
    /// <param name="namespace">The Kubernetes namespace of the resource</param>
    /// <param name="name">The name of the resource, if any</param>
    /// <returns>A new <see cref="V1SubjectAccessReview"/></returns>
    public static V1SubjectAccessReview CreateReview(KubernetesUser user, AggregatedApiResource resource, string @namespace, string? name) => new()
    {
        ApiVersion = "authorization.k8s.io/v1",
        Kind = "SubjectAccessReview",
        Spec = new()
        {
            User = user.Name,
            Groups = [.. user.Groups],
            Extra = user.Extra.Count > 0 ? user.Extra.ToDictionary(e => e.Key, e => (IList<string>)[.. e.Value]) : null,
            ResourceAttributes = new()
            {
                Group = AggregatedApiDefaults.Group,
                Version = AggregatedApiDefaults.Version,
                Resource = resource.Resource,
                Subresource = resource.Subresource,
                Verb = resource.Verb,
                NamespaceProperty = @namespace,
                Name = name
            }
        }
    };

}
