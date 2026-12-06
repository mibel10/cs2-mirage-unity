#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg(any(windows, test))]
mod launch;
#[cfg(windows)]
mod windows;

#[cfg(windows)]
fn main() {
    windows::run();
}

#[cfg(not(windows))]
fn main() {
    eprintln!("Esta versão do launcher Mirage é para Windows x64.");
}
