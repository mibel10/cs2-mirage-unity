//! Download only project-owned release assets, verify first, then activate atomically.
use anyhow::{anyhow, bail, ensure, Context, Result};
use reqwest::{blocking::Client, redirect::Policy, Url};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::{
    collections::HashSet,
    fs::{self, File, OpenOptions},
    io::{self, Read, Seek, SeekFrom, Write},
    path::{Component, Path, PathBuf},
    sync::{atomic::{AtomicBool, Ordering}, Mutex, OnceLock},
    time::{Duration, Instant},
};

pub const RELEASES: &str = "https://github.com/mibel10/CsJoJoDownloads/releases";
const API: &str = "https://api.github.com/repos/mibel10/CsJoJoDownloads/releases";
const ARCHIVE: &str = "Mirage-Windows-x64.zip";
const MAX_PACKAGE: u64 = 2 * 1024 * 1024 * 1024;
const MAX_EXPANDED: u64 = 16 * 1024 * 1024 * 1024;
const MAX_FILE_COUNT: usize = 50_000;
const INVENTORY: &str = "mirage-launcher-inventory.json";

#[derive(Clone, Deserialize)]
struct Release {
    tag_name: String,
    draft: bool,
    prerelease: bool,
    published_at: Option<String>,
    #[serde(default)]
    body: Option<String>,
    assets: Vec<Asset>,
}
#[derive(Clone, Deserialize)]
struct Asset {
    id: u64,
    name: String,
    browser_download_url: String,
    state: String,
    size: u64,
    digest: Option<String>,
}
#[derive(Clone, Debug)]
pub struct Candidate {
    pub tag: String,
    pub id: u64,
    pub size: u64,
    pub published: String,
    pub notes: String,
    url: Url,
    sha: String,
}

#[derive(Deserialize, Serialize, Debug, Clone)]
pub struct Installed {
    pub id: u64,
    pub tag: String,
    pub published: String,
    #[serde(default)]
    archive_sha: Option<String>,
    dir: String,
}

#[derive(Deserialize, Serialize)]
struct Entry {
    path: PathBuf,
    size: u64,
    sha: String,
}

fn redirects() -> Policy {
    Policy::custom(|attempt| {
        if attempt.previous().len() < 6
            && attempt.url().scheme() == "https"
            && matches!(
                attempt.url().host_str(),
                Some(
                    "github.com"
                        | "release-assets.githubusercontent.com"
                        | "objects.githubusercontent.com"
                )
            )
            && attempt.url().username().is_empty()
            && attempt.url().password().is_none()
            && attempt.url().port().is_none()
        {
            attempt.follow()
        } else {
            attempt.error("redirecionamento fora do GitHub")
        }
    })
}

fn client() -> Result<Client> {
    static CLIENT: Mutex<Option<Client>> = Mutex::new(None);
    let mut cached = CLIENT.lock().map_err(|_| anyhow!("cliente HTTP indisponível"))?;
    if let Some(client) = cached.as_ref() { return Ok(client.clone()); }
    let client = Client::builder()
        .user_agent(concat!("mirage-launcher/", env!("CARGO_PKG_VERSION")))
        .connect_timeout(Duration::from_secs(10))
        .redirect(redirects())
        .build()?;
    *cached = Some(client.clone());
    Ok(client)
}

pub fn check(beta: bool) -> Result<Option<Candidate>> {
    static CACHE: OnceLock<Mutex<Option<(Instant, Vec<Release>, bool)>>> = OnceLock::new();
    let cache = CACHE.get_or_init(|| Mutex::new(None));
    if let Ok(cached) = cache.lock() {
        if let Some((at, releases, truncated)) = cached.as_ref() {
            if at.elapsed() < Duration::from_secs(30) {
                return select_bounded(releases.clone(), beta, *truncated);
            }
        }
    }
    let client = client()?;
    let deadline = Instant::now() + Duration::from_secs(20);
    let mut releases = Vec::new();
    let mut truncated = true;
    for page in 1..=5 {
        let remaining = deadline.saturating_duration_since(Instant::now());
        ensure!(!remaining.is_zero(), "consulta ao catálogo excedeu o tempo total");
        let response = client
            .get(format!("{API}?per_page=30&page={page}"))
            .timeout(remaining.min(Duration::from_secs(12)))
            .send()?
            .error_for_status()?;
        let batch: Vec<Release> = serde_json::from_reader(response.take(2_000_000))?;
        let last = batch.len() < 30;
        releases.extend(batch);
        if last {
            truncated = false;
            break;
        }
    }
    if let Ok(mut cached) = cache.lock() {
        *cached = Some((Instant::now(), releases.clone(), truncated));
    }
    select_bounded(releases, beta, truncated)
}

fn select_bounded(releases: Vec<Release>, beta: bool, truncated: bool) -> Result<Option<Candidate>> {
    let result = select(releases, beta)?;
    ensure!(result.is_some() || !truncated, "nenhum pacote compatível nas páginas consultadas; catálogo parcial");
    Ok(result)
}

fn select(mut releases: Vec<Release>, beta: bool) -> Result<Option<Candidate>> {
    releases.sort_by(|a, b| b.published_at.cmp(&a.published_at));
    let mut rejected = None;
    for r in releases {
        if r.draft || (r.prerelease && !beta) {
            continue;
        }
        let Some(published) = r.published_at else {
            continue;
        };
        let mut assets = r
            .assets
            .into_iter()
            .filter(|a| a.name == ARCHIVE && a.state == "uploaded");
        let Some(a) = assets.next() else {
            continue;
        };
        if assets.next().is_some() || !(1..=MAX_PACKAGE).contains(&a.size) {
            rejected = Some("nome duplicado ou tamanho inválido do ZIP");
            continue;
        }
        let Some(sha) = a.digest.as_deref().and_then(|v| v.strip_prefix("sha256:"))
            .filter(|v| v.len() == 64 && v.bytes().all(|b| b.is_ascii_hexdigit())) else {
            rejected = Some("release sem SHA-256 oficial do GitHub");
            continue;
        };
        let mut expected = Url::parse(RELEASES)?;
        expected.path_segments_mut().map_err(|_| anyhow!("url base inválida"))?
            .push("download").push(&r.tag_name).push(ARCHIVE);
        let Ok(url) = Url::parse(&a.browser_download_url) else {
            rejected = Some("link oficial inválido");
            continue;
        };
        if url != expected {
            rejected = Some("URL não pertence ao pacote oficial");
            continue;
        }
        return Ok(Some(Candidate {
            tag: r.tag_name,
            id: a.id,
            size: a.size,
            published,
            url,
            sha: sha.to_ascii_lowercase(),
            notes: format!("{}{}", rejected.map_or(String::new(), |reason|
                format!("A versão mais recente não pôde ser oferecida ({reason}). Esta é uma alternativa verificada.\n\n")),
                r.body.unwrap_or_default().chars().take(2_100).collect::<String>()),
        }));
    }
    if let Some(reason) = rejected { bail!("{reason}"); }
    Ok(None)
}

