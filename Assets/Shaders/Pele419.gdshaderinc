// (2026-12-17, o pedido 419) Mesma luz na pele do corpo, no retrato, no borrao e na miragem.
// (2026-12-18, o pedido 430) Um valor negativo desliga a segunda cor nas folhas de pele comum.
uniform vec3 segunda_cor = vec3(-1.0);
// (2026-12-18, o pedido 448) A mascara do Bio guarda o cinza em RGB e a regiao em oito degraus de alfa.
uniform bool bio_seletivo448 = false;
uniform vec3 tons_bio448[8];
uniform bool pele_seletiva = false;
uniform sampler2D pele_neutra : filter_nearest, repeat_disable;

vec3 pintar_pele(vec3 original, vec2 lugar, vec3 tom) {
	vec4 pele = texture(pele_neutra, lugar);
	if (bio_seletivo448) {
		int regiao = int(round(pele.a * 8.0));
		if (regiao == 0) return original;
		vec3 escolhido = tons_bio448[regiao - 1];
		if (escolhido.x < 0.0) return original;
		float luz = round(pele.r * 255.0);
		return luz <= 192.0 ? escolhido * (luz / 192.0) : mix(escolhido, vec3(1.0), (luz - 192.0) / 209.0);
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
