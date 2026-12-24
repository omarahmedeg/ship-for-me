#!/usr/bin/env node
/**
 * Generates the Kustomize base (deploy/k8s/base) so the 14 near-identical services stay consistent.
 * Edit this file, run `node deploy/k8s/generate.mjs`, commit the output. Render with:
 *   kubectl kustomize deploy/k8s/overlays/production
 */
import { mkdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { stringify } from "yaml";

const root = join(dirname(fileURLToPath(import.meta.url)), "base");
rmSync(root, { recursive: true, force: true });
mkdirSync(join(root, "services"), { recursive: true });
mkdirSync(join(root, "migrations"), { recursive: true });

const secretKey = (name, key, optional = false) => ({ name, valueFrom: { secretKeyRef: { name: "shipforme-secrets", key, ...(optional ? { optional: true } : {}) } } });
const pg = (svc) => secretKey("ConnectionStrings__Postgres", `postgres-${svc}`);

// db: the service owns a database and runs migrations. replicas/cpu/memory are production defaults; overlays scale down.
const services = [
  { name: "identity", db: true, env: [secretKey("Seed__Admin__Email", "seed-admin-email", true), secretKey("Seed__Admin__Password", "seed-admin-password", true), secretKey("Google__ClientId", "google-client-id", true), secretKey("Google__ClientSecret", "google-client-secret", true)] },
  { name: "profiles", db: true, env: [secretKey("Kyc__DocumentHashSalt", "kyc-hash-salt")] },
  { name: "trips", db: true },
  { name: "requests", db: true },
  { name: "matching", db: true },
  { name: "orders", db: true },
  { name: "payments", db: true, env: [secretKey("Payments__Stripe__SecretKey", "stripe-secret-key"), secretKey("Payments__Stripe__PublishableKey", "stripe-publishable-key"), secretKey("Payments__Stripe__WebhookSecret", "stripe-webhook-secret")] },
  { name: "notifications", db: true, env: [secretKey("Email__Username", "smtp-username", true), secretKey("Email__Password", "smtp-password", true), secretKey("WebPush__PublicKey", "webpush-public-key", true), secretKey("WebPush__PrivateKey", "webpush-private-key", true)] },
  { name: "media", db: true, env: [secretKey("Storage__AccessKey", "storage-access-key"), secretKey("Storage__SecretKey", "storage-secret-key")] },
  { name: "reviews", db: true },
  { name: "disputes", db: true },
  { name: "chat", db: true, memory: "384Mi" },
  { name: "fraud", db: true },
  { name: "adminbff", db: true, db_name: "admin", env: [secretKey("RabbitManagement__Password", "rabbitmq-password")] },
  { name: "gateway", db: false, memory: "384Mi" },
];

const labels = (name, component = "service") => ({ "app.kubernetes.io/name": name, "app.kubernetes.io/part-of": "shipforme", "app.kubernetes.io/component": component });
const selector = (name) => ({ "app.kubernetes.io/name": name });

const doc = (o) => stringify(o, { lineWidth: 0 });
const docs = (list) => list.map(doc).join("---\n");

const podSecurity = { runAsNonRoot: true, seccompProfile: { type: "RuntimeDefault" } };
const containerSecurity = { allowPrivilegeEscalation: false, readOnlyRootFilesystem: true, capabilities: { drop: ["ALL"] } };

function dotnetPod(s, args = []) {
  const image = `shipforme/${s.name}`;
  return {
    serviceAccountName: s.name,
    automountServiceAccountToken: false,
    securityContext: podSecurity,
    terminationGracePeriodSeconds: 45,
    containers: [{
      name: s.name,
      image,
      ...(args.length ? { args } : {}),
      ports: [{ name: "http", containerPort: 8080 }],
      envFrom: [{ configMapRef: { name: "shipforme-config" } }],
      env: [
        ...(s.db ? [pg(s.db_name ?? s.name)] : []),
        secretKey("ConnectionStrings__Redis", "redis-connection"),
        secretKey("RabbitMq__Password", "rabbitmq-password"),
        secretKey("Jwt__SigningKey", "jwt-signing-key"),
        secretKey("Kafka__SaslUsername", "kafka-username", true),
        secretKey("Kafka__SaslPassword", "kafka-password", true),
        ...(s.env ?? []),
      ],
      securityContext: containerSecurity,
      volumeMounts: [{ name: "tmp", mountPath: "/tmp" }],
      ...(args.length ? {} : {
        startupProbe: { httpGet: { path: "/health/live", port: "http" }, periodSeconds: 3, failureThreshold: 40 },
        livenessProbe: { httpGet: { path: "/health/live", port: "http" }, periodSeconds: 15, timeoutSeconds: 3 },
        readinessProbe: { httpGet: { path: "/health/ready", port: "http" }, periodSeconds: 10, timeoutSeconds: 3, failureThreshold: 3 },
      }),
      resources: { requests: { cpu: "100m", memory: s.memory ?? "256Mi" }, limits: { memory: s.memory ?? "512Mi" } },
      ...(args.length ? {} : { lifecycle: { preStop: { exec: { command: ["sleep", "5"] } } } }),
    }],
    volumes: [{ name: "tmp", emptyDir: {} }],
  };
}

const spread = (name) => [
  { maxSkew: 1, topologyKey: "topology.kubernetes.io/zone", whenUnsatisfiable: "ScheduleAnyway", labelSelector: { matchLabels: selector(name) } },
  { maxSkew: 1, topologyKey: "kubernetes.io/hostname", whenUnsatisfiable: "ScheduleAnyway", labelSelector: { matchLabels: selector(name) } },
];

function workload(name, pod, { port = 8080, replicas = 2, hpaMax = 10 } = {}) {
  return [
    { apiVersion: "v1", kind: "ServiceAccount", metadata: { name, labels: labels(name) }, automountServiceAccountToken: false },
    {
      apiVersion: "apps/v1", kind: "Deployment", metadata: { name, labels: labels(name) },
      spec: {
        replicas, revisionHistoryLimit: 5,
        selector: { matchLabels: selector(name) },
        strategy: { type: "RollingUpdate", rollingUpdate: { maxSurge: 1, maxUnavailable: 0 } },
        template: { metadata: { labels: labels(name), annotations: { "prometheus.io/scrape": "true", "prometheus.io/port": String(port), "prometheus.io/path": "/metrics" } }, spec: { ...pod, topologySpreadConstraints: spread(name) } },
      },
    },
    { apiVersion: "v1", kind: "Service", metadata: { name, labels: labels(name) }, spec: { selector: selector(name), ports: [{ name: "http", port: 80, targetPort: "http" }] } },
    { apiVersion: "policy/v1", kind: "PodDisruptionBudget", metadata: { name, labels: labels(name) }, spec: { minAvailable: 1, selector: { matchLabels: selector(name) } } },
    {
      apiVersion: "autoscaling/v2", kind: "HorizontalPodAutoscaler", metadata: { name, labels: labels(name) },
      spec: {
        scaleTargetRef: { apiVersion: "apps/v1", kind: "Deployment", name }, minReplicas: replicas, maxReplicas: hpaMax,
        metrics: [{ type: "Resource", resource: { name: "cpu", target: { type: "Utilization", averageUtilization: 70 } } }],
        behavior: { scaleDown: { stabilizationWindowSeconds: 300 } },
      },
    },
  ];
}

const resources = [];
for (const s of services) {
  const file = `services/${s.name}.yaml`;
  writeFileSync(join(root, file), docs(workload(s.name, dotnetPod(s))));
  resources.push(file);
}

// --- migrations: one Job per database, run before rolling out new images (see deploy/k8s/README.md)
const migrations = [];
for (const s of services.filter((x) => x.db)) {
  const job = {
    apiVersion: "batch/v1", kind: "Job",
    metadata: { name: `migrate-${s.name}`, labels: labels(`migrate-${s.name}`, "migration") },
    spec: {
      backoffLimit: 2, ttlSecondsAfterFinished: 86400,
      template: {
        metadata: { labels: labels(`migrate-${s.name}`, "migration") },
        // Jobs run before the services are applied on a fresh cluster, so they cannot rely on the services' ServiceAccounts.
        spec: { ...dotnetPod(s, ["--migrate"]), restartPolicy: "Never", serviceAccountName: "migrate" },
      },
    },
  };
  const file = `migrations/${s.name}.yaml`;
  writeFileSync(join(root, file), doc(job));
  migrations.push(file);
}
writeFileSync(join(root, "migrations", "serviceaccount.yaml"), doc({
  apiVersion: "v1", kind: "ServiceAccount", metadata: { name: "migrate", labels: labels("migrate", "migration-account") }, automountServiceAccountToken: false,
}));
writeFileSync(join(root, "migrations", "kustomization.yaml"), doc({
  apiVersion: "kustomize.config.k8s.io/v1beta1", kind: "Kustomization", resources: ["serviceaccount.yaml", ...migrations.map((f) => f.replace("migrations/", ""))],
}));

// --- web + admin (Next.js)
const next = [
  // The "Continue with Google" button is shown only when the client id is present.
  { name: "web", host: "web.example.com", port: 3000, env: [secretKey("GOOGLE_CLIENT_ID", "google-client-id", true)] },
  { name: "admin", host: "admin.example.com", port: 3000, env: [] },
];
for (const n of next) {
  const pod = {
    serviceAccountName: n.name, automountServiceAccountToken: false, securityContext: { ...podSecurity, runAsUser: 1000, runAsGroup: 1000 },
    containers: [{
      name: n.name, image: `shipforme/${n.name}`, ports: [{ name: "http", containerPort: 3000 }],
      env: [{ name: "GATEWAY_URL", value: "http://gateway" }, { name: "PORT", value: "3000" }, { name: "HOSTNAME", value: "0.0.0.0" }, ...(n.name === "admin" ? [{ name: "REQUIRE_STAFF_2FA", value: "true" }] : []), ...n.env],
      securityContext: containerSecurity,
      volumeMounts: [{ name: "tmp", mountPath: "/tmp" }, { name: "next-cache", mountPath: `/srv/apps/${n.name}/.next/cache` }],
      startupProbe: { httpGet: { path: "/api/health", port: "http" }, periodSeconds: 3, failureThreshold: 30 },
      livenessProbe: { httpGet: { path: "/api/health", port: "http" }, periodSeconds: 15, timeoutSeconds: 3 },
      readinessProbe: { httpGet: { path: "/api/health", port: "http" }, periodSeconds: 10, timeoutSeconds: 3 },
      resources: { requests: { cpu: "100m", memory: "192Mi" }, limits: { memory: "512Mi" } },
      lifecycle: { preStop: { exec: { command: ["sleep", "5"] } } },
    }],
    volumes: [{ name: "tmp", emptyDir: {} }, { name: "next-cache", emptyDir: {} }],
  };
  const list = workload(n.name, pod, { port: 3000, hpaMax: 8 });
  const file = `services/${n.name}.yaml`;
  writeFileSync(join(root, file), docs(list));
  resources.push(file);
}

// --- ingress (TLS via cert-manager; hosts are overridden per environment)
const rule = (host, svc) => ({ host, http: { paths: [{ path: "/", pathType: "Prefix", backend: { service: { name: svc, port: { name: "http" } } } }] } });
const ingress = (name, host, svc, annotations = {}) => ({
  apiVersion: "networking.k8s.io/v1", kind: "Ingress",
  metadata: { name, labels: labels(name, "ingress"), annotations: { "cert-manager.io/cluster-issuer": "letsencrypt", ...annotations } },
  spec: { ingressClassName: "nginx", tls: [{ hosts: [host], secretName: `${name}-tls` }], rules: [rule(host, svc)] },
});
writeFileSync(join(root, "ingress.yaml"), docs([
  ingress("web", "web.example.com", "web", { "nginx.ingress.kubernetes.io/proxy-body-size": "1m" }),
  // SignalR needs long-lived connections.
  ingress("api", "api.example.com", "gateway", { "nginx.ingress.kubernetes.io/proxy-read-timeout": "3600", "nginx.ingress.kubernetes.io/proxy-send-timeout": "3600", "nginx.ingress.kubernetes.io/proxy-body-size": "1m" }),
  // Restrict the console to your office/VPN ranges before going live.
  ingress("admin", "admin.example.com", "admin", { "nginx.ingress.kubernetes.io/whitelist-source-range": "0.0.0.0/0" }),
]));
resources.push("ingress.yaml");

// --- network policies: default deny, then open only what the topology needs
const np = (name, spec) => ({ apiVersion: "networking.k8s.io/v1", kind: "NetworkPolicy", metadata: { name, labels: labels(name, "network-policy") }, spec });
writeFileSync(join(root, "network-policies.yaml"), docs([
  np("default-deny-ingress", { podSelector: {}, policyTypes: ["Ingress"] }),
  np("allow-same-namespace", { podSelector: {}, policyTypes: ["Ingress"], ingress: [{ from: [{ podSelector: {} }] }] }),
  np("allow-ingress-controller", {
    podSelector: { matchExpressions: [{ key: "app.kubernetes.io/name", operator: "In", values: ["web", "admin", "gateway"] }] },
    policyTypes: ["Ingress"],
    ingress: [{ from: [{ namespaceSelector: { matchLabels: { "kubernetes.io/metadata.name": "ingress-nginx" } } }] }],
  }),
  np("allow-metrics-scrape", {
    podSelector: {}, policyTypes: ["Ingress"],
    ingress: [{ from: [{ namespaceSelector: { matchLabels: { "kubernetes.io/metadata.name": "monitoring" } } }] }],
  }),
]));
resources.push("network-policies.yaml");

// --- shared config (non-secret). Secrets are provided out-of-band (see secrets.example.yaml).
const config = {
  apiVersion: "v1", kind: "ConfigMap", metadata: { name: "shipforme-config", labels: labels("shipforme-config", "config") },
  data: {
    ASPNETCORE_ENVIRONMENT: "Production",
    Urls: "http://+:8080",
    Database__AutoMigrate: "false",
    // Staff must have two-factor on; the admin console walks them through setting it up on first sign-in.
    Security__RequireStaffTwoFactor: "true",
    WebPush__Subject: "mailto:support@example.com",
    DOTNET_gcServer: "0",
    DOTNET_EnableDiagnostics: "0",
    RabbitMq__Host: "rabbitmq.example.internal",
    RabbitMq__Username: "shipforme",
    RabbitMq__VirtualHost: "/",
    RabbitMq__UseTls: "true",
    RabbitMq__QuorumQueues: "true",
    Kafka__Enabled: "true",
    Kafka__BootstrapServers: "kafka.example.internal:9093",
    Kafka__SecurityProtocol: "SaslSsl",
    Cors__Origins__0: "https://web.example.com",
    Cors__Origins__1: "https://admin.example.com",
    App__WebBaseUrl: "https://web.example.com",
    App__BaseUrl: "https://web.example.com",
    Payments__Provider: "stripe",
    Storage__ServiceUrl: "https://s3.eu-west-1.amazonaws.com",
    Storage__PublicUrl: "",
    Storage__Region: "eu-west-1",
    Storage__Bucket: "shipforme-files-prod",
    Storage__ForcePathStyle: "false",
    Scanner__Host: "clamav.example.internal",
    Scanner__Port: "3310",
    Scanner__AllowNoScanner: "false",
    Email__Host: "smtp.example.com",
    Email__Port: "587",
    Email__UseTls: "true",
    Email__FromAddress: "no-reply@example.com",
    RabbitManagement__Url: "https://rabbitmq.example.internal:15671",
    RabbitManagement__Username: "shipforme",
    Services__identity: "http://identity",
    Services__profiles: "http://profiles",
    Services__trips: "http://trips",
    Services__requests: "http://requests",
    Services__matching: "http://matching",
    Services__orders: "http://orders",
    Services__payments: "http://payments",
    Services__notifications: "http://notifications",
    Services__media: "http://media",
    Services__reviews: "http://reviews",
    Services__disputes: "http://disputes",
    Services__chat: "http://chat",
    Services__fraud: "http://fraud",
    Services__adminbff: "http://adminbff",
  },
};
writeFileSync(join(root, "configmap.yaml"), doc(config));
resources.push("configmap.yaml");

const secretKeys = [
  "redis-connection", "rabbitmq-password", "jwt-signing-key", "kyc-hash-salt",
  "stripe-secret-key", "stripe-publishable-key", "stripe-webhook-secret",
  "storage-access-key", "storage-secret-key", "smtp-username", "smtp-password",
  "seed-admin-email", "seed-admin-password", "kafka-username", "kafka-password",
  "google-client-id", "google-client-secret",
  "webpush-public-key", "webpush-private-key",
  ...services.filter((s) => s.db).map((s) => `postgres-${s.db_name ?? s.name}`),
];
writeFileSync(join("deploy", "k8s", "secrets.example.yaml"), `# TEMPLATE ONLY. Do not commit real values. Create the secret from your secret manager (External Secrets Operator,
# Sealed Secrets, or \`kubectl create secret generic shipforme-secrets --from-file=...\`) with exactly these keys.
${doc({
  apiVersion: "v1", kind: "Secret", metadata: { name: "shipforme-secrets", namespace: "shipforme" }, type: "Opaque",
  stringData: Object.fromEntries(secretKeys.map((k) => [k, k.startsWith("postgres-") ? `Host=<host>;Port=5432;Database=shipforme_${k.slice(9)};Username=<user>;Password=<password>;SSL Mode=Require` : k === "redis-connection" ? "<host>:6380,password=<password>,ssl=true,abortConnect=false" : "<change-me>"])),
})}`);

writeFileSync(join(root, "kustomization.yaml"), doc({
  apiVersion: "kustomize.config.k8s.io/v1beta1", kind: "Kustomization", namespace: "shipforme", resources: resources.sort(),
}));
console.log(`generated ${resources.length} resource files and ${migrations.length} migration jobs`);