fn component_ok(name: &str) -> bool {
    let stem = name
        .split('.')
        .next()
        .unwrap_or("")
        .trim_end_matches(' ')
        .to_ascii_uppercase();
    !name.is_empty()
        && name.len() <= 255
        && !name.ends_with([' ', '.'])
        && !name
            .chars()
            .any(|c| c.is_control() || "\\:/<>|?*\"".contains(c))
        && !matches!(
            stem.as_str(),
            "CON" | "PRN" | "AUX" | "NUL" | "CONIN$" | "CONOUT$"
        )
        && !["COM", "LPT"].into_iter().any(|x| {
            stem.strip_prefix(x).is_some_and(|n| {
                matches!(
                    n,
                    "0" | "1" | "2" | "3" | "4" | "5" | "6" | "7" | "8" | "9" | "¹" | "²" | "³"
                )
            })
        })
}

fn safe(path: &Path) -> bool {
    (1..=30).contains(&path.components().count())
        && path
            .components()
            .all(|x| matches!(x, Component::Normal(s) if s.to_str().is_some_and(component_ok)))
}

pub fn json<T: for<'de> Deserialize<'de>>(path: &Path, limit: u64) -> Result<T> {
    let meta = fs::symlink_metadata(path)?;
    ensure!(
        plain(&meta) && meta.is_file() && meta.len() <= limit,
        "arquivo de controle inválido"
    );
    Ok(serde_json::from_reader(File::open(path)?.take(limit))?)
}

pub fn save_json(root: &Path, path: &str, payload: &impl Serialize) -> Result<()> {
    fs::create_dir_all(root)?;
    let mut temp = tempfile::NamedTempFile::new_in(root)?;
    serde_json::to_writer(&mut temp, payload)?;
    temp.flush()?;
    temp.as_file().sync_all()?;
    let target = root.join(path);
    temp.persist(&target)?;
    // Best-effort: make the rename itself durable where the platform supports
    // syncing a directory handle (ignored where it does not, e.g. Windows).
    if let Some(parent) = target.parent() {
        if let Ok(dir) = File::open(parent) {
            let _ = dir.sync_all();
        }
    }
    Ok(())
}

pub fn selected(root: &Path) -> Result<Option<Installed>> {
    let marker = root.join("active.json");
    match fs::symlink_metadata(&marker) {
        Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(None),
        Err(e) => return Err(e.into()),
        Ok(_) => (),
    }
    let v: Installed = json(&marker, 16384)?;
    ensure!(
        v.dir.starts_with(&format!("{}-", v.id)) && component_ok(&v.dir),
        "instalação inválida"
    );
    Ok(Some(v))
}

pub fn game_path(root: &Path, v: &Installed) -> PathBuf {
    root.join("versions").join(&v.dir)
}

fn plain(meta: &fs::Metadata) -> bool {
    #[cfg(windows)]
    {
        use std::os::windows::fs::MetadataExt;
        if meta.file_attributes() & 0x400 != 0 {
            return false;
        }
    }
    !meta.file_type().is_symlink()
}

fn resolve_file(root: &Path, path: &Path) -> Result<PathBuf> {
    ensure!(safe(path), "caminho inválido no inventário");
    let mut full = root.to_owned();
    let mut parts = path.components().peekable();
    while let Some(part) = parts.next() {
        full.push(part.as_os_str());
        let m = fs::symlink_metadata(&full).context("arquivo da instalação ausente")?;
        ensure!(
            plain(&m)
                && if parts.peek().is_some() {
                    m.is_dir()
                } else {
                    m.is_file()
                },
            "arquivo redirecionado ou inválido"
        );
    }
    Ok(full)
}

fn nonempty_plain(path: &Path) -> bool {
    fs::symlink_metadata(path).is_ok_and(|meta| plain(&meta) && meta.is_file() && meta.len() != 0)
}

/// Inventory integrity alone does not show that the archive contains a Unity runtime.
pub fn unity_player_ready(dir: &Path) -> Result<()> {
    let data = dir.join("CS2Tactical_Data");
    for file in ["CS2Tactical.exe", "UnityPlayer.dll", "CS2Tactical_Data/globalgamemanagers"] {
        ensure!(nonempty_plain(&dir.join(file)), "pacote Unity sem {file}");
    }
    let mono = nonempty_plain(&data.join("Managed/Assembly-CSharp.dll"))
        && nonempty_plain(&dir.join("MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll"));
    let il2cpp = nonempty_plain(&dir.join("GameAssembly.dll"))
        && nonempty_plain(&data.join("il2cpp_data/Metadata/global-metadata.dat"));
    ensure!(mono || il2cpp, "pacote Unity incompleto: falta o backend Mono ou IL2CPP");
    Ok(())
}

const EAC_SETTINGS: &str = "EasyAntiCheat/Settings.json";
const PLAYER_SETTINGS: &str = "CS2Tactical_Data/StreamingAssets/mirage-eos-client.json";

fn read_eac_config(dir: &Path, relative: &str) -> Result<serde_json::Map<String, serde_json::Value>> {
    const LIMIT: u64 = 16 * 1024;
    // The preflight reports file/field names only; don't include JSON values or
    // service credentials in user-facing errors.
    let path = dir.join(relative);
    let file = File::open(path).map_err(|_| anyhow!("não consegui ler {relative}"))?;
    let mut bytes = Vec::new();
    file.take(LIMIT + 1).read_to_end(&mut bytes).map_err(|_| anyhow!("não consegui ler {relative}"))?;
    ensure!(bytes.len() as u64 <= LIMIT, "{relative} excede 16 KB");
    let json: serde_json::Value = serde_json::from_slice(bytes.strip_prefix(&[0xef, 0xbb, 0xbf]).unwrap_or(&bytes))
        .map_err(|_| anyhow!("JSON inválido em {relative}"))?;
    let serde_json::Value::Object(object) = json else { bail!("JSON inválido em {relative}"); };
    Ok(object)
}

