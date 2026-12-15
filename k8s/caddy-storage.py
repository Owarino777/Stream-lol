"""Initialiser Caddy et synchroniser son répertoire de données avec lol/caddy-storage."""
import base64
import http.client
import ipaddress
import json
import os
from pathlib import Path
import signal
import ssl
import threading


ACCOUNT = Path("/var/run/secrets/kubernetes.io/serviceaccount")
SECRET = "/api/v1/namespaces/lol/secrets/caddy-storage"
CONFIG = Path("/config")
TEMPLATES = Path("/templates")
DATA = Path("/data/caddy")


def request(path, patch=None):
    # Relire le jeton projeté à chaque requête. Aucun proxy, redirection ou outil externe.
    connection = http.client.HTTPSConnection(
        os.environ["KUBERNETES_SERVICE_HOST"], int(os.environ["KUBERNETES_SERVICE_PORT"]),
        context=ssl.create_default_context(cafile=ACCOUNT / "ca.crt"), timeout=5)
    headers = {"Authorization": "Bearer " + (ACCOUNT / "token").read_text().strip()}
    try:
        if patch is None:
            connection.request("GET", path, headers=headers)
        else:
            headers["Content-Type"] = "application/merge-patch+json"
            connection.request("PATCH", path, json.dumps(patch).encode(), headers)
        response = connection.getresponse()
        if response.status != 200:
            raise RuntimeError("API Kubernetes indisponible")
        if patch is None:
            return json.load(response)
    finally:
        connection.close()


def worker_ip():
    node = request("/api/v1/nodes/" + os.environ["NODE_NAME"])
    for entry in node["status"]["addresses"]:
        if entry["type"] == "ExternalIP":
            address = ipaddress.ip_address(entry["address"])
            if address.version == 4:
                return str(address)
    raise ValueError("ExternalIP IPv4 absente")


def encode(value):
    return base64.b64encode(value).decode("ascii")


def snapshot():
    files = {}
    for path in sorted(DATA.rglob("*")):
        relative = path.relative_to(DATA)
        # Les verrous sont propres au processus, les restaurer bloquerait les renouvellements.
        if relative.parts[0] == "locks":
            continue
        if path.is_symlink():
            raise ValueError("Lien inattendu")
        if not path.is_file():
            continue
        content = path.read_bytes()
        if not content:
            raise ValueError("Écriture incomplète")
        if path.suffix == ".json":
            json.loads(content)
        files[relative.as_posix()] = encode(content)
    value = encode(json.dumps(files, separators=(",", ":")).encode()) if files else None
    has_certificate = any(name.startswith("certificates/") and name.endswith(".crt") for name in files)
    return value, has_certificate


def validate(value):
    # Caddy peut renouveler le certificat entre deux lectures. Exiger une paire
    # cohérente et une seconde collecte identique avant d'écraser la sauvegarde.
    for path in (DATA / "certificates").rglob("*"):
        if path.suffix in (".key", ".crt", ".json") and path.is_file():
            if not path.with_suffix(".json").is_file() or not path.with_suffix(".crt").is_file():
                raise ValueError("Certificat incomplet")
            if path.suffix == ".crt":
                ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER).load_cert_chain(
                    path, path.with_suffix(".key"), password=b"")
    if snapshot()[0] != value:
        raise ValueError("Stockage incohérent")


def restore(value):
    files = json.loads(base64.b64decode(value, validate=True))
    if not isinstance(files, dict) or not files:
        raise ValueError("Sauvegarde invalide")
    for name, encoded in files.items():
        if "\\" in name or ":" in name or any(part in ("", ".", "..") for part in name.split("/")):
            raise ValueError("Chemin invalide")
        path = DATA / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(base64.b64decode(encoded, validate=True))
    validate(value)


def initialize():
    marker = CONFIG / "worker"
    if marker.exists():
        # Redémarrage du seul sidecar. Ne jamais écraser les fichiers de Caddy en service.
        return marker.read_text(), None
    ip = worker_ip()
    value = request(SECRET).get("data", {}).get(ip)
    if value is not None:
        restore(value)
    origin = os.environ["RELAY_URL_TEMPLATE"].replace("{ip}", ip)
    config = (TEMPLATES / "Caddyfile").read_text().replace("ORIGINE_RELAIS", origin)
    if ip == os.environ["SITE_IP"]:
        config += (TEMPLATES / "site.caddy").read_text()
    (CONFIG / "Caddyfile").write_text(config)
    pending = CONFIG / "worker.tmp"
    pending.write_text(ip)
    pending.replace(marker)
    return ip, value


def save(ip, previous):
    current, has_certificate = snapshot()
    ready = CONFIG / "synced"
    if not has_certificate:
        # Ne jamais écraser une sauvegarde TLS par un simple compte ACME.
        ready.unlink(missing_ok=True)
        return previous
    if current != previous:
        validate(current)
        # Un PATCH par entrée, jamais de remplacement du dictionnaire des autres workers.
        request(SECRET, {"data": {ip: current}})
        print("Stockage Caddy sauvegardé.")
    if not ready.exists():
        ready.touch()
    return current


def main():
    os.umask(0o077)
    stop = threading.Event()
    signal.signal(signal.SIGTERM, lambda *_: stop.set())
    try:
        ip, previous = initialize()
    except Exception:
        # Ni corps de réponse, ni chemin issu du Secret, ni exception brute dans les journaux.
        raise SystemExit("Initialisation Caddy refusée. Vérifier le nœud, le Secret et les droits.")
    while True:
        final = stop.wait(3)
        try:
            previous = save(ip, previous)
        except Exception:
            (CONFIG / "synced").unlink(missing_ok=True)
            print("Sauvegarde Caddy impossible. Vérifier le stockage, sa taille et les droits.")
            if final:
                raise SystemExit(1)
        if final:
            return


if __name__ == "__main__":
    main()
