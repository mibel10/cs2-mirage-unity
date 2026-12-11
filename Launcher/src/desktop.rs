#[cfg(windows)]
use crate::launch::{self, MatchPool};
use crate::store::{self, Candidate, Installed};
use crate::presentation::{self, LaunchProfile};
use anyhow::{Context, Result};
use serde::{Deserialize, Serialize};
use slint::{ComponentHandle, Timer, TimerMode};
use std::{
    cell::RefCell,
    collections::VecDeque,
    env, fs,
    path::{Component, Path, PathBuf},
    process::{Child, Command},
    rc::Rc,
    sync::{
        atomic::{AtomicBool, AtomicU8, Ordering},
        mpsc, Arc,
    },
    time::{Duration, Instant},
};

slint::include_modules!();

#[derive(Debug, Serialize, Deserialize, Clone)]
#[serde(default)]
struct Prefs {
    beta: bool,
    folder: Option<PathBuf>,
    auto_check: bool,
    profile: i32,
}
impl Default for Prefs {
    fn default() -> Self { Self { beta: false, folder: None, auto_check: true, profile: 0 } }
}

enum Event {
    Catalog(Result<Option<Candidate>>),
    Installed(Result<(Installed, Option<String>)>),
    Prepared(std::result::Result<Command, String>, bool),
    Verified(Result<()>),
    Recovered(Result<Installed>),
    CleanupPreview(Result<store::CleanupPlan>),
    CleanupApplied(Result<usize>),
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
    game_running: bool,
    #[cfg(windows)]
    next_game_probe: Instant,
    #[cfg(windows)]
    handoff_until: Option<Instant>,
    #[cfg(windows)]
    consecutive_probe_errors: u8,
    operation: Option<Arc<Operation>>,
    cleanup: Option<(Instant, store::CleanupPlan)>,
    local_probe: std::cell::RefCell<Option<(Instant, PathBuf, LocalProbe)>>,
    checking: bool,
    closing: bool,
    status: String,
    progress: f32,
    history: VecDeque<String>,
    next_catalog_check: Instant,
    next_status_refresh: Instant,
    tx: mpsc::Sender<Event>,
}

const OPEN: u8 = 0;
const CANCELLED: u8 = 1;
const COMMITTING: u8 = 2;

#[derive(Default)]
struct Operation {
    phase: AtomicU8,
    stop: AtomicBool,
}
impl Operation {
    fn can_cancel(&self) -> bool { self.phase.load(Ordering::Acquire) == OPEN }
    fn cancel(&self) -> bool {
        if self.phase.compare_exchange(OPEN, CANCELLED, Ordering::AcqRel, Ordering::Acquire).is_ok() {
            self.stop.store(true, Ordering::Release);
            return true;
        }
        false
    }
    fn commit(&self) -> bool {
        self.phase.compare_exchange(OPEN, COMMITTING, Ordering::AcqRel, Ordering::Acquire).is_ok()
    }
}

#[derive(Clone)]
struct LocalProbe {
    game: Option<PathBuf>,
    protected: Result<(PathBuf, store::EacPreflight), String>,
    open_issue: String,
    recover: bool,
}

