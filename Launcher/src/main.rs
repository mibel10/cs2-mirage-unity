#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]

#[cfg(feature = "desktop")]
mod desktop;
#[cfg(any(test, all(feature = "desktop", windows)))]
mod launch;
#[cfg(any(feature = "desktop", test))]
mod store;
#[cfg(any(feature = "desktop", test))]
mod presentation;

#[cfg(feature = "desktop")]
fn main() -> anyhow::Result<()> {
    desktop::run()
}

#[cfg(not(feature = "desktop"))]
fn main() {}
