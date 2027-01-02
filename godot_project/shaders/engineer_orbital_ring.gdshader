shader_type canvas_item;
render_mode blend_add;

// 3-Layer Depth-Occluded Tilted Orbital Halo Shader (z_index = 0 safe!).
// Mount two synced Sprite2D halves:
// - Back half (is_front = 0.0) inside TorqueAura (drawn BEHIND %Visuals)
// - Front half (is_front = 1.0) inside VfxAnchor (drawn IN FRONT OF %Visuals)
// Produces true 2.5D foreground/background occlusion around The Engineer with ZERO blue hues.
uniform float is_front : hint_range(0.0, 1.0) = 1.0;
uniform float intensity : hint_range(0.0, 1.0) = 0.0;
uniform float spin_speed : hint_range(-4.0, 4.0) = 1.15;
uniform float form_mix : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	if (intensity <= 0.005) {
		discard;
	}

	// Centered unit coordinates in [-1, 1]
	vec2 p = UV * 2.0 - 1.0;

	// Split cleanly across the horizontal mid-plane (smooth 4% anti-aliased feather at side edges)
	float half_mask = is_front > 0.5
		? smoothstep(-0.04, 0.04, p.y)
		: smoothstep(0.04, -0.04, p.y);
	if (half_mask <= 0.002) {
		discard;
	}

	float r = length(p);
	float ang = atan(p.y, p.x);

	// Primary thin luminous orbital ribbon at r = 0.78 + secondary hairline inner ring at r = 0.68
	float main_ring = exp(-pow((r - 0.78) / 0.042, 2.0));
	float inner_ring = exp(-pow((r - 0.68) / 0.020, 2.0)) * 0.48;

	// Rotating clockwork ticks & traveling starlight beads along the ellipse
	float rot_ang = ang - TIME * spin_speed;
	float ticks = 0.62 + 0.38 * smoothstep(0.15, 0.85, cos(rot_ang * 12.0));
	float bead1 = pow(0.5 + 0.5 * cos(ang - TIME * (spin_speed * 1.45)), 10.0);
	float bead2 = pow(0.5 + 0.5 * cos(ang + 3.14159 - TIME * (spin_speed * 1.45)), 10.0);
	float beads = (bead1 + bead2) * exp(-pow((r - 0.78) / 0.075, 2.0));

	// Front half reads slightly brighter and crisper than back half for immediate 2.5D depth perception
	float depth_boost = mix(0.68, 1.08, is_front);
	// Softly taper at outer edges so the quad boundary is 100% invisible
	float edge_fade = 1.0 - smoothstep(0.88, 0.99, r);

	float alpha = (main_ring * ticks + inner_ring + beads * 0.95) * half_mask * edge_fade * intensity * depth_boost;

	// Strict zero-blue palette: sakura-amethyst Torque shifting toward radiant champagne-gold in Clockwork Form!
	vec3 col_torque = mix(vec3(0.95, 0.60, 0.98), vec3(1.0, 0.82, 0.54), 0.35 + 0.65 * bead1);
	vec3 col_form = mix(vec3(1.0, 0.80, 0.46), vec3(1.0, 0.94, 0.76), 0.40 + 0.60 * (bead1 + bead2));
	vec3 col = mix(col_torque, col_form, form_mix);

	COLOR = vec4(col, clamp(alpha * 0.85, 0.0, 0.92));
}
