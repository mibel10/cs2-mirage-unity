use std::{
    io,
    path::{Path, PathBuf},
    process::Command,
};

const GAME: &str = "CS2Tactical.exe";
const BOOTSTRAPPER: &str = "start_protected_game.exe";
const EAC_SETTINGS: &str = "EasyAntiCheat/Settings.json";

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum MatchPool {
    Open,
    Protected,
}

impl MatchPool {
    fn game_arg(self) -> &'static str {
        match self {
            Self::Open => "--match-pool=open",
            Self::Protected => "--match-pool=protected",
        }
    }
}

fn require_file(root: &Path, relative: &str) -> Result<PathBuf, String> {
    let path = root.join(relative);
    match path.metadata() {
        Ok(meta) if meta.is_file() => Ok(path),
        Ok(_) => Err(format!("{relative} não é um arquivo da instalação.")),
        Err(err) if err.kind() == io::ErrorKind::NotFound => {
            Err(format!("Não encontrei {relative} na pasta do jogo."))
        }
        Err(err) => Err(format!("Não consegui acessar {relative}: {err}")),
    }
}

/// The launcher only selects a workflow. Only the trusted game server can
/// decide an EAC client is protected; no local file or flag proves that.
pub fn prepare(root: &Path, pool: MatchPool) -> Result<Command, String> {
    if !root.is_absolute() {
        return Err("A pasta do jogo precisa ter um caminho absoluto.".into());
    }
    let game = require_file(root, GAME)?;
    let executable = match pool {
        MatchPool::Open => game,
        MatchPool::Protected => {
            let bootstrapper = require_file(root, BOOTSTRAPPER)?;
            require_file(root, EAC_SETTINGS)?;
            bootstrapper
        }
    };
    let mut command = Command::new(executable);
    command.current_dir(root).arg(pool.game_arg());
    Ok(command)
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::{
        fs,
        sync::atomic::{AtomicUsize, Ordering},
    };

    struct TestInstall(PathBuf);

    impl TestInstall {
        fn new() -> Self {
            static NEXT: AtomicUsize = AtomicUsize::new(0);
            let root = std::env::temp_dir();
            loop {
                let path = root.join(format!(
                    "Mirage teste espaço {}-{}",
                    std::process::id(),
                    NEXT.fetch_add(1, Ordering::Relaxed)
                ));
                match fs::create_dir(&path) {
                    Ok(()) => return Self(path),
                    Err(err) if err.kind() == io::ErrorKind::AlreadyExists => continue,
                    Err(err) => panic!("test install: {err}"),
                }
            }
        }

        fn add(&self, relative: &str) {
            let path = self.0.join(relative);
            fs::create_dir_all(path.parent().unwrap()).unwrap();
            fs::write(path, b"test file").unwrap();
        }
    }

    impl Drop for TestInstall {
        fn drop(&mut self) {
            let _ = fs::remove_dir_all(&self.0);
        }
    }

    #[test]
    fn open_crossplay_does_not_require_eac() {
        let install = TestInstall::new();
        install.add(GAME);
        let command = prepare(&install.0, MatchPool::Open).unwrap();
        assert_eq!(command.get_program(), install.0.join(GAME).as_os_str());
        assert_eq!(command.get_current_dir(), Some(install.0.as_path()));
        assert_eq!(
            command.get_args().collect::<Vec<_>>(),
            ["--match-pool=open"]
        );
    }

    #[test]
    fn protected_uses_only_the_bootstrapper() {
        let install = TestInstall::new();
        for file in [GAME, BOOTSTRAPPER, EAC_SETTINGS] {
            install.add(file);
        }
        let command = prepare(&install.0, MatchPool::Protected).unwrap();
        assert_eq!(
            command.get_program(),
            install.0.join(BOOTSTRAPPER).as_os_str()
        );
        assert_eq!(command.get_current_dir(), Some(install.0.as_path()));
        assert_eq!(
            command.get_args().collect::<Vec<_>>(),
            ["--match-pool=protected"]
        );
    }

    #[test]
    fn protected_without_bootstrapper_never_falls_back() {
        let install = TestInstall::new();
        install.add(GAME);
        let err = prepare(&install.0, MatchPool::Protected).unwrap_err();
        assert!(err.contains(BOOTSTRAPPER));
    }

    #[cfg(unix)]
    #[test]
    fn launches_selected_executable_from_game_root_with_the_pool_argument() {
        use std::os::unix::fs::PermissionsExt;

        let install = TestInstall::new();
        let marker = "test-cwd-marker";
        install.add(marker);
        install.add(EAC_SETTINGS);
        for (file, output) in [(GAME, "game"), (BOOTSTRAPPER, "bootstrapper")] {
            let path = install.0.join(file);
            fs::write(
                &path,
                format!("#!/bin/sh\n[ -f {marker} ] || exit 3\nprintf '%s %s' '{output}' \"$1\"\n"),
            )
            .unwrap();
            fs::set_permissions(path, fs::Permissions::from_mode(0o700)).unwrap();
        }
        for (pool, expected) in [
            (MatchPool::Open, "game --match-pool=open"),
            (MatchPool::Protected, "bootstrapper --match-pool=protected"),
        ] {
            let output = prepare(&install.0, pool).unwrap().output().unwrap();
            assert!(output.status.success());
            assert_eq!(String::from_utf8(output.stdout).unwrap(), expected);
        }
    }

    #[test]
    fn missing_eac_settings_is_reported_before_spawn() {
        let install = TestInstall::new();
        install.add(GAME);
        install.add(BOOTSTRAPPER);
        let err = prepare(&install.0, MatchPool::Protected).unwrap_err();
        assert!(err.contains(EAC_SETTINGS));
    }

    #[test]
    fn directories_are_not_executables_and_relative_roots_are_rejected() {
        let install = TestInstall::new();
        fs::create_dir(install.0.join(GAME)).unwrap();
        assert!(prepare(&install.0, MatchPool::Open).is_err());
        assert!(prepare(Path::new("."), MatchPool::Open).is_err());
    }
}
