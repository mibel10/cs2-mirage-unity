#[cfg(windows)]
use crate::launch::{self, MatchPool};
use crate::store::{self, Candidate, Installed};
use anyhow::{Context, Result};
use serde::{Deserialize, Serialize};
use slint::{ComponentHandle, Timer, TimerMode};
use std::{
    cell::RefCell,
    env, fs,
    path::{Component, Path, PathBuf},
    process::{Child, Command},
    rc::Rc,
    sync::{
        atomic::{AtomicBool, Ordering},
        mpsc, Arc,
    },
    time::Duration,
};

slint::include_modules!();

#[derive(Debug, Default, Serialize, Deserialize, Clone)]
#[serde(default)]
struct Prefs {
    beta: bool,
    folder: Option<PathBuf>,
}

enum Event {
    Catalog(Result<Option<Candidate>>),
    Installed(Result<Installed>),
    Verified(Result<()>),
    Progress(f32, String),
}

struct State {
    app_root: PathBuf,
    bundle: PathBuf,
    folder: PathBuf,
    prefs: Prefs,
    available: Option<Candidate>,
    installed: Option<Installed>,
    child: Option<Child>,
    operation: Option<Arc<AtomicBool>>,
    checking: bool,
    closing: bool,
    status: String,
    progress: f32,
    tx: mpsc::Sender<Event>,
}