fn eac_field<'a>(object: &'a serde_json::Map<String, serde_json::Value>, field: &str) -> Option<&'a str> {
    let mut entries = object.iter().filter(|(name, _)| name.eq_ignore_ascii_case(field));
    let (_, value) = entries.next()?;
    if entries.next().is_some() { return None; }
    value.as_str().filter(|value| !value.trim().is_empty())
}

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct EacPreflight {
    pub setup_available: bool,
}

/// Check the on-disk kit, not the service, the EOS login, or any live match.
pub fn protected_player_ready(dir: &Path) -> Result<EacPreflight> {
    unity_player_ready(dir)?;
    for file in ["start_protected_game.exe", "CS2Tactical.exe.eac", EAC_SETTINGS, PLAYER_SETTINGS] {
        ensure!(nonempty_plain(&dir.join(file)), "pacote EAC sem {file}");
    }
    let boot = read_eac_config(dir, EAC_SETTINGS)?;
    let player = read_eac_config(dir, PLAYER_SETTINGS)?;
    ensure!(eac_field(&boot, "executable") == Some("CS2Tactical.exe"),
        "Settings.json não aponta para CS2Tactical.exe");
    for field in ["productId", "sandboxId", "deploymentId"] {
        let id = eac_field(&boot, field).filter(|id| {
            (8..=128).contains(&id.len())
                && id.bytes().all(|b| b.is_ascii_alphanumeric() || b == b'-')
                && !["your", "replace", "example", "placeholder"].iter().any(|s| id.to_ascii_lowercase().contains(s))
        });
        ensure!(id.is_some(), "campo {field} inválido no Settings.json");
        ensure!(id == player.get(field).and_then(serde_json::Value::as_str), "os pacotes EAC e Unity têm {field} diferentes");
    }
    for field in ["clientId", "clientSecret"] {
        ensure!(player.get(field).and_then(serde_json::Value::as_str).is_some_and(|v| !v.trim().is_empty()), "falta {field} no JSON de jogador EOS");
    }
    let sdk = "EOSSDK-Win64-Shipping.dll";
    ensure!([dir.join(sdk), dir.join("CS2Tactical_Data/Plugins/x86_64").join(sdk),
        dir.join("CS2Tactical_Data/Plugins").join(sdk)].iter().any(|path| nonempty_plain(path)),
        "pacote EAC sem {sdk}");
    Ok(EacPreflight {
        setup_available: nonempty_plain(&dir.join("Install-MirageEac.ps1"))
            && nonempty_plain(&dir.join("EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe")),
    })
}

pub fn recovery_available(root: &Path) -> bool {
    recovery_record(root).and_then(|v| unity_player_ready(&game_path(root, &v))).is_ok()
}

#[cfg(test)]
pub fn recover_selection(root: &Path, cancel: &AtomicBool) -> Result<Installed> {
    recover_selection_with_commit(root, cancel, || !cancel.load(Ordering::Acquire))
}

fn recovery_record(root: &Path) -> Result<Installed> {
    let v: Installed = json(&root.join("active-recovery.json"), 16384)?;
    ensure!(v.id != 0 && v.dir.starts_with(&format!("{}-", v.id)) && component_ok(&v.dir),
        "registro de recuperação inválido");
    Ok(v)
}

pub fn recover_selection_with_commit(root: &Path, cancel: &AtomicBool, commit: impl FnOnce() -> bool) -> Result<Installed> {
    let lock = install_lock(root)?;
    let v = recovery_record(root)?;
    verify(root, &v, cancel)?;
    ensure!(commit(), "operação cancelada");
    save_json(root, "active.json", &v)?;
    drop(lock);
    Ok(v)
}

fn install_lock(root: &Path) -> Result<File> {
    let lock = OpenOptions::new()
        .create(true).truncate(false).read(true).write(true)
        .open(root.join("install.lock"))?;
    fs2::FileExt::try_lock_exclusive(&lock).context("outra instalação está em andamento")?;
    Ok(lock)
}

pub fn verify(root: &Path, v: &Installed, cancel: &AtomicBool) -> Result<()> {
    let dir = game_path(root, v);
    for path in [root.to_owned(), root.join("versions"), dir.clone()] {
        let meta = fs::symlink_metadata(path)?;
        ensure!(
            plain(&meta) && meta.is_dir(),
            "pasta da instalação redirecionada"
        );
    }
    unity_player_ready(&dir)?;
    let entries: Vec<Entry> = json(&dir.join(INVENTORY), 24_000_000)?;
    ensure!(
        (1..=MAX_FILE_COUNT).contains(&entries.len()),
        "inventário inválido"
    );
    let mut buf = vec![0; 128 * 1024];
    for entry in entries {
        let file = resolve_file(&dir, &entry.path)?;
        ensure!(
            digest(
                &mut File::open(file)?,
                &mut io::sink(),
                entry.size,
                cancel,
                &mut buf,
                |_| {}
            )? == entry.sha,
            "arquivo alterado: {}",
            entry.path.display()
        );
    }
    Ok(())
}

#[derive(Clone, Debug)]
pub struct CleanupPlan {
    active: String,
    fallback: Option<Installed>,
    entries: Vec<(Installed, u64)>,
}
impl CleanupPlan {
    pub fn count(&self) -> usize { self.entries.len() }
    pub fn bytes(&self) -> u64 { self.entries.iter().fold(0u64, |n, (_, size)| n.saturating_add(*size)) }
}

