from pathlib import Path
import tempfile
import unittest

from stage_windows import stage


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

    def test_protected_assets_go_beside_game(self):
        stage(self.game, self.launcher, self.output, self.dist)
        self.assertTrue((self.output / "start_protected_game.exe").is_file())
        self.assertEqual((self.output / "EasyAntiCheat/Settings.json").read_bytes(), self.settings.read_bytes())

    def test_invalid_config_does_not_produce_partial_output(self):
        self.settings.write_text('{"executable":"../evil.exe"}')
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)
        self.assertFalse(self.output.exists())

    def test_reject_impersonating_official_overlay(self):
        (self.game / "EasyAntiCheat").mkdir()
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output)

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

    def test_reject_symlink_from_dist(self):
        (self.dist / "EasyAntiCheat/extra").symlink_to(self.launcher)
        with self.assertRaises(ValueError):
            stage(self.game, self.launcher, self.output, self.dist)


if __name__ == "__main__":
    unittest.main()
