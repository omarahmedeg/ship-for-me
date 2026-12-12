#!/usr/bin/env bash
# Deploys (or updates) the whole platform on a single-node cluster: secrets -> databases/brokers -> migrations -> services.
# Idempotent: run it again after pushing new images. Existing secrets are never regenerated.
#
#   DOMAIN=shipforme.duckdns.org OWNER=your-github-user bash deploy/free/deploy.sh
#
# Optional: IMAGE_TAG (default latest), IMAGE_PREFIX (default ghcr.io/<owner>/shipforme), ADMIN_EMAIL, ACME_EMAIL,
#           NAMESPACE (default shipforme), CREDENTIALS_FILE (default ~/shipforme-credentials.txt)
set -euo pipefail

: "${DOMAIN:?set DOMAIN, for example shipforme.duckdns.org}"
IMAGE_TAG="${IMAGE_TAG:-latest}"
if [[ -z "${IMAGE_PREFIX:-}" ]]; then
  : "${OWNER:?set OWNER (your GitHub user or organisation) or IMAGE_PREFIX}"
  IMAGE_PREFIX="ghcr.io/${OWNER,,}/shipforme"
fi
NAMESPACE="shipforme"
ADMIN_EMAIL="${ADMIN_EMAIL:-admin@${DOMAIN}}"
CREDENTIALS_FILE="${CREDENTIALS_FILE:-$HOME/shipforme-credentials.txt}"
export KUBECONFIG="${KUBECONFIG:-/etc/rancher/k3s/k3s.yaml}"

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
k8s="$here/../k8s"

# Work on a copy so the committed manifests keep their placeholders.
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cp -r "$k8s" "$work/k8s"
sed -i "s|ghcr.io/your-org/shipforme|${IMAGE_PREFIX}|g; s|newTag: [^ ,}]*|newTag: ${IMAGE_TAG}|" "$work/k8s/components/images/kustomization.yaml"
render() { kubectl kustomize "$work/k8s/overlays/free${1:+/$1}" | sed "s/__DOMAIN__/${DOMAIN}/g"; } # no argument = the services

rand() { openssl rand -base64 48 | tr -dc 'A-Za-z0-9' | head -c "${1:-32}"; }
b64url() { base64 -w0 | tr '+/' '-_' | tr -d '='; }

# ---- 1. namespace and secrets -----------------------------------------------------------------------------------------
kubectl apply -f "$k8s/overlays/free/namespace.yaml"

if kubectl -n "$NAMESPACE" get secret shipforme-secrets >/dev/null 2>&1; then
  echo "secrets: keeping the existing shipforme-secrets"
else
  echo "secrets: generating new ones"
  pg_password="$(rand 32)"
  admin_password="$(rand 18)Aa1"
  args=(
    --from-literal=postgres-password="$pg_password"
    --from-literal=redis-connection="redis:6379,abortConnect=false"
    --from-literal=rabbitmq-password="$(rand 32)"
    --from-literal=jwt-signing-key="$(rand 64)"
    --from-literal=kyc-hash-salt="$(rand 32)"
    --from-literal=storage-access-key="$(rand 20)"
    --from-literal=storage-secret-key="$(rand 40)"
    # The fake payment provider needs no Stripe account; put real test keys here later to use Stripe.
    --from-literal=stripe-secret-key="not-configured"
    --from-literal=stripe-publishable-key="not-configured"
    --from-literal=stripe-webhook-secret="not-configured"
    --from-literal=seed-admin-email="$ADMIN_EMAIL"
    --from-literal=seed-admin-password="$admin_password"
  )
  # VAPID keys for Web Push (P-256: 32-byte private scalar, 65-byte uncompressed public point, both base64url).
  pem="$(openssl ecparam -name prime256v1 -genkey -noout)"
  args+=(
    --from-literal=webpush-private-key="$(printf '%s' "$pem" | openssl ec -outform DER 2>/dev/null | tail -c +8 | head -c 32 | b64url)"
    --from-literal=webpush-public-key="$(printf '%s' "$pem" | openssl ec -pubout -outform DER 2>/dev/null | tail -c 65 | b64url)"
  )
  for db in identity profiles trips requests matching orders payments notifications media reviews disputes chat fraud admin; do
    args+=(--from-literal=postgres-$db="Host=postgres;Port=5432;Database=shipforme_$db;Username=postgres;Password=$pg_password;Maximum Pool Size=15")
  done
  kubectl -n "$NAMESPACE" create secret generic shipforme-secrets "${args[@]}"

  umask 077
  cat > "$CREDENTIALS_FILE" <<EOF
Ship For Me: first admin account (change the password and set up two-factor at first sign-in)
  Admin console : https://admin.${DOMAIN}
  Email         : ${ADMIN_EMAIL}
  Password      : ${admin_password}
EOF
  echo "secrets: first admin login saved to $CREDENTIALS_FILE"
fi

# ---- 2. databases, cache, brokers, storage ----------------------------------------------------------------------------
echo "infra: applying"
render infra | kubectl apply -f -
for s in postgres redis rabbitmq kafka s3; do
  kubectl -n "$NAMESPACE" rollout status "statefulset/$s" --timeout=600s
done
kubectl -n "$NAMESPACE" rollout status deploy/mailpit --timeout=180s

# ---- 3. database migrations (one Job per database; a failed one stops the release) -------------------------------------
echo "migrations: running"
# The Jobs read the shared ConfigMap, which belongs to the services' manifests, so apply just that first.
render | kubectl apply -l app.kubernetes.io/component=config -f -
kubectl -n "$NAMESPACE" delete job -l app.kubernetes.io/component=migration --ignore-not-found --wait=true
render migrations | kubectl apply -f -
kubectl -n "$NAMESPACE" wait --for=condition=complete job -l app.kubernetes.io/component=migration --timeout=900s || {
  kubectl -n "$NAMESPACE" logs -l app.kubernetes.io/component=migration --tail=60 --prefix || true
  echo "a migration failed; nothing was rolled out" >&2
  exit 1
}

# ---- 4. services -------------------------------------------------------------------------------------------------------
echo "services: applying"
existing=false
kubectl -n "$NAMESPACE" get deploy gateway >/dev/null 2>&1 && existing=true
render | kubectl apply -f -
# A moving tag such as "latest" does not change the pod spec, so ask for new pods explicitly on updates.
if $existing && [[ "$IMAGE_TAG" == "latest" ]]; then
  kubectl -n "$NAMESPACE" rollout restart deploy -l app.kubernetes.io/part-of=shipforme
fi
for d in $(kubectl -n "$NAMESPACE" get deploy -l app.kubernetes.io/part-of=shipforme -o name); do
  kubectl -n "$NAMESPACE" rollout status "$d" --timeout=600s
done

cat <<EOF

Ship For Me is up.
  Website       https://app.${DOMAIN}
  Admin console https://admin.${DOMAIN}   (login: $CREDENTIALS_FILE)
  API           https://api.${DOMAIN}/health/ready
Certificates are issued by Let's Encrypt within a minute or two: kubectl -n ${NAMESPACE} get certificate
Outgoing email is caught by Mailpit: kubectl -n ${NAMESPACE} port-forward svc/mailpit 8025:8025
EOF
