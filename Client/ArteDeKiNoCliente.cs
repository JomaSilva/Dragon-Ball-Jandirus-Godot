using Godot;
using Jandirus.Core.Combat;

namespace Jandirus.Client;

/// <summary>
/// COMO CADA ARTE DE KI SE DESENHA -- a metade de TELA da <see cref="ArteDeProjetil"/>.
///
/// ============================ ELE ERA UM FORMATADOR DE CAMINHO, E VIROU A MESA DE ESTILOS ============================
/// Este arquivo dizia onde morava a folha de cada arte (`res://Assets/Sprites/Beams/Beam3.tres`) e a
/// carregava. O dono mandou trocar as folhas por shader (2026-10-07): *"ao inves de usar sprite pra
/// cada beam como era no byond, fazer eles por efeitos, noise e shaders do proprio godot"*. Nao ha
/// mais folha pra carregar; o que cada arte precisa agora e de um ESTILO -- os numeros que o
/// `FeixeDeKi.gdshader` e o `EsferaDeKi.gdshader` recebem.
///
/// ============================ CADA ESTILO E A LEITURA DE UMA FOLHA, E NAO UM DESENHO NOVO ============================
/// As 42 artes do original nao sao 42 cores do mesmo raio: o Masenko tem a casca em dente de serra,
/// o Static Beam estoura em espinhos e solta descarga, o Makkankosappo e um fio com aneis em volta, o
/// Kamehameha 2 e chapado e sem nucleo, o tiro do Android e um losango. Perder isso seria apagar a
/// unica diferenca visivel entre vinte tecnicas -- e o jogador ESCOLHE uma destas na mesa.
///
/// Entao cada linha abaixo foi escrita olhando a folha de mesmo nome (os quadros `origin`/`tail`/
/// `head` dos raios, o `default` das bolas) e respondendo quatro perguntas: que TAMANHO tem cada
/// bola, a ponta e redonda / em chama / em seta / em coroa, o que ENFEITA o tronco, e quais sao os
/// tres tons do desenho.
///
/// ============================ A COR CONTINUA SENDO `icon += rgb(...)` ============================
/// No BYOND a folha e (quase sempre) CINZA e o jogo SOMA a cor do ki de quem atirou
/// (`beams.dm:130-132`, `blasts.dm:56`). Isso nao mudou: cada estilo guarda os tres tons DA FOLHA --
/// casca, manto e nucleo -- e a <see cref="Rampa.Com"/> soma a tinta em cima, canal a canal, com teto.
/// Por isso o Galick Ho continua roxo na mao de qualquer um (a folha dele ja e roxa) e o Ki Wave e
/// da cor de quem atira (a folha dele e cinza).
///
/// ============================ E TODO RAIO TEM O MESMO DESENHO GERAL ============================
/// Depois de ver os raios de shader no jogo, o dono mandou uma imagem e pediu (2026-10-07): *"faca os
/// beams em geral terem esse efeito , ele ser maior quando sai da mao do personagem, ai ele afina ate
/// chega na cabeca do beam onde cresce dnv, e esses efeitos em volta e q parece uma onda/fogo e bem
/// legal tb, e faca elas se moverem em volta do beam"*. Isso e do `FeixeDeKi.gdshader` (o cabecalho
/// dele conta a imagem peca por peca) e vale pra TODA arte: duas explosoes com um leque de labaredas,
/// o tronco afinando entre elas, e fitas dando a volta nele.
///
/// O que continua sendo de cada arte e o que esta nesta mesa -- e duas coisas daqui dizem QUANTO do
/// desenho geral ela leva: <see cref="EstiloDeFeixe.Labareda"/> e <see cref="EstiloDeFeixe.Onda"/>.
///
/// ============================ E AS MEDIDAS QUE SAO REGRA NAO ESTAO AQUI ============================
/// A meia espessura do tronco e a frente da cabeca moram no Core
/// (<see cref="ArteDeProjetil.MeiaEspessuraDoTronco"/>, <see cref="ArteDeProjetil.FrenteDaCabeca"/>),
/// porque o servidor corta e encosta por elas. Este arquivo so diz o que e APARENCIA: quanto do
/// tronco e macico, o tamanho das bolas das pontas, os enfeites e a cor.
/// ==================================================================================================
/// </summary>
public static class ArteDeKiNoCliente
{
	/// <summary>
	/// OS TRES TONS DE UMA ARTE -- casca, manto e nucleo, do mais escuro ao mais claro -- como estavam
	/// na folha do original, ANTES da tinta de quem atira.
	/// </summary>
	public readonly record struct Rampa(Color Borda, Color Manto, Color Nucleo)
	{
		public static Rampa De(string borda, string manto, string nucleo) =>
			new(new Color(borda), new Color(manto), new Color(nucleo));

		/// <summary>
		/// A rampa TINGIDA: o `icon += rgb(blastR, blastG, blastB)` do DM, canal a canal, com teto em 1.
		/// E soma e nao produto pelo motivo que o `Personagem.gdshader` ja pagou: onde o tom e escuro,
		/// multiplicar zera -- e a casca do raio viraria preta em vez de virar a cor do ki.
		/// </summary>
		public (Vector3 Borda, Vector3 Manto, Vector3 Nucleo) Com(Color tinta) =>
			(Somar(Borda, tinta), Somar(Manto, tinta), Somar(Nucleo, tinta));

		private static Vector3 Somar(Color tom, Color tinta) => new(
			Mathf.Min(tom.R + tinta.R, 1f), Mathf.Min(tom.G + tinta.G, 1f), Mathf.Min(tom.B + tinta.B, 1f));

		/// <summary>
		/// A COR FORTE DE UM RAIO -- a QUARTA, a que nao esta na folha: as labaredas compridas, as fitas e o
		/// fio que contorna o feixe (o uniform `cor_fundo` do `FeixeDeKi.gdshader`).
		///
		/// ============================ POR QUE OS TRES TONS NAO BASTAM ============================
		/// A imagem que o dono mandou tem um azul FORTE por fora, um azul claro e o branco. Os tres tons
		/// da folha chegam ao shader com a tinta do ki SOMADA e com teto (<see cref="Com"/>), e somar
		/// clareia: num Kamehameha 1 de ki azul a casca vira ciano (38, 255, 255) e o manto um ciano mais
		/// palido -- dois tons claros, e nenhum forte. O leque saia todo da mesma cor do tronco.
		///
		/// E O SHADER NAO TEM COMO REFAZER A CONTA: com dois canais no teto o matiz ja se perdeu (o verde e
		/// o azul viraram 255 os dois, e quem era maior nao se sabe mais). So aqui, antes do teto, da pra
		/// saber de que cor aquela soma REALMENTE e.
		///
		/// ============================ A RECEITA ============================
		///   1. o tom da casca mais MEIA tinta, sem teto;
		///   2. dividido pelo maior canal -- fica o matiz, com toda a luz, sem estourar nada;
		///   3. a saturacao elevada a 0,4 (uma cor ja forte quase nao muda; uma palida vira cor de verdade:
		///      o ki azul-claro de fabrica, `Aura.CorDoKiCru`, sai (82, 163, 255) numa folha cinza);
		///   4. e, se nao sobrou cor nenhuma (ki branco em folha cinza), um cinza-claro -- pra o leque ainda
		///      ter contorno em volta do miolo branco.
		///
		/// MEIA TINTA, E NAO A TINTA INTEIRA: onde a folha TEM cor propria (o dourado do Final Flash, o roxo
		/// do Galick Ho) a soma cheia com um ki forte da branco -- e esta e a unica cor do desenho em que a
		/// da folha ainda consegue aparecer. Com meia tinta o Final Flash de quem tem ki azul sai com o
		/// leque dourado; com a inteira saia cinza (medido no catalogo do laboratorio).
		///
		/// DIVERGENCIA DECLARADA: o DM so tem a soma (`beams.dm:130-132`); esta cor nao existe la. Ela e do
		/// desenho que o dono pediu, e nao da regra de ninguem.
		/// ===================================================================
		/// </summary>
		public Vector3 Fundo(Color tinta)
		{
			var soma = new Vector3(Borda.R + tinta.R * TintaNoFundo, Borda.G + tinta.G * TintaNoFundo, Borda.B + tinta.B * TintaNoFundo);
			float maior = Mathf.Max(soma.X, Mathf.Max(soma.Y, soma.Z));
			if (maior < 0.0001f) return Vector3.One * FundoSemCor;

			Vector3 matiz = soma / maior;
			float saturacao = 1f - Mathf.Min(matiz.X, Mathf.Min(matiz.Y, matiz.Z));
			float forte = Mathf.Pow(saturacao, 0.4f);
			float k = saturacao > 0.0001f ? forte / saturacao : 0f;
			return (Vector3.One - (Vector3.One - matiz) * k) * Mathf.Lerp(FundoSemCor, 1f, forte);
		}

		private const float TintaNoFundo = 0.5f;

		/// <summary>A luz da cor forte quando ela nao tem cor nenhuma: um cinza-claro, e nao o branco do miolo.</summary>
		private const float FundoSemCor = 0.8f;
	}

