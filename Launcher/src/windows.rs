//! Minimal native Windows frontend; std::process owns process creation.
use crate::launch::{self, MatchPool};
use std::{
    cell::RefCell,
    ffi::c_void,
    io,
    path::PathBuf,
    process::Child,
    ptr::{null, null_mut},
};

type Hwnd = *mut c_void;
type Handle = *mut c_void;
type WndProc = unsafe extern "system" fn(Hwnd, u32, usize, isize) -> isize;

#[repr(C)]
struct WindowClass {
    style: u32,
    wnd_proc: Option<WndProc>,
    class_extra: i32,
    window_extra: i32,
    instance: Handle,
    icon: Handle,
    cursor: Handle,
    background: Handle,
    menu_name: *const u16,
    class_name: *const u16,
}

#[repr(C)]
struct Message {
    window: Hwnd,
    kind: u32,
    wparam: usize,
    lparam: isize,
    time: u32,
    point_x: i32,
    point_y: i32,
    private: u32,
}

#[link(name = "kernel32")]
extern "system" {
    fn GetModuleHandleW(name: *const u16) -> Handle;
}

#[link(name = "gdi32")]
extern "system" {
    fn GetStockObject(index: i32) -> Handle;
}

#[link(name = "user32")]
extern "system" {
    fn LoadCursorW(instance: Handle, name: *const u16) -> Handle;
    fn RegisterClassW(class_info: *const WindowClass) -> u16;
    fn CreateWindowExW(
        ex_style: u32,
        class: *const u16,
        title: *const u16,
        style: u32,
        x: i32,
        y: i32,
        width: i32,
        height: i32,
        parent: Hwnd,
        menu: Handle,
        instance: Handle,
        param: *mut c_void,
    ) -> Hwnd;
    fn DefWindowProcW(window: Hwnd, kind: u32, wparam: usize, lparam: isize) -> isize;
    fn DestroyWindow(window: Hwnd) -> i32;
    fn GetMessageW(msg: *mut Message, window: Hwnd, min: u32, max: u32) -> i32;
    fn DispatchMessageW(msg: *const Message) -> isize;
    fn TranslateMessage(msg: *const Message) -> i32;
    fn IsDialogMessageW(window: Hwnd, msg: *mut Message) -> i32;
    fn MessageBoxW(window: Hwnd, text: *const u16, caption: *const u16, t: u32) -> i32;
    fn PostQuitMessage(code: i32);
    fn SendMessageW(window: Hwnd, msg: u32, wparam: usize, lparam: isize) -> isize;
    fn SetTimer(window: Hwnd, id: usize, interval: u32, proc: *const c_void) -> usize;
    fn KillTimer(window: Hwnd, id: usize) -> i32;
    fn SetFocus(window: Hwnd) -> Hwnd;
    fn SetWindowTextW(window: Hwnd, text: *const u16) -> i32;
    fn EnableWindow(window: Hwnd, enable: i32) -> i32;
    fn ShowWindow(window: Hwnd, cmd: i32) -> i32;
}

const CW_USEDEFAULT: i32 = i32::MIN;
const WS_TOP_LEVEL: u32 = 0x00CA_0000; // caption, system menu, minimize box
const WS_CHILD_VISIBLE: u32 = 0x5000_0000;
const WS_TABSTOP: u32 = 0x0001_0000;
const WM_DESTROY: u32 = 0x0002;
const WM_SETFONT: u32 = 0x0030;
const WM_COMMAND: u32 = 0x0111;
const WM_TIMER: u32 = 0x0113;
const OPEN: usize = 11;
const PROTECTED: usize = 12;
const POLL: usize = 1;

struct WindowState {
    root: PathBuf,
    open_button: Hwnd,
    protected_button: Hwnd,
    status_label: Hwnd,
    active: Option<(Child, MatchPool)>,
}

thread_local! {
    static APP: RefCell<Option<WindowState>> = const { RefCell::new(None) };
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}

