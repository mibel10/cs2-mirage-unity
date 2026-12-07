#!/usr/bin/env python3
"""Build a private Mirage test package on a dedicated Windows Actions runner."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from stage_windows import require_plain_tree, require_file

ROOT = Path(__file__).resolve().parents[2]
SDK = Path("Assets/Plugins/MirageLocalEOS")


def config():
    folder = os.environ.get("MIRAGE_EAC_KIT_DIR")
    if not folder:
        raise ValueError("Defina MIRAGE_EAC_KIT_DIR na conta do runner.")
    kit = Path(folder)
    if not kit.is_absolute() or not kit.is_dir() or kit.resolve().is_relative_to(ROOT):
        raise ValueError("O kit deve ser uma pasta absoluta existente, fora do checkout.")
    recipient = os.environ.get("MIRAGE_EAC_AGE_RECIPIENT", "").strip()
    if not re.fullmatch(r"age1[0-9a-z]{58}", recipient):
        raise ValueError("Configure a chave pública age em MIRAGE_EAC_AGE_RECIPIENT.")
    age = shutil.which("age")
    if not age:
        raise ValueError("Instale age no PATH do runner.")
    ids = [os.environ.get(key, "") for key in ("GITHUB_RUN_ID", "GITHUB_RUN_ATTEMPT")]
    if not all(re.fullmatch(r"[0-9]+", value) for value in ids):
        raise ValueError("Este script é exclusivo do GitHub Actions.")
    temp = Path(os.environ["RUNNER_TEMP"]).resolve(strict=True)
    artifact = temp / f"Mirage-Windows-EAC-{ids[0]}-{ids[1]}.zip.age"
    if artifact.exists() or artifact.is_symlink():
        raise ValueError("Já existe um artefato para esta tentativa.")
    return kit.resolve(), recipient, age, temp, artifact


def main():
    if sys.platform != "win32":
        raise ValueError("Use um runner Windows x64 com Unity e Rust.")
    kit, recipient, age, temp, artifact = config()
    require_plain_tree(kit / SDK)
    require_file(kit / SDK, "x86_64/EOSSDK-Win64-Shipping.dll")
    sdk_out = ROOT / SDK
    meta = sdk_out.with_suffix(".meta")
    if any(path.exists() or path.is_symlink() for path in (sdk_out, meta)):
        raise ValueError("O checkout já contém SDK local. Use o checkout isolado do workflow.")

    with tempfile.TemporaryDirectory(prefix="mirage-eac-", dir=temp) as temp_name:
        work = Path(temp_name)
        package = work / "Mirage-Windows-eac-test"
        encrypted = work / "Mirage-Windows.zip.age"
        sdk_out.mkdir(parents=True, exist_ok=False)
        try:
            shutil.copytree(kit / SDK, sdk_out, dirs_exist_ok=True)
            subprocess.run(
                [sys.executable, str(ROOT / "Tools/Eac/build_protected_windows.py"),
                 "--dist", str(kit / ".eac-local/dist"),
                 "--config", str(kit / ".eac-local/mirage-eos-client.json"),
                 "--module", str(kit / ".eac-local/game.eac"),
                 "--output", str(package)],
                cwd=ROOT, check=True,
            )
            archive = shutil.make_archive(str(work / "Mirage-Windows"), "zip", root_dir=package)
            subprocess.run([age, "-r", recipient, "-o", str(encrypted), archive], check=True)
            if not encrypted.is_file() or encrypted.stat().st_size == 0:
                raise ValueError("O age não produziu o pacote cifrado.")
            encrypted.replace(artifact)
        finally:
            shutil.rmtree(sdk_out)
            meta.unlink(missing_ok=True)
    print("Pacote cifrado pronto para o GitHub Actions.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.CalledProcessError, KeyError) as error:
        if isinstance(error, subprocess.CalledProcessError):
            sys.exit(f"A etapa anterior falhou (código {error.returncode}). Veja o log acima.")
        sys.exit(str(error))