impl State {
    fn busy(&self) -> bool {
        self.checking || self.operation.is_some() || self.child.is_some()
    }
    fn bundled_eac_test(&self) -> bool {
        self.bundle.join("CS2Tactical.exe").is_file()
            && self.bundle.join("CS2Tactical.exe.eac").is_file()
    }
    fn game_folder(&self) -> Option<PathBuf> {
        if self.bundled_eac_test() {
            return Some(self.bundle.clone());
        }
        self.installed
            .as_ref()
            .map(|v| store::game_path(&self.folder, v))
            .or_else(|| {
                self.bundle
                    .join("CS2Tactical.exe")
                    .is_file()
                    .then(|| self.bundle.clone())
            })
    }
    fn paint(&self, ui: &MirageWindow) {
        let game = self.game_folder();
        ui.set_can_play(
            cfg!(windows)
                && self.operation.is_none()
                && self.child.is_none()
                && game
                    .as_ref()
                    .is_some_and(|p| p.join("CS2Tactical.exe").is_file()),
        );
        ui.set_can_protected(
            cfg!(windows)
                && self.operation.is_none()
                && self.child.is_none()
                && game.as_ref().is_some_and(|p| {
                    [
                        "CS2Tactical.exe",
                        "start_protected_game.exe",
                        "EasyAntiCheat/Settings.json",
                    ]
                    .iter()
                    .all(|f| p.join(f).is_file())
                }),
        );
        ui.set_can_install(!self.busy() && self.available.is_some());
        ui.set_can_verify(!self.busy() && self.installed.is_some());
        ui.set_working(self.busy());
        ui.set_can_cancel(self.operation.is_some() && !self.closing);
        ui.set_beta_enabled(self.prefs.beta);
        ui.set_progress_value(self.progress);
        ui.set_status_text(self.status.as_str().into());
        ui.set_has_install(game.is_some());
        ui.set_install_label(
            match (&self.available, &self.installed) {
                (Some(a), Some(v)) if a.id == v.id => "Reinstalar",
                (Some(a), Some(v)) if a.published < v.published => "Instalar versão anterior",
                (Some(_), Some(_)) => "Atualizar",
                _ => "Instalar",
            }
            .into(),
        );
        let installed = if self.bundled_eac_test() {
            "Abrindo o pacote EAC local de teste".to_string()
        } else {
            self.installed
                .as_ref()
                .map(|v| format!("Instalada: {}", v.tag))
                .unwrap_or_else(|| {
                    if game.is_some() {
                        "Pacote local ao lado do launcher".into()
                    } else {
                        "Não instalado".into()
                    }
                })
        };
        ui.set_installed_label(installed.into());
        let release = self
            .available
            .as_ref()
            .map(|v| format!("{}   •   {:.0} MB", v.tag, v.size as f64 / 1e6))
            .unwrap_or_else(|| "Nenhum ZIP disponível no canal selecionado".into());
        ui.set_release_label(release.into());
        ui.set_release_notes(
            self.available
                .as_ref()
                .map(|v| v.notes.as_str())
                .unwrap_or("")
                .into(),
        );
    }
    fn check(&mut self) {
        if self.busy() {
            return;
        }
        self.checking = true;
        self.available = None;
        self.status = "Consultando CsJoJoDownloads…".into();
        let beta = self.prefs.beta;
        let tx = self.tx.clone();
        std::thread::spawn(move || {
            let _ = tx.send(Event::Catalog(store::check(beta)));
        });
    }
    fn install(&mut self) {
        if self.busy() {
            return;
        }
        let Some(candidate) = self.available.clone() else {
            return;
        };
        let folder = self.folder.clone();
        let tx = self.tx.clone();
        let cancel = Arc::new(AtomicBool::new(false));
        self.operation = Some(cancel.clone());
        self.progress = 0.;
        self.status = format!("Baixando {}…", candidate.tag);
        std::thread::spawn(move || {
            let result = store::install(&folder, &candidate, &cancel, |p, label| {
                let _ = tx.send(Event::Progress(p, label));
            });
            let _ = tx.send(Event::Installed(result));
        });
    }
    fn verify(&mut self) {
        if self.busy() {
            return;
        }
        let Some(installed) = self.installed.clone() else {
            return;
        };
        let folder = self.folder.clone();
        let tx = self.tx.clone();
        let cancel = Arc::new(AtomicBool::new(false));
        self.operation = Some(cancel.clone());
        self.progress = 0.;
        self.status = "Verificando SHA-256 dos arquivos instalados…".into();
        std::thread::spawn(move || {
            let _ = tx.send(Event::Verified(store::verify(&folder, &installed, &cancel)));
        });
    }
    fn cancel(&mut self) {
        if let Some(flag) = &self.operation {
            flag.store(true, Ordering::Relaxed);
            self.status = "Cancelando com segurança…".into();
        }
    }
    fn event(&mut self, event: Event) {
        match event {
            Event::Catalog(result) => {
                self.checking = false;
                self.status = match result {
                    Ok(Some(v)) => {
                        self.available = Some(v);
                        "Catálogo atualizado.".into()
                    }
                    Ok(None) => "Nenhum ZIP Windows publicado neste canal.".into(),
                    Err(e) => format!("Falha ao consultar releases: {e:#}"),
                };
            }
            Event::Installed(result) => {
                self.operation = None;
                match result {
                    Ok(v) => {
                        self.status = format!(
                            "{} instalada. Para EAC, instale o serviço oficial neste PC.",
                            v.tag
                        );
                        self.installed = Some(v);
                        self.progress = 1.;
                    }
                    Err(e) => {
                        self.progress = 0.;
                        self.status = format!("Instalação não concluída: {e:#}");
                    }
                }
            }
            Event::Verified(result) => {
                self.operation = None;
                self.status = match result {
                    Ok(()) => "Todos os arquivos do inventário conferem.".into(),
                    Err(e) => format!("Verificação não concluída: {e:#}. Use Reinstalar se o pacote oficial estiver disponível."),
                };
            }
            Event::Progress(p, label) => {
                self.progress = p;
                if !self
                    .operation
                    .as_ref()
                    .is_some_and(|flag| flag.load(Ordering::Relaxed))
                {
                    self.status = label;
                }
            }
        }
    }
    fn play(&mut self, protected: bool) {
        #[cfg(windows)]
        {
            if self.operation.is_some() || self.child.is_some() {
                return;
            }
            let Some(folder) = self.game_folder() else {
                return;
            };
            let pool = if protected {
                MatchPool::Protected
            } else {
                MatchPool::Open
            };
            match launch::prepare(&folder, pool)
                .and_then(|mut cmd| cmd.spawn().map_err(|e| e.to_string()))
            {
                Ok(child) => {
                    self.child = Some(child);
                    self.status = if protected {
                        "Inicializador EAC aberto. A sala confirma a proteção."
                    } else {
                        "Jogo iniciado no modo aberto."
                    }
                    .into();
                }
                Err(e) => self.status = format!("Não consegui abrir o jogo: {e}"),
            }
        }
        #[cfg(not(windows))]
        {
            let _ = protected;
            self.status = "Esta versão do jogo pelo launcher exige Windows x64.".into();
        }
    }
    fn poll_child(&mut self) -> bool {
        let Some(child) = &mut self.child else {
            return false;
        };
        match child.try_wait() {
            Ok(None) => return false,
            Ok(Some(exit)) if exit.success() => {
                self.status = "Processo do jogo ou inicializador encerrado.".into()
            }
            Ok(Some(exit)) => self.status = format!("O processo terminou com erro ({exit})."),
            Err(e) => {
                self.status = format!("Não consegui consultar o jogo: {e}");
                return true;
            }
        }
        self.child = None;
        true
    }
    fn prefs(&mut self, prefs: Prefs) -> bool {
        match store::save_json(&self.app_root, "settings.json", &prefs) {
            Ok(()) => {
                self.prefs = prefs;
                true
            }
            Err(e) => {
                self.status = format!("Não consegui salvar as configurações: {e:#}");
                false
            }
        }
    }
    fn set_folder(&mut self, input: &str) -> Result<()> {
        let folder = PathBuf::from(input.trim());
        anyhow::ensure!(
            folder.is_absolute()
                && !folder
                    .components()
                    .any(|c| matches!(c, Component::ParentDir)),
            "Use um caminho absoluto, sem '..'."
        );
        let installed = store::selected(&folder)?;
        let mut prefs = self.prefs.clone();
        prefs.folder = Some(folder.clone());
        if self.prefs(prefs) {
            self.folder = folder;
            self.installed = installed;
            self.status = "Pasta atualizada. A instalação anterior não foi movida.".into();
        }
        Ok(())
    }
}