	/// <summary>
	/// O ESTILO DE UM RAIO. Os tamanhos sao em pixel na escala 1; os enfeites vao de 0 a 1 e tem o
	/// mesmo nome do uniform que recebem no `FeixeDeKi.gdshader` (la esta o que cada um desenha).
	/// </summary>
	public sealed record EstiloDeFeixe
	{
		/// <summary>O raio da bola da PONTA. A frente dela cai em `FrenteDaCabeca` -- isso e regra, nao estilo.</summary>
		public float Cabeca { get; init; } = 7f;

		/// <summary>O raio da bola da MAO.</summary>
		public float Boca { get; init; } = 7f;

		/// <summary>
		/// Que fracao da meia espessura da REGRA e tronco macico. 1 na maioria; menos nas artes em que o
		/// que chega ate a beirada e enfeite (descarga, fiapo, anel) e o tronco em si e mais fino.
		/// </summary>
		public float Macico { get; init; } = 1f;

		public float Ponta { get; init; }

		/// <summary>
		/// Quanto as PONTAS desta arte ja eram labareda na folha, de 0 a 1. Nao e uniform do raio: e o que
		/// enche a <see cref="Labareda"/> dele (e, numa bola feita desta arte, a chama da bola).
		/// </summary>
		public float Chama { get; init; }

