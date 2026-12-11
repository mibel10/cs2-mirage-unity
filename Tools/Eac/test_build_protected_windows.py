from pathlib import Path
import os
import tempfile
import unittest
from unittest.mock import patch

from build_protected_windows import TARGET, build, unity_exe, unity_version
from stage_windows import PUBLIC_PLAYER_CONFIG


class BuildScriptTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.project = Path(temp.name)
        self.config = self.project / "private-client.json"
        self.config.write_text('{"productId":"testprod001","sandboxId":"testsand001",'
                               '"deploymentId":"testdeploy001","clientId":"example","clientSecret":"fixture"}')
        self.module = self.project / "game.eac"
        self.module.write_bytes(b"mock module data")
        self.dist = self.project / "dist"
        (self.dist / "EasyAntiCheat").mkdir(parents=True)
        (self.dist / "start_protected_game.exe").write_bytes(b"mock")
        (self.dist / "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe").write_bytes(b"mock")
        (self.dist / "EasyAntiCheat/Settings.json").write_text(
            '{"productid":"testprod001","sandboxid":"testsand001",'
            '"deploymentid":"testdeploy001","executable":"CS2Tactical.exe"}')
        (self.project / "ProjectSettings").mkdir()
        (self.project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.29f1\n")
        self.output = self.project / "Mirage-eac-test"
        self.calls = []

    def runner(self, args, *, cwd, env, phase):
        self.calls.append(args)
        self.assertEqual(cwd, self.project)
        if "-executeMethod" in args:
            self.assertIn("CIBuild.WindowsEac", args)
            self.assertIn("StandaloneWindows64", args)
            exe = Path(env["MIRAGE_EAC_BUILD_EXE"])
            exe.write_bytes(b"mock Unity player")
            sdk = exe.parent / "CS2Tactical_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll"
            sdk.parent.mkdir(parents=True)
            sdk.write_bytes(b"mock SDK")
            Path(args[-1]).write_text("mock build log\nBuild succeeded!\n")
        else:
            self.assertIn(TARGET, args)
            launcher = Path(env["CARGO_TARGET_DIR"]) / TARGET / "release/mirage-launcher.exe"
            launcher.parent.mkdir(parents=True)
            launcher.write_bytes(b"mock launcher")

    def run_build(self, runner=None):
        return build(self.project, "Unity.exe", "cargo", self.dist, self.config,
                     self.module, self.output, runner=runner or self.runner)

    def test_pipeline_keeps_module_and_config_in_local_output(self):
        log = self.run_build()
        self.assertEqual(len(self.calls), 2)
        self.assertTrue(log.is_file())
        self.assertEqual((self.output / "CS2Tactical.exe.eac").read_bytes(), self.module.read_bytes())
        self.assertEqual((self.output / PUBLIC_PLAYER_CONFIG).read_bytes(), self.config.read_bytes())
        self.assertTrue((self.output / "Install-MirageEac.ps1").is_file())
        self.assertFalse((self.project / "Assets").exists())
        self.assertFalse(list((self.project / "Builds").glob(".mirage-eac-build-*")))

    def test_bad_ids_fail_before_starting_any_program(self):
        self.config.write_text(self.config.read_text().replace("testdeploy001", "different"))
        with self.assertRaisesRegex(ValueError, "mesmos"):
            self.run_build()
        self.assertFalse(self.calls)
        self.assertFalse(self.output.exists())

    def test_unity_log_without_success_marker_stops_before_launcher(self):
        def runner(args, *, cwd, env, phase):
            self.calls.append(args)
            self.assertIn("-executeMethod", args)
            Path(env["MIRAGE_EAC_BUILD_EXE"]).write_bytes(b"partial player")
            Path(args[-1]).write_text("Editor exited without building")

        with self.assertRaisesRegex(ValueError, "não confirmou"):
            self.run_build(runner)
        self.assertEqual(len(self.calls), 1)
        self.assertFalse(self.output.exists())

    def test_failed_editor_does_not_build_launcher_or_leave_package(self):
        def fail(args, **kwargs):
            self.calls.append(args)
            raise ValueError("mock compiler failure")
        with self.assertRaisesRegex(ValueError, "Log da Unity"):
            self.run_build(fail)
        self.assertEqual(len(self.calls), 1)
        self.assertFalse(self.output.exists())

    def test_unity_hub_uses_actual_project_version(self):
        unity = self.project / "Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe"
        unity.parent.mkdir(parents=True)
        unity.touch()
        with patch.dict(os.environ, {"ProgramFiles": str(self.project)}):
            self.assertEqual(unity_version(self.project), "6000.3.29f1")
            self.assertEqual(unity_exe(self.project, None), unity)


if __name__ == "__main__":
    unittest.main()
