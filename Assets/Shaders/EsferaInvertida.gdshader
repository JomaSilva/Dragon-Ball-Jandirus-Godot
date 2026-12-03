shader_type canvas_item;
render_mode unshaded;

// (2026-11-16, o pedido 236) A ESFERA DE CORES INVERTIDAS DAS ESTREIAS LENDARIAS -- o dono: "faça uma esfera de shaders (todos q estao no
// local veem isso) q se expande, e tudo dessa esfera fica com as cores invertidas, e dps outra esfera pulsa fazendo as cores voltarem".
// Le a tela ja desenhada (o mundo, por baixo da UI -- o quad mora numa camada de tela abaixo do HUD, ver `Client/Transformacao.Cutscene.cs`)
// e devolve em negativo o que esta ENTRE as duas frentes: a de fora e a esfera que inverte, a de dentro e a que devolve as cores. Cada
// frente tem um aro escuro, como na imagem que ele mandou. O centro e os raios chegam em px do quad, ja convertidos do mundo pelo tocador;
// o robo `--diagcutscene` refaz a mesma conta na foto de antes.
uniform sampler2D tela : hint_screen_texture, repeat_disable, filter_nearest;
uniform vec2 tamanho = vec2(1280.0, 720.0);
uniform vec2 centro = vec2(640.0, 360.0);
uniform float raio_de_fora = 0.0;
uniform float raio_de_dentro = 0.0;
uniform float aro = 28.0;
uniform vec3 cor_do_aro : source_color = vec3(0.02, 0.02, 0.07);
uniform float forca_do_aro : hint_range(0.0, 1.0) = 0.9;

void fragment() {
	vec3 c = texture(tela, SCREEN_UV).rgb;
	float d = distance(UV * tamanho, centro);
	float invertido = step(d, raio_de_fora) * step(raio_de_dentro, d);
	vec3 saida = mix(c, vec3(1.0) - c, invertido);
	// o aro de cada frente: cheio em cima dela, some a `aro` px de distancia
	float a = 0.0;
	if (raio_de_fora > 0.0) a = max(a, 1.0 - smoothstep(0.0, aro, abs(d - raio_de_fora)));
	if (raio_de_dentro > 0.0) a = max(a, 1.0 - smoothstep(0.0, aro, abs(d - raio_de_dentro)));
	COLOR = vec4(mix(saida, cor_do_aro, a * forca_do_aro), 1.0);
}