impl WindowState {
    fn status(&self, value: &str) {
        unsafe { SetWindowTextW(self.status_label, wide(value).as_ptr()) };
    }

    fn busy(&self, busy: bool) {
        unsafe {
            EnableWindow(self.open_button, i32::from(!busy));
            EnableWindow(self.protected_button, i32::from(!busy));
        }
    }

    fn start(&mut self, pool: MatchPool) {
        if self.active.is_some() {
            return;
        }
        match launch::prepare(&self.root, pool).and_then(|mut cmd| {
            cmd.spawn()
                .map_err(|err| format!("Falha ao iniciar: {err}"))
        }) {
            Ok(child) => {
                self.active = Some((child, pool));
                self.busy(true);
                self.status(match pool {
                    MatchPool::Open => "Jogo iniciado. A fila aberta fica disponível no menu.",
                    MatchPool::Protected => {
                        "Inicializador EAC aberto. A confirmação acontece no servidor."
                    }
                });
            }
            Err(err) => self.status(&err),
        }
    }

    fn poll(&mut self) {
        let Some((child, pool)) = self.active.as_mut() else {
            return;
        };
        let message = match child.try_wait() {
            Ok(None) => return,
            Ok(Some(exit)) if exit.success() => match pool {
                MatchPool::Open => "O jogo foi encerrado.".into(),
                MatchPool::Protected => "O inicializador EAC foi encerrado. Confira o jogo.".into(),
            },
            Ok(Some(exit)) => {
                let kind = match pool {
                    MatchPool::Open => "O jogo",
                    MatchPool::Protected => "O inicializador EAC",
                };
                format!("{kind} foi encerrado com erro ({exit}).")
            }
            Err(err) => format!("Não consegui verificar o processo: {err}"),
        };
        self.active = None;
        self.busy(false);
        self.status(&message);
    }
}

unsafe extern "system" fn window_proc(hwnd: Hwnd, msg: u32, wparam: usize, lparam: isize) -> isize {
    match msg {
        WM_DESTROY => {
            KillTimer(hwnd, POLL);
            PostQuitMessage(0);
            0
        }
        WM_TIMER if wparam == POLL => {
            APP.with(|app| {
                if let Ok(mut state) = app.try_borrow_mut() {
                    if let Some(state) = state.as_mut() {
                        state.poll();
                    }
                }
            });
            0
        }
        WM_COMMAND if lparam != 0 && wparam >> 16 == 0 => {
            let pool = match wparam & 0xffff {
                OPEN => MatchPool::Open,
                PROTECTED => MatchPool::Protected,
                _ => return DefWindowProcW(hwnd, msg, wparam, lparam),
            };
            APP.with(|app| {
                if let Ok(mut state) = app.try_borrow_mut() {
                    if let Some(state) = state.as_mut() {
                        state.start(pool);
                    }
                }
            });
            0
        }
        _ => DefWindowProcW(hwnd, msg, wparam, lparam),
    }
}

fn create_control(
    hwnd: Hwnd,
    class: &str,
    caption: &str,
    id: Option<usize>,
    rect: [i32; 4],
    instance: Handle,
) -> io::Result<Hwnd> {
    let [x, y, width, height] = rect;
    let style = WS_CHILD_VISIBLE | if id.is_some() { WS_TABSTOP } else { 0 };
    let control = unsafe {
        CreateWindowExW(
            0,
            wide(class).as_ptr(),
            wide(caption).as_ptr(),
            style,
            x,
            y,
            width,
            height,
            hwnd,
            id.unwrap_or(0) as Handle,
            instance,
            null_mut(),
        )
    };
    if control.is_null() {
        Err(io::Error::last_os_error())
    } else {
        unsafe { SendMessageW(control, WM_SETFONT, GetStockObject(17) as usize, 1) };
        Ok(control)
    }
}

