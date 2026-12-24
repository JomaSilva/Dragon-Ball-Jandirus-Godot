// (2026-12-17, o pedido 419) Mesma luz na pele do corpo, no retrato, no borrao e na miragem.
// (2026-12-18, o pedido 430) Um valor negativo desliga a segunda cor nas folhas de pele comum.
uniform vec3 segunda_cor = vec3(-1.0);
// (2026-12-18, o pedido 448) A mascara do Bio guarda o cinza em RGB e a regiao em oito degraus de alfa.
uniform bool bio_seletivo448 = false;
uniform vec3 tons_bio448[8];
uniform bool pele_seletiva = false;
uniform sampler2D pele_neutra : filter_nearest, repeat_disable;

// (2026-12-20, o pedido 475) Tail.png usa cinzas 122 e 192. O mesmo relevo alimenta corpo, borrao e miragem.
// A raiz permanece na cintura. De frente o corpo esconde somente a parte
// que passa por tras dele. O restante continua por cima do traje e sob a capa.
uniform sampler2D frente_cauda : filter_nearest, repeat_disable;
uniform vec4 recorte_cauda = vec4(0.0);

vec4 ocultar_raiz(vec4 pixel, vec2 uv, vec2 passo) {
	if (recorte_cauda.x != 0.0 && pixel.a > 0.0) {
		vec2 local_cauda = floor(uv / passo) * vec2(sign(recorte_cauda.x), 1.0) + recorte_cauda.zw;
		if (all(greaterThanEqual(local_cauda, vec2(0.0))) && all(lessThan(local_cauda, vec2(32.0)))) {
			ivec2 xy = ivec2(local_cauda + abs(recorte_cauda.xy)) - ivec2(1, 0);
			// Os vaos entre a mao e o quadril deixam ver a continuidade da cauda.
			if (texelFetch(frente_cauda, xy, 0).a > 0.5) return vec4(0.0);
		}
	}
	return pixel;
}

vec3 pintar_cauda(vec4 pixel, vec3 tom, int modo) {
	if (pixel.a < 0.004) return vec3(0.0);
	float luz = clamp((pixel.r * 255.0 - 122.0) / 70.0, 0.0, 1.0);
	// Na pelagem do SSJ4, cinzas 122, 157 e 192 correspondem a 33, 66 e 99 em vermelho hexadecimal.
	// A sombra laranja e a luz dourada são as da paleta dos cabelos SSJ.
	if (modo == 6) return mix(vec3(255.0,147.0,66.0)/255.0, tom, luz);
	if (modo == 5) return tom * mix(1.0 / 3.0, 1.0, luz);
	if (modo == 3) return tom * mix(0.84, 1.0, luz);
	// Recuperar a luminosidade do pelo original para o marrom, o mestico e os brancos do Instinto e do Beast.
	float pelo = mix(49.0, 77.0, luz) / 255.0;
	if (modo == 2) return tom * (pelo * 2.0);
	return min(tom + vec3(pelo), vec3(1.0));
}

vec3 pintar_pele(vec3 original, vec2 lugar, vec3 tom) {
	vec4 pele = texture(pele_neutra, lugar);
	if (bio_seletivo448) {
		int regiao = int(round(pele.a * 8.0));
		// (2026-12-22, o pedido 481) O amarelado do potencial soma por cima das familias, como soma na folha sem escolha. Fora dele o tom e zero.
		if (regiao == 0) return min(original + tom, vec3(1.0));
		vec3 escolhido = tons_bio448[regiao - 1];
		if (escolhido.x < 0.0) return min(original + tom, vec3(1.0));
		float luz = round(pele.r * 255.0);
		return (luz <= 192.0 ? escolhido * (luz / 192.0) : mix(escolhido, vec3(1.0), (luz - 192.0) / 209.0)) + tom;
	}
	if (pele.a < 0.5) return original;
	// (2026-12-18, o pedido 430) O mapa do Janemba guarda o cinza das duas regioes em canais separados.
	// As sombras da paleta original sao as da arte. Cores escolhidas usam apenas a intensidade do cinza.
	if (segunda_cor.r >= 0.0) {
		bool vermelho = pele.g > 0.0;
		float cinza = round(255.0 * (vermelho ? pele.g : pele.r));
		vec3 cor = vermelho ? segunda_cor : tom;
		vec3 padrao = vermelho ? vec3(218.0, 44.0, 44.0) : vec3(164.0, 134.0, 200.0);
		if (cinza < 192.0 && distance(cor * 255.0, padrao) < 0.5) {
			if (!vermelho) return vec3(96.0, 72.0, 134.0) / 255.0;
			return (cinza > 100.0 ? vec3(164.0, 22.0, 30.0) : vec3(98.0, 8.0, 18.0)) / 255.0;
		}
		return cor * (cinza / 192.0);
	}
	// (2026-12-17, o pedido 419) O cinza 192 recebe a cor exata. Acima dele ha luz ate no preto, abaixo ha sombra ate no branco.
	float nivel = pele.r * 255.0;
	return nivel <= 192.0 ? tom * (nivel / 192.0) : mix(tom, vec3(1.0), (nivel - 192.0) / 255.0);
}