		public float Coroa { get; init; }
		public float Serrilha { get; init; }
		public float Granulado { get; init; }
		public float Fiapos { get; init; }
		public float Aneis { get; init; }
		public float Eletrico { get; init; }
		public float Pulsar { get; init; }
		public float Brancura { get; init; } = 0.5f;
		public Rampa Tons { get; init; } = CinzaDeRaio;

		/// <summary>
		/// QUANTO DE LEQUE as duas explosoes deste raio tem, de 0 a 1 (o uniform `labareda`, antes de o
		/// `PintorDeKi.Labareda` abafa-lo pelo tamanho da bola).
		///
		/// TODO raio tem leque -- e o desenho geral que o dono pediu -- e por isso o piso e 0,7 e nao zero.
		/// O que a <see cref="Chama"/> da folha acrescenta e o resto: as artes cujas pontas ja eram
		/// labaredas no original (o Kamehameha 1, o Enkumei, o Beam2) levam o leque cheio.
		/// </summary>
		public float Labareda => 0.7f + 0.3f * Chama;

		/// <summary>
		/// AS FITAS em volta do tronco (o uniform `onda`): todo raio as tem, MENOS os que ja tem coisa dando
		/// a volta nele -- os aneis da broca e as descargas do Static Beam. Fita por cima de anel sao duas
		/// helices de passos diferentes se atropelando.
		/// </summary>
		public float Onda => Aneis + Eletrico > 0f ? 0f : 1f;
	}

	/// <summary>
	/// As formas de fundo de uma bola. **OS NUMEROS SAO OS DO SHADER** (`EsferaDeKi.gdshader`, as
	/// constantes do topo): trocar um aqui sem trocar la desenha a forma vizinha, calado.
	/// </summary>
	public enum Forma
	{
		Orbe = 0,
		Anel = 1,
		Disco = 2,
		Lamina = 3,
		Concha = 4,
		Losango = 5,
		Vortice = 6,
		Faisca = 7,
		Alvo = 8,
	}

	/// <summary>O ESTILO DE UMA BOLA. Mesma convencao do <see cref="EstiloDeFeixe"/>.</summary>
	public sealed record EstiloDeBola
	{
		public Forma Forma { get; init; } = Forma.Orbe;

		/// <summary>O raio, em px na escala 1.</summary>
		public float Raio { get; init; } = 6f;

		/// <summary>O comprimento do rastro, em RAIOS, com o tiro em velocidade cheia. Zero = nao deixa rastro.</summary>
		public float Rastro { get; init; }

		public float Chama { get; init; }
		public float Escuro { get; init; }
		public float Fervura { get; init; }
		public float Calma { get; init; }
		public float Eletrico { get; init; }
		public float Pontilhado { get; init; }
		public float Pontos { get; init; } = 8f;
		public float Aro { get; init; }
		public float Pulsar { get; init; }
		public float Brancura { get; init; } = 0.5f;

		/// <summary>
		/// (2026-10-23) A ESFERA DO HAKAI, de 0 a 1 (o uniform `hakai`): o miolo quase branco com raios de luz, o corpo de plasma
		/// magenta, a BORDA ESCURA, os ARCOS escuros orbitando, o halo magenta grande e os graos escuros -- a imagem que o dono
		/// mandou. So os dois tiros do kit do Deus da Destruicao a tem; zero em toda outra bola, e o shader nao muda nada nelas.
		/// </summary>
		public float Hakai { get; init; }

		/// <summary>
		/// (2026-10-23) O RITMO dos arcos e dos graos do Hakai (o uniform `giro`): 1 na Destroyer Sphere, mais na Fury -- a menor
		/// gira mais depressa. So o bloco do Hakai le.
		/// </summary>
		public float Giro { get; init; } = 1f;

		/// <summary>
		/// NAO GIRA COM O RUMO. So o disco: ele e uma serra DEITADA vista de cima, e uma coisa deitada
		/// aparece larga na horizontal da tela pra onde quer que voe (a folha do Kienzan nao tinha
		/// direcao nenhuma, e era por isso).
		/// </summary>
		public bool SemGiro { get; init; }

		/// <summary>
		/// NAO LEVA A COR DO KI de quem atira. So as balas das armas de fogo: chumbo e aco nao sao energia, e a folha
		/// delas nao e somada com a cor do dono no original (`Guns.dm:121-135`). Quem obedece e o `ProjetilDesenhado.Vestir`.
		/// </summary>
		public bool SemTinta { get; init; }

		/// <summary>
		/// (v0.3.0) A ARTE TEM A COR DELA: a tinta do ki de quem atira NAO entra nos tons (o shader recebe os tons como estao), e a
		/// LUZ e o estouro saem desta cor. Diferente do <see cref="SemTinta"/>, que apaga a luz junto (chumbo nao brilha). A
		/// Genkidama: a energia do planeta, e no DM a imagem dela nunca levava `icon += rgb` (`SpiritBomb.dm:45-54`) -- ela e
		/// azul na mao de qualquer um, como no anime. E (2026-10-23) a esfera do Hakai: roxa na mao do Bills e de quem tem o
		/// titulo, qualquer que seja o ki. Quem obedece e o `ProjetilDesenhado.Vestir` e o `PintorDeKi.MaterialDeBola`.
		/// </summary>
		public Color? CorPropria { get; init; }

