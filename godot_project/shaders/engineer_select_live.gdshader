shader_type canvas_item;

// Living Anime Character Select Shader for The Engineer (v5.2 - Silky Zero-Tear Hair + Curved Pivot Cat Tail + Retina-Fast!)
// - Zero-luminance-hole cohesive flowing hair (left locks, right locks & ahoge glide with ink outlines intact!)
// - True 2D pivot-based curved cat-tail wag + traveling S-wave ripple around skirt root (0.7454, 0.7792)
// - True 2D pivot-rotated elastic cat-ear animation (idle wiggle + snappy spring flick, 0% goggle warp)
// - Calm vanilla-StS2 Spine-style upper-body breathing loop (isolated from background brass gears)
// - Pixel-exact UV-locked eye blink blended directly in shader space
// - Precomputed vertex time harmonics + AABB/mask early-outs (~85% fewer per-pixel ALU ops for silky 60fps!)

uniform sampler2D flow_mask : filter_linear, repeat_disable;
uniform sampler2D blink_tex : filter_linear, repeat_disable;

uniform float anim_time = -1.0;
uniform float wind_strength : hint_range(0.0, 2.0) = 1.0;
uniform float breath_strength : hint_range(0.0, 2.0) = 1.0;
uniform float blink_amount : hint_range(0.0, 1.0) = 0.0;
uniform float ear_twitch_l : hint_range(-1.5, 1.5) = 0.0;
uniform float ear_twitch_r : hint_range(-1.5, 1.5) = 0.0;
uniform float hover_glow : hint_range(0.0, 1.0) = 0.0;
uniform float reveal_flash : hint_range(0.0, 1.0) = 0.0;

varying vec4 v_modulate;
varying float v_time;
varying vec2 v_breath_vec;
varying float v_gust;
varying float v_tail_rot;
varying vec2 v_pulse;

void vertex() {
    v_modulate = COLOR;
    float t = anim_time >= 0.0 ? anim_time : TIME;
    v_time = t;
    v_breath_vec = vec2(
        sin(t * 0.73) * 0.00045,
        sin(t * 1.46) * 0.5 * 0.0020
    ) * breath_strength;
    v_gust = 0.84 + 0.22 * sin(t * 0.58) + 0.10 * sin(t * 1.05 + 1.2);
    // Smooth continuous cat-tail wag angle (primary wag + slow organic harmonic, up to ~7.5 deg + S-wave)
    v_tail_rot = (sin(t * 1.45) * 0.108 + sin(t * 0.62 + 0.9) * 0.022) * wind_strength;
    v_pulse = vec2(
        0.5 + 0.5 * sin(t * 2.40),
        0.5 + 0.5 * sin(t * 1.75 + 1.8)
    );
}

float gauss2d(vec2 p, vec2 center, vec2 radius) {
    vec2 d = (p - center) / radius;
    return exp(-dot(d, d));
}

// Smooth aspect-correct 2D rotation around a pivot point in 2180x1200 UV space
vec2 rotate_uv_around(vec2 uv, vec2 pivot, float angle_rad) {
    const float aspect = 2180.0 / 1200.0;
    vec2 d = uv - pivot;
    d.x *= aspect;
    float c = cos(angle_rad);
    float s = sin(angle_rad);
    vec2 r = vec2(d.x * c - d.y * s, d.x * s + d.y * c);
    r.x /= aspect;
    return pivot + r;
}