// Check only installation files originally recorded by the launcher. A single
// unknown file, redirected directory, or changed byte keeps that entire version.
fn pristine_bytes(root: &Path, v: &Installed, cancel: &AtomicBool) -> Result<u64> {
    verify(root, v, cancel)?;
    let game = game_path(root, v);
    let entries: Vec<Entry> = json(&game.join(INVENTORY), 24_000_000)?;
    let mut paths = HashSet::new();
    let mut total = 0u64;
    for entry in entries {
        ensure!(paths.insert(entry.path), "inventário de limpeza duplicado");
        total = total.checked_add(entry.size).context("tamanho de limpeza fora do limite")?;
    }
    let mut pending = vec![game.clone()];
    let mut seen = 0usize;
    while let Some(folder) = pending.pop() {
        for node in fs::read_dir(folder)? {
            ensure!(!cancel.load(Ordering::Acquire), "operação cancelada");
            let node = node?;
            let path = node.path();
            let relative = path.strip_prefix(&game)?;
            let meta = fs::symlink_metadata(&path)?;
            seen += 1;
            ensure!(seen <= MAX_FILE_COUNT * 2 && relative.components().count() <= 64 && plain(&meta),
                "pasta modificada ou complexa demais para limpar");
            if meta.is_dir() { pending.push(path); }
            else {
                ensure!(meta.is_file() &&
                    (relative == Path::new(INVENTORY) || paths.remove(relative)),
                    "arquivo local não pertence à instalação original");
            }
        }
    }
    ensure!(paths.is_empty(), "arquivos originais ausentes");
    Ok(total)
}

pub fn plan_cleanup(root: &Path, cancel: &AtomicBool) -> Result<CleanupPlan> {
    let active = selected(root)?.context("nenhuma instalação ativa para proteger")?;
    for path in [root.to_owned(), root.join("versions")] {
        let meta = fs::symlink_metadata(path)?;
        ensure!(meta.is_dir() && plain(&meta), "biblioteca redirecionada");
    }
    let recovery = json::<Installed>(&root.join("active-recovery.json"), 16384).ok().map(|v| v.dir);
    let mut candidates = Vec::new();
    for item in fs::read_dir(root.join("versions"))?.take(512) {
        ensure!(!cancel.load(Ordering::Acquire), "operação cancelada");
        let item = item?;
        let Ok(dir) = item.file_name().into_string() else { continue; };
        if !component_ok(&dir) || dir == active.dir || recovery.as_ref() == Some(&dir) { continue; }
        let Some(id) = dir.split_once('-').and_then(|(id, _)| id.parse::<u64>().ok()) else { continue; };
        if id == 0 { continue; }
        let modified = fs::symlink_metadata(item.path().join(INVENTORY)).and_then(|m| m.modified()).ok();
        let v = Installed { id, dir, tag: String::new(), published: String::new(), archive_sha: None };
        if let Ok(size) = pristine_bytes(root, &v, cancel) {
            candidates.push((modified, v, size));
        }
    }
    candidates.sort_by(|a,b| b.0.cmp(&a.0).then(b.1.dir.cmp(&a.1.dir)));
    // Preserve a verified previous build, as well as the active and redundant marker.
    let fallback = candidates.iter().position(|(_,v,_)| v.id != active.id)
        .map(|index| candidates.remove(index).1);
    Ok(CleanupPlan { active: active.dir, fallback,
        entries: candidates.into_iter().map(|(_,v,size)| (v,size)).collect() })
}

pub fn apply_cleanup(root: &Path, plan: &CleanupPlan, cancel: &AtomicBool,
    in_use: impl Fn(&Path)->io::Result<bool>, commit: impl FnOnce()->bool) -> Result<usize> {
    let _lock = install_lock(root)?;
    let active = selected(root)?.context("nenhuma instalação ativa para proteger")?;
    ensure!(active.dir == plan.active, "a versão ativa mudou; confira a limpeza novamente");
    let recovery = recovery_record(root).ok();
    let independently_kept = plan.fallback.as_ref().or_else(|| recovery.as_ref()
        .filter(|v| v.dir != active.dir && v.id != active.id));
    let distinct_ok = independently_kept.is_some_and(|v| verify(root, v, cancel).is_ok());
    let mut ready = Vec::new();
    for (v, _) in &plan.entries {
        ensure!(!cancel.load(Ordering::Acquire), "operação cancelada");
        if v.dir == active.dir || recovery.as_ref().is_some_and(|r| r.dir == v.dir) ||
            (!distinct_ok && v.id != active.id) { continue; }
        let path = game_path(root, v);
        if !in_use(&path)? && pristine_bytes(root, v, cancel).is_ok() { ready.push(path); }
    }
    ensure!(!cancel.load(Ordering::Acquire) && commit(), "operação cancelada");
    let mut removed = 0;
    for path in ready {
        if in_use(&path)? { continue; }
        // Only revalidated selected paths are removed; links are never followed.
        fs::remove_dir_all(&path)?;
        removed += 1;
    }
    Ok(removed)
}

fn digest(
    input: &mut impl Read,
    output: &mut impl Write,
    size: u64,
    cancel: &AtomicBool,
    buf: &mut [u8],
    mut progress: impl FnMut(u64),
) -> Result<String> {
    let mut h = Sha256::new();
    let mut got = 0u64;
    loop {
        ensure!(!cancel.load(Ordering::Relaxed), "operação cancelada");
        let n = input.read(buf)?;
        if n == 0 {
            break;
        }
        got += n as u64;
        ensure!(got <= size, "arquivo maior que o declarado");
        output.write_all(&buf[..n])?;
        h.update(&buf[..n]);
        progress(got);
    }
    ensure!(got == size, "arquivo incompleto");
    Ok(hex::encode(h.finalize()))
}

