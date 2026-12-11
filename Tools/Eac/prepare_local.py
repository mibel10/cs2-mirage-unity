#!/usr/bin/env python3
"""Prepare local Mirage EAC inputs from the developer's official SDK ZIP."""
import argparse
import getpass
import io
import json
import re
import shutil
import stat
import sys
from pathlib import Path, PurePosixPath
from zipfile import BadZipFile, ZipFile

from stage_windows import require_sha256, validate_settings

ROOT = Path(__file__).resolve().parents[2]


class PreparationError(ValueError):
    """A safe, user-facing diagnostic without config values or local paths."""


def read_archive(archive):
    files = {}
    seen = set()
    for info in archive.infolist():
        name = info.filename.replace("\\", "/").rstrip("/")
        parts = name.split("/")
        if (any(not p or p in (".", "..") or ":" in p for p in parts)
                or stat.S_ISLNK(info.external_attr >> 16) or name.casefold() in seen):
            raise PreparationError("ZIP contém um caminho inseguro ou duplicado.")
        seen.add(name.casefold())
        if not info.is_dir():
            files[name] = info
    return files


def prepare(root, sdk, module, data):
    if any(not isinstance(data.get(k), str) or not data[k].strip()
           for k in ("productId", "sandboxId", "deploymentId", "clientId", "clientSecret")):
        raise PreparationError("Preencha os cinco valores do GameClient de teste.")
    config = {k: data[k] for k in ("productId", "sandboxId", "deploymentId", "clientId", "clientSecret")}
    if any(not re.fullmatch(r"[a-zA-Z0-9-]{8,128}", config[k])
           for k in ("productId", "sandboxId", "deploymentId")):
        raise PreparationError("Confira os IDs de produto, sandbox e deployment.")
    if not 0 < module.stat().st_size <= 16384:
        raise PreparationError("Arquivo eac vazio ou grande demais.")

    local = root / ".eac-local"
    integrations = root / "Assets/Plugins/MirageLocalEOS"
    if local.exists() or local.is_symlink() or integrations.exists() or integrations.is_symlink():
        raise PreparationError("Já existe preparação local. Use um clone novo para não sobrescrever arquivos.")
    # Optional independent pin: MIRAGE_EOS_SDK_SHA256 obtained from the vendor
    # outside the downloaded ZIP. When set, the outer ZIP (and transitively
    # the inner EOS_AntiCheatTools ZIP, dist and DLL inside it) must match
    # before anything is extracted.
    try:
        require_sha256(sdk, "MIRAGE_EOS_SDK_SHA256")
    except ValueError as ex:
        raise PreparationError(str(ex)) from None
    with ZipFile(sdk) as z:
        files = read_archive(z)
        cs = {k.removeprefix("SDK/Source/"): v for k, v in files.items()
              if k.startswith("SDK/Source/") and k.endswith(".cs")}
        dll = files.get("SDK/Bin/EOSSDK-Win64-Shipping.dll")
        packs = [v for k, v in files.items()
                 if k.startswith("SDK/Tools/EOS_AntiCheatTools-win32-x64-") and k.endswith(".zip")]
        if not cs or dll is None or len(packs) != 1 or packs[0].file_size > 64000000:
            raise PreparationError("Use o SDK C# oficial com Win64 e EOS_AntiCheatTools-win32-x64.")
        with ZipFile(io.BytesIO(z.read(packs[0]))) as eac:
            dist = {k: v for k, v in read_archive(eac).items() if k.startswith("dist/")}
            must = {"dist/start_protected_game.exe", "dist/EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe",
                    "dist/EasyAntiCheat/Settings.json"}
            if not must <= dist.keys():
                raise PreparationError("O dist para Windows está incompleto.")
            if sum(x.file_size for x in dist.values()) + sum(x.file_size for x in cs.values()) + dll.file_size > 150000000:
                raise PreparationError("As entradas selecionadas excedem o tamanho esperado.")
            settings_name = "dist/EasyAntiCheat/Settings.json"
            settings = json.loads(eac.read(dist.pop(settings_name)).decode("utf-8-sig"))
            fields = {k.casefold(): config[k] for k in ("productId", "sandboxId", "deploymentId")}
            fields["executable"] = "CS2Tactical.exe"
            settings = {k: v for k, v in settings.items() if k.casefold() not in fields}
            settings.update(fields)
            local.mkdir(mode=0o700)
            try:
                for name, info in dist.items():
                    extract(eac, info, local / PurePosixPath(name))
                write_json(local / settings_name, settings)
                validate_settings(local / settings_name)
                write_json(local / "mirage-eos-client.json", config)
                shutil.copyfile(module, local / "game.eac")
                integrations.mkdir(parents=True)
                for name, info in cs.items():
                    extract(z, info, integrations / "Source" / PurePosixPath(name))
                extract(z, dll, integrations / "x86_64/EOSSDK-Win64-Shipping.dll")
            except Exception:
                shutil.rmtree(local)
                if integrations.is_dir():
                    shutil.rmtree(integrations)
                raise


def write_json(path, data):
    with path.open("x", encoding="utf-8") as f:
        json.dump(data, f, indent=2)
        f.write("\n")


def extract(archive, info, dest):
    dest.parent.mkdir(parents=True, exist_ok=True)
    with archive.open(info) as src, dest.open("xb") as out:
        shutil.copyfileobj(src, out)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("sdk", type=Path)
    cli.add_argument("module", type=Path)
    cli.add_argument("--config", type=Path)
    args = cli.parse_args()
    try:
        if not args.sdk.is_file():
            raise PreparationError("Não encontrei o ZIP do SDK no primeiro caminho.")
        if not args.module.is_file():
            raise PreparationError("Não encontrei o arquivo .eac no segundo caminho.")
        if args.config and not args.config.is_file():
            raise PreparationError("Não encontrei o JSON indicado em --config.")
        if args.config:
            with args.config.open(encoding="utf-8-sig") as f:
                data = json.load(f)
        else:
            data = {k: input(k + ": ").strip() for k in
                    ("productId", "sandboxId", "deploymentId", "clientId")}
            data["clientSecret"] = getpass.getpass("Client Secret do GameClient de teste: ")
        if not isinstance(data, dict):
            raise PreparationError("A configuração deve ser um objeto JSON.")
        prepare(ROOT, args.sdk, args.module, data)
    except PreparationError as exc:
        print(f"Preparação falhou: {exc}", file=sys.stderr)
        return 1
    except (BadZipFile, EOFError):
        print("Preparação falhou: o ZIP está incompleto ou não é um ZIP válido.", file=sys.stderr)
        return 1
    except PermissionError:
        print("Preparação falhou: sem permissão para ler a entrada ou escrever no projeto.", file=sys.stderr)
        return 1
    except OSError as exc:
        print(f"Preparação falhou: erro de disco ou arquivo (código {exc.errno}).", file=sys.stderr)
        return 1
    except (ValueError, AttributeError, TypeError):
        print("Preparação falhou: configuração JSON inválida ou incompatível.", file=sys.stderr)
        return 1
    print("Entradas locais preparadas. Revise o importador da DLL na Unity; depois rode Build-Mirage-EAC.cmd --check.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
