#!/usr/bin/env python3
"""Assemble a new Windows distribution without installing or running EOS software."""
import argparse
import json
import math
import os
from pathlib import Path
import shutil
import sys
import tempfile


MAX_SETTINGS_BYTES = 16 * 1024
MAX_SETTINGS_DEPTH = 32
PUBLIC_PLAYER_CONFIG = Path("CS2Tactical_Data/StreamingAssets/mirage-eos-client.json")
WINDOWS_DEVICES = frozenset({"con", "prn", "aux", "nul", "conin$", "conout$"}) | frozenset(
    prefix + digit for prefix in ("com", "lpt") for digit in "123456789¹²³"
)
PRIVATE_FILE_SUFFIXES = frozenset({".key", ".pfx", ".p12", ".kdbx"})
PRIVATE_DIRS = frozenset({".git", ".ssh", ".aws", ".azure", ".gnupg", ".docker"})


def require_plain_tree(root):
    if not root.is_dir() or root.is_symlink():
        raise ValueError(f"Esperava uma pasta sem links: {root}")
    names = set()
    for path in root.rglob("*"):
        if path.is_symlink() or not (path.is_dir() or path.is_file()):
            raise ValueError(f"Arquivo especial ou link não permitido: {path}")
        relative = path.relative_to(root)
        for part in relative.parts:
            base = part.split(".", 1)[0].rstrip(" ").casefold()
            if (part != part.rstrip(" .") or any(ord(c) < 32 or c in ':<>|"\\?*' for c in part)
                    or base in WINDOWS_DEVICES):
                raise ValueError("O pacote contém um nome incompatível com Windows.")
        windows_name = tuple(part.casefold() for part in relative.parts)
        leaf = windows_name[-1]
        if (any(part in PRIVATE_DIRS or part == ".env" or part.startswith(".env.") for part in windows_name)
                or path.suffix.casefold() in PRIVATE_FILE_SUFFIXES
                or leaf in {"mirage-eos-server.json", "credentials.json", "id_rsa", "id_ed25519"}):
            raise ValueError("O pacote contém um possível arquivo privado. Use entradas limpas.")
        if leaf == PUBLIC_PLAYER_CONFIG.name and relative != PUBLIC_PLAYER_CONFIG:
            raise ValueError("A configuração EOS pública está fora do local esperado.")
        if windows_name in names:
            raise ValueError("O pacote contém caminhos que se confundem no Windows.")
        names.add(windows_name)


def require_file(root, rel):
    p = root / rel
    if not p.is_file() or p.is_symlink() or p.stat().st_size == 0:
        raise ValueError(f"Arquivo obrigatório ausente/vazio: {rel}")
    return p


def read_settings(path, *, fold=False):
    def read_pairs(pairs):
        result = {}
        seen = set()
        for key, value in pairs:
            folded = key.casefold()
            if folded in seen:
                raise ValueError("A configuração EOS contém uma chave duplicada.")
            seen.add(folded)
            result[folded if fold else key] = value
        return result

    def reject_number(_value):
        raise ValueError("A configuração EOS contém um número não finito.")

    def finite_float(value):
        parsed = float(value)
        return parsed if math.isfinite(parsed) else reject_number(value)

    # Bound the read itself, not just a prior stat of a file which may change.
    with path.open("rb") as source:
        raw = source.read(MAX_SETTINGS_BYTES + 1)
    if len(raw) > MAX_SETTINGS_BYTES:
        raise ValueError("Configuração EOS excede o limite.")
    try:
        cfg = json.loads(
            raw.decode("utf-8-sig"),
            object_pairs_hook=read_pairs,
            parse_constant=reject_number,
            parse_float=finite_float,
        )
    except (UnicodeError, RecursionError, json.JSONDecodeError):
        raise ValueError("Configuração EOS não é um JSON UTF-8 válido.") from None
    if not isinstance(cfg, dict):
        raise ValueError("A configuração EOS precisa ser um objeto.")
    pending = [(cfg, 1)]
    while pending:
        value, depth = pending.pop()
        if isinstance(value, (dict, list)):
            if depth > MAX_SETTINGS_DEPTH:
                raise ValueError("A configuração EOS contém objetos aninhados demais.")
            children = value.values() if isinstance(value, dict) else value
            pending.extend((child, depth + 1) for child in children)
    return cfg


