---
title: Cloud Streams 1.0
description: Cloud Streams leaves beta. From now on, minor and patch releases never break the API, the resources, the configuration or the chart.
author: Cloud Streams maintainers
date: 2026-11-30T10:30:00Z
tags: [release]
teaser: Cloud Streams leaves beta
---

Cloud Streams 1.0 is out. It's the first release that comes with a promise: from now on, Cloud Streams follows [semantic versioning](https://semver.org/). A minor or patch release never breaks the API, the resources, the configuration or the Helm chart, and a major release says, in [UPGRADING.md](https://github.com/neuroglia-io/cloud-streams/blob/main/UPGRADING.md), what it breaks and how to upgrade.

## What 1.0 is made of

The 0.x releases built up what Cloud Streams is today:

- **Subscriptions** that read a namespace's stream, or one of its partitions, filter it with [CloudEvents SQL](/docs/subscriptions/#filters), attribute patterns or jq, transform events before delivering them, and can be replayed from any point in time.
- **Delivery** that retries until an event is acknowledged, sets failed events aside in dead letters, signs deliveries following the Standard Webhooks specification, batches, and preserves the order of related events.
- **Transports**: HTTP, Kafka, NATS, AMQP, Amazon SQS and SNS, Google Cloud Pub/Sub, Azure Service Bus, other Cloud Streams gateways, and PostgreSQL outboxes as sources.
- **Namespaces** that isolate tenants, teams and environments, with roles to match.
- **Kubernetes**: custom resources, an operator, and a `kubectl` plugin that lists, suspends, resumes, skips, replays and traces.
- **Knative**: sources and triggers deliver to gateways, and subscriptions deliver to Knative Services, Brokers and Channels by reference.
- **MCP**, so that AI agents can search events and operate subscriptions, and a dashboard for people.

## What changed in 1.0

1.0 cleans up what 0.x carried along:

- **The events API moved** under the resource API, where the path names the namespace, as it does for resources: `GET /api/resources/v1/namespaces/{namespace}/cloudevents/stream`, for example. The old paths are no longer served, and answer `404 Not Found`.
- **`Authentication:Dashboard:RequiredRoles` is removed.** A process configured with it refuses to start, rather than grant administration to every signed-in user. Move its roles to `Authentication:Dashboard:Roles:Admins`.
- **The migrations of 0.x are gone.** Upgrade to 0.101 or later first, let it start once, then upgrade to 1.0.

[UPGRADING.md](https://github.com/neuroglia-io/cloud-streams/blob/main/UPGRADING.md) lists every change, with the old and new paths side by side.

## Get it

The images, the Helm chart and the `kubectl` plugin are published with [the release](https://github.com/neuroglia-io/cloud-streams/releases/tag/v1.0.0). [Getting started](/docs/getting-started/) runs it locally in a couple of minutes.
