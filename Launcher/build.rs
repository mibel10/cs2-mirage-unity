fn main() {
    #[cfg(feature = "desktop")]
    slint_build::compile_with_config(
        "ui/launcher.slint",
        slint_build::CompilerConfiguration::new().with_style("fluent".into()),
    )
    .expect("compile Mirage UI");
}
