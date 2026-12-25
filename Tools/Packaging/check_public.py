"""Check the public Git index without printing file contents or secret values."""
from io import BytesIO
import posixpath
import re
import subprocess
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urlsplit

ROOT = Path(__file__).resolve().parents[2]
PRIVATE_DIRS = {"userdata", "localonly", "downloadani", "verification", "backups",
                ".cache", "logs", "artifacts", "library", "temp", "recordings"}
PRIVATE_SUFFIXES = {".vrm", ".bonianim", ".unitypackage", ".zip", ".wav", ".mp3",
                    ".mp4", ".pfx", ".key", ".pem", ".onnx", ".gguf", ".exe", ".pdb"}
SENSITIVE = re.compile(
    rb"(?:github_pat_|gh[pousr]_|sk-)[A-Za-z0-9_-]{20,}|AIza[A-Za-z0-9_-]{35}"
    rb"|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"
    rb"|[a-zA-Z]:[\\/]+Users[\\/]+[^\\/\s]+[\\/]", re.I)
LINK = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)\)")


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT)


def forbidden(name):
    path = PurePosixPath(name.lower())
    return (bool(set(path.parts) & PRIVATE_DIRS) or path.suffix in PRIVATE_SUFFIXES
            or path.name.startswith(".env") or path.name == "animationtools.json"
            or (path.parts[:2] == ("assets", "models") and path.name != ".gitkeep"))


def check():
    files = set(git("ls-files", "-z").decode().strip("\0").split("\0"))
    errors = []
    for name in sorted(files):
        if forbidden(name):
            errors.append(f"Archivo privado o de distribución: {name}")
    # Read only indexed text. Never follow a symlink from a pull request.
    names = sorted(n for n in files if not forbidden(n) and n.lower().endswith(
        (".md", ".cs", ".yml", ".yaml", ".py", ".json", ".ps1", ".cmd", ".unity", ".asset", ".txt")))
    batch = subprocess.run(["git", "cat-file", "--batch"], cwd=ROOT, check=True,
                           input="".join(":" + n + "\n" for n in names).encode(), stdout=subprocess.PIPE)
    stream = BytesIO(batch.stdout)
    for name in names:
        header = stream.readline().split()
        data = stream.read(int(header[2]))
        stream.read(1)
        if SENSITIVE.search(data):
            errors.append(f"Posible clave o ruta personal: {name}")
        if not name.endswith(".md") or name.startswith("Licencias/"):
            continue
        for link in LINK.findall(data.decode("utf-8-sig")):
            url = urlsplit(link)
            if url.scheme or url.netloc or not url.path:
                continue
            target = posixpath.normpath(posixpath.join(posixpath.dirname(name), unquote(url.path)))
            if target not in files and not any(f.startswith(target + "/") for f in files):
                errors.append(f"Enlace local roto en {name}: {target}")
    if errors:
        raise SystemExit("\n".join(errors))
    print(f"Revisión correcta de {len(files)} archivos del índice.")


if __name__ == "__main__":
    check()