impl State {
    fn inspect_local(&self) -> LocalProbe {
        let now = Instant::now();
        if let Some((at, folder, status)) = self.local_probe.borrow().as_ref() {
            if *folder == self.folder && now.duration_since(*at) < Duration::from_millis(700) {
                return status.clone();
            }
        }
        let managed = self.installed.as_ref().map(|v| store::game_path(&self.folder, v));
        let managed_check = managed.as_deref().map(store::unity_player_ready);
        let bundled_check = store::unity_player_ready(&self.bundle);
        let managed_ready = managed_check.as_ref().is_some_and(Result::is_ok);
        let game = if managed_ready {
            managed.clone()
        } else if bundled_check.is_ok() {
            Some(self.bundle.clone())
        } else { None };

        // Retain the existing preference for an intentionally adjacent EAC kit,
        // but never substitute an open kit for a failed protected check.
        let mut protected = Err("Nenhum pacote Unity pronto. Instale o jogo na aba Downloads; o modo protegido exige o pacote EAC oficial.".into());
        let candidates = bundled_check.is_ok().then_some(&self.bundle).into_iter()
            .chain(managed.as_ref().filter(|p| managed_ready && *p != &self.bundle));
        for root in candidates {
            match store::protected_player_ready(root) {
                Ok(ready) => {
                    protected = Ok((root.clone(), ready));
                    break;
                }
                Err(err) => {
                    protected = Err(format!("{err}. Use o pacote protegido oficial; um ZIP aberto não habilita o EAC."));
                }
            }
        }
        let open_issue = match managed_check {
            Some(Err(err)) => format!("{err}. Em Downloads, verifique ou reinstale o jogo."),
            _ if self.bundle.join("CS2Tactical.exe").is_file() => {
                match bundled_check {
                    Err(err) => format!("{err}. Substitua o pacote local incompleto ou instale pelo Downloads."),
                    Ok(()) => String::new(),
                }
            }
            _ => "Instale uma build Windows x64 na aba Downloads.".into(),
        };
        let status = LocalProbe { game, protected, open_issue,
            recover: !managed_ready && store::recovery_available(&self.folder) };
        *self.local_probe.borrow_mut() = Some((now, self.folder.clone(), status.clone()));
        status
    }