fn unpack(
    archive: File,
    dir: &Path,
    cancel: &AtomicBool,
    mut progress: impl FnMut(f32, String),
) -> Result<()> {
    let mut zip = zip::ZipArchive::new(archive)?;
    ensure!(
        (1..=MAX_FILE_COUNT).contains(&zip.len()),
        "quantidade de arquivos fora do limite"
    );
    let total_items = zip.len();
    let mut required = 0u64;
    let mut prefix = None;
    for i in 0..zip.len() {
        let item = zip.by_index(i)?;
        required = required
            .checked_add(item.size())
            .context("ZIP grande demais")?;
        let path = item.enclosed_name().context("caminho fora do pacote")?;
        if path.file_name().is_some_and(|n| n == "CS2Tactical.exe") && !item.is_dir() {
            ensure!(prefix.is_none(), "mais de um candidato a executável");
            prefix = Some(path.parent().unwrap_or(Path::new("")).to_owned());
        }
    }
    let prefix = prefix.context("ZIP sem CS2Tactical.exe")?;
    ensure!(
        required <= MAX_EXPANDED && fs2::available_space(dir)? >= required,
        "espaço insuficiente para extrair o ZIP"
    );
    let mut inventory = Vec::new();
    let mut paths = HashSet::new();
    let mut buf = vec![0; 128 * 1024];
    for i in 0..zip.len() {
        ensure!(!cancel.load(Ordering::Relaxed), "operação cancelada");
        let mut item = zip.by_index(i)?;
        ensure!(
            !item.name().contains('\\') && !item.name().split('/').any(|p| matches!(p, "." | "..")),
            "caminho inválido no ZIP"
        );
        let enclosed = item
            .enclosed_name()
            .filter(|p| safe(p))
            .context("caminho inválido no ZIP")?;
        let Ok(rel) = enclosed.strip_prefix(&prefix) else {
            bail!("arquivo fora da pasta do jogo no ZIP");
        };
        if rel.as_os_str().is_empty() && item.is_dir() {
            continue;
        }
        ensure!(
            safe(rel) && !rel.as_os_str().eq_ignore_ascii_case(INVENTORY),
            "caminho reservado ou inválido"
        );
        ensure!(
            !rel.extension()
                .and_then(|s| s.to_str())
                .is_some_and(|s| s.eq_ignore_ascii_case("eac")),
            "módulo privado .eac não pode ser distribuído"
        );
        ensure!(
            paths.insert(rel.to_string_lossy().to_lowercase()),
            "caminho duplicado no ZIP"
        );
        ensure!(
            matches!(
                item.unix_mode().unwrap_or(0) & 0o170000,
                0 | 0o040000 | 0o100000
            ),
            "link ou arquivo especial no ZIP"
        );
        let path = dir.join(rel);
        if item.is_dir() {
            fs::create_dir_all(&path)?;
            continue;
        }
        fs::create_dir_all(path.parent().context("pasta inválida")?)?;
        let mut file = OpenOptions::new()
            .create_new(true)
            .write(true)
            .open(&path)?;
        let size = item.size();
        let sha = digest(&mut item, &mut file, size, cancel, &mut buf, |_| {})?;
        file.sync_all()?;
        inventory.push(Entry {
            path: rel.to_owned(),
            size,
            sha,
        });
        if i % 100 == 0 {
            progress(
                0.78 + 0.20 * i as f32 / total_items as f32,
                "Preparando os arquivos…".into(),
            );
        }
    }
    unity_player_ready(dir)?;
    let mut list = File::create_new(dir.join(INVENTORY))?;
    serde_json::to_writer(&mut list, &inventory)?;
    list.flush()?;
    ensure!(
        list.metadata()?.len() <= 24_000_000,
        "inventário grande demais"
    );
    list.sync_all()?;
    Ok(())
}

const DOWNLOAD_IDLE: Duration = Duration::from_secs(25);