		public Rampa Tons { get; init; } = CinzaDeBola;
	}

	/// <summary>Os tres cinzas da `Beam3.dmi`, a folha padrao de raio (`beams.dm:4`).</summary>
	private static readonly Rampa CinzaDeRaio = Rampa.De("313131", "808080", "c0c0c0");

	/// <summary>Os tres cinzas da `1.dmi`, a bola padrao (`race.dm:62`).</summary>
	private static readonly Rampa CinzaDeBola = Rampa.De("464646", "696969", "afafaf");

	/// <summary>
	/// (2026-10-19) OS TONS DO RAIO DO SHATTERING THE LIMIT, no lugar dos tons da arte -- o dono: *"a técnica de ki em questao saia
	/// vermelha"*. A soma do DM (<see cref="Rampa.Com"/>) nao vence uma folha que JA tem cor: o vermelho somado ao azul do Kamehameha saia
	/// branco-rosado com as bordas azuis, e ao roxo do Galick Ho saia magenta (medido nas fotos da `--diaglimite`). Por isso o raio marcado
	/// (`ProjetilDesenhado.DoLimite`) troca a rampa inteira, como a arte de cor propria (a Genkidama). ESCOLHA: a casca vermelho-sangue, o
	/// manto vermelho vivo e o nucleo quase branco -- o desenho de toda arte guarda o miolo claro.
	/// </summary>
	public static readonly Rampa TonsDoLimite = Rampa.De("b00000", "ff2a1a", "ffd6cc");

	/// <summary>
	/// (2026-10-23) OS TONS DA ESFERA DO HAKAI, tirados da imagem do dono: a casca VIOLETA, o manto MAGENTA e o miolo
	/// BRANCO-ROSADO. Entram sem a tinta de quem atira (`CorPropria`). O preto-arroxeado da borda e dos arcos nao e um quarto
	/// tom: o shader o tira da casca (`EsferaDeKi.gdshader`, o bloco do Hakai), porque a casca tambem acende o halo -- pintada
	/// de preto, ela apagaria o halo junto.
	/// </summary>
	public static readonly Rampa TonsDoHakai = Rampa.De("8c1ee6", "ff3cf0", "fff0ff");

	/// <summary>
	/// (2026-10-23) A COR DA ESFERA DO HAKAI -- a da luz que ela lanca no chao e a do estouro. Um roxo-magenta entre a casca e o
	/// manto; o `rgb(160, 60, 220)` que o DM somava na esfera (`GodOfDestruction.dm:317`) e o mesmo roxo, um pouco mais escuro.
	/// </summary>
	public static readonly Color CorDoHakai = new("d23cff");

