import hashlib
import json
import os
from pathlib import Path
import stat
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch

from stage_windows import MAX_SETTINGS_BYTES, stage

import io
from zipfile import ZipFile

import prepare_local


class PackageTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.game, self.dist = (self.root / n for n in ("game", "dist"))
        self.launcher, self.output = (self.root / n for n in ("launcher.exe", "out"))
        (self.game / "CS2Tactical_Data/Plugins/x86_64").mkdir(parents=True)
        (self.dist / "EasyAntiCheat").mkdir(parents=True)
        for p in (
            self.game / "CS2Tactical.exe",
            self.game / "CS2Tactical_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll",
            self.dist / "start_protected_game.exe",
            self.dist / "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe",
            self.launcher,
        ):
            p.write_bytes(b"fixture, not an executable")
        self.player = self.game / "CS2Tactical_Data/StreamingAssets/mirage-eos-client.json"
        self.player.parent.mkdir()
        self.player.write_text(
            '{"productId":"testprod001","sandboxId":"testsand001","deploymentId":"testdeploy001",'
            '"clientId":"fixture","clientSecret":"fixture"}'
        )
        self.settings = self.dist / "EasyAntiCheat/Settings.json"
        self.settings.write_text(
            '{"productid":"testprod001","sandboxid":"testsand001",'
            '"deploymentid":"testdeploy001","executable":"CS2Tactical.exe"}'
        )

    def test_open_package_omits_bootstrapper(self):
        stage(self.game, self.launcher, self.output)
        self.assertTrue((self.output / "mirage-launcher.exe").is_file())
        self.assertFalse((self.output / "start_protected_game.exe").exists())
        self.assertFalse((self.output / "Install-MirageEac.ps1").exists())

    def test_protected_assets_go_beside_game(self):
        stage(self.game, self.launcher, self.output, self.dist)
        self.assertTrue((self.output / "start_protected_game.exe").is_file())
        self.assertTrue((self.output / "Install-MirageEac.ps1").is_file())
        original = self.settings.read_bytes()
        expected = json.loads(original)
        expected["requested_splash"] = "EasyAntiCheat/SplashScreen.png"
        self.assertEqual(json.loads((self.output / "EasyAntiCheat/Settings.json").read_bytes()), expected)
        self.assertEqual(self.settings.read_bytes(), original)
        for name in ("SplashScreen.png", "BootstrapperIcon.ico"):
            source = Path(__file__).with_name("Branding") / name
            self.assertEqual((self.output / "EasyAntiCheat" / name).read_bytes(), source.read_bytes())

    def test_branding_replaces_case_variant_of_splash_setting(self):
        settings = json.loads(self.settings.read_text())
        settings["Requested_Splash"] = "old.png"
        self.settings.write_text(json.dumps(settings))
        stage(self.game, self.launcher, self.output, self.dist)
        packaged = json.loads((self.output / "EasyAntiCheat/Settings.json").read_bytes())
        self.assertNotIn("Requested_Splash", packaged)
        self.assertEqual(packaged["requested_splash"], "EasyAntiCheat/SplashScreen.png")
        self.assertEqual(json.loads(self.settings.read_text()), settings)

    def test_invalid_config_does_not_produce_partial_output(self):
        self.settings.write_text('{"executable":"../evil.exe"}')
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_reject_impersonating_official_overlay(self):
        (self.game / "EasyAntiCheat").mkdir()
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output)

    def test_official_settings_reject_non_finite_values_in_extra_fields(self):
        start = self.settings.read_text()[:-1]
        for constant in ("NaN", "Infinity", "-Infinity", "1e999"):
            with self.subTest(constant=constant):
                self.settings.write_text(start + ',"extra":' + constant + '}')
                with self.assertRaisesRegex(ValueError, "não finito"):
                    stage(self.game, self.launcher, self.output, self.dist)
                self.assertFalse(self.output.exists())

    def test_player_settings_enforces_byte_limit_and_safe_parse_errors(self):
        for label, raw, message in (
            ("size", b" " * (MAX_SETTINGS_BYTES + 1), "excede o limite"),
            ("encoding", b"\xff", "JSON UTF-8 válido"),
            ("nesting", b'{"extra":' + b"[" * 40 + b"]" * 40 + b"}", "aninhados demais"),
        ):
            with self.subTest(label=label):
                self.player.write_bytes(raw)
                with self.assertRaisesRegex(ValueError, message):
                    stage(self.game, self.launcher, self.output)
                self.assertFalse(self.output.exists())

    def test_player_settings_accepts_utf8_bom_at_the_exact_byte_limit(self):
        raw = b"\xef\xbb\xbf" + self.player.read_bytes()
        self.player.write_bytes(raw.ljust(MAX_SETTINGS_BYTES, b" "))
        stage(self.game, self.launcher, self.output, self.dist)
        self.assertTrue(self.output.is_dir())

    def test_requires_sdk_in_game(self):
        next(self.game.rglob("EOSSDK-Win64-Shipping.dll")).unlink()
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)

    def test_requires_only_expected_public_player_settings(self):
        self.player.write_text('{"serverSecret":"not to be shipped"}')
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_rejects_mismatched_deployment(self):
        self.player.write_text(self.player.read_text().replace("testdeploy001", "otherdeploy001"))
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_does_not_replace_existing_output(self):
        self.output.mkdir()
        sentinel = self.output / "keep.txt"
        sentinel.write_text("unchanged")
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output)
        self.assertEqual(sentinel.read_text(), "unchanged")

    def test_duplicate_case_insensitive_keys_rejected(self):
        self.settings.write_text('{"executable":"CS2Tactical.exe","Executable":"another.exe"}')
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)

    def test_reject_duplicate_public_client_keys(self):
        data = self.player.read_text()
        self.player.write_text(data[:-1] + ',"clientId":"outro"}')
        with self.assertRaisesRegex(ValueError, "duplicada"):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_reject_case_colliding_windows_paths(self):
        first = self.game / "SampleData.bin"
        first.write_text("original")
        second = self.game / "sampledata.bin"
        if second.exists():
            self.skipTest("volume já é case-insensitive")
        second.write_text("not the same")
        with self.assertRaisesRegex(ValueError, "se confundem"):
            stage(self.game, self.launcher, self.output)
        self.assertFalse(self.output.exists())

    def test_open_allows_absent_eos_config(self):
        self.player.unlink()
        stage(self.game, self.launcher, self.output)
        self.assertTrue(self.output.is_dir())

    def test_open_does_not_copy_a_server_shaped_client_config(self):
        self.player.write_text('{"expectedPlayerClientId":"misplaced server setup"}')
        with self.assertRaisesRegex(ValueError, "Configuração de jogador inválida"):
            stage(self.game, self.launcher, self.output)
        self.assertFalse(self.output.exists())

    def test_refuses_private_artifacts_from_either_input_without_logging_values(self):
        for root, name in ((self.game, ".ENV.local"), (self.dist / "EasyAntiCheat", "server.P12")):
            with self.subTest(name=name):
                file = root / name
                file.write_text("sensitive fixture")
                with self.assertRaisesRegex(ValueError, "arquivo privado") as result:
                    stage(self.game, self.launcher, self.output, self.dist)
                self.assertNotIn("sensitive fixture", str(result.exception))
                self.assertFalse(self.output.exists())
                file.unlink()

    def test_refuses_reserved_win32_device_names(self):
        device = self.game / "COM¹.txt"
        try:
            device.write_bytes(b"fixture")
        except OSError:
            self.skipTest("o sistema já impede criar nomes reservados")
        with self.assertRaisesRegex(ValueError, "incompatível com Windows"):
            stage(self.game, self.launcher, self.output)
        self.assertFalse(self.output.exists())

    def test_refuses_second_public_configuration_outside_streamingassets(self):
        (self.game / self.player.name).write_bytes(self.player.read_bytes())
        with self.assertRaisesRegex(ValueError, "fora do local esperado"):
            stage(self.game, self.launcher, self.output)
        self.assertFalse(self.output.exists())

    def test_explicit_test_module_keeps_exact_bytes_and_name(self):
        module = self.root / "game.exe.eac(1).json"
        module.write_bytes(b"fixture downloaded from the vendor\r\n")
        test_output = self.root / "mirage-eac-test"
        stage(self.game, self.launcher, test_output, self.dist, module)
        self.assertEqual((test_output / "CS2Tactical.exe.eac").read_bytes(), module.read_bytes())

    def test_module_override_never_leaks_into_normal_package(self):
        module = self.root / "downloaded.eac"
        module.write_bytes(b"fixture")
        with self.assertRaisesRegex(ValueError, "-eac-test"):
            stage(self.game, self.launcher, self.output, self.dist, module)
        (self.game / "CS2Tactical.exe.eac").write_bytes(b"forgotten test file")
        with self.assertRaisesRegex(ValueError, "fora das entradas"):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_reject_windows_reparse_point_before_descending(self):
        redirected_dir = self.game / "Redirected"
        redirected_dir.mkdir()
        read_metadata = Path.lstat
        list_entries = Path.iterdir

        def lstat(path, *args, **kwargs):
            if path == redirected_dir:
                return SimpleNamespace(st_mode=stat.S_IFDIR,
                                       st_file_attributes=stat.FILE_ATTRIBUTE_REPARSE_POINT)
            return read_metadata(path, *args, **kwargs)

        def iterdir(path):
            self.assertNotEqual(path, redirected_dir, "the package must not traverse a reparse point")
            return list_entries(path)

        with patch.object(Path, "lstat", lstat), patch.object(Path, "iterdir", iterdir):
            with self.assertRaisesRegex(ValueError, "redirecionamento"):
                stage(self.game, self.launcher, self.output)
        self.assertFalse(self.output.exists())

    def test_pinned_setup_sha256_must_match_before_staging(self):
        setup = self.dist / "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe"
        good = hashlib.sha256(setup.read_bytes()).hexdigest()
        with patch.dict(os.environ, {"MIRAGE_EAC_SETUP_SHA256": good}):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertTrue(self.output.is_dir())
        other = self.root / "out2"
        with patch.dict(os.environ, {"MIRAGE_EAC_SETUP_SHA256": "0" * 64}):
            with self.assertRaisesRegex(ValueError, "SHA-256 não confere"):
                stage(self.game, self.launcher, other, self.dist)
        self.assertFalse(other.exists())

    def test_malformed_sha256_pin_is_rejected(self):
        with patch.dict(os.environ, {"MIRAGE_EAC_BOOTSTRAPPER_SHA256": "not-a-digest"}):
            with self.assertRaisesRegex(ValueError, "inválido"):
                stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_reject_symlink_from_dist(self):
        (self.dist / "EasyAntiCheat/extra").symlink_to(self.launcher)
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)


class PrepareLocalPinTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        inner = io.BytesIO()
        with ZipFile(inner, "w") as z:
            z.writestr("dist/start_protected_game.exe", b"boot")
            z.writestr("dist/EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe", b"setup")
            z.writestr("dist/EasyAntiCheat/Settings.json", "{}")
        self.sdk = self.root / "sdk.zip"
        with ZipFile(self.sdk, "w") as z:
            z.writestr("SDK/Source/A.cs", b"class A {}")
            z.writestr("SDK/Bin/EOSSDK-Win64-Shipping.dll", b"dll")
            z.writestr("SDK/Tools/EOS_AntiCheatTools-win32-x64-test.zip", inner.getvalue())
        self.module = self.root / "game.eac"
        self.module.write_bytes(b"module")
        self.data = {"productId": "testprod001", "sandboxId": "testsand001",
                     "deploymentId": "testdeploy001", "clientId": "cid", "clientSecret": "sec"}

    def test_sdk_sha256_pin_must_match_before_extraction(self):
        with patch.dict(os.environ, {"MIRAGE_EOS_SDK_SHA256": "0" * 64}):
            with self.assertRaisesRegex(prepare_local.PreparationError, "SHA-256 não confere"):
                prepare_local.prepare(self.root, self.sdk, self.module, self.data)
        self.assertFalse((self.root / ".eac-local").exists())
        good = hashlib.sha256(self.sdk.read_bytes()).hexdigest()
        with patch.dict(os.environ, {"MIRAGE_EOS_SDK_SHA256": good}):
            prepare_local.prepare(self.root, self.sdk, self.module, self.data)
        self.assertTrue((self.root / ".eac-local/dist/start_protected_game.exe").is_file())


if __name__ == "__main__":
    unittest.main()