#[derive(Debug)]
struct TransferIdle(&'static str);
impl std::fmt::Display for TransferIdle {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result { f.write_str(self.0) }
}
impl std::error::Error for TransferIdle {}

async fn wait_for_io<F: std::future::Future>(task: F, cancel: &AtomicBool, idle: Duration, error: &'static str) -> Result<F::Output> {
    let mut task = std::pin::pin!(task);
    let started = Instant::now();
    loop {
        ensure!(!cancel.load(Ordering::Relaxed), "operação cancelada");
        let remaining = idle.saturating_sub(started.elapsed());
        if remaining.is_zero() { return Err(TransferIdle(error).into()); }
        if let Ok(out) = tokio::time::timeout(remaining.min(Duration::from_millis(150)), task.as_mut()).await {
            return Ok(out);
        }
    }
}

fn download(
    release: &Candidate,
    output: &mut File,
    cancel: &AtomicBool,
    mut progress: impl FnMut(f32, String),
) -> Result<()> {
    ensure!(release.size > 0 && release.size <= MAX_PACKAGE, "tamanho de pacote inválido");
    let runtime = tokio::runtime::Builder::new_current_thread()
        .enable_all()
        .build()?;
    runtime.block_on(async {
        let client = download_client()?;
        for attempt in 0..3 {
            ensure!(!cancel.load(Ordering::Relaxed), "operação cancelada");
            output.set_len(0)?;
            output.seek(SeekFrom::Start(0))?;
            match download_attempt(&client, release, output, cancel, &mut progress).await {
                Ok(()) => { output.sync_all()?; return Ok(()); }
                Err(error) => {
                    if cancel.load(Ordering::Relaxed) || attempt == 2 || !retryable_download(&error) { return Err(error); }
                    let wait = Duration::from_secs(1 << attempt);
                    progress(0.0, format!("Conexão interrompida. Tentativa {}/3 em {}s…", attempt + 2, wait.as_secs()));
                    wait_for_io(tokio::time::sleep(wait), cancel, wait + Duration::from_secs(1), "espera da nova tentativa excedida").await?;
                }
            }
        }
        unreachable!()
    })
}

fn download_client() -> Result<reqwest::Client> {
    // One pool for this operation and its retries; never retain live sockets after its Tokio runtime exits.
    Ok(reqwest::Client::builder().user_agent(concat!("mirage-launcher/", env!("CARGO_PKG_VERSION")))
        .connect_timeout(Duration::from_secs(10)).redirect(redirects()).build()?)
}

fn retryable_download(error: &anyhow::Error) -> bool {
    error.chain().any(|cause| {
        cause.downcast_ref::<TransferIdle>().is_some() || cause.downcast_ref::<reqwest::Error>().is_some_and(|e|
            e.is_timeout() || e.is_connect() || e.is_body() || e.is_decode() ||
                e.status().is_some_and(|s| matches!(s.as_u16(), 408 | 500 | 502 | 503 | 504)))
    })
}

async fn download_attempt(client: &reqwest::Client, release: &Candidate, output: &mut File,
    cancel: &AtomicBool, progress: &mut impl FnMut(f32, String)) -> Result<()> {
        let request = client.get(release.url.clone()).send();
        let mut response = wait_for_io(request, cancel, DOWNLOAD_IDLE, "servidor não respondeu ao pedido de download").await??.error_for_status()?;
        if let Some(length) = response.content_length() { ensure!(length == release.size, "tamanho HTTP não corresponde ao pacote"); }
        let mut h = Sha256::new();
        let mut received = 0u64;
        let started = Instant::now();
        let mut last = started;
        let mut meter = crate::presentation::TransferMeter::default();
        while let Some(chunk) = wait_for_io(response.chunk(), cancel, DOWNLOAD_IDLE,
            "download sem receber dados por 25 segundos; tente novamente").await?? {
            received += chunk.len() as u64;
            ensure!(received <= release.size, "ZIP maior que o declarado");
            h.update(&chunk);
            output.write_all(&chunk)?;
            if last.elapsed() >= Duration::from_millis(150) {
                progress(
                    0.77 * received as f32 / release.size as f32,
                    meter.sample(received, release.size, started.elapsed().as_secs_f64()),
                );
                last = Instant::now();
            }
        }
        ensure!(
            received == release.size && hex::encode(h.finalize()) == release.sha,
            "SHA-256 não corresponde ou download incompleto. A instalação atual foi preservada."
        );
        Ok(())
}

#[cfg(test)]
pub fn install(root: &Path, release: &Candidate, cancel: &AtomicBool,
    progress: impl FnMut(f32, String)) -> Result<Installed> {
    install_with_commit(root, release, cancel, progress, || !cancel.load(Ordering::Acquire)).map(|(v, _)| v)
}

pub fn install_with_commit(
    root: &Path,
    release: &Candidate,
    cancel: &AtomicBool,
    mut progress: impl FnMut(f32, String),
    commit: impl FnOnce() -> bool,
) -> Result<(Installed, Option<String>)> {
    ensure!(root.is_absolute(), "use um caminho absoluto para instalar");
    let versions = root.join("versions");
    fs::create_dir_all(&versions)?;
    for p in [root, versions.as_path()] {
        ensure!(
            fs::symlink_metadata(p).is_ok_and(|m| plain(&m) && m.is_dir()),
            "pasta de instalação redirecionada"
        );
    }
    let _lock = install_lock(root)?;
    if let Ok(Some(active)) = selected(root) {
        if active.id == release.id && active.tag == release.tag && active.archive_sha.as_deref() == Some(release.sha.as_str()) {
            // "Reinstalar" still repairs damaged files. An intact matching
            // version need not be downloaded or copied again.
            if verify(root, &active, cancel).is_ok() {
                ensure!(commit(), "operação cancelada");
                let warning = record_recovery(root, &active);
                progress(1.0, "Essa versão já estava instalada e íntegra.".into());
                return Ok((active, warning));
            }
            ensure!(!cancel.load(Ordering::Relaxed), "operação cancelada");
        }
    }
    ensure!(
        fs2::available_space(root)? > release.size,
        "espaço insuficiente para baixar o ZIP"
    );
    let stage = tempfile::Builder::new()
        .prefix(".download-")
        .tempdir_in(root)?;
    let zip = stage.path().join("download.zip");
    let stage_payload = tempfile::Builder::new()
        .prefix(&format!("{}-", release.id))
        .tempdir_in(&versions)?;
    let mut file = File::create_new(&zip)?;
    download(release, &mut file, cancel, &mut progress)?;
    drop(file);
    progress(0.78, "Download verificado. Extraindo…".into());
    unpack(
        File::open(&zip)?,
        stage_payload.path(),
        cancel,
        &mut progress,
    )?;
    ensure!(commit(), "operação cancelada");
    let installed = Installed {
        id: release.id,
        tag: release.tag.clone(),
        published: release.published.clone(),
        archive_sha: Some(release.sha.clone()),
        dir: stage_payload
            .path()
            .file_name()
            .context("pasta inválida")?
            .to_string_lossy()
            .into_owned(),
    };
    let payload = stage_payload.keep();
    if let Err(e) = save_json(root, "active.json", &installed) {
        let _ = fs::remove_dir_all(payload);
        return Err(e);
    }
    // This copy can restore only the last recorded selection after verifying its content.
    let warning = record_recovery(root, &installed);
    Ok((installed, warning))
}

fn record_recovery(root: &Path, installed: &Installed) -> Option<String> {
    let mut failure = None;
    for attempt in 0..3 {
        match save_json(root, "active-recovery.json", installed) {
            Ok(()) => return None,
            Err(err) => failure = Some(err),
        }
        if attempt < 2 { std::thread::sleep(Duration::from_millis(100)); }
    }
    failure.map(|err| format!("Instalação mantida, mas não consegui salvar o registro para recuperação: {err:#}"))
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;
    use zip::write::SimpleFileOptions;

    #[test]
    fn distinguishes_a_truncated_catalog_from_an_empty_catalog() {
        assert!(select_bounded(Vec::new(), false, false).unwrap().is_none());
        assert!(select_bounded(Vec::new(), false, true).is_err());
    }

    #[test]
    fn stalled_download_future_times_out_and_remains_cancellable() {
        let runtime = tokio::runtime::Builder::new_current_thread().enable_all().build().unwrap();
        let cancel = AtomicBool::new(false);
        let stalled = || std::future::pending::<()>();
        let result = runtime.block_on(wait_for_io(stalled(), &cancel, Duration::from_millis(20), "conexão parada"));
        assert!(result.unwrap_err().to_string().contains("conexão parada"));
        cancel.store(true, Ordering::Release);
        let result = runtime.block_on(wait_for_io(stalled(), &cancel, Duration::from_secs(25), "conexão parada"));
        assert!(result.unwrap_err().to_string().contains("operação cancelada"));
    }

    fn preflight_file(dir: &Path, relative: &str, data: &[u8]) {
        let path = dir.join(relative);
        fs::create_dir_all(path.parent().unwrap()).unwrap();
        fs::write(path, data).unwrap();
    }

    fn unity_fixture(dir: &Path) {
        for file in ["CS2Tactical.exe", "UnityPlayer.dll", "CS2Tactical_Data/globalgamemanagers",
            "GameAssembly.dll", "CS2Tactical_Data/il2cpp_data/Metadata/global-metadata.dat"] {
            preflight_file(dir, file, b"data");
        }
    }

    fn protected_fixture(dir: &Path) {
        unity_fixture(dir);
        for file in ["start_protected_game.exe", "CS2Tactical.exe.eac",
            "CS2Tactical_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll"] {
            preflight_file(dir, file, b"data");
        }
        preflight_file(dir, EAC_SETTINGS, br#"{"executable":"CS2Tactical.exe","productid":"testproduct01","sandboxid":"testsandbox01","deploymentid":"testdeploy01"}"#);
        preflight_file(dir, PLAYER_SETTINGS, br#"{"productId":"testproduct01","sandboxId":"testsandbox01","deploymentId":"testdeploy01","clientId":"fixture","clientSecret":"not-a-secret"}"#);
    }

    #[test]
    fn open_only_build_is_not_a_protected_kit() {
        let root = tempfile::tempdir().unwrap();
        unity_fixture(root.path());
        assert!(unity_player_ready(root.path()).is_ok());
        assert!(protected_player_ready(root.path()).unwrap_err().to_string().contains("start_protected_game.exe"));
    }

    #[test]
    fn protected_preflight_validates_the_kit_but_setup_is_separate() {
        let root = tempfile::tempdir().unwrap();
        protected_fixture(root.path());
        assert_eq!(protected_player_ready(root.path()).unwrap(), EacPreflight { setup_available: false });
        preflight_file(root.path(), "Install-MirageEac.ps1", b"test");
        preflight_file(root.path(), "EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe", b"test");
        assert_eq!(protected_player_ready(root.path()).unwrap(), EacPreflight { setup_available: true });
        fs::remove_file(root.path().join("CS2Tactical_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll")).unwrap();
        assert!(protected_player_ready(root.path()).unwrap_err().to_string().contains("EOSSDK"));
    }

    #[test]
    fn malformed_or_mismatched_configs_are_reported_without_values() {
        let root = tempfile::tempdir().unwrap();
        protected_fixture(root.path());
        preflight_file(root.path(), EAC_SETTINGS, &[b'a'; 16 * 1024 + 1]);
        assert!(protected_player_ready(root.path()).unwrap_err().to_string().contains("16 KB"));
        preflight_file(root.path(), EAC_SETTINGS, b"{");
        assert!(protected_player_ready(root.path()).unwrap_err().to_string().contains("JSON inválido"));
        protected_fixture(root.path());
        preflight_file(root.path(), PLAYER_SETTINGS, br#"{"productId":"token-to-never-display","clientSecret":"another-private-value"}"#);
        let error = protected_player_ready(root.path()).unwrap_err().to_string();
        assert!(error.contains("productId"));
        assert!(!error.contains("token-to-never-display") && !error.contains("another-private-value"));
    }

    fn fixture_release(tag: &str, beta: bool, draft: bool, date: &str) -> Release {
        Release {
            tag_name: tag.into(),
            draft,
            prerelease: beta,
            published_at: Some(date.into()),
            body: Some("Mudanças".into()),
            assets: vec![Asset {
                id: 13,
                name: ARCHIVE.into(),
                state: "uploaded".into(),
                size: 20,
                browser_download_url: format!("{RELEASES}/download/{tag}/{ARCHIVE}"),
                digest: Some(format!("sha256:{}", "ab".repeat(32))),
            }],
        }
    }
    #[test]
    fn catalog_obeys_beta_choice_and_never_installs_drafts() {
        for (allow, expected) in [(false, "v1"), (true, "v2-beta")] {
            let releases = vec![
                fixture_release("v1", false, false, "01"),
                fixture_release("v2-beta", true, false, "02"),
                fixture_release("v3-draft", false, true, "03"),
            ];
            assert_eq!(select(releases, allow).unwrap().unwrap().tag, expected);
        }
        assert!(select(vec![], false).unwrap().is_none());
    }

    #[test]
    fn catalog_requires_exact_origin_and_digest() {
        let mut a = fixture_release("v1", false, false, "01");
        a.assets[0].browser_download_url = "https://github.com/elsewhere/download.exe".into();
        assert!(select(vec![a], false).is_err());
        let mut a = fixture_release("v1", false, false, "01");
        a.assets[0].digest = None;
        assert!(select(vec![a], false).is_err());
    }

    fn bundle(extra: Option<&str>, prefix: &str) -> Vec<u8> {
        let mut out = zip::ZipWriter::new(io::Cursor::new(Vec::new()));
        for name in [
            "CS2Tactical.exe",
            "UnityPlayer.dll",
            "CS2Tactical_Data/globalgamemanagers",
            "GameAssembly.dll",
            "CS2Tactical_Data/il2cpp_data/Metadata/global-metadata.dat",
        ]
        .into_iter()
        .chain(extra)
        {
            out.start_file(format!("{prefix}{name}"), SimpleFileOptions::default())
                .unwrap();
            out.write_all(b"fixture payload").unwrap();
        }
        out.finish().unwrap().into_inner()
    }

    fn served(bytes: Vec<u8>, id: u64) -> (Candidate, std::thread::JoinHandle<()>) {
        served_attempts(bytes, id, vec![200])
    }

    fn served_attempts(bytes: Vec<u8>, id: u64, statuses: Vec<u16>) -> (Candidate, std::thread::JoinHandle<()>) {
        let socket = TcpListener::bind("127.0.0.1:0").unwrap();
        let addr = socket.local_addr().unwrap();
        let candidate = Candidate {
            tag: format!("v{id}"),
            id,
            published: "today".into(),
            size: bytes.len() as u64,
            notes: String::new(),
            url: Url::parse(&format!("http://{addr}/fixture.zip")).unwrap(),
            sha: hex::encode(Sha256::digest(&bytes)),
        };
        let handle = std::thread::spawn(move || {
            use std::io::BufRead;
            for status in statuses {
            let (mut stream, _) = socket.accept().unwrap();
            stream.set_read_timeout(Some(Duration::from_secs(5))).unwrap();
            let mut headers = io::BufReader::new(&mut stream);
            loop {
                let mut line = String::new();
                if headers.read_line(&mut line).unwrap() == 0 || line == "\r\n" {
                    break;
                }
            }
            let body = format!(
                "HTTP/1.1 {status} Fixture\r\nContent-Length: {}\r\nConnection: close\r\n\r\n",
                if status == 200 { bytes.len() } else { 0 }
            );
            if stream.write_all(body.as_bytes()).is_ok() {
                if status == 200 { let _ = stream.write_all(&bytes); }
            }
            }
        });
        (candidate, handle)
    }

    #[test]
    fn transient_download_retries_and_only_publishes_verified_installation() {
        let dir = tempfile::tempdir().unwrap();
        let (candidate, server) = served_attempts(bundle(None, ""), 707, vec![503, 200]);
        let mut retried = false;
        let installed = install(dir.path(), &candidate, &AtomicBool::new(false), |_, status| {
            retried |= status.contains("Tentativa");
        }).unwrap();
        server.join().unwrap();
        assert!(retried);
        verify(dir.path(), &installed, &AtomicBool::new(false)).unwrap();
        assert_eq!(selected(dir.path()).unwrap().unwrap().id, 707);
    }

    #[test]
    fn retries_are_bounded_and_cancellable_without_an_active_install() {
        let dir = tempfile::tempdir().unwrap();
        let (candidate, server) = served_attempts(bundle(None, ""), 708, vec![503; 3]);
        let mut retries = 0;
        assert!(install(dir.path(), &candidate, &AtomicBool::new(false), |_, status| {
            retries += usize::from(status.contains("Tentativa"));
        }).is_err());
        server.join().unwrap();
        assert_eq!(retries, 2);
        assert!(selected(dir.path()).unwrap().is_none());

        let stop = AtomicBool::new(false);
        let (candidate, server) = served_attempts(bundle(None, ""), 709, vec![503]);
        assert!(install(dir.path(), &candidate, &stop, |_, status| {
            if status.contains("Tentativa") { stop.store(true, Ordering::Release); }
        }).is_err());
        server.join().unwrap();
        assert!(selected(dir.path()).unwrap().is_none());
    }

    #[test]
    fn verified_download_rolls_forward_without_losing_the_previous_on_failure() {
        let dir = tempfile::tempdir().unwrap();
        let stop = AtomicBool::new(false);
        let (a, thread) = served(bundle(None, "bundle/"), 133);
        let v = install(dir.path(), &a, &stop, |_, _| {}).unwrap();
        thread.join().unwrap();
        assert_eq!(selected(dir.path()).unwrap().unwrap().id, 133);
        verify(dir.path(), &v, &stop).unwrap();
        let mut b = served(bundle(None, ""), 138);
        b.0.sha = "0".repeat(64);
        assert!(install(dir.path(), &b.0, &stop, |_, _| {})
            .unwrap_err()
            .to_string()
            .contains("SHA-256"));
        b.1.join().unwrap();
        assert_eq!(selected(dir.path()).unwrap().unwrap().id, 133);
        let (c, thread) = served(bundle(None, ""), 144);
        let next = install(dir.path(), &c, &stop, |_, _| {}).unwrap();
        thread.join().unwrap();
        assert_eq!(selected(dir.path()).unwrap().unwrap().id, 144);
        assert!(game_path(dir.path(), &v).is_dir());
        fs::write(
            game_path(dir.path(), &next).join("UnityPlayer.dll"),
            b"mutated payload",
        )
        .unwrap();
        assert!(verify(dir.path(), &next, &stop).is_err());
    }

    #[test]
    fn public_zip_rejects_private_eac_and_unsafe_names() {
        let dir = tempfile::tempdir().unwrap();
        for name in [
            "CS2Tactical.exe.eac",
            "data/../escape",
            "data/aux.dat",
            "unityplayer.DLL",
        ] {
            let (v, thread) = served(bundle(Some(name), ""), 2);
            assert!(
                install(dir.path(), &v, &AtomicBool::new(false), |_, _| {}).is_err(),
                "{name}"
            );
            thread.join().unwrap();
            assert!(selected(dir.path()).unwrap().is_none());
        }
    }
    #[test]
    fn newest_incomplete_catalog_keeps_verified_alternative() {
        let correct = fixture_release("v1", false, false, "01");
        let mut incomplete = fixture_release("v2", false, false, "02");
        incomplete.assets[0].digest = None;
        let available = select(vec![correct, incomplete], false).unwrap().unwrap();
        assert_eq!(available.tag, "v1");
        assert!(available.notes.contains("versão mais recente"));
    }

    #[test]
    fn repairs_selection_only_after_verifying_the_recorded_installation() {
        let dir = tempfile::tempdir().unwrap();
        let stop = AtomicBool::new(false);
        let (release, worker) = served(bundle(None, ""), 42);
        let installed = install(dir.path(), &release, &stop, |_,_|()).unwrap();
        worker.join().unwrap();
        fs::write(dir.path().join("active.json"), b"{").unwrap();
        assert!(selected(dir.path()).is_err());
        assert_eq!(recover_selection(dir.path(), &stop).unwrap().dir, installed.dir);
        fs::remove_file(game_path(dir.path(), &installed).join("GameAssembly.dll")).unwrap();
        assert!(recover_selection(dir.path(), &stop).is_err());
        assert!(unity_player_ready(&game_path(dir.path(), &installed)).is_err());
    }

    #[test]
    fn same_intact_asset_does_not_duplicate_payload() {
        let dir = tempfile::tempdir().unwrap();
        let stop = AtomicBool::new(false);
        let (release, worker) = served(bundle(None, ""), 42);
        let installed = install(dir.path(), &release, &stop, |_,_|()).unwrap();
        worker.join().unwrap();
        assert_eq!(install(dir.path(), &release, &stop, |_,_|()).unwrap().dir, installed.dir);
        assert_eq!(fs::read_dir(dir.path().join("versions")).unwrap().count(), 1);
    }

    #[test]
    fn cleanup_preserves_last_version_unmanaged_and_in_use() {
        let root = tempfile::tempdir().unwrap();
        let stop = AtomicBool::new(false);
        let mut installed = Vec::new();
        for id in 11..17 {
            let (release, worker) = served(bundle(None, ""), id);
            installed.push(install(root.path(), &release, &stop, |_,_|{}).unwrap());
            worker.join().unwrap();
        }
        let edited = game_path(root.path(), &installed[0]);
        let running = game_path(root.path(), &installed[1]);
        fs::write(edited.join("my-mod"), b"do not delete").unwrap();
        let plan = plan_cleanup(root.path(), &stop).unwrap();
        assert_eq!(plan.count(), 3);
        assert!(plan.bytes() > 0);
        assert_eq!(apply_cleanup(root.path(), &plan, &stop, |p| Ok(p == running), || true).unwrap(), 2);
        assert!(edited.join("my-mod").is_file());
        assert!(running.is_dir());
        assert!(game_path(root.path(), &installed[4]).is_dir());
        assert_eq!(selected(root.path()).unwrap().unwrap().id, 16);
    }

}
