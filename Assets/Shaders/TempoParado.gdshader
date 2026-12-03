shader_type canvas_item;
render_mode unshaded;

// (2026-11-05, o pedido 230) O TEMPO PARADO DO GULDO -- o dono: "todos ficam com as cores do jogo (menos a UI do jogo) puxado pro marrom".
// Le a tela ja desenhada (o mundo, por baixo da UI -- ver `Client/FiltroDoTempoParado.cs`) e devolve cada pixel puxado pro sepia: a matriz
// classica do sepia, misturada `forca` com a cor de antes. O robo `--diagtempo` refaz a mesma conta na foto de antes.
uniform sampler2D tela : hint_screen_texture, repeat_disable, filter_nearest;
uniform float forca : hint_range(0.0, 1.0) = 0.85;

void fragment() {
	vec3 c = texture(tela, SCREEN_UV).rgb;
	vec3 marrom = min(vec3(
		dot(c, vec3(0.393, 0.769, 0.189)),
		dot(c, vec3(0.349, 0.686, 0.168)),
		dot(c, vec3(0.272, 0.534, 0.131))), vec3(1.0));
	COLOR = vec4(mix(c, marrom, forca), 1.0);
}
