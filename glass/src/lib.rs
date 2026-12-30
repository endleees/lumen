//! Lumen's Windows bridge to the rf-glass renderer.
//!
//! The caller owns both HWNDs. Only the backdrop gets a DirectComposition
//! surface. The WPF content window stays above it and out of its own reflection.

use rf_glass::{CaptureMode, GlassOptions, GlassState, LensSpec, LookParams};
use std::panic::catch_unwind;

#[link(name = "user32")]
unsafe extern "system" {
    fn GetWindowThreadProcessId(hwnd: isize, process_id: *mut u32) -> u32;
}

fn own_window(hwnd: isize) -> bool {
    if hwnd == 0 {
        return false;
    }
    let mut pid = 0;
    // SAFETY: user32 validates the opaque HWND, and pid is a writable DWORD.
    let thread = unsafe { GetWindowThreadProcessId(hwnd, &mut pid) };
    thread != 0 && pid == std::process::id()
}

fn options(dark: i32, radius: f32) -> GlassOptions {
    GlassOptions {
        radius_px: Some(radius),
        cut_corners: true,
        shape: None,
        ..GlassOptions::window(dark != 0)
    }
}

/// Radius is in device pixels. A successful attach may still be starting.
#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_attach(hwnd: isize, dark: i32, radius: f32) -> i32 {
    catch_unwind(|| {
        i32::from(own_window(hwnd) && rf_glass::attach_with(hwnd, options(dark, radius)))
    })
    .unwrap_or(0)
}

/// The four optical settings use rf-glass's native 0–100 scale.
#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_set(
    hwnd: isize,
    dark: i32,
    radius: f32,
    frost: f32,
    tint: f32,
    refraction: f32,
    saturation: f32,
) {
    let _ = catch_unwind(|| {
        rf_glass::set_look(LookParams {
            frost,
            tint,
            refraction,
            saturation,
        });
        rf_glass::set_options(hwnd, options(dark, radius));
    });
}

#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_selection(
    hwnd: isize,
    key: i32,
    x: f32,
    y: f32,
    width: f32,
    height: f32,
    clip_x: f32,
    clip_y: f32,
    clip_width: f32,
    clip_height: f32,
    radius: f32,
    animate: i32,
) {
    let _ = catch_unwind(|| {
        let selection = (key > 0).then_some(LensSpec {
            key: key as u64,
            rect: [x, y, width, height],
            clip: [clip_x, clip_y, clip_width, clip_height],
            radius,
        });
        rf_glass::set_lens(hwnd, 0, selection, animate != 0);
    });
}

#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_state(hwnd: isize) -> i32 {
    catch_unwind(|| match rf_glass::state(hwnd) {
        GlassState::Off => 0,
        GlassState::Starting => 1,
        GlassState::Running => 2,
        GlassState::Failed(_) => 3,
    })
    .unwrap_or(3)
}

#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_detach(hwnd: isize) {
    let _ = catch_unwind(|| {
        if hwnd != 0 && rf_glass::state(hwnd) != GlassState::Off {
            rf_glass::detach(hwnd);
        }
    });
}

#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_shown(hwnd: isize) {
    let _ = catch_unwind(|| rf_glass::shown(hwnd));
}

/// Register the Lumen content window before attachment. Unregister it before
/// destroying the window. Session mode changes only the renderer's own view.
#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_content(hwnd: isize, on: i32) {
    let _ = catch_unwind(|| {
        if own_window(hwnd) {
            rf_glass::exclude_from_capture(hwnd, on != 0);
        }
    });
}

#[unsafe(no_mangle)]
pub extern "C" fn lumen_glass_mode() -> i32 {
    catch_unwind(|| match rf_glass::capture_mode() {
        CaptureMode::Off => 0,
        CaptureMode::Session => 1,
        CaptureMode::Affinity => 2,
    })
    .unwrap_or(0)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn invalid_handle_cannot_start_the_engine() {
        assert_eq!(lumen_glass_attach(0, 1, 16.0), 0);
        assert_eq!(lumen_glass_state(0), 0);
        assert_eq!(lumen_glass_mode(), 0);
    }

    #[test]
    fn synthetic_backdrop_uses_the_real_renderer_without_a_window() {
        let mut pixels = Vec::with_capacity(256 * 192 * 4);
        for y in 0..192 {
            for x in 0..256 {
                let stripe = if x % 24 < 12 { 220 } else { 40 };
                pixels.extend_from_slice(&[x as u8, stripe, y as u8, 255]);
            }
        }
        let render = |dark| {
            rf_glass::render_offscreen(&pixels, 256, 192, (32, 32, 192, 128), 18.0, 1.0, dark)
                .expect("render synthetic glass")
        };
        let dark = render(true);
        let light = render(false);
        let center = 4 * (64 * 192 + 96);
        assert_eq!(dark.len(), 192 * 128 * 4);
        assert_eq!(light.len(), dark.len());
        assert_eq!(dark[3], 0);
        assert_eq!(dark[center + 3], 255);
        assert_ne!(dark[center..center + 3], light[center..center + 3]);
        assert_eq!(lumen_glass_mode(), 0);
    }
}
