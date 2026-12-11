#!/usr/bin/env python3
"""Compile and package a local protected Mirage test build on Windows."""
import argparse
from datetime import datetime
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from stage_windows import (
    PUBLIC_PLAYER_CONFIG, read_settings, require_plain_tree, require_file,
    stage, validate_player_settings, validate_settings,
)

ROOT = Path(__file__).resolve().parents[2]
TARGET = "x86_64-pc-windows-msvc"


def unity_version(project):
    raw = (project / "ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8-sig")
    match = re.search(r"^m_EditorVersion:\s*([0-9]+\.[0-9]+\.[0-9]+[a-z][0-9]+)\s*$", raw, re.M)
    if not match:
        raise ValueError("Versão da Unity ausente ou inválida.")
    return match[1]


def unity_exe(project, explicit):
    if explicit is not None:
        path = explicit.resolve()
    else:
        hub = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Unity/Hub/Editor"
        path = hub / unity_version(project) / "Editor/Unity.exe"
    if not path.is_file():
        raise ValueError(f"Unity.exe não encontrado: {path}. Instale a versão do projeto ou use --unity.")
    return path


def settings_match(dist, player):
    require_plain_tree(dist)
    require_file(dist, "start_protected_game.exe")
    require_file(dist, "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe")
    bootstrap = validate_settings(require_file(dist, "EasyAntiCheat/Settings.json"))
    data = read_settings(require_file(player.parent, player.name))
    fields = {"productId", "sandboxId", "deploymentId", "clientId", "clientSecret"}
    if set(data) != fields or any(not isinstance(value, str) or not value.strip() for value in data.values()):
        raise ValueError("Use o JSON do GameClient, não o do servidor nem o arquivo .eac do módulo.")
    if any(bootstrap[key.casefold()] != data[key] for key in ("productId", "sandboxId", "deploymentId")):
        raise ValueError("Produto, sandbox e deployment precisam ser os mesmos no cliente e no dist.")
    return data


def run_checked(args, *, cwd, env, phase):
    print(f"{phase}…", flush=True)
    try:
        subprocess.run([str(arg) for arg in args], cwd=cwd, env=env, check=True)
    except (OSError, subprocess.CalledProcessError):
        raise ValueError(f"{phase} falhou. Veja o log/erro acima.") from None


def build(project, unity, cargo, dist, config, module, output, *, runner=run_checked):
    # Refuse invalid private inputs before launching the editor or writing build output.
    output = output.absolute()
    dist = dist.absolute()
    if not output.name.casefold().endswith("-eac-test") or output.exists() or output.is_symlink():
        raise ValueError("Escolha uma pasta nova terminada em -eac-test.")
    if output.resolve().is_relative_to(dist.resolve()):
        raise ValueError("A saída não pode ficar dentro do dist da Epic.")
    settings_match(dist, config)
    require_file(module.parent, module.name)
    if module.stat().st_size > 16 * 1024:
        raise ValueError("O arquivo .eac do módulo excede o limite de teste.")

    builds = project / "Builds"
    builds.mkdir(exist_ok=True)
    log = builds / f"mirage-eac-{datetime.now():%Y%m%d-%H%M%S-%f}.log"
    # Scratch Unity build and Rust objects stay out of a public release and out of Git.
    with tempfile.TemporaryDirectory(prefix=".mirage-eac-build-", dir=builds) as tmp:
        work = Path(tmp)
        game = work / "Windows"
        game.mkdir()
        # Keep compiled Rust dependencies between runs. Unity and private
        # packaging inputs still stay in a fresh temporary directory.
        target_dir = builds / ".mirage-rust-cache"
        env = os.environ.copy()
        env["MIRAGE_EAC_BUILD_EXE"] = str(game / "CS2Tactical.exe")
        env["CARGO_TARGET_DIR"] = str(target_dir)
        try:
            runner([unity, "-batchmode", "-nographics", "-quit", "-projectPath", project,
                    "-buildTarget", "StandaloneWindows64", "-executeMethod", "CIBuild.WindowsEac",
                    "-logFile", log], cwd=project, env=env, phase="Compilando Mirage na Unity")
        except ValueError as ex:
            raise ValueError(f"{ex} Log da Unity: {log}") from None
        # Unity batchmode can exit 0 without building; require CIBuild's own success marker.
        unity_log = log.read_text(encoding="utf-8", errors="replace")
        if "Build succeeded!" not in unity_log or "Build Failed!" in unity_log:
            raise ValueError(f"A Unity não confirmou o sucesso da build. Veja o log: {log}")
        require_file(game, "CS2Tactical.exe")
        config_destination = game / PUBLIC_PLAYER_CONFIG
        if config_destination.exists() or config_destination.is_symlink():
            # The editor copied a local StreamingAssets config. Do not silently substitute a second identity.
            if validate_player_settings(game) != settings_match(dist, config):
                raise ValueError("A Unity incluiu outro GameClient. Use a mesma configuração local.")
        else:
            config_destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(config, config_destination)

        runner([cargo, "build", "--manifest-path", project / "Launcher/Cargo.toml",
                "--release", "--locked", "--target", TARGET], cwd=project, env=env,
               phase="Compilando launcher Windows")
        launcher = target_dir / TARGET / "release/mirage-launcher.exe"
        stage(game, launcher, output, dist, module)
    return log


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, help="Unity.exe se o Unity Hub foi instalado em outro caminho")
    parser.add_argument("--dist", type=Path, default=ROOT / ".eac-local/dist")
    parser.add_argument("--config", type=Path, help="JSON privado local com a configuração do GameClient")
    parser.add_argument("--module", type=Path, default=ROOT / ".eac-local/game.eac")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--check", action="store_true", help="Valida o ambiente e as entradas sem compilar")
    parser.add_argument("--open-output", action="store_true", help="Abre a pasta local após o sucesso")
    args = parser.parse_args(argv)
    if sys.platform != "win32":
        parser.exit(2, "Execute em Windows com Unity Hub, Rust e Visual Studio Build Tools (C++).\n")
    config = args.config
    if config is None:
        local = ROOT / ".eac-local/mirage-eos-client.json"
        config = local if local.is_file() else ROOT / "Assets/StreamingAssets/mirage-eos-client.json"
    output = args.output or ROOT / "Builds" / f"Mirage-{datetime.now():%Y%m%d-%H%M%S-%f}-eac-test"
    try:
        cargo = shutil.which("cargo")
        if cargo is None:
            raise ValueError("Cargo não encontrado. Instale Rust e reabra o terminal.")
        unity = unity_exe(ROOT, args.unity)
        if args.check:
            settings_match(args.dist, config)
            module = require_file(args.module.absolute().parent, args.module.name)
            if module.stat().st_size > 16 * 1024:
                raise ValueError("O arquivo .eac do módulo excede o limite de teste.")
            print("Unity, Cargo e entradas locais localizados; IDs conferem. Não foi executada nenhuma build.")
            return
        log = build(ROOT, unity, cargo, args.dist, config, args.module, output)
    except (OSError, ValueError) as ex:
        parser.exit(1, f"Não foi possível preparar a build: {ex}\n")
    print(f"Build de teste: {output.absolute()}")
    print(f"Log da Unity: {log}")
    print("No Windows de teste, execute Install-MirageEac.ps1 como administrador e abra mirage-launcher.exe.")
    print("Não publique esta pasta: ela contém o override local do módulo, não uma release autenticada.")
    if args.open_output:
        try:
            os.startfile(output.absolute())
        except OSError as ex:
            print(f"Não consegui abrir a pasta automaticamente: {ex}")


if __name__ == "__main__":
    main()