	// =====================================================================
	// OS RAIOS
	// =====================================================================
	private static readonly Dictionary<ArteDeKi, EstiloDeFeixe> Feixes = new()
	{
		// --- Icons/Beams ---
		// `Beam3`: a barra limpa, com as pontas so um pouco mais largas que o tronco.
		[ArteDeKi.Beam3] = new() { Cabeca = 7, Boca = 7, Brancura = 0.62f },

		// `Beam2`: tronco medio e duas bolas em CHAMA rasgada.
		[ArteDeKi.Beam2] = new() { Cabeca = 13, Boca = 13, Chama = 1, Tons = Rampa.De("4d4d4d", "7e7e7e", "d2d2d2") },

		// `Beam4` (Boom Wave): o fio que troca de espessura a cada quadro, com uma bolinha na ponta.
		[ArteDeKi.Beam4] = new() { Cabeca = 5, Boca = 4, Pulsar = 1, Brancura = 0.3f, Tons = Rampa.De("383838", "545454", "777777") },

		// `Beam11` (Raio Colossal): barra branca de contorno, entre duas bolas redondas do dobro da largura.
		[ArteDeKi.Beam11] = new() { Cabeca = 14, Boca = 14.5f, Chama = 0.25f, Brancura = 0.85f, Tons = Rampa.De("000000", "c0c0c0", "ffffff") },

		// `BeamMasenko`: a casca inteira em dente de serra, a mao em ponta de chama.
		[ArteDeKi.BeamMasenko] = new() { Cabeca = 8, Boca = 6, Macico = 0.7f, Serrilha = 1, Chama = 0.5f, Brancura = 0.7f, Tons = Rampa.De("000000", "808080", "f7f7f7") },

		// `BeamStaticBeam`: tronco fino, descargas ate a beirada, a ponta num estouro de espinhos.
		[ArteDeKi.BeamStaticBeam] = new() { Cabeca = 15, Boca = 11, Macico = 0.4f, Coroa = 1, Eletrico = 1, Brancura = 0.8f, Tons = Rampa.De("000000", "c0c0c0", "f8f8f8") },

		// `Beam - Big Fire` (Final Flash): o muro. A folha ja e DOURADA -- e o que o faz amarelo em quem tem ki azul.
		[ArteDeKi.BeamBigFire] = new() { Cabeca = 29, Boca = 27, Chama = 0.55f, Brancura = 0.8f, Tons = Rampa.De("f8b020", "f8d030", "f8f8c0") },

		// `EraserCannon`: a folha quase nao tem tronco -- e uma bola grande com cauda. Verde de fabrica.
		[ArteDeKi.EraserCannon] = new() { Cabeca = 18, Boca = 6, Chama = 0.7f, Brancura = 0.75f, Tons = Rampa.De("00f200", "9dff9d", "d2ffd2") },

		// `Makkankosappo`: um fio com ANEIS correndo em volta e a ponta em broca. Vermelho-laranja de fabrica.
		[ArteDeKi.Makkankosappo] = new() { Cabeca = 5, Boca = 9, Macico = 0.5f, Ponta = 1, Aneis = 1, Chama = 0.6f, Tons = Rampa.De("ff0000", "ff8040", "ffd0a0") },

		// --- Icons/Techniques: os seis do sorteio do Kamehameha (`beams/Kamehameha.dm:15-20`) ---
		[ArteDeKi.Kamehameha1] = new() { Cabeca = 13, Boca = 13, Chama = 1, Brancura = 0.6f, Tons = Rampa.De("12a5ff", "8cf6ff", "ffffff") },
		// o 2 e CHAPADO: duas cores, nenhum branco -- o unico Kamehameha sem nucleo
		[ArteDeKi.Kamehameha2] = new() { Cabeca = 14, Boca = 14, Brancura = 0.12f, Tons = Rampa.De("00ccff", "00ffff", "9affff") },
		[ArteDeKi.Kamehameha3] = new() { Cabeca = 14, Boca = 14, Chama = 0.6f, Granulado = 1, Brancura = 0.3f, Tons = Rampa.De("0099ff", "00ccff", "b0ffff") },
		// o 4 e a CAPSULA: na folha as pontas tem a largura do tronco, e sao tres faixas lisas. (No desenho
		// geral elas ganham o bojo minimo do `PintorDeKi.Medir` -- sem ele nao haveria de onde afinar.)
		[ArteDeKi.Kamehameha4] = new() { Cabeca = 13, Boca = 13, Brancura = 0.45f, Tons = Rampa.De("0066ff", "00ccff", "ccffff") },
		[ArteDeKi.Kamehameha5] = new() { Cabeca = 14, Boca = 14, Macico = 0.8f, Fiapos = 1, Brancura = 0.9f, Tons = Rampa.De("2fddff", "2fddff", "ffffff") },
		[ArteDeKi.Kamehameha6] = new() { Cabeca = 14, Boca = 14, Chama = 0.9f, Granulado = 1, Tons = Rampa.De("047ae1", "2ad5ff", "ffffff") },

		// `galacticgun` (Galick Ho): roxo de fabrica, casca pontilhada.
		[ArteDeKi.GalacticGun] = new() { Cabeca = 13, Boca = 13, Chama = 0.8f, Granulado = 0.8f, Serrilha = 0.25f, Brancura = 0.6f, Tons = Rampa.De("9900cc", "cc66ff", "ffe6ff") },

		// `Makkankosappo3` (Death Beam): o fio rosa com uma chama pequena na ponta.
		[ArteDeKi.Makkankosappo3] = new() { Cabeca = 7, Boca = 6, Chama = 0.8f, Tons = Rampa.De("ff66ff", "ff66ff", "ffccff") },

		// `Makkankosappo4`: a linha de contorno escuro, sem nucleo.
		[ArteDeKi.Makkankosappo4] = new() { Cabeca = 5, Boca = 3, Chama = 0.4f, Brancura = 0.1f, Tons = Rampa.De("000000", "545454", "8a8a8a") },

		// `Dodompa`: um tom so, e as duas pontas em SETA.
		[ArteDeKi.Dodompa] = new() { Cabeca = 5.5f, Boca = 4, Ponta = 1, Brancura = 0.1f, Tons = Rampa.De("5a5a5a", "7e7e7e", "a8a8a8") },

		// `Enkumei`: fio branco entre duas chamas em camadas.
		[ArteDeKi.Enkumei] = new() { Cabeca = 14, Boca = 14, Chama = 1, Brancura = 0.55f, Tons = Rampa.De("2a2a2a", "6c6c6c", "ffffff") },
	};

	/// <summary>
	/// O raio sem arte: liso, e MACICO ate a beirada que a regra da pra quem nao tem linha na tabela
	/// (`ArteDeProjetil.MeiaEspessuraDoTronco`, 8 px). Ele ja foi mais fino que a regra (62%), sem enfeite
	/// nenhum cobrindo a diferenca -- o corte e o cruzamento aconteciam 3 px fora do que se via, e a
	/// bancada `--diagartedeki` mediu.
	/// </summary>
	private static readonly EstiloDeFeixe FeixeNeutro = new() { Cabeca = 9, Boca = 8, Brancura = 0.6f };