fn window(root: PathBuf) -> io::Result<()> {
    let instance = unsafe { GetModuleHandleW(null()) };
    if instance.is_null() {
        return Err(io::Error::last_os_error());
    }
    let class_name = wide("MirageRustLauncher");
    let class = WindowClass {
        style: 0,
        wnd_proc: Some(window_proc),
        class_extra: 0,
        window_extra: 0,
        instance,
        icon: null_mut(),
        cursor: unsafe { LoadCursorW(null_mut(), 32512usize as *const u16) },
        background: 16usize as Handle, // COLOR_BTNFACE + 1
        menu_name: null(),
        class_name: class_name.as_ptr(),
    };
    if unsafe { RegisterClassW(&class) } == 0 {
        return Err(io::Error::last_os_error());
    }
    let hwnd = unsafe {
        CreateWindowExW(
            0,
            class_name.as_ptr(),
            wide("Mirage | Launcher").as_ptr(),
            WS_TOP_LEVEL,
            CW_USEDEFAULT,
            CW_USEDEFAULT,
            520,
            280,
            null_mut(),
            null_mut(),
            instance,
            null_mut(),
        )
    };
    if hwnd.is_null() {
        return Err(io::Error::last_os_error());
    }

    let result = (|| {
        create_control(
            hwnd,
            "STATIC",
            "MIRAGE  /  JOGAR ONLINE",
            None,
            [20, 20, 450, 20],
            instance,
        )?;
        let open_button = create_control(
            hwnd,
            "BUTTON",
            "Crossplay aberto",
            Some(OPEN),
            [20, 50, 220, 38],
            instance,
        )?;
        let protected_button = create_control(
            hwnd,
            "BUTTON",
            "Somente protegidos (EAC)",
            Some(PROTECTED),
            [252, 50, 220, 38],
            instance,
        )?;
        create_control(
            hwnd,
            "STATIC",
            "Aberto: joga com todas as plataformas.\r\nProtegido: o servidor precisa validar o EAC de cada jogador.\r\nO treino offline continua disponível no menu do jogo.",
            None,
            [20, 104, 460, 62],
            instance,
        )?;
        let status_label = create_control(
            hwnd,
            "STATIC",
            "Escolha como quer abrir o jogo.",
            None,
            [20, 183, 460, 50],
            instance,
        )?;
        if unsafe { SetTimer(hwnd, POLL, 500, null()) } == 0 {
            return Err(io::Error::last_os_error());
        }
        APP.with(|app| {
            app.replace(Some(WindowState {
                root,
                open_button,
                protected_button,
                status_label,
                active: None,
            }));
        });
        unsafe {
            ShowWindow(hwnd, 5);
            SetFocus(open_button);
        }
        let mut message = Message {
            window: null_mut(),
            kind: 0,
            wparam: 0,
            lparam: 0,
            time: 0,
            point_x: 0,
            point_y: 0,
            private: 0,
        };
        loop {
            let result = unsafe { GetMessageW(&mut message, null_mut(), 0, 0) };
            match result {
                -1 => return Err(io::Error::last_os_error()),
                0 => return Ok(()),
                _ => unsafe {
                    if IsDialogMessageW(hwnd, &mut message) == 0 {
                        TranslateMessage(&message);
                        DispatchMessageW(&message);
                    }
                },
            }
        }
    })();
    if result.is_err() {
        unsafe { DestroyWindow(hwnd) };
    }
    result
}

pub fn run() {
    let result = std::env::current_exe()
        .and_then(|exe| {
            exe.parent()
                .map(PathBuf::from)
                .ok_or_else(|| io::Error::new(io::ErrorKind::NotFound, "pasta do launcher ausente"))
        })
        .and_then(window);
    if let Err(err) = result {
        unsafe {
            MessageBoxW(
                null_mut(),
                wide(&format!("Não consegui abrir o launcher: {err}")).as_ptr(),
                wide("Mirage | Launcher").as_ptr(),
                0x10,
            )
        };
    }
}
