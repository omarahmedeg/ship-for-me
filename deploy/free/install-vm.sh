#!/usr/bin/env bash
# One-time setup of a fresh Ubuntu/Oracle Linux VM: k3s (Kubernetes + Traefik ingress + metrics-server), the host firewall
# for ports 80/443, cert-manager and a Let's Encrypt issuer. Safe to run again.
#
#   sudo ACME_EMAIL=you@example.com bash deploy/free/install-vm.sh
set -euo pipefail

: "${ACME_EMAIL:?set ACME_EMAIL (Lets Encrypt sends expiry warnings there)}"
CERT_MANAGER_VERSION="${CERT_MANAGER_VERSION:-v1.17.2}"

if [[ $EUID -ne 0 ]]; then echo "run with sudo" >&2; exit 1; fi

# ---- host firewall --------------------------------------------------------------------------------------------------
# Oracle's Ubuntu images ship an iptables ruleset that rejects everything except SSH, in addition to the cloud security list.
open_ports() {
  if command -v firewall-cmd >/dev/null 2>&1 && systemctl is-active --quiet firewalld; then
    for p in 80 443 6443; do firewall-cmd --permanent --add-port="$p/tcp" >/dev/null; done
    firewall-cmd --reload >/dev/null
    echo "firewalld: opened 80, 443"
  elif command -v iptables >/dev/null 2>&1; then
    for p in 80 443; do
      iptables -C INPUT -p tcp --dport "$p" -j ACCEPT 2>/dev/null || iptables -I INPUT 1 -p tcp --dport "$p" -j ACCEPT
    done
    if command -v netfilter-persistent >/dev/null 2>&1; then netfilter-persistent save >/dev/null
    elif [[ -d /etc/iptables ]]; then iptables-save > /etc/iptables/rules.v4
    else echo "note: install iptables-persistent so the rules survive a reboot"; fi
    echo "iptables: opened 80, 443"
  fi
}
open_ports

# ---- k3s ------------------------------------------------------------------------------------------------------------
if ! command -v k3s >/dev/null 2>&1; then
  # Keep the real client IP (rate limits and fraud rules use it): Traefik's Service must not SNAT.
  mkdir -p /var/lib/rancher/k3s/server/manifests
  cat > /var/lib/rancher/k3s/server/manifests/traefik-config.yaml <<'EOF'
apiVersion: helm.cattle.io/v1
kind: HelmChartConfig
metadata:
  name: traefik
  namespace: kube-system
spec:
  valuesContent: |-
    service:
      spec:
        externalTrafficPolicy: Local
EOF
  curl -sfL https://get.k3s.io | INSTALL_K3S_EXEC="--write-kubeconfig-mode 644" sh -
fi
export KUBECONFIG=/etc/rancher/k3s/k3s.yaml

echo "waiting for the node..."
for i in $(seq 1 60); do
  if [[ -n "$(kubectl get nodes -o name 2>/dev/null)" ]]; then break; fi
  sleep 2
done
kubectl wait --for=condition=Ready node --all --timeout=180s

# ---- cert-manager + Let's Encrypt -----------------------------------------------------------------------------------
kubectl apply -f "https://github.com/cert-manager/cert-manager/releases/download/${CERT_MANAGER_VERSION}/cert-manager.yaml"
kubectl -n cert-manager rollout status deploy/cert-manager deploy/cert-manager-webhook deploy/cert-manager-cainjector --timeout=300s

# The webhook needs a few seconds after it is "ready" before it accepts issuers.
issuer_yaml() {
  cat <<EOF
apiVersion: cert-manager.io/v1
kind: ClusterIssuer
metadata:
  name: letsencrypt
spec:
  acme:
    server: https://acme-v02.api.letsencrypt.org/directory
    email: ${ACME_EMAIL}
    privateKeySecretRef: { name: letsencrypt-account-key }
    solvers:
      - http01: { ingress: { ingressClassName: traefik } }
EOF
}
for i in $(seq 1 20); do
  if issuer_yaml | kubectl apply -f - 2>/dev/null; then break; fi
  sleep 5
done
kubectl get clusterissuer letsencrypt

echo
echo "Done. Next: DOMAIN=<your domain> OWNER=<github user> bash deploy/free/deploy.sh"