	// =====================================================================
	// AS BOLAS
	// =====================================================================
	private static readonly Dictionary<ArteDeKi, EstiloDeBola> Bolas = new()
	{
		// --- Icons/Techniques ---
		// `BasenioBlast` (Kill Driver): um ARO oco, amarelo de fabrica.
		[ArteDeKi.BasenioBlast] = new() { Forma = Forma.Anel, Raio = 14, Brancura = 0.6f, Tons = Rampa.De("ffff00", "ffff66", "ffffcc") },

		// `Kikoho`: a concha -- frente redonda, costas em espinho. A folha e escura e meio transparente.
		[ArteDeKi.Kikoho] = new() { Forma = Forma.Concha, Raio = 13, Brancura = 0.35f, Tons = Rampa.De("2a3a3a", "4a6a6a", "9ab0b0") },

		// `Kienzan`: a serra deitada.
		[ArteDeKi.Kienzan] = new() { Forma = Forma.Disco, Raio = 15, SemGiro = true, Tons = Rampa.De("545454", "777777", "a1a1a1") },

		// `KiHead` no estado `paralysis`: um estalo de faiscas e descarga. Amarelado de fabrica.
		[ArteDeKi.KiHead] = new() { Forma = Forma.Faisca, Raio = 9, Eletrico = 1, Brancura = 0.6f, Tons = Rampa.De("707070", "ffff66", "ffff99") },

		// --- Icons/Blasts: as bolas de raca, simples e carregada ---
		[ArteDeKi.Blast1] = new() { Raio = 4.5f, Rastro = 2.2f, Brancura = 0.6f },
		[ArteDeKi.Blast18] = new() { Raio = 6.5f, Rastro = 3.6f, Chama = 0.3f, Brancura = 0.65f, Tons = Rampa.De("464646", "858585", "b6b6b6") },
		[ArteDeKi.Blast5] = new() { Raio = 3.5f, Rastro = 0.8f, Brancura = 0.3f, Tons = Rampa.De("151515", "858585", "858585") },
		[ArteDeKi.Blast6] = new() { Raio = 6, Rastro = 1.4f, Brancura = 0.3f, Tons = Rampa.De("1c1c1c", "5b5b5b", "858585") },
		// o 7 do Yardrat: uma bolinha com outra girando em volta
		[ArteDeKi.Blast7] = new() { Raio = 3.5f, Rastro = 2, Pontilhado = 1, Pontos = 1, Tons = Rampa.De("232323", "4d4d4d", "9a9a9a") },
		[ArteDeKi.Blast8] = new() { Forma = Forma.Losango, Raio = 9, Rastro = 0.8f, Chama = 0.8f, Brancura = 0.35f, Tons = Rampa.De("1c1c1c", "4d4d4d", "858585") },
		// os dois do Android: o losango com o contorno em circuito -- aqui, em descarga
		[ArteDeKi.Blast10] = new() { Forma = Forma.Losango, Raio = 7.5f, Eletrico = 1, Brancura = 0.3f, Tons = Rampa.De("2a2a2a", "4d4d4d", "696969") },
		[ArteDeKi.Blast11] = new() { Forma = Forma.Losango, Raio = 10, Rastro = 0.6f, Eletrico = 1, Brancura = 0.3f, Tons = Rampa.De("2a2a2a", "4d4d4d", "696969") },
		// o 19 do Genie: nao e bola, e um punhado de brilhos
		[ArteDeKi.Blast19] = new() { Forma = Forma.Faisca, Raio = 7, Brancura = 0.7f, Tons = Rampa.De("4d4d4d", "8c8c8c", "afafaf") },
		// o 20 (Tiro Carregado): a bola cheia, de contorno escuro
		[ArteDeKi.Blast20] = new() { Raio = 9, Rastro = 0.9f, Brancura = 0.8f, Tons = Rampa.De("000817", "acabab", "c1cbe3") },
		// o 31 do Ogre: o dardo com um aro em volta
		[ArteDeKi.Blast31] = new() { Raio = 5.5f, Rastro = 2.6f, Aro = 1, Brancura = 0.6f, Tons = Rampa.De("151515", "696969", "afafaf") },
		// o 35: a bola de FOGO -- vermelho, laranja e branco de fabrica
		[ArteDeKi.Blast35] = new() { Raio = 9, Rastro = 1.1f, Chama = 1, Brancura = 0.7f, Tons = Rampa.De("ff0000", "fa9a10", "fdfdfe") },
		// o 28 (Bala Dispersa): a bola que incha e murcha
		[ArteDeKi.Blast28] = new() { Raio = 6.5f, Pulsar = 1, Brancura = 0.25f, Tons = Rampa.De("4d4d4d", "696969", "657e89") },
		// o 30 (Esfera Teleguiada): a bola com um colar de pontos
		[ArteDeKi.Blast30] = new() { Raio = 6, Pontilhado = 1, Pontos = 8, Brancura = 0.6f, Tons = Rampa.De("464646", "777777", "a8a8a8") },
		// o 12 (o padrao da tecnica inventada): o dardo fino
		[ArteDeKi.Blast12] = new() { Raio = 3.5f, Rastro = 3.2f, Brancura = 0.4f, Tons = Rampa.De("151515", "5b5b5b", "8c8c8c") },
		// o 14: o alvo de treino, aneis dentro de aneis -- rosa de fabrica
		[ArteDeKi.Blast14] = new() { Forma = Forma.Alvo, Raio = 14, Brancura = 0.4f, Tons = Rampa.De("ff0000", "ff0066", "ff00ff") },

		// `deathball2017purple2`: a DEATH BALL -- miolo escuro, casca roxa acesa, descargas. A folha tem 98x89.
		[ArteDeKi.DeathBall2017Purple2] = new() { Raio = 36, Escuro = 1, Eletrico = 1, Tons = Rampa.De("700878", "a040d0", "ffffff") },

		// `Blast - Spiraling Ki` (Spirit Gun): miolo branco com bracos em espiral.
		[ArteDeKi.BlastSpiralingKi] = new() { Forma = Forma.Vortice, Raio = 23, Brancura = 0.8f, Tons = Rampa.De("385898", "88d8f8", "f8f8f8") },

		// `Daitoppa`: a meia-lua de ar do Kiai. Palida de fabrica.
		[ArteDeKi.Daitoppa] = new() { Forma = Forma.Lamina, Raio = 14, Brancura = 0.3f, Tons = Rampa.De("8fd0cc", "aee9e7", "d8fffd") },

		// ============================ A GENKIDAMA TEM 96 PX DE RAIO, E NAO OS 150 DA FOLHA ============================
		// `SpiritBomb22017.png` e uma imagem de 450x450 com a bola ocupando uns 300 px de diametro: no
		// BYOND ela e MAIOR que tudo. Aqui a tela mostra 240 px de altura no zoom padrao -- com 150 de
		// raio o jogador nao veria a borda da propria bola. 96 px (tres tiles de raio) ainda e a maior
		// coisa que voa no jogo, e cabe na tela. A escala que o servidor manda (`+0,1` por pulso,
		// `SpiritBomb.dm:119-121`) multiplica isto, como multiplicava a folha.
		//
		// (v0.3.0) A COR E DELA, E NAO DE QUEM LANCA (`CorPropria`), e os tons sao os do anime (o dono mandou a imagem: *"algo
		// esferico azul com uma bola branca no centro"*): a borda num ciano forte, o manto claro, o miolo branco. Antes a tinta
		// do ki somava nos tons e a bola saia quase toda branca, com o halo da cor de quem a erguia (amarelado na foto medida).
		// =============================================================================================================
		[ArteDeKi.SpiritBomb] = new()
		{
			// (v0.3.0) O RAIO MORA NO CORE: o servidor tambem o le, pra por a bola em cima da cabeca e solta-la na frente do corpo.
			Raio = ArteDeProjetil.RaioDaGenkidama, Calma = 1, Brancura = 0.8f, CorPropria = new Color("5fd8ff"),
			Tons = Rampa.De("28c6ee", "a8f2ff", "ffffff"),
		},

		// ============================ A ESFERA DO HAKAI (2026-10-23, com a imagem do dono) ============================
		// Os dois tiros do kit do Deus da Destruicao, do Bills e de quem tem o titulo (`ArteDeProjetil`, a tabela): o desenho
		// e o bloco do Hakai do `EsferaDeKi.gdshader`, os tons os da imagem, e a cor e da arte (`CorPropria`), e nao do ki.
		// OS TAMANHOS SAO ESCOLHA (o dono deixou: "a esfera maior, a Fury menor"):
		//   * a DESTROYER SPHERE tem o raio do IMPACTO de uma bola (`Projetil.RaioDeImpacto`, meio tile): o que se ve e o
		//     que acerta, e ela e a maior das duas;
		//   * a FURY tem 10 px e gira o dobro (`Giro`): a menor, e a mais agitada. A VELOCIDADE do tiro nao mudou -- e regra,
		//     e no DM os dois andam igual (`walk(A, A.dir, 2)`, `GodOfDestruction.dm:286` e `:329`).
		// Nenhuma das duas tem rastro: a esfera da imagem e redonda, e a borda escura contornaria o rabo do cometa.
		// ==============================================================================================================
		[ArteDeKi.HakaiEsfera] = new()
		{
			Raio = Projetil.RaioDeImpacto, Hakai = 1, Brancura = 0.7f, CorPropria = CorDoHakai, Tons = TonsDoHakai,
		},
		[ArteDeKi.HakaiFuria] = new()
		{
			Raio = 10f, Hakai = 1, Giro = 2f, Brancura = 0.7f, CorPropria = CorDoHakai, Tons = TonsDoHakai,
		},

		// ============================ AS BALAS (v0.2.1, as armas de fogo) ============================
		// `Bullet.dmi`: doze pixels pretos -- um risco de chumbo, sem brilho nenhum.
		[ArteDeKi.Bala] = new() { Raio = 1.8f, Rastro = 2.4f, Brancura = 0.05f, SemTinta = true, Tons = Rampa.De("000000", "1c1c1c", "3a3a3a") },
		// `Bullet 3.dmi`: o chumbo da escopeta, preto com um miolo branco.
		[ArteDeKi.Chumbo] = new() { Raio = 2.4f, Rastro = 1.2f, Brancura = 0.5f, SemTinta = true, Tons = Rampa.De("000000", "2a2a2a", "ffffff") },
		// `Missile.dmi`: o corpo cinza e o fogo amarelo atras.
		[ArteDeKi.Missil] = new() { Raio = 5.5f, Rastro = 2.8f, Chama = 1, Brancura = 0.35f, SemTinta = true, Tons = Rampa.De("545454", "ffcc33", "ffff33") },
	};