    fn busy(&self) -> bool {
        self.checking || self.operation.is_some() || self.game_busy()
    }
    fn game_busy(&self) -> bool {
        if self.child.is_some() || self.game_running { return true; }
        #[cfg(windows)]
        if self.handoff_until.is_some() { return true; }
        false
    }
    fn game_folder(&self) -> Option<PathBuf> {
        self.inspect_local().game
    }
    fn refresh_preflight(&mut self) {
        *self.local_probe.borrow_mut() = None;
        self.status = "Pré-checagem local concluída. Veja os dois modos na aba Jogar.".into();
    }
    fn paint(&self, ui: &MirageWindow) {
        let local = self.inspect_local();
        let compatible = cfg!(all(windows, target_arch = "x86_64"));
        let can_start = compatible && self.operation.is_none() && !self.game_busy();
        ui.set_can_play(can_start && local.game.is_some());
        ui.set_can_protected(can_start && local.protected.is_ok());
        ui.set_show_eac_folder(compatible && local.protected.as_ref().is_ok_and(|(_, kit)| kit.setup_available));
        let managed_path = self.installed.as_ref().map(|v| store::game_path(&self.folder, v));
        let game_unverified = local.game.is_some() && managed_path.as_ref() != local.game.as_ref();
        let protected_unverified = local.protected.as_ref().is_ok_and(|(p, _)| managed_path.as_ref() != Some(p));
        let (open_label, open_detail) = if !compatible {
            ("Windows x64 necessário", "Neste computador você pode consultar os downloads, mas não abrir esta build.".into())
        } else if local.game.is_some() && game_unverified {
            ("Pacote local (não verificado)", "Pacote ao lado do launcher sem inventário SHA-256; confira a origem dos arquivos. Sem Easy Anti-Cheat.".into())
        } else if local.game.is_some() {
            ("Arquivos prontos", "Sem Easy Anti-Cheat. A conexão com o Unity Relay é verificada dentro do jogo.".into())
        } else {
            ("Instalação pendente", local.open_issue)
        };
        let (protected_label, protected_detail) = if !compatible {
            ("Windows x64 necessário", "A build protegida atual requer o inicializador oficial do EAC no Windows.".into())
        } else {
            match &local.protected {
                Ok((_, kit)) if kit.setup_available => (
                    if protected_unverified { "Pacote local (não verificado)" } else { "Arquivos prontos; sessão não confirmada" },
                    "Se o serviço ainda não estiver instalado, abra a pasta EAC e rode Install-MirageEac.ps1 como administrador. A proteção só é confirmada na sala.".into()),
                Ok(_) => (
                    if protected_unverified { "Pacote local (não verificado)" } else { "Arquivos prontos; sessão não confirmada" },
                    "Se o serviço ainda não estiver instalado, obtenha o instalador no pacote oficial. A proteção só é confirmada na sala.".into()),
                Err(err) => ("Pacote protegido pendente", err.clone()),
            }
        };
        ui.set_open_preflight_label(open_label.into());
        ui.set_open_preflight_detail(open_detail.into());
        ui.set_protected_preflight_label(protected_label.into());
        ui.set_protected_preflight_detail(protected_detail.into());
        ui.set_can_install(!self.busy() && self.available.is_some());
        ui.set_can_verify(!self.busy() && self.installed.is_some());
        ui.set_can_recover(!self.busy() && local.recover);
        ui.set_can_cleanup(cfg!(windows) && !self.busy() && self.installed.is_some());
        ui.set_cleanup_label(if self.cleanup.as_ref().is_some_and(|(until, _)| Instant::now() < *until) {
            "Confirmar limpeza"
        } else { "Conferir versões antigas" }.into());
        ui.set_working(self.busy());
        ui.set_can_cancel(!self.closing && self.operation.as_ref().is_some_and(|op| op.can_cancel()));
        ui.set_beta_enabled(self.prefs.beta);
        ui.set_progress_value(self.progress);
        ui.set_profile_index(self.prefs.profile);
        ui.set_auto_check(self.prefs.auto_check);
        ui.set_stage_label(presentation::stage(self.progress, self.checking || self.operation.is_some()).into());
        ui.set_activity_text(if self.history.is_empty() { "Nenhuma operação concluída nesta sessão.".into() }
            else { self.history.iter().rev().cloned().collect::<Vec<_>>().join("\n\n").into() });
        let storage = fs2::available_space(&self.folder).or_else(|_| fs2::available_space(&self.app_root))
            .map(|n| format!("{:.1} GiB livres", n as f64 / 1_073_741_824.0)).unwrap_or_else(|_| "Espaço indisponível".into());
        ui.set_storage_label(storage.into());
        ui.set_status_text(self.status.as_str().into());
        ui.set_has_install(local.game.is_some());
        ui.set_install_label(
            match (&self.available, &self.installed) {
                (Some(a), Some(v)) if a.id == v.id => "Reinstalar",
                (Some(a), Some(v)) if a.published < v.published => "Instalar versão anterior",
                (Some(_), Some(_)) => "Atualizar",
                _ => "Instalar",
            }
            .into(),
        );
        let installed = if local.protected.as_ref().is_ok_and(|(p, _)| *p == self.bundle) {
            match &self.installed {
                Some(v) => format!("Aberto: {} instalada · Protegido: pacote local de teste", v.tag),
                None => "Pacote EAC local de teste".to_string(),
            }
        } else {
            self.installed
                .as_ref()
                .map(|v| format!("Instalada: {}", v.tag))
                .unwrap_or_else(|| {
                    if local.game.is_some() {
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
        self.next_catalog_check = Instant::now() + Duration::from_secs(15 * 60);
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
        let cancel = Arc::new(Operation::default());
        self.operation = Some(cancel.clone());
        self.progress = 0.;
        self.status = format!("Baixando {}…", candidate.tag);
        std::thread::spawn(move || {
            let result = store::install_with_commit(&folder, &candidate, &cancel.stop, |p, label| {
                let _ = tx.send(Event::Progress(p, label));
            }, || {
                if !cancel.commit() { return false; }
                let _ = tx.send(Event::Progress(0.99, "Consolidando instalação…".into()));
                true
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
        let cancel = Arc::new(Operation::default());
        self.operation = Some(cancel.clone());
        self.progress = 0.;
        self.status = "Verificando SHA-256 dos arquivos instalados…".into();
        std::thread::spawn(move || {
            let _ = tx.send(Event::Verified(store::verify(&folder, &installed, &cancel.stop)));
        });
    }
    fn recover(&mut self) {
        if self.busy() || !self.inspect_local().recover {
            return;
        }
        let folder = self.folder.clone();
        let tx = self.tx.clone();
        let cancel = Arc::new(Operation::default());
        self.operation = Some(cancel.clone());
        self.status = "Conferindo a instalação antes de recuperar a seleção…".into();
        std::thread::spawn(move || {
            let _ = tx.send(Event::Recovered(store::recover_selection_with_commit(&folder, &cancel.stop, || cancel.commit())));
        });
    }
    fn cleanup_versions(&mut self) {
        if !cfg!(windows) || self.busy() || self.installed.is_none() { return; }
        let plan = self.cleanup.take().filter(|(until, _)| Instant::now() < *until).map(|(_,p)| p);
        let folder = self.folder.clone();
        let tx = self.tx.clone();
        let operation = Arc::new(Operation::default());
        self.operation = Some(operation.clone());
        self.status = if plan.is_some() { "Revalidando as versões antes de limpar…" } else {
            "Buscando cópias antigas intactas…"
        }.into();
        std::thread::spawn(move || {
            if let Some(plan) = plan {
                let check = |path: &Path| -> std::io::Result<bool> {
                    #[cfg(windows)] { launch::already_running(path) }
                    #[cfg(not(windows))] { let _ = path; Ok(false) }
                };
                let result = store::apply_cleanup(&folder, &plan, &operation.stop, check, || {
                    operation.commit()
                });
                let _ = tx.send(Event::CleanupApplied(result));
            } else {
                let _ = tx.send(Event::CleanupPreview(store::plan_cleanup(&folder, &operation.stop)));
            }
        });
    }

    fn cancel(&mut self) {
        if let Some(flag) = &self.operation {
            if flag.cancel() {
                self.status = "Cancelando com segurança…".into();
            } else if flag.phase.load(Ordering::Acquire) == COMMITTING {
                self.status = "Aguardando a conclusão da gravação…".into();
            }
        }
    }
    fn event(&mut self, event: Event) {
        let record = !matches!(&event, Event::Progress(..));
        if matches!(&event, Event::Installed(_) | Event::Recovered(_)) {
            self.cleanup = None;
            *self.local_probe.borrow_mut() = None;
        }
        match event {
            Event::Catalog(result) => {
                self.checking = false;
                self.status = match result {
                    Ok(Some(v)) => {
                        self.available = Some(v);
                        "Catálogo atualizado.".into()
                    }
                    Ok(None) => { self.available = None; "Nenhum ZIP Windows publicado neste canal.".into() },
                    Err(e) => format!("Catálogo indisponível: {e:#}. A instalação e o último catálogo em memória foram preservados."),
                };
            }
            Event::Installed(result) => {
                self.operation = None;
                match result {
                    Ok((v, warning)) => {
                        self.status = warning.unwrap_or_else(|| format!(
                            "{} instalada. Para EAC, instale o serviço oficial neste PC.",
                            v.tag
                        ));
                        self.installed = Some(v);
                        self.progress = 1.;
                    }
                    Err(e) => {
                        self.progress = 0.;
                        self.status = format!("Instalação não concluída: {e:#}");
                    }
                }
            }
            Event::CleanupPreview(result) => {
                self.operation = None;
                self.status = match result {
                    Ok(plan) if plan.count() > 0 => {
                        let msg = format!("{} cópias verificadas somam {:.1} MB. Confirme em 25 s. A ativa, a anterior e arquivos modificados ficam.",
                            plan.count(), plan.bytes() as f64 / 1e6);
                        self.cleanup = Some((Instant::now() + Duration::from_secs(25), plan));
                        msg
                    }
                    Ok(_) => "Nenhuma versão antiga reconhecida e segura para remover.".into(),
                    Err(err) => format!("Não consegui conferir versões antigas: {err:#}"),
                };
            }
            Event::CleanupApplied(result) => {
                self.operation = None;
                self.status = match result {
                    Ok(n) => format!("{n} versões antigas removidas. Instalação ativa preservada."),
                    Err(err) => format!("Limpeza encerrada: {err:#}"),
                };
            }
            Event::Recovered(result) => {
                self.operation = None;
                match result {
                    Ok(install) => { self.installed = Some(install); self.status = "Seleção recuperada; arquivos verificados.".into(); }
                    Err(e) => self.status = format!("Seleção não recuperada: {e:#}"),
                }
            }
            Event::Prepared(result, protected) => {
                self.operation = None;
                match result.and_then(|mut cmd| {
                    LaunchProfile::from_index(self.prefs.profile).unwrap_or(LaunchProfile::Saved).apply(&mut cmd);
                    cmd.spawn().map_err(|e| e.to_string())
                }) {
                    Ok(child) => {
                        self.child = Some(child);
                        self.handoff_until = protected.then(|| Instant::now() + Duration::from_secs(15));
                        self.next_game_probe = Instant::now();
                        self.status = if protected {
                            "Inicializador da Epic aberto. Conclua o login se solicitado e confirme a proteção na sala do jogo."
                        } else {
                            "Jogo iniciado no modo aberto."
                        }
                        .into();
                    }
                    Err(e) => self.status = format!("Não consegui abrir o jogo: {e}"),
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
                    .is_some_and(|flag| flag.stop.load(Ordering::Acquire))
                {
                    self.status = label;
                }
            }
        }
        if record {
            if self.history.back() != Some(&self.status) {
                if self.history.len() >= 8 { self.history.pop_front(); }
                self.history.push_back(self.status.clone());
            }
        }
    }
    fn play(&mut self, protected: bool) {
        #[cfg(windows)]
        {
            if self.operation.is_some() || self.game_busy() {
                return;
            }
            if !cfg!(target_arch = "x86_64") {
                self.status = "Esta build exige Windows x64.".into();
                return;
            }
            // Re-read on click so deleting/replacing a file after paint cannot
            // enter a different mode or launch an installation now incomplete.
            *self.local_probe.borrow_mut() = None;
            let local = self.inspect_local();
            let folder = if protected {
                match local.protected {
                    Ok((folder, _)) => folder,
                    Err(reason) => { self.status = reason; return; }
                }
            } else {
                match local.game {
                    Some(folder) => folder,
                    None => { self.status = local.open_issue; return; }
                }
            };
            match launch::already_running(&folder) {
                Ok(true) => { self.status = "O Mirage já está aberto nesta pasta.".into(); return; }
                Ok(false) => {}
                Err(err) => { self.status = format!("Não consegui verificar se o Mirage já está aberto: {err}"); return; }
            }
            let pool = if protected {
                MatchPool::Protected
            } else {
                MatchPool::Open
            };
            // Installed (managed) copies carry a SHA-256 inventory: verify it on a
            // worker thread before spawning. A local bundle beside the launcher
            // has no inventory and is launched as-is (labelled unverified in paint).
            let managed = self
                .installed
                .clone()
                .filter(|v| store::game_path(&self.folder, v) == folder);
            let cancel = Arc::new(Operation::default());
            self.operation = Some(cancel.clone());
            self.progress = 0.;
            self.status = if managed.is_some() {
                "Verificando SHA-256 dos arquivos antes de jogar…".into()
            } else {
                "Preparando o jogo…".into()
            };
            let tx = self.tx.clone();
            let library = self.folder.clone();
            std::thread::spawn(move || {
                let result = (|| -> std::result::Result<Command, String> {
                    if let Some(v) = &managed {
                        store::verify(&library, v, &cancel.stop)
                            .map_err(|e| format!("Verificação dos arquivos falhou: {e:#}"))?;
                    }
                    launch::prepare(&folder, pool)
                })();
                let _ = tx.send(Event::Prepared(result, protected));
            });
        }
        #[cfg(not(windows))]
        {
            let _ = protected;
            self.status = "Esta versão do jogo pelo launcher exige Windows x64.".into();
        }
    }
    fn poll_child(&mut self) -> bool {
        let mut changed = false;
        if let Some(child) = &mut self.child {
            match child.try_wait() {
                Ok(None) => {}
                Ok(Some(exit)) => {
                    self.child = None;
                    #[cfg(windows)]
                    let awaiting_handoff = self.handoff_until.is_some();
                    #[cfg(not(windows))]
                    let awaiting_handoff = false;
                    if !awaiting_handoff {
                        self.status = if exit.success() { "O jogo foi encerrado.".into() }
                                      else { format!("O processo terminou com erro ({exit}).") };
                    }
                    changed = true;
                }
                Err(e) => {
                    // The Child may be unqueryable, but independent image-path
                    // detection can still track the actual game.
                    self.child = None;
                    self.status = format!("Não consegui consultar o processo inicial: {e}");
                    changed = true;
                }
            }
        }
        #[cfg(windows)]
        {
            let now = Instant::now();
            if now >= self.next_game_probe {
                self.next_game_probe = now + Duration::from_secs(1);
                let installed = self.installed.as_ref().map(|v| store::game_path(&self.folder, v));
                let roots = std::iter::once(self.bundle.as_path()).chain(installed.as_deref().filter(|p| *p != self.bundle.as_path()));
                let mut detected = false;
                let mut uncertain = false;
                for root in roots {
                    if !root.join("CS2Tactical.exe").is_file() { continue; }
                    match launch::already_running(root) {
                        Ok(true) => { detected = true; break; }
                        Ok(false) => {}
                        Err(_) => uncertain = true,
                    }
                }
                self.consecutive_probe_errors = if uncertain && !detected { self.consecutive_probe_errors.saturating_add(1) } else { 0 };
                if detected != self.game_running && (detected || !uncertain || self.consecutive_probe_errors >= 3) {
                    self.game_running = detected;
                    if self.child.is_none() && self.handoff_until.is_none() && self.operation.is_none() && !self.checking {
                        self.status = if detected { "Mirage já aberto.".into() } else if uncertain {
                            "Não consegui confirmar se o Mirage ainda está aberto.".into()
                        } else { "O jogo foi encerrado.".into() };
                    }
                    changed = true;
                }
                if self.handoff_until.is_some_and(|until| now >= until) && self.child.is_none() {
                    self.handoff_until = None;
                    if !self.game_running {
                        self.status = if uncertain { "Não consegui confirmar se o Mirage está aberto; confira antes de tentar novamente.".into() }
                            else { "O inicializador encerrou sem abrir o Mirage. Confira o Easy Anti-Cheat e tente novamente.".into() };
                    }
                    changed = true;
                }
            }
        }
        changed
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
            self.cleanup = None;
            *self.local_probe.borrow_mut() = None;
            self.status = "Pasta atualizada. A instalação anterior não foi movida.".into();
        }
        Ok(())
    }

    fn export_diagnostics(&mut self) {
        // Deliberately omit paths, usernames, environment variables, tokens, release URLs and raw errors.
        let snapshot = serde_json::json!({
            "launcher": env!("CARGO_PKG_VERSION"), "os": env::consts::OS,
            "architecture": env::consts::ARCH, "installed": self.installed.as_ref().map(|v| &v.tag),
            "available": self.available.as_ref().map(|v| &v.tag), "game_running": self.game_busy(),
            "operation_active": self.operation.is_some(), "beta_channel": self.prefs.beta,
            "graphics_profile": LaunchProfile::from_index(self.prefs.profile).and_then(LaunchProfile::argument),
            "notice": "Local preflight does not attest Easy Anti-Cheat protection."
        });
        self.status = match store::save_json(&self.app_root, "diagnostics.json", &snapshot) {
            Ok(()) => match open_link(self.app_root.as_os_str(), true) {
                Ok(()) => "Diagnóstico sem credenciais exportado para diagnostics.json. Pasta aberta.".into(),
                Err(e) => format!("Diagnóstico salvo; não consegui abrir a pasta: {e}"),
            },
            Err(e) => format!("Não consegui exportar o diagnóstico: {e:#}"),
        };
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
    let mut child = cmd.arg(target).spawn()?;
    // Don't retain a completed child indefinitely on Linux.
    std::thread::spawn(move || { let _ = child.wait(); });
    Ok(())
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
    // Bounded, plain-file read (same discipline as store control files):
    // a huge or symlinked settings.json must not force allocation before the UI.
    let settings_path = app.join("settings.json");
    let mut prefs: Prefs = match fs::symlink_metadata(&settings_path) {
        Err(_) => Prefs::default(),
        Ok(_) => match store::json::<Prefs>(&settings_path, 64 * 1024) {
            Ok(prefs) => prefs,
            Err(e) => {
                settings_warning = Some(format!("Configurações inválidas: {e}"));
                Prefs::default()
            }
        },
    };
    if LaunchProfile::from_index(prefs.profile).is_none() { prefs.profile = 0; }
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
        game_running: false,
        #[cfg(windows)]
        next_game_probe: Instant::now(),
        #[cfg(windows)]
        handoff_until: None,
        #[cfg(windows)]
        consecutive_probe_errors: 0,
        operation: None,
        cleanup: None,
        local_probe: Default::default(),
        checking: false,
        closing: false,
        status: String::new(),
        progress: 0.,
        history: VecDeque::with_capacity(8),
        next_catalog_check: Instant::now() + Duration::from_secs(15 * 60),
        next_status_refresh: Instant::now(),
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
    bind!(on_cleanup_versions, |m| { m.cleanup_versions(); });
    bind!(on_recover_game, |m| { m.recover(); });
    bind!(on_verify_game, |m| {
        m.verify();
    });
    bind!(on_refresh_preflight, |m| { m.refresh_preflight(); });
    bind!(on_export_diagnostics, |m| { m.export_diagnostics(); });
    bind!(on_set_profile, |m, index| {
        if !m.busy() && LaunchProfile::from_index(index).is_some() {
            let mut prefs = m.prefs.clone(); prefs.profile = index;
            if m.prefs(prefs) { m.status = "Perfil salvo. Será aplicado apenas ao abrir uma build compatível do jogo.".into(); }
        }
    });
    bind!(on_set_auto_check, |m, enabled| {
        let mut prefs = m.prefs.clone(); prefs.auto_check = enabled;
        if m.prefs(prefs) { m.status = "Preferência de busca automática salva.".into(); }
    });
    bind!(on_open_eac_folder, |m| {
        *m.local_probe.borrow_mut() = None;
        if let Ok((folder, kit)) = m.inspect_local().protected {
            if kit.setup_available {
                if let Err(e) = open_link(folder.as_os_str(), true) {
                    m.status = format!("Não consegui abrir a pasta EAC: {e}");
                }
            }
        }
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
                m.available = None; // Never retain a beta candidate after switching back to stable.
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
            if model.prefs.auto_check && !model.busy() && Instant::now() >= model.next_catalog_check { model.check(); changed = true; }
            if model.operation.is_some() && Instant::now() >= model.next_status_refresh {
                model.next_status_refresh = Instant::now() + Duration::from_secs(1); changed = true;
            }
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
        if model.prefs.auto_check { model.check(); }
        else { model.status = "Busca automática desativada. O jogo instalado pode ser aberto sem consultar releases.".into(); }
        if let Some(warning) = settings_warning {
            model.status = warning;
        }
        model.paint(&ui);
    }
    ui.run()?;
    Ok(())
}
