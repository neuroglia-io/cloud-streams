# Krew manifest of the `kubectl cloud-streams` plugin

[`cloud-streams.yaml`](cloud-streams.yaml) is the **template** of the [krew](https://krew.sigs.k8s.io/) manifest of the `kubectl cloud-streams` plugin. Its `{{...}}` placeholders (the tag, the version, and the sha256 of the archive of each platform) are substituted by the `publish-kubectl-plugin` job of [`.github/workflows/publish.yml`](../../.github/workflows/publish.yml) when a release is published. That job uploads to the release:

- `kubectl-cloud_streams_<os>_<arch>.tar.gz` (`.zip` for Windows) for `linux/amd64`, `linux/arm64`, `darwin/amd64`, `darwin/arm64` and `windows/amd64`, each containing the self-contained executable and the license;
- `cloud-streams.yaml`, the rendered manifest;
- `checksums.txt`, the sha256 of each archive.

## Installing from a release

With [krew installed](https://krew.sigs.k8s.io/docs/user-guide/setup/install/), install the plugin from the manifest of a release:

```shell
kubectl krew install --manifest-url=https://github.com/neuroglia-io/cloud-streams/releases/download/<tag>/cloud-streams.yaml
kubectl cloud-streams version
```

Plugins installed from a manifest URL are not upgraded by `kubectl krew upgrade`: to upgrade, uninstall the plugin (`kubectl krew uninstall cloud-streams`) and install the manifest of the newer release.

## Submitting to krew-index

Publishing the plugin to the central [krew-index](https://github.com/kubernetes-sigs/krew-index), so that it installs with `kubectl krew install cloud-streams`, is a separate, manual step: open a pull request adding the rendered `cloud-streams.yaml` of a release to `plugins/` of krew-index, following its [plugin naming and submission guidelines](https://krew.sigs.k8s.io/docs/developer-guide/release/new-plugin/). Later releases can then be bumped with the [krew-release-bot](https://github.com/rajatjindal/krew-release-bot), which would need its own workflow and template.
