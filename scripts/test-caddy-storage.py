"""Exercice local du sidecar. Python standard et OpenSSL, sans connexion ni clé existante."""
import base64
import contextlib
import importlib.util
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[1]
module = importlib.util.spec_from_file_location("storage", ROOT / "k8s/caddy-storage.py")
storage = importlib.util.module_from_spec(module)
module.loader.exec_module(storage)


def check(condition):
    if not condition:
        raise AssertionError("Contrôle du stockage en échec")


class Cluster:
    """Seul le corps du PATCH est autorisé à transporter les données."""

    def __init__(self):
        self.ip = "192.0.2.10"
        self.data = {}
        self.calls = []
        self.writes = 0
        self.fail = False

    def request(self, method, path, body=None, headers=None):
        self.calls.append((method, path))
        check(headers["Authorization"] == "Bearer " + storage.ACCOUNT.joinpath("token").read_text())
        self.result = {}
        if self.fail:
            raise OSError(self.private)
        if path == "/api/v1/nodes/worker":
            check(method == "GET")
            self.result = {"status": {"addresses": [
                {"type": "InternalIP", "address": "10.0.0.1"},
                {"type": "ExternalIP", "address": self.ip},
            ]}}
        else:
            check(path == "/api/v1/namespaces/lol/secrets/caddy-storage")
            if method == "PATCH":
                check(headers["Content-Type"] == "application/merge-patch+json")
                payload = json.loads(body)
                check(list(payload) == ["data"] and list(payload["data"]) == [self.ip])
                self.data.update(payload["data"])
                self.writes += 1
            else:
                check(method == "GET" and body is None)
                self.result = {"data": self.data} if self.data else {}

    def getresponse(self):
        response = io.BytesIO(json.dumps(self.result).encode())
        response.status = 200
        return response

    def close(self):
        pass