fn app_root() -> Result<PathBuf> {
    #[cfg(windows)]
    let path = env::var_os("LOCALAPPDATA").map(PathBuf::from);
    #[cfg(not(windows))]
    let path = env::var_os("XDG_DATA_HOME")
        .map(PathBuf::from)
        .or_else(|| env::var_os("HOME").map(|h| PathBuf::from(h).join(".local/share")));
    Ok(path
        .filter(|p| p.is_absolute())
        .context("Pasta de dados do usuário indisponível")?
        .join("MirageLauncher"))
}

fn open_link(target: &std::ffi::OsStr, is_folder: bool) -> std::io::Result<()> {
    #[cfg(windows)]
    let mut cmd = if is_folder {
        Command::new("explorer.exe")
    } else {
        let mut cmd = Command::new("rundll32.exe");
        cmd.arg("url.dll,FileProtocolHandler");
        cmd
    };
    #[cfg(not(windows))]
    let mut cmd = {
        let _ = is_folder;
        Command::new("xdg-open")
    };
    cmd.arg(target).spawn().map(|_| ())
}

pub fn run() -> Result<()> {
    let app = app_root()?;
    fs::create_dir_all(&app)?;
    let lock = fs::OpenOptions::new()
        .create(true)
        .truncate(false)
        .read(true)
        .write(true)
        .open(app.join("launcher.lock"))?;
    fs2::FileExt::try_lock_exclusive(&lock).context("O Mirage Launcher já está aberto")?;
    let mut settings_warning = None;
    let prefs = match fs::read(app.join("settings.json")) {
        Ok(bytes) => match serde_json::from_slice(&bytes) {
            Ok(prefs) => prefs,
            Err(e) => {
                settings_warning = Some(format!("Configurações inválidas: {e}"));
                Prefs::default()
            }
        },
        Err(_) => Prefs::default(),
    };
    let folder = prefs
        .folder
        .clone()
        .filter(|p| p.is_absolute())
        .unwrap_or_else(|| app.join("game"));
    let installed = match store::selected(&folder) {
        Ok(v) => v,
        Err(e) => {
            settings_warning = Some(format!("Instalação precisa de reparo: {e:#}"));
            None
        }
    };
    let bundle = env::current_exe()?
        .parent()
        .context("Pasta do launcher ausente")?
        .to_owned();
    let (tx, rx) = mpsc::channel();
    let s = Rc::new(RefCell::new(State {
        app_root: app,
        bundle,
        folder,
        prefs,
        available: None,
        installed,
        child: None,
        operation: None,
        checking: false,
        closing: false,
        status: String::new(),
        progress: 0.,
        tx,
    }));
    let ui = MirageWindow::new()?;
    ui.set_folder_entry(s.borrow().folder.to_string_lossy().as_ref().into());

    macro_rules! bind {
        ($signal:ident, |$m:ident $(, $arg:ident)?| $body:block) => {{
            let sub = s.clone();
            let weak = ui.as_weak();
            ui.$signal(move |$($arg)?| {
                let mut model = sub.borrow_mut();
                let $m = &mut *model;
                $body
                if let Some(ui) = weak.upgrade() { model.paint(&ui); }
            });
        }};
    }
    bind!(on_check_release, |m| {
        m.check();
    });
    bind!(on_install_game, |m| {
        m.install();
    });
    bind!(on_cancel_work, |m| {
        m.cancel();
    });
    bind!(on_verify_game, |m| {
        m.verify();
    });
    bind!(on_play_open, |m| {
        m.play(false);
    });
    bind!(on_play_protected, |m| {
        m.play(true);
    });
    bind!(on_set_beta, |m, enabled| {
        if !m.busy() {
            let mut p = m.prefs.clone();
            p.beta = enabled;
            if m.prefs(p) {
                m.check();
            }
        }
    });
    bind!(on_save_folder, |m, input| {
        if !m.busy() {
            if let Err(e) = m.set_folder(input.as_str()) {
                m.status = e.to_string();
            }
        }
    });
    bind!(on_open_folder, |m| {
        if let Err(e) =
            fs::create_dir_all(&m.folder).and_then(|_| open_link(m.folder.as_os_str(), true))
        {
            m.status = format!("Não consegui abrir a pasta: {e}");
        }
    });
    bind!(on_open_game_folder, |m| {
        if let Some(path) = m.game_folder() {
            if let Err(e) = open_link(path.as_os_str(), true) {
                m.status = format!("Não consegui abrir a pasta do jogo: {e}");
            }
        }
    });
    bind!(on_open_releases, |m| {
        if let Err(e) = open_link(Path::new(store::RELEASES).as_os_str(), false) {
            m.status = format!("Não consegui abrir as releases: {e}");
        }
    });
    {
        let sub = s.clone();
        ui.window().on_close_requested(move || {
            let mut model = sub.borrow_mut();
            if model.operation.is_some() {
                model.closing = true;
                model.cancel();
                slint::CloseRequestResponse::KeepWindowShown
            } else {
                slint::CloseRequestResponse::HideWindow
            }
        });
    }
    let timer = Timer::default();
    {
        let sub = s.clone();
        let weak = ui.as_weak();
        timer.start(TimerMode::Repeated, Duration::from_millis(125), move || {
            let mut model = sub.borrow_mut();
            let mut changed = model.poll_child();
            while let Ok(event) = rx.try_recv() {
                changed = true;
                model.event(event);
            }
            if let Some(ui) = weak.upgrade() {
                if model.closing && model.operation.is_none() {
                    let _ = ui.hide();
                } else if changed {
                    model.paint(&ui);
                }
            }
        });
    }
    {
        let mut model = s.borrow_mut();
        model.check();
        if let Some(warning) = settings_warning {
            model.status = warning;
        }
        model.paint(&ui);
    }
    ui.run()?;
    Ok(())
}