	/// <summary>A bola sem arte: lisa, com um rastro curto.</summary>
	private static readonly EstiloDeBola BolaNeutra = new() { Raio = 6, Rastro = 1.5f, Brancura = 0.6f };

	/// <summary>
	/// O ESTILO DE RAIO desta arte.
	///
	/// ARTE DE BOLA NUM RAIO ACONTECE, e e legitimo: a tecnica customizada de RAIO pode escolher
	/// qualquer folha de `Techniques` (`ArteDeProjetil.PermitidasPara`), e la moram o disco e o aro.
	/// O raio sai no feitio neutro, com os TONS da arte escolhida -- quem escolheu o aro amarelo ganha
	/// um raio amarelo.
	/// </summary>
	public static EstiloDeFeixe EstiloDoFeixe(ArteDeKi a)
	{
		if (Feixes.TryGetValue(a, out EstiloDeFeixe? e)) return e;
		return Bolas.TryGetValue(a, out EstiloDeBola? b) ? FeixeNeutro with { Tons = b.Tons } : FeixeNeutro;
	}

	/// <summary>
	/// O ESTILO DE BOLA desta arte.
	///
	/// ARTE DE RAIO NUMA BOLA TAMBEM ACONTECE (o teleguiado customizado escolhe em `Techniques`, onde
	/// moram os Kamehamehas). A bola sai sendo a CABECA daquele raio voando sozinha -- o mesmo tamanho,
	/// a mesma chama, os mesmos tons --, que e literalmente o que a folha desenhava nesse caso.
	/// </summary>
	public static EstiloDeBola EstiloDaBola(ArteDeKi a)
	{
		if (Bolas.TryGetValue(a, out EstiloDeBola? b)) return b;
		if (!Feixes.TryGetValue(a, out EstiloDeFeixe? f)) return BolaNeutra;
		return new EstiloDeBola
		{
			Raio = f.Cabeca, Rastro = 1.2f, Chama = f.Chama, Eletrico = f.Eletrico,
			Brancura = f.Brancura, Tons = f.Tons,
		};
	}