def exercise(folder, cluster, log):
    def pod(name):
        storage.DATA = folder / name / "data"
        storage.CONFIG = folder / name / "config"
        storage.DATA.mkdir(parents=True)
        storage.CONFIG.mkdir()

    storage.ACCOUNT = folder
    storage.TEMPLATES = folder
    (folder / "token").write_text(os.urandom(24).hex())
    (folder / "Caddyfile").write_text("ORIGINE_RELAIS\n")
    (folder / "site.caddy").write_text("site\n")
    os.environ.update(KUBERNETES_SERVICE_HOST="invalid", KUBERNETES_SERVICE_PORT="443",
                      NODE_NAME="worker", SITE_IP=cluster.ip, RELAY_URL_TEMPLATE="https://video-{ip}.sslip.io")
    pod("first")
    ip, initial = storage.initialize()
    check(initial is None and ip == cluster.ip and (storage.CONFIG / "worker").is_file())
    check((storage.CONFIG / "Caddyfile").read_text() == "https://video-192.0.2.10.sslip.io\nsite\n")
    check(storage.save(ip, initial) is None and not cluster.writes)
    check(not (storage.CONFIG / "synced").exists())

    openssl = shutil.which("openssl")
    if not openssl and os.name == "nt":
        openssl = Path(os.environ["ProgramFiles"]) / "Git/usr/bin/openssl.exe"
    if not openssl or not Path(openssl).is_file():
        raise RuntimeError("OpenSSL est nécessaire pour le test local de restauration TLS.")
    cert = storage.DATA / "certificates/ca/site"
    cert.mkdir(parents=True)
    command = [str(openssl), "req", "-x509", "-newkey", "ec", "-pkeyopt", "ec_paramgen_curve:prime256v1",
               "-nodes", "-days", "1", "-subj", "/CN=site.invalid", "-keyout", "site.key", "-out", "site.crt"]
    subprocess.run(command, cwd=cert, timeout=15, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    key = (cert / "site.key").read_bytes()
    cluster.private = key.splitlines()[1].decode()
    (cert / "site.json").write_text('{"generation":1}')
    (storage.DATA / "locks").mkdir()
    (storage.DATA / "locks/obsolete.lock").write_text("transient")
    (storage.DATA / "acme").mkdir()
    (storage.DATA / "acme/account.key").write_bytes(os.urandom(32))
    expected = storage.save(ip, initial)
    check(expected and storage.save(ip, expected) == expected and cluster.writes == 1)
    check((storage.CONFIG / "synced").is_file())
    (cert / "site.key").write_bytes(b"partial")
    try:
        storage.save(ip, expected)
    except storage.ssl.SSLError:
        pass
    else:
        raise AssertionError("Paire invalide acceptée")
    check(cluster.data[ip] == expected)
    (cert / "site.key").write_bytes(key)
    (cert / "site.json").write_text('{"generation":2}')
    check(storage.initialize() == (ip, None))  # Redémarrage isolé sans restaurer la génération 1.
    (folder / "token").write_text(os.urandom(24).hex())
    updated = storage.save(ip, expected)
    check(updated != expected and cluster.writes == 2)

    pod("relay")
    cluster.ip = "192.0.2.11"
    check(storage.initialize() == (cluster.ip, None))
    check("site" not in (storage.CONFIG / "Caddyfile").read_text())
    (storage.DATA / "instance.uuid").write_text("other")
    check(storage.save(cluster.ip, None) is None)
    shutil.copytree(cert, storage.DATA / "certificates/ca/relay")
    storage.save(cluster.ip, None)
    check(len(cluster.data) == 2 and cluster.data[ip] == updated)
    pod("replacement")
    cluster.ip = ip
    check(storage.initialize() == (ip, updated))
    check(storage.save(ip, updated) == updated and (storage.CONFIG / "synced").is_file())
    check((storage.DATA / "certificates/ca/site/site.key").read_bytes() == key)
    check(not (storage.DATA / "locks").exists())
    check(storage.snapshot() == (updated, True))

    # Un message d'erreur de l'API peut contenir des données sensibles.
    cluster.fail = True
    with patch.object(storage.threading.Event, "wait", return_value=True):
        try:
            storage.main()
        except SystemExit as error:
            check(error.code == 1)
        else:
            raise AssertionError("Échec du dernier PATCH non détecté")
    cluster.fail = False
    check(not (storage.CONFIG / "synced").exists())
    pod("corrupt")
    cluster.data[ip] = storage.encode(json.dumps({"../escape": storage.encode(key)}).encode())
    try:
        storage.main()
    except SystemExit as error:
        print(error)
    else:
        raise AssertionError("Restauration dangereuse acceptée")
    check(not (storage.CONFIG / "worker").exists() and not (storage.DATA.parent / "escape").exists())
    yaml = (ROOT / "k8s/caddy.yaml").read_text(encoding="utf-8")
    rendered = yaml.replace("CADDY_STORAGE_SCRIPT", Path(storage.__file__).read_text(encoding="utf-8"))
    rbac = (ROOT / "k8s/rbac.yaml").read_text(encoding="utf-8")
    output = log.getvalue() + rendered + rbac + repr(command + sys.argv + cluster.calls)
    for marker in (cluster.private, base64.b64encode(key).decode(), expected, updated,
                   (folder / "token").read_text(), "BEGIN PRIVATE KEY"):
        check(marker not in output)


if __name__ == "__main__":
    fake = Cluster()
    captured = io.StringIO()
    with tempfile.TemporaryDirectory(prefix="caddy-test-") as directory, \
            patch.object(storage.http.client, "HTTPSConnection", return_value=fake), \
            patch.object(storage.ssl, "create_default_context"), \
            contextlib.redirect_stdout(captured), contextlib.redirect_stderr(captured):
        exercise(Path(directory), fake, captured)
    print("[OK] Caddy : sauvegarde, rotation, deux IPv4, restauration TLS, refus et absence de fuite.")