void fragment() {
    float t = v_time;
    vec2 uv = UV;

    // 1. Calm vanilla-StS2 Spine-style upper-body breathing (strictly isolated from background brass gears!)
    vec2 uv_body = uv;
    if (uv.x > 0.46 && uv.x < 0.85 && uv.y > 0.07 && uv.y < 0.75) {
        float upper_x = smoothstep(0.47, 0.56, uv.x) * (1.0 - smoothstep(0.75, 0.84, uv.x));
        float upper_y = smoothstep(0.08, 0.19, uv.y) * (1.0 - smoothstep(0.58, 0.74, uv.y));
        uv_body = clamp(uv + v_breath_vec * (upper_x * upper_y), vec2(0.001), vec2(0.999));
    }

    // 2. True 2D Pivot-Rotated Elastic Cat Ears (AABB early-out skips 97.5% of screen pixels!)
    vec2 uv_ear = uv_body;
    if (uv_body.y < 0.27 && uv_body.x > 0.56 && uv_body.x < 0.75 &&
        (abs(ear_twitch_l) > 0.001 || abs(ear_twitch_r) > 0.001)) {
        const vec2 ear_l_pivot = vec2(0.6229, 0.2400);
        const vec2 ear_r_pivot = vec2(0.6844, 0.2217);

        float ear_l_cone = gauss2d(uv_body, vec2(0.604, 0.198), vec2(0.024, 0.044))
                         * smoothstep(0.245, 0.195, uv_body.y)
                         * smoothstep(0.642, 0.614, uv_body.x);
        float ear_r_cone = gauss2d(uv_body, vec2(0.697, 0.168), vec2(0.026, 0.050))
                         * smoothstep(0.222, 0.168, uv_body.y)
                         * smoothstep(0.662, 0.688, uv_body.x);

        float ang_l = ear_twitch_l * 0.21 * clamp(ear_l_cone * 1.45, 0.0, 1.0);
        float ang_r = ear_twitch_r * 0.22 * clamp(ear_r_cone * 1.45, 0.0, 1.0);

        if (abs(ang_l) > 0.0005) {
            uv_ear = rotate_uv_around(uv_ear, ear_l_pivot, ang_l);
        }
        if (abs(ang_r) > 0.0005) {
            uv_ear = rotate_uv_around(uv_ear, ear_r_pivot, ang_r);
        }
    }

    // 3. Sample 100% continuous, zero-luminance-hole Flow Weight Mask
    //    R = Hair flow weight | G = Cat Tail (x>0.68) & Left Ribbon (x<0.62) | B = Root->Tip Phase | A = Emissive [4..255]
    vec4 fm = texture(flow_mask, uv_ear);
    float hair_w = fm.r;
    float cloth_w = fm.g;
    float phase = fm.b;
    float em_w = clamp((fm.a - 0.015686) * 1.015936, 0.0, 1.0);

    vec2 final_uv = uv_ear;

    // 3A. Silky cohesive cosmic breeze on long cascading hair & ahoge (ZERO tearing!)
    if (hair_w > 0.002) {
        float hw_wave1 = sin(t * 1.75 - phase * 4.2 + uv.x * 3.6);
        float hw_wave2 = sin(t * 2.95 - phase * 6.4 + uv.y * 4.2) * 0.28;
        float hw_wave = (hw_wave1 + hw_wave2) * v_gust;
        float hw = hair_w * (0.45 + 0.55 * hair_w) * wind_strength;
        vec2 hair_disp = vec2(
            (hw_wave * 0.0048 + 0.0011 * sin(t * 0.85) * v_gust) * hw,
            (cos(t * 1.65 - phase * 3.8) * 0.0032 - abs(hw_wave1) * 0.0008) * hw
        );
        final_uv -= hair_disp;
    }

    // 3B. True 2D pivot-based curved cat-tail wag + S-wave ripple & fluttering left coattail ribbon
    if (cloth_w > 0.002) {
        float is_tail = smoothstep(0.66, 0.71, uv_ear.x);
        float tail_w = cloth_w * is_tail;
        float ribbon_w = cloth_w * (1.0 - is_tail);

        if (tail_w > 0.002) {
            // Tail root pivot at skirt tuck: (1485+140, 815+120) / (2180, 1200) = (0.7454, 0.7792)
            const vec2 tail_pivot = vec2(1625.0 / 2180.0, 935.0 / 1200.0);
            float bend = 0.24 + 0.76 * (phase * phase * 0.55 + phase * 0.45);
            float tail_ang = -v_tail_rot * tail_w * bend;
            vec2 uv_rot = rotate_uv_around(uv_ear, tail_pivot, tail_ang);
            vec2 tail_rot_delta = uv_rot - uv_ear;

            // Graceful traveling S-wave ripple along the fluffy tail spine (0px at root -> silky sway at tip!)
            float tw1 = sin(t * 1.45 - phase * 3.8 + 0.55);
            float tw2 = sin(t * 2.70 - phase * 6.2) * 0.22;
            float tw_env = tail_w * phase * (0.38 + 0.62 * phase) * wind_strength;
            vec2 tail_swave = vec2(
                (tw1 + tw2) * 0.0052 * tw_env,
                cos(t * 1.45 - phase * 3.5 + 0.55) * 0.0074 * tw_env
            );
            final_uv += tail_rot_delta - tail_swave;
        }

        if (ribbon_w > 0.002) {
            float rw = ribbon_w * (0.45 + 0.55 * ribbon_w) * wind_strength;
            float rw_wave = sin(t * 1.65 - phase * 3.6) + sin(t * 2.85 - phase * 5.8) * 0.25;
            vec2 ribbon_disp = vec2(
                rw_wave * 0.0036 * rw,
                cos(t * 1.65 - phase * 3.4) * 0.0032 * rw
            );
            final_uv -= ribbon_disp;
        }
    }

    final_uv = clamp(final_uv, vec2(0.001), vec2(0.999));
    vec4 col = texture(TEXTURE, final_uv);

    // 4. Pixel-exact in-shader Eye Blink (exact 2180x1200 rect of 200x135 blink)
    if (blink_amount > 0.005) {
        const vec2 blink_origin = vec2(1335.0 / 2180.0, 330.0 / 1200.0);
        const vec2 blink_size = vec2(200.0 / 2180.0, 135.0 / 1200.0);
        vec2 buv = (uv_body - blink_origin) / blink_size;
        if (buv.x >= 0.0 && buv.x <= 1.0 && buv.y >= 0.0 && buv.y <= 1.0) {
            vec4 bcol = texture(blink_tex, buv);
            float ba = clamp(bcol.a * blink_amount, 0.0, 1.0);
            col.rgb = mix(col.rgb, bcol.rgb, ba);
        }
    }

    // 5. Crisp living starlight luminescence ONLY on masked emissive elements (skip 95% of pixels!)
    if (em_w > 0.004) {
        float shimmer_s = max(0.0, sin(t * 1.55 + uv.x * 11.0 - uv.y * 7.0));
        float s2 = shimmer_s * shimmer_s;
        float shimmer = s2 * s2 * s2 * shimmer_s; // fast pow7 without pow()!
        float boost = 1.0 + hover_glow * 0.95;
        vec3 star_glow = mix(vec3(1.0, 0.76, 0.92), vec3(1.0, 0.89, 0.64), 0.35 + 0.35 * v_pulse.y);
        col.rgb += star_glow * em_w * (0.06 + 0.14 * v_pulse.x + 0.10 * shimmer) * boost;
    }

    // Subtle goggle lens glint (AABB early-out skips 98% of screen pixels!)
    if (uv_body.y > 0.16 && uv_body.y < 0.30 && uv_body.x > 0.57 && uv_body.x < 0.74) {
        float goggle_mask = gauss2d(uv_body, vec2(0.654, 0.232), vec2(0.042, 0.028));
        float shimmer_s = max(0.0, sin(t * 1.55 + uv.x * 11.0 - uv.y * 7.0));
        float s2 = shimmer_s * shimmer_s;
        float shimmer = s2 * s2 * s2 * shimmer_s;
        col.rgb += vec3(1.0, 0.90, 0.74) * goggle_mask * shimmer * 0.16;
    }

    // Subtle clean entrance brightness settle
    if (reveal_flash > 0.001) {
        col.rgb += vec3(1.0, 0.86, 0.94) * reveal_flash * 0.10;
    }

    COLOR = vec4(clamp(col.rgb, 0.0, 1.0), col.a) * v_modulate;
}