def validate_settings(path):
    cfg = read_settings(path, fold=True)
    if cfg.get("executable") != "CS2Tactical.exe":
        raise ValueError("O campo executable do EAC deve apontar para CS2Tactical.exe.")
    for field in ("productid", "sandboxid", "deploymentid"):
        value = cfg.get(field)
        if not isinstance(value, str) or len(value.strip()) < 8 or any(
            marker in value.casefold() for marker in ("your", "replace", "example", "placeholder")
        ) or any(ch.isspace() for ch in value):
            raise ValueError(f"Preencha {field} com o ID real do produto no Portal da Epic.")
    return cfg


def validate_player_settings(game):
    config = require_file(game, PUBLIC_PLAYER_CONFIG)
    data = read_settings(config)
    fields = {"productId", "sandboxId", "deploymentId", "clientId", "clientSecret"}
    if not isinstance(data, dict) or set(data) != fields or any(
        not isinstance(value, str) or not value.strip() for value in data.values()
    ):
        raise ValueError("Configuração de jogador inválida. Nunca empacote campos de servidor.")
    return data


def stage(game, launcher, output, official_dist=None):
    require_plain_tree(game)
    require_file(game, "CS2Tactical.exe")
    if not (game / "CS2Tactical_Data").is_dir():
        raise ValueError("Pasta CS2Tactical_Data ausente do build da Unity.")
    require_file(launcher.parent, launcher.name)
    if output.exists() or output.is_symlink():
        raise ValueError("Use uma pasta de saída nova; nada será sobrescrito.")
    output = output.parent.resolve() / output.name
    game = game.resolve()
    if output.is_relative_to(game):
        raise ValueError("A pasta de saída não pode ficar dentro do build da Unity.")
    player = None
    if (game / PUBLIC_PLAYER_CONFIG).exists():
        # The open output is also distributed to clients: do not let it ship
        # malformed or server-shaped player configuration by accident.
        player = validate_player_settings(game)
    if official_dist is not None:
        require_plain_tree(official_dist)
        if output.is_relative_to(official_dist.resolve()):
            raise ValueError("A saída não pode ficar dentro do pacote da Epic.")
        require_file(official_dist, "start_protected_game.exe")
        require_file(official_dist, "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe")
        settings = require_file(official_dist, "EasyAntiCheat/Settings.json")
        bootstrap = validate_settings(settings)
        if player is None:
            raise ValueError("A build protegida precisa da configuração EOS pública do jogador.")
        if any(bootstrap[key.casefold()] != player[key] for key in ("productId", "sandboxId", "deploymentId")):
            raise ValueError("Produto, sandbox e deployment do launcher e do jogo precisam coincidir.")
        if not any(p.is_file() and p.stat().st_size for p in game.rglob("EOSSDK-Win64-Shipping.dll")):
            raise ValueError("O build da Unity não inclui EOSSDK-Win64-Shipping.dll.")
    protected_names = {"start_protected_game.exe", "easyanticheat", "mirage-launcher.exe"}
    for p in game.iterdir():
        if p.name.casefold() in protected_names:
            raise ValueError(f"Use o build da Unity limpo; entrada já contém {p.name}.")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".mirage-package-", dir=output.parent) as scratch:
        build = Path(scratch) / "package"
        shutil.copytree(game, build)
        shutil.copy2(launcher, build / "mirage-launcher.exe")
        if official_dist is not None:
            shutil.copy2(official_dist / "start_protected_game.exe", build / "start_protected_game.exe")
            shutil.copytree(official_dist / "EasyAntiCheat", build / "EasyAntiCheat")
        if output.exists() or output.is_symlink():
            raise ValueError("A pasta de saída já existe.")
        os.rename(build, output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path, help="Pasta do build Windows da Unity")
    parser.add_argument("--launcher", required=True, type=Path, help="Launcher Windows compilado")
    parser.add_argument("--output", required=True, type=Path, help="Pasta nova de saída")
    parser.add_argument("--official-dist", type=Path, help="Opcional: dist oficial do EOS para Windows, configurado")
    args = parser.parse_args()
    try:
        stage(args.game, args.launcher, args.output, args.official_dist)
    except (OSError, ValueError) as ex:
        sys.exit(f"Pacote não preparado: {ex}")
    print(f"Pacote montado em {args.output}. Isto não valida uma sessão protegida.")


if __name__ == "__main__":
    main()
