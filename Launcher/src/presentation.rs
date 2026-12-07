//! Pure presentation policy shared by UI, downloads and regression tests.
use std::process::Command;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum LaunchProfile { Saved, Competitive, Balanced, LowSpec }

impl LaunchProfile {
    pub fn from_index(index: i32) -> Option<Self> {
        match index { 0 => Some(Self::Saved), 1 => Some(Self::Competitive), 2 => Some(Self::Balanced), 3 => Some(Self::LowSpec), _ => None }
    }
    pub fn argument(self) -> Option<&'static str> {
        match self { Self::Saved => None, Self::Competitive => Some("competitive"), Self::Balanced => Some("balanced"), Self::LowSpec => Some("low-spec") }
    }
    pub fn apply(self, command: &mut Command) {
        command.env_remove("MIRAGE_GRAPHICS_PROFILE");
        if let Some(profile) = self.argument() {
            command.arg(format!("--mirage-profile={profile}")).env("MIRAGE_GRAPHICS_PROFILE", profile);
        }
    }
}

pub fn stage(progress: f32, working: bool) -> &'static str {
    if !working { return "PRONTO / AGUARDANDO AÇÃO"; }
    if !progress.is_finite() || progress < 0.01 { "PREPARANDO / CONFERINDO" }
    else if progress < 0.78 { "01 / BAIXANDO PACOTE" }
    else if progress < 0.96 { "02 / EXTRAÇÃO SEGURA · SHA-256 CONFERIDO" }
    else { "03 / CONFIRMAÇÃO DA INSTALAÇÃO" }
}

#[derive(Default)]
pub struct TransferMeter { last_bytes: u64, last_seconds: f64, speed: Option<f64> }

impl TransferMeter {
    pub fn sample(&mut self, received: u64, total: u64, seconds: f64) -> String {
        if seconds.is_finite() && seconds > self.last_seconds && received >= self.last_bytes {
            let elapsed = seconds - self.last_seconds;
            if elapsed >= 0.5 {
                let sample = (received - self.last_bytes) as f64 / elapsed;
                if sample.is_finite() && sample > 0.0 {
                    self.speed = Some(self.speed.map_or(sample, |old| old * 0.65 + sample * 0.35));
                }
                self.last_bytes = received;
                self.last_seconds = seconds;
            }
        }
        let amount = format!("{:.1} / {:.1} MiB", received.min(total) as f64 / 1_048_576.0, total as f64 / 1_048_576.0);
        match self.speed {
            Some(speed) if speed > 0.0 => {
                let remaining = ((total.saturating_sub(received)) as f64 / speed).ceil().min(359_999.0) as u64;
                format!("{amount} · {:.1} MiB/s · restante {}:{:02}", speed / 1_048_576.0, remaining / 60, remaining % 60)
            }
            _ => format!("{amount} · calculando velocidade…"),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn profiles_are_bounded_and_never_invent_protection_flags() {
        assert_eq!(LaunchProfile::from_index(-1), None);
        assert_eq!(LaunchProfile::from_index(4), None);
        for i in 0..4 {
            let mut command = Command::new("fixture.exe");
            LaunchProfile::from_index(i).unwrap().apply(&mut command);
            let args: Vec<_> = command.get_args().map(|a| a.to_string_lossy()).collect();
            assert_eq!(args.len(), usize::from(i != 0));
            assert!(args.iter().all(|a| a.starts_with("--mirage-profile=")));
            assert!(!args.iter().any(|a| a.contains("eac") || a.contains("protected")));
        }
    }
    #[test]
    fn eta_handles_zero_samples_completion_and_bad_clocks() {
        let mut meter = TransferMeter::default();
        assert!(meter.sample(0, 1024, 0.0).contains("calculando"));
        assert!(meter.sample(512, 1024, 1.0).contains("0:01"));
        assert!(meter.sample(1024, 1024, 2.0).contains("0:00"));
        let invalid = TransferMeter::default().sample(0, 0, f64::NAN);
        assert!(!invalid.contains("NaN") && !invalid.contains("inf"));
    }
    #[test]
    fn stages_match_installer_boundaries() {
        assert!(stage(0.4, true).starts_with("01"));
        assert!(stage(0.8, true).starts_with("02"));
        assert!(stage(0.99, true).starts_with("03"));
        assert!(stage(1.0, false).starts_with("PRONTO"));
    }
}
