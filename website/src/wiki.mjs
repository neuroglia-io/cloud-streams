// The wiki pages the docs are generated from, in the order of the wiki's sidebar
export const WIKI_PAGES = [
  { page: 'Getting-Started', slug: 'getting-started', title: 'Getting started', group: 'Start', summary: 'Docker Compose, Helm, and a first subscription' },
  { page: 'Concepts', slug: 'concepts', title: 'Concepts', group: 'Start', summary: 'Cloud events, streams, partitions, resources and components' },
  { page: 'Subscriptions', slug: 'subscriptions', title: 'Subscriptions', group: 'Use', summary: 'Partitions, filters, mutations, replay and suspension' },
  { page: 'Delivery', slug: 'delivery', title: 'Delivery', group: 'Use', summary: 'Retries, dead letters, signatures, batches, ordering and acknowledgements' },
  { page: 'Ingestion', slug: 'ingestion', title: 'Ingestion', group: 'Use', summary: 'Publishing, admission and the schema registry' },
  { page: 'Transports', slug: 'transports', title: 'Transports', group: 'Use', summary: 'Kafka, NATS, AMQP, AWS, Google Cloud, Azure, PostgreSQL, sinks and feeds' },
  { page: 'Namespaces', slug: 'namespaces', title: 'Namespaces', group: 'Use', summary: 'Tenants, teams and environments, isolated' },
  { page: 'Security', slug: 'security', title: 'Security', group: 'Run', summary: 'Authentication, roles, publishers and exposure' },
  { page: 'Kubernetes', slug: 'kubernetes', title: 'Kubernetes', group: 'Run', summary: 'Custom resources, the operator and the kubectl plugin' },
  { page: 'Knative', slug: 'knative', title: 'Knative', group: 'Run', summary: 'Knative sources, triggers and addressables' },
  { page: 'Operations', slug: 'operations', title: 'Operations', group: 'Run', summary: 'Searching and tracing events, the dashboard and monitoring' },
  { page: 'API-Reference', slug: 'api-reference', title: 'API reference', group: 'Reference', summary: 'REST, MCP, the CloudEvents Subscriptions API and AsyncAPI' },
];
