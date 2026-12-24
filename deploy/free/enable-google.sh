#!/usr/bin/env bash
# Turns on "Continue with Google" for the running deployment. Asks for the OAuth client's id and secret and stores them in
# the cluster secret (never in git). Run it again to replace them.
#
#   bash deploy/free/enable-google.sh
#
# The OAuth client (type "Web application") needs this redirect URI: https://app.<domain>/api/auth/google/callback
set -euo pipefail
NAMESPACE="shipforme"
export KUBECONFIG="${KUBECONFIG:-/etc/rancher/k3s/k3s.yaml}"
kubectl() { if [[ -r "$KUBECONFIG" ]]; then command kubectl "$@"; else sudo k3s kubectl "$@"; fi; }

read -rp "Google client ID: " id
read -rsp "Google client secret (hidden): " secret; echo
id="$(printf '%s' "$id" | tr -d '[:space:]')"
secret="$(printf '%s' "$secret" | tr -d '[:space:]')"
[[ "$id" == *.apps.googleusercontent.com ]] || { echo "That is not a client ID (it ends in .apps.googleusercontent.com)." >&2; exit 1; }
[[ -n "$secret" ]] || { echo "The client secret is empty." >&2; exit 1; }

b64() { printf '%s' "$1" | base64 -w0; }
# Through stdin, so the secret does not show up in the process list.
printf '{"data":{"google-client-id":"%s","google-client-secret":"%s"}}' "$(b64 "$id")" "$(b64 "$secret")" \
  | kubectl -n "$NAMESPACE" patch secret shipforme-secrets --type=merge --patch-file=/dev/stdin

kubectl -n "$NAMESPACE" rollout restart deploy/identity deploy/web
kubectl -n "$NAMESPACE" rollout status deploy/identity --timeout=300s
kubectl -n "$NAMESPACE" rollout status deploy/web --timeout=300s
echo "Google sign-in is on."
