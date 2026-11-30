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

using System.Text.RegularExpressions;

namespace CloudStreams.Core.Application.Validation;

/// <summary>
/// Validates <see cref="Destination"/>s, and the references to addressable Kubernetes objects they and subscribers may use
/// </summary>
public static partial class DestinationValidator
{

    /// <summary>
    /// Validates the specified reference to an addressable Kubernetes object
    /// </summary>
    /// <param name="reference">The reference to validate</param>
    /// <param name="path">The path of the reference in the resource, used to key errors</param>
    /// <returns>The errors, keyed by the path of the property they concern, if any</returns>
    public static IReadOnlyList<(string Path, string Error)> ValidateReference(AddressableReference? reference, string path)
    {
        var errors = new List<(string, string)>();
        if (reference == null)
        {
            errors.Add((path, $"'{path}' must be set"));
            return errors;
        }
        if (string.IsNullOrWhiteSpace(reference.ApiVersion) || !ApiVersionPattern().IsMatch(reference.ApiVersion))
            errors.Add(($"{path}.apiVersion", $"'{path}.apiVersion' must be the API version of a kind of Kubernetes object, e.g. 'serving.knative.dev/v1', or 'v1' for a Kubernetes service"));
        if (string.IsNullOrWhiteSpace(reference.Kind) || !KindPattern().IsMatch(reference.Kind))
            errors.Add(($"{path}.kind", $"'{path}.kind' must be the kind of a Kubernetes object, e.g. 'Service'"));
        if (string.IsNullOrWhiteSpace(reference.Name) || reference.Name.Length > 253 || !NamePattern().IsMatch(reference.Name))
            errors.Add(($"{path}.name", $"'{path}.name' must be the name of a Kubernetes object"));
        return errors;
    }

    /// <summary>
    /// Validates the specified destination
    /// </summary>
    /// <param name="destination">The destination to validate</param>
    /// <param name="path">The path of the destination in the resource, used to key errors</param>
    /// <returns>The errors, keyed by the path of the property they concern, if any</returns>
    public static IReadOnlyList<(string Path, string Error)> Validate(Destination destination, string path)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var errors = new List<(string, string)>();
        var set = (destination.Endpoint == null ? 0 : 1) + (destination.Sink == null ? 0 : 1) + (destination.Ref == null ? 0 : 1);
        if (set != 1) errors.Add((path, $"Exactly one of '{path}.endpoint', '{path}.sink' and '{path}.ref' must be set"));
        if (destination.Endpoint != null) errors.AddRange(EndpointValidator.Validate(destination.Endpoint, false, $"{path}.endpoint"));
        if (destination.Sink != null && !ResourceValidationRules.IsResourceName(destination.Sink)) errors.Add(($"{path}.sink", $"'{path}.sink' must be the name of a sink"));
        if (destination.Ref != null) errors.AddRange(ValidateReference(destination.Ref, $"{path}.ref"));
        return errors;
    }

    [GeneratedRegex(@"^([a-z0-9]([-a-z0-9]*[a-z0-9])?(\.[a-z0-9]([-a-z0-9]*[a-z0-9])?)*/)?v[0-9]+((alpha|beta)[0-9]+)?$")]
    private static partial Regex ApiVersionPattern();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,62}$")]
    private static partial Regex KindPattern();

    [GeneratedRegex("^[a-z0-9]([-a-z0-9.]*[a-z0-9])?$")]
    private static partial Regex NamePattern();

}
