#![cfg(feature = "desktop")]

use slint::platform::software_renderer::{MinimalSoftwareWindow, RepaintBufferType};
use slint::platform::{Platform, PointerEventButton, WindowAdapter, WindowEvent};
use slint::{ComponentHandle, LogicalPosition, PhysicalSize, Rgb8Pixel};
use std::{cell::Cell, rc::Rc};

slint::include_modules!();

struct Offscreen(Rc<MinimalSoftwareWindow>);

impl Platform for Offscreen {
    fn create_window_adapter(&self) -> Result<Rc<dyn WindowAdapter>, slint::PlatformError> {
        Ok(self.0.clone())
    }
}

fn click(ui: &MirageWindow, x: f32, y: f32) {
    let position = LogicalPosition::new(x, y);
    let button = PointerEventButton::Left;
    ui.window()
        .dispatch_event(WindowEvent::PointerMoved { position });
    ui.window()
        .dispatch_event(WindowEvent::PointerPressed { position, button });
    ui.window()
        .dispatch_event(WindowEvent::PointerReleased { position, button });
    slint::platform::update_timers_and_animations();
}

fn render(window: &MinimalSoftwareWindow, width: usize, height: usize, name: &str) {
    let mut pixels = vec![Rgb8Pixel::default(); width * height];
    assert!(window.draw_if_needed(|renderer| {
        renderer.render(&mut pixels, width);
    }));
    assert!(pixels.iter().any(|px| px.r > 190 && px.g > 180));
    if let Some(path) = std::env::var_os("MIRAGE_UI_PREVIEW_DIR") {
        use std::io::Write;
        let path = std::path::PathBuf::from(path);
        std::fs::create_dir_all(&path).unwrap();
        let mut out = std::io::BufWriter::new(
            std::fs::File::create(path.join(format!("{name}.ppm"))).unwrap(),
        );
        write!(out, "P6\n{width} {height}\n255\n").unwrap();
        let rgb: Vec<u8> = pixels.iter().flat_map(|px| [px.r, px.g, px.b]).collect();
        out.write_all(&rgb).unwrap();
        out.flush().unwrap();
    }
}

#[test]
fn home_downloads_and_settings_render_and_route_actions() {
    let window = MinimalSoftwareWindow::new(RepaintBufferType::NewBuffer);
    slint::platform::set_platform(Box::new(Offscreen(window.clone()))).unwrap();
    let ui = MirageWindow::new().unwrap();
    window.set_size(PhysicalSize::new(1180, 820));
    ui.set_status_text("Catálogo atualizado.".into());
    ui.set_installed_label("Não instalado".into());
    ui.set_release_label("v0.2.0   •   420 MB".into());
    ui.set_release_notes("Ajustes de jogabilidade e iluminação em Mirage.".into());
    ui.set_folder_entry("C:\\Games\\Mirage".into());
    ui.set_can_install(false);
    ui.set_storage_label("24.5 GiB livres".into());
    ui.set_activity_text("Catálogo atualizado.\n\nArquivos verificados.".into());
    ui.set_stage_label("PRONTO / AGUARDANDO AÇÃO".into());
    ui.set_open_preflight_label("Arquivos prontos".into());
    ui.set_open_preflight_detail("Unity Relay conecta ao entrar em uma sala.".into());
    ui.set_protected_preflight_label("Pacote protegido pendente".into());
    ui.set_protected_preflight_detail("Use o pacote protegido oficial.".into());
    let open_play_count = Rc::new(Cell::new(0));
    let c = open_play_count.clone();
    ui.on_play_open(move || c.set(c.get() + 1));
    let protected_play_count = Rc::new(Cell::new(0));
    let c = protected_play_count.clone();
    ui.on_play_protected(move || c.set(c.get() + 1));
    let count = Rc::new(Cell::new(0));
    let called = count.clone();
    ui.on_install_game(move || called.set(called.get() + 1));
    ui.show().unwrap();
    render(&window, 1180, 820, "mirage-home");
    ui.set_can_play(true);
    for y in (300..560).step_by(5) { click(&ui, 980., y as f32); }
    assert_eq!(protected_play_count.get(), 0);
    assert_eq!(open_play_count.get(), 0);
    ui.set_protected_preflight_label("Arquivos prontos; sessão não confirmada".into());
    ui.set_can_protected(true);
    for y in (300..560).step_by(5) {
        click(&ui, 980., y as f32);
        if protected_play_count.get() > 0 { break; }
    }
    assert_eq!(protected_play_count.get(), 1);
    assert_eq!(open_play_count.get(), 0);
    ui.set_can_protected(false);
    ui.set_can_play(false);
    for (page, name) in [(1, "mirage-downloads"), (2, "mirage-settings"), (3, "mirage-about"), (4, "mirage-activity")] {
        ui.set_page(page);
        render(&window, 1180, 820, name);
    }
    ui.set_page(1);
    ui.set_can_install(true);
    // Click each point only until the install action has fired.
    for y in (200..620).step_by(5) {
        click(&ui, 265., y as f32);
        if count.get() > 0 {
            break;
        }
    }
    assert_eq!(count.get(), 1);
    ui.set_can_install(false);
    for y in (200..620).step_by(5) {
        click(&ui, 265., y as f32);
    }
    assert_eq!(count.get(), 1);
    window.set_size(PhysicalSize::new(880, 700));
    ui.set_page(0);
    render(&window, 880, 700, "mirage-home-compact");
    ui.set_page(2);
    render(&window, 880, 700, "mirage-settings-compact");
}