	/// <summary>Esta arte tem estilo PROPRIO (e nao o neutro)? Pra bancada: toda entrada do enum tem que ter.</summary>
	public static bool TemEstilo(ArteDeKi a) => Feixes.ContainsKey(a) || Bolas.ContainsKey(a);

	internal static bool EFeixe(ArteDeKi a) => Feixes.ContainsKey(a);

	// =====================================================================
	// A CARGA NA MAO -- os nove desenhos da `BlastCharges.dmi`
	// =====================================================================
	/// <summary>Os tres cinzas da `BlastCharges.dmi`.</summary>
	private static readonly Rampa CinzaDeCarga = Rampa.De("2a2a2a", "545454", "9a9a9a");

	/// <summary>
	/// O BRILHO QUE SE JUNTA NA MAO antes de um raio, pelo `ChargeState` do personagem (1 a 9 -- ver
	/// `ArteDeProjetil.CargaDeRaio`). Sao nove folhas no original e nove estilos aqui, na mesma ordem:
	/// a estrela que pisca, as bolas com colar de pontos, a bolinha, a de quatro pontos, as de
	/// satelite, a grande e o redemoinho.
	/// </summary>
	public static EstiloDeBola EstiloDaCarga(int estado) => estado switch
	{
		1 => new() { Forma = Forma.Faisca, Raio = 6.5f, Brancura = 0.7f, Tons = CinzaDeCarga },
		2 => new() { Raio = 4.5f, Pontilhado = 1, Pontos = 8, Pulsar = 0.6f, Tons = CinzaDeCarga },
		3 => new() { Raio = 4.5f, Pontilhado = 1, Pontos = 6, Pulsar = 0.8f, Brancura = 0.7f, Tons = CinzaDeCarga },
		4 => new() { Raio = 3.5f, Pulsar = 1, Brancura = 0.6f, Tons = CinzaDeCarga },
		5 => new() { Raio = 4, Pontilhado = 1, Pontos = 4, Tons = CinzaDeCarga },
		6 => new() { Raio = 4.5f, Pontilhado = 1, Pontos = 1, Tons = CinzaDeCarga },
		7 => new() { Raio = 5, Pontilhado = 1, Pontos = 2, Brancura = 0.65f, Tons = CinzaDeCarga },
		8 => new() { Raio = 7.5f, Pulsar = 0.5f, Brancura = 0.7f, Tons = CinzaDeCarga },
		_ => new() { Forma = Forma.Vortice, Raio = 6, Brancura = 0.6f, Tons = CinzaDeCarga },
	};

	/// <summary>
	/// O NOME QUE O MENU DA TECNICA CUSTOMIZADA MOSTRA -- o `"[prefix]: [f]"` do `pick_game_icon`
	/// (`customattacks.dm:551`), que e literalmente `"Blasts: 12.dmi"`.
	///
	/// O rotulo e o NOME DO ARQUIVO do original e nao um apelido bonito, e isso e escolha: o catalogo
	/// tem 42 artes e quase nenhuma tem nome de jogo (o `28.dmi` nao se chama nada). Inventar apelidos
	/// seria inventar conteudo, e o original ja resolveu mostrando o arquivo. O desenho mudou; o nome
	/// pelo qual o jogador conhece cada um, nao.
	/// </summary>
	public static string Rotulo(ArteDeKi a)
	{
		(string pasta, string arquivo) = ArteDeProjetil.Folha(a);
		return pasta.Length == 0 ? "(padrao)" : $"{pasta}: {arquivo}{(arquivo.Contains('.') ? "" : ".dmi")}";
	}
}
