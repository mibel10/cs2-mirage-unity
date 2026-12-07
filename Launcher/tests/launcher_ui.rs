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

fn click_button(ui: &MirageWindow, label: &str) {
    // Slint is pinned to 1.15.1. Keep its internal item-query API confined to this
    // test; deliver real pointer events instead of bypassing enabled/click routing.
    use slint::private_unstable_api::re_exports::{AccessibleRole, AccessibleStringProperty, WindowInner};
    let mut pending = vec![WindowInner::from_pub(ui.window()).window_item_rc().unwrap()];
    let mut positions = Vec::new();
    while let Some(item) = pending.pop() {
        if let Some(child) = item.first_child() { pending.push(child); }
        if let Some(sibling) = item.next_sibling() { pending.push(sibling); }
        if item.accessible_role() == AccessibleRole::Button && item.is_visible() &&
            item.accessible_string_property(AccessibleStringProperty::Label).as_deref() == Some(label) {
            let rect = item.geometry();
            assert!(rect.size.width > 0.0 && rect.size.height > 0.0, "button {label:?} must have a clickable area");
            let center = item.map_to_window(rect.center());
            positions.push(LogicalPosition::new(center.x, center.y));
        }
    }
    assert_eq!(positions.len(), 1, "expected one visible button {label:?}");
    let position = positions[0];
    let size = ui.window().size();
    let scale = ui.window().scale_factor();
    assert!(position.x >= 0.0 && position.y >= 0.0 &&
        position.x < size.width as f32 / scale && position.y < size.height as f32 / scale,
        "button {label:?} must be inside the window");
    click(ui, position.x, position.y);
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
    ui.set_release_label("v0.3.0   •   420 MB".into());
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
    let eac_folder_count = Rc::new(Cell::new(0));
    let called = eac_folder_count.clone();
    ui.on_open_eac_folder(move || called.set(called.get() + 1));
    ui.show().unwrap();
    for (width, height, scale) in [(1180, 820, 1.0), (880, 700, 1.0), (1760, 1400, 2.0)] {
        ui.window().dispatch_event(WindowEvent::ScaleFactorChanged { scale_factor: scale });
        window.set_size(PhysicalSize::new(width, height));
        ui.set_page(0);
        ui.set_show_eac_folder(false);
        ui.set_protected_preflight_label("Pacote protegido pendente".into());
        ui.set_can_play(true);
        ui.set_can_protected(false);
        render(&window, width as usize, height as usize, &format!("mirage-home-{width}-{scale}dpi"));
        let open_before = open_play_count.get();
        let protected_before = protected_play_count.get();
        click_button(&ui, "ABRIR COM EAC");
        assert_eq!(protected_play_count.get(), protected_before, "disabled EAC must not launch");
        assert_eq!(open_play_count.get(), open_before, "disabled EAC must not fall back to open play");
        click_button(&ui, "JOGAR ABERTO");
        assert_eq!(open_play_count.get(), open_before + 1);
        assert_eq!(protected_play_count.get(), protected_before);

        ui.set_protected_preflight_label("Arquivos prontos; sessão não confirmada".into());
        ui.set_can_protected(true);
        ui.set_show_eac_folder(true);
        render(&window, width as usize, height as usize, &format!("mirage-eac-{width}-{scale}dpi"));
        click_button(&ui, "ABRIR COM EAC");
        assert_eq!(protected_play_count.get(), protected_before + 1, "one EAC click must launch once");
        assert_eq!(open_play_count.get(), open_before + 1, "EAC must not route to open play");
        let folders_before = eac_folder_count.get();
        click_button(&ui, "Pasta EAC");
        assert_eq!(eac_folder_count.get(), folders_before + 1);
        assert_eq!(protected_play_count.get(), protected_before + 1, "opening the EAC folder must not launch");

        ui.set_can_play(false);
        ui.set_can_protected(false);
        click_button(&ui, "JOGAR ABERTO");
        click_button(&ui, "ABRIR COM EAC");
        assert_eq!(open_play_count.get(), open_before + 1);
        assert_eq!(protected_play_count.get(), protected_before + 1);
    }
    ui.window().dispatch_event(WindowEvent::ScaleFactorChanged { scale_factor: 1.0 });
    window.set_size(PhysicalSize::new(1180, 820));
    for (page, name) in [(1, "mirage-downloads"), (2, "mirage-settings"), (3, "mirage-about"), (4, "mirage-activity")] {
        ui.set_page(page);
        render(&window, 1180, 820, name);
    }
    ui.set_page(1);
    ui.set_can_install(true);
    render(&window, 1180, 820, "mirage-downloads-ready");
    click_button(&ui, "Instalar");
    assert_eq!(count.get(), 1);
    ui.set_can_install(false);
    click_button(&ui, "Instalar");
    assert_eq!(count.get(), 1);
    window.set_size(PhysicalSize::new(880, 700));
    ui.set_page(0);
    render(&window, 880, 700, "mirage-home-compact");
    ui.set_page(2);
    render(&window, 880, 700, "mirage-settings-compact");
}
