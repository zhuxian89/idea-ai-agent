"""Build the x64 portable ZIP and per-user Inno Setup installer."""
import hashlib
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[2]
PROJECT = ROOT / "windows/LocalAIAgentClient"
OUT = ROOT / "build/windows-client"
STAGE = OUT / "stage"
DIST = OUT / "dist"
FILES = (
    "LocalAIAgentClient.exe",
    "LocalAIAgentClient.exe.config",
    "Microsoft.Web.WebView2.Core.dll",
    "Microsoft.Web.WebView2.Wpf.dll",
    "runtimes/win-x64/native/WebView2Loader.dll",
)


def verify_pe(data):
    offset = struct.unpack_from("<I", data, 0x3c)[0]
    if data[offset:offset + 6] != b"PE\0\0\x64\x86":
        raise ValueError("Expected x64 PE")


def main():
    version = ET.parse(PROJECT / "LocalAIAgentClient.csproj").findtext(".//Version")
    with tempfile.TemporaryDirectory() as tmp:
        env = dict(os.environ, IDE_AGENT_REMOTE_HOST_DIR=str(Path(tmp) / "remote"),
                   IDE_AGENT_DATA_DIR=str(Path(tmp) / "data"), MINDFS_AGENTS_CONFIG=str(Path(tmp) / "agents.json"))
        for args in [[], ["-race", "-run", "TestTaskStoreSnapshotMigration"]]:
            subprocess.run(["go", "test", "./server/internal/kanban", *args, "-count=1"], cwd=ROOT / "runtime", env=env, check=True)
    subprocess.run(["dotnet", "build", str(PROJECT), "-c", "Release", "-warnaserror"], check=True)
    if STAGE.exists():
        shutil.rmtree(STAGE)
    DIST.mkdir(parents=True, exist_ok=True)
    built = PROJECT / "bin/Release/net48"
    for name in FILES:
        dest = STAGE / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(built / name, dest)
    for name in (FILES[0], FILES[-1]):
        verify_pe((STAGE / name).read_bytes())
    name = f"LocalAIAgentClient-{version}-windows-x64"
    archive = DIST / (name + "-portable.zip")
    installer = DIST / (name + "-setup.exe")
    if installer.exists():
        installer.unlink()
    subprocess.run([os.environ.get("ISCC", "iscc"), "client.iss"], cwd=Path(__file__).parent, check=True)
    verify_pe(installer.read_bytes())
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as package:
        for entry in FILES:
            package.write(STAGE / entry, entry)
    with zipfile.ZipFile(archive) as package:
        if set(package.namelist()) != set(FILES) or any(package.read(n) != (built / n).read_bytes() for n in FILES):
            raise ValueError("Portable ZIP differs from the build")
    for artifact in (installer, archive):
        digest = hashlib.sha256(artifact.read_bytes()).hexdigest()
        artifact.with_suffix(artifact.suffix + ".sha256").write_text(f"{digest}  {artifact.name}\n", encoding="ascii")
        print(artifact.name, artifact.stat().st_size, digest)


if __name__ == "__main__":
    main()
