<p align="center">
  <img src="assets/logo-typing.png" height="350px" alt="Logo"/>
</p>
<hr>

## Contents

- [About](#about)
	+ [Features](#features)
	+ [Benefits](#benefits)
- [Getting started](#getting-started)
- [Documentation](#documentation)
- [Contributing](#contributing)

## About

Cloud Streams is a cloud-native tool that empowers users to capture and process [cloud events](https://cloudevents.io/) in real-time, enabling event-driven architectures that are both scalable and efficient. With Cloud Streams, you can customize how you stream, filter, partition, and mutate the [cloud events](https://cloudevents.io/) you consume using declarative rules, giving you full control over how your data is processed and consumed.

As event-driven architectures have become more popular, so too have the challenges associated with building and managing them, especially when dealing with large volumes of data. This is where Cloud Streams comes in. This powerful and straightforward tool provides a simple and effective way to capture, process, and route cloud events in real-time, allowing you to create event-driven architectures that are both flexible and reliable.

### Features

- **Streaming**: Cloud Streams allows users to stream cloud events in real-time, ensuring that all relevant data is captured and processed as soon as it becomes available. This feature is especially useful for applications that require real-time data processing, such as financial trading or IoT applications.
- **Filtering**: Cloud Streams provides powerful filtering capabilities, allowing users to filter cloud events based on declarative rules, in CloudEvents SQL, on attributes or with jq expressions. This ensures that only relevant data is captured and processed, reducing processing time and improving overall system performance.
- **Persistence**: Cloud Streams ensures that all consumed cloud events are persisted, guaranteeing that data is not lost and will eventually be delivered to the appropriate consumers. This feature is especially useful for mission-critical applications where data loss is not acceptable.
- **Routing**: Cloud Streams provides flexible routing capabilities, allowing users to route cloud events based on declarative rules. This ensures that data is sent to the correct consumers, reducing data processing errors and improving system efficiency.
- **Transports**: Cloud Streams delivers cloud events over HTTP, to Kafka topics, NATS subjects, AMQP exchanges, Amazon SQS queues and SNS topics, Google Cloud Pub/Sub topics, Azure Service Bus queues and topics, and other Cloud Streams instances, and consumes them over HTTP and from Kafka topics, NATS subjects, AMQP queues, SQS queues, Pub/Sub subscriptions, Service Bus queues and subscriptions, and PostgreSQL outboxes and changes.
- **Knative**: Knative sources and triggers deliver to Cloud Streams gateways, subscriptions deliver to Knative Services, Brokers and Channels by reference, and subscribers may reply with cloud events, as Knative subscribers do.
- **Signed deliveries**: Cloud Streams signs the deliveries of the endpoints that ask for it following the Standard Webhooks specification, so that subscribers can verify them with off-the-shelf libraries, and its gateways verify the signatures of their publishers the same way.
- **Mutations**: Cloud Streams offers the capability to modify incoming events prior to sending them to subscribers, which allows for backward compatibility and the ability to remove or transform sensitive data.
- **Fault Tolerance**: Cloud Streams provides fault tolerance by implementing atomic, configurable retry policies that enable brokers to resend missed events to a consumer that was previously unavailable or that responded with a non-success status code. This ensures that all missed events are eventually received by the consumer in the order they were originally posted. The retry policy enables potential errors to be fixed at the consumer level, without the risk of losing data.
- **Playback**: Cloud Streams provides playback capabilities, allowing users to play back previously captured cloud events. This can be useful for debugging, testing, or catastrophic recovery purposes. With this feature, users can recover from system failures or data corruption by replaying previously captured events.

### Benefits

- **Scalability**: Cloud Streams is designed to be highly scalable, allowing users to process large volumes of data with ease. This makes it an ideal solution for applications with rapidly changing data requirements.
- **Flexibility**: Cloud Streams provides flexible filtering and routing capabilities, allowing users to customize the way their data is processed and consumed. This ensures that users can adapt to changing data requirements quickly and easily.
- **Efficiency**: Cloud Streams' filtering and routing capabilities improve data processing efficiency, reducing the time and resources required to process data. This can lead to significant cost savings over time.
- **Reliability**: Cloud Streams is designed to be highly reliable, ensuring that data is captured, processed, and consumed accurately and efficiently. This makes it an ideal solution for mission-critical applications.
- **Historical Data Access**: Cloud Streams provides historical data access capabilities, allowing users to access previously captured cloud events. This can be useful for analyzing historical data, as well as for replaying events for debugging, testing, or catastrophic recovery purposes. With this feature, users can recover from system failures or data corruption by accessing previously captured events.
- **Easy to Integrate**: Cloud Streams is extremely easy to integrate in existing solutions. As a matter of fact, producers can publish events to Cloud Streams simply by POSTing Cloud Events, using the [structured content mode](https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/bindings/http-protocol-binding.md#32-structured-content-mode), to a specific gateway. Consumers, on the other hand, only need to have an endpoint that can accept cloud events sent over HTTP using the [structured content mode](https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/bindings/http-protocol-binding.md#32-structured-content-mode). That's it. All the configuration, and control, is offloaded to Cloud Streams resources such as subscriptions.

## Getting started

Run Cloud Streams locally with Docker Compose:

```shell
git clone https://github.com/neuroglia-io/cloud-streams.git
cd cloud-streams
docker compose -f "deployments/docker-compose/docker-compose.yml" up --build
```

Publish a cloud event to the gateway:

```shell
curl -X POST http://localhost:8080/api/events/pub \
  -H 'Content-Type: application/cloudevents+json' \
  -d '{ "specversion": "1.0", "id": "1", "source": "https://orders.example.com", "type": "order.placed", "data": { "total": 42 } }'
```

Then create a subscription from the dashboard, at [http://localhost:8080](http://localhost:8080), or with the API (see [Getting started](https://github.com/neuroglia-io/cloud-streams/wiki/Getting-Started)).

On Kubernetes, install the Helm chart, published with every release, and point it at your KurrentDB and Redis:

```shell
helm install cloud-streams oci://ghcr.io/neuroglia-io/charts/cloud-streams --version <release> \
  --set kurrentdb.connectionString='kurrentdb://kurrentdb:2113?tls=false' \
  --set redis.connectionString='redis:6379'
```

## Documentation

The documentation lives in the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki)📚:

| Topic | |
|---|---|
| [Getting started](https://github.com/neuroglia-io/cloud-streams/wiki/Getting-Started) | Docker Compose, Helm, and a first subscription |
| [Concepts](https://github.com/neuroglia-io/cloud-streams/wiki/Concepts) | Cloud events, streams, partitions, resources and components |
| [Subscriptions](https://github.com/neuroglia-io/cloud-streams/wiki/Subscriptions) | Partitions, filters (CloudEvents SQL, attributes, jq), mutations, replay and suspension |
| [Delivery](https://github.com/neuroglia-io/cloud-streams/wiki/Delivery) | Retries, dead letters, signed deliveries, batches, ordering, acknowledgements and scaling |
| [Ingestion](https://github.com/neuroglia-io/cloud-streams/wiki/Ingestion) | Publishing, admission and the schema registry |
| [Transports](https://github.com/neuroglia-io/cloud-streams/wiki/Transports) | Kafka, NATS, AMQP, AWS, Google Cloud, Azure, PostgreSQL, sinks and feeds |
| [Namespaces](https://github.com/neuroglia-io/cloud-streams/wiki/Namespaces) | Multi-tenancy |
| [Security](https://github.com/neuroglia-io/cloud-streams/wiki/Security) | Authentication, roles, publishers and exposure |
| [Kubernetes](https://github.com/neuroglia-io/cloud-streams/wiki/Kubernetes) | Custom resources, the operator and the kubectl plugin |
| [Knative](https://github.com/neuroglia-io/cloud-streams/wiki/Knative) | Knative sources, triggers and addressables |
| [Operations](https://github.com/neuroglia-io/cloud-streams/wiki/Operations) | Searching and tracing events, the dashboard and monitoring |
| [API reference](https://github.com/neuroglia-io/cloud-streams/wiki/API-Reference) | REST, MCP, the CloudEvents Subscriptions API and AsyncAPI |

Upgrading to a new major version? See [UPGRADING.md](UPGRADING.md).

## Contributing

👋 **Welcome Contributors!**

We're thrilled that you're interested in contributing to our project on GitHub. Whether you're a seasoned developer or new to open source, there are many ways you can contribute and make a difference.

### How to Contribute

1. **Fork the Repository**: Start by forking our repository to your GitHub account.
2. **Clone the Repository**: Clone the forked repository to your local machine using `git clone`.
3. **Create a Branch**: Create a new branch for your contribution (`git checkout -b my-feature`).
4. **Make Changes**: Make your changes and additions to the codebase.
5. **Commit Changes**: Commit your changes with descriptive commit messages, whose subject reads `type(scope): description`, e.g. `fix(broker): retry deliveries refused with 429`: they keep the history readable. Releases are cut by hand, when there's something worth releasing, with the *Release* workflow, and their notes list the pull requests merged since the previous release.
6. **Push Changes**: Push your changes to your forked repository (`git push origin my-feature`).
7. **Submit a Pull Request**: Open a pull request from your forked repository to our main repository.

### Types of Contributions

- **Bug Fixes**: Help us squash those pesky bugs.
- **Feature Additions**: Introduce new features or enhancements.
- **Documentation**: Improve our documentation, in the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki), to make it more comprehensive. Breaking changes go to [UPGRADING.md](UPGRADING.md).
- **Code Optimization**: Help optimize existing code for better performance.
- **Issue Reporting**: Report bugs, suggest features, or ask questions by opening issues.

### Code of Conduct

Please review and adhere to our [Code of Conduct](CODE_OF_CONDUCT.md) while participating in this project.

### Get in Touch

If you have any questions or need assistance, feel free to reach out via GitHub issues or discussions.

### Let's Build Together!

Every contribution counts, no matter how big or small. We appreciate your time and effort in making our project better. Thank you for being part of our open source community!

Happy Coding! 🚀
