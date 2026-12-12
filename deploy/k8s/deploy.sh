#!/usr/bin/env bash
# Deploys one environment from CI or a workstation.
#
#   IMAGE_TAG=sha-<commit> IMAGE_PREFIX=ghcr.io/acme/shipforme ./deploy/k8s/deploy.sh staging migrate
#   IMAGE_TAG=sha-<commit> IMAGE_PREFIX=ghcr.io/acme/shipforme ./deploy/k8s/deploy.sh staging rollout
#
# Always migrate first and only roll out when every migration Job succeeded. Migrations must be backwards compatible with
# the previous release (expand, deploy, contract) because old pods keep serving while the new ones start.
set -euo pipefail

env_name="${1:?usage: deploy.sh <staging|production> <migrate|rollout>}"
action="${2:?usage: deploy.sh <staging|production> <migrate|rollout>}"
: "${IMAGE_TAG:?IMAGE_TAG is required (for example sha-<commit>)}"
: "${IMAGE_PREFIX:?IMAGE_PREFIX is required (for example ghcr.io/acme/shipforme)}"

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
namespace="shipforme"
[[ "$env_name" == "staging" ]] && namespace="shipforme-staging"

# Work on a copy so the committed manifests keep their placeholders.
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cp -r "$here" "$work/k8s"
prefix="${IMAGE_PREFIX,,}"
sed -i "s|ghcr.io/your-org/shipforme|${prefix}|g; s|newTag: [^ ,}]*|newTag: ${IMAGE_TAG}|" "$work/k8s/components/images/kustomization.yaml"

case "$action" in
  migrate)
    kubectl apply -f "$here/overlays/$env_name/namespace.yaml"
    # The Jobs read the shared ConfigMap, which belongs to the services' manifests, so apply just that first.
    kubectl kustomize "$work/k8s/overlays/$env_name" | kubectl apply -l app.kubernetes.io/component=config -f -
    # Jobs are immutable; remove the previous run before creating the new one.
    kubectl -n "$namespace" delete job -l app.kubernetes.io/component=migration --ignore-not-found --wait=true
    kubectl kustomize "$work/k8s/overlays/$env_name/migrations" | kubectl apply -f -
    kubectl -n "$namespace" wait --for=condition=complete job -l app.kubernetes.io/component=migration --timeout=600s || {
      kubectl -n "$namespace" logs -l app.kubernetes.io/component=migration --tail=100 --prefix || true
      echo "migration failed; not rolling out" >&2
      exit 1
    }
    ;;
  rollout)
    kubectl kustomize "$work/k8s/overlays/$env_name" | kubectl apply -f -
    for d in $(kubectl -n "$namespace" get deploy -l app.kubernetes.io/part-of=shipforme -o name); do
      kubectl -n "$namespace" rollout status "$d" --timeout=300s || {
        echo "rollout of $d failed; rolling back" >&2
        kubectl -n "$namespace" rollout undo "$d"
        exit 1
      }
    done
    ;;
  *)
    echo "unknown action: $action" >&2
    exit 2
    ;;
esac
