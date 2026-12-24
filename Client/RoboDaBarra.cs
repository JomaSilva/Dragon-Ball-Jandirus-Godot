using Godot;
using Jandirus.Core.Appearance;
using CorpoDeForma = Jandirus.Core.Forms.CorpoDeForma;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA BARRA (`--diagbarra`, o pedido 277, 2026-12-01). O dono: *"faça a barra de informaçoes de vida , ki etc q
/// ficam no canto superior esquerdo ser inspirado nessa aparencia, ter a imagem atual do rosto do personagem (a aparencia muda conforma
/// transforma tb) a barra amarela seria o ki, o ki em 100% ela fica cheia e brilhando pulsando lentamente, ao passar de 100% de ki, uma
/// barra roxa começa a subir cobrindo o amarelo (no estilo q era no budokai tenkaichi 3) teriam mais 2 barras abaixo do ki, a do vigor e
/// da nutriçao"*.
///
/// MEDE NA FOTO o painel de luta do canto (`PainelDeLuta`, `Barra`, `RostoNoPainel`), por grupos -- o barato primeiro, a carga e a
/// forma (o Super Saiyajin, sem cena) por ultimo:
///   B.  os pipelines: o controle (um material que ninguem desenha) monta, e o primeiro roxo e o primeiro halo nao;
///   H.  o painel no HUD: o canto (14,14), sem moldura, a chapa das letras embaixo, o tamanho que cabe, o nome em cima da faixa;
///   P.  os enfeites: a faixa de dois degraus, mais fechada embaixo, o rastro azul que some e o risco azul por cima do rosto;
///   V.  a vida: o verde-agua, o degrade, o brilho, a proporcao, o trilho, o traco do desmaio e o PALHA da vida recem-perdida;
///   K.  o Ki: os cinco gomos, a proporcao, parada abaixo de 100%, cheia e com o halo que pulsa a 100%, e o ROXO acima;
///   F.  o vigor e a nutricao: a proporcao, as quatro cores, a cascata, o teto e o numero vermelho;
///   L.  as legendas: o rotulo e o numero, o lugar, dentro da faixa;
///   R.  o rosto: o boneco do mundo, enquadrado e recortado, parado, que muda com a forma e volta, e fica de frente andando; o quadro
///       de frente, a cadencia, a tinta (o olho verde do SSJ1) e, no fim de tudo, o MACACO (o Oozaru, a folha grande) e a volta dele.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// NADA DE COORDENADA CRAVADA: todo ponto de amostra sai das portas de producao (`TrilhoNaTelaDeTeste`, `GomoNaTelaDeTeste`,
/// `MioloDoGomoNaTelaDeTeste`, `PainelDeLuta.NaTelaDeTeste` com as listas `FaixaDaVida`/`FaixaDeBaixo`/`Rastro`/`Risco`, o retangulo de
/// cada `Control`), e o ponto de tela vira pixel da foto pelo fator foto/tela (o do `RoboDaCutscene.TrechoDaBarraDeKi`). O MUNDO atras do
/// painel e a foto do mesmo passo com o HUD escondido -- com um fundo liso e claro do palco atras do canto, que da contraste a faixa
/// (ver o `Percurso`); o ROSTO e o que muda na foto quando so ele se esconde.
///
/// AS FOTOS (o dono as olha): `user://dbarra-NOME.png` (o quadro inteiro) e `user://dbarra-NOME-painel.png` (o painel de status com 12 px
/// de folga, ampliado 3x sem inventar cor) -- tiradas SEM o fundo do palco, com o mundo de verdade atras do painel.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13122 --kiteste --bpteste 3000000 --horateste 0.5 --campoteste 8 --semfauna
///         --diagbarra --raca Saiyan --conta bancada_dbarra_cn --nome Barrista
/// </summary>
public partial class RoboDaBarra : Node
{
	private const string P = "[dbarra] ";

	/// <summary>A folga de "e o mesmo pixel" (o mundo atras do painel, o rosto entre duas fotos): a do pedido.</summary>
	private const float FolgaDeIgual = 0.03f;

	/// <summary>Quanto a faixa escurece o mundo, no minimo (luminancia).</summary>
	private const double Escurece = 0.12;

	/// <summary>A diferenca (no canal que mais mudou) a partir da qual um pixel conta como mudado -- a do `RoboDaLava`.</summary>
	private const float LimiarDePixel = 0.1f;

	/// <summary>Quanto a media do miolo de um gomo pode diferir da cor do miolo (o arredondamento da beirada).</summary>
	private const float FolgaDoMiolo = 0.06f;

	// A PALETA ESPERADA (2026-12-01, o pedido 277): os valores do pedido, conferidos no `Tema.cs` e no contrato e medidos na foto da rodada
	// `ah4` (o miolo do Ki saiu 168,148,26; a capsula 246,226,60; o roxo do teto 91,42,168; o perigo 224,90,74 ...). Toda regua que diz "a
	// cor e X" compara com ELA, e nao com o `Tema`: lendo o `Tema`, a cor podia ser trocada por qualquer outra e a regua acompanhava. As
	// barras SOLTAS que o robo monta continuam com o `Tema` -- e assim que a producao as monta.
	private static readonly Color VidaEsperada = new("22e6bc"), VidaClaraEsperada = new("a6fbd6"), PalhaEsperada = new("d6dcc0");
	private static readonly Color KiEsperado = new("f6e23c"), MioloDoKiEsperado = new("a8941a"), MioloRoxoEsperado = new("5b2aa8");
	private static readonly Color NutricaoEsperada = new("f08a2e"), FaixaEsperada = new("101a2c");
	private static readonly Color DestaqueEsperado = new("f0a041"), PerigoEsperado = new("e05a4a"), TextoEsperado = new("e6e9f2");

	/// <summary>
	/// O VERDE DO OLHO DO SUPER SAIYAJIN (o `VerdeDoOlhoSuperSaiyajin` do `Formas.cs`, a escada inteira): a camada de olho e a
	/// `Eyes_Black.png`, PRETA em todo pixel aceso, e o verde so chega a ela pela tinta (SOMA) do material -- a regua R13.
	/// </summary>
	private static readonly Color OlhoDoSsjEsperado = new("40a060");

	// A GEOMETRIA ESPERADA DO DESENHO, em px do painel a 100% (o contrato: "5 gomos de 32 px com vao de 5"; o paralelogramo da foto do
	// dono, que a vida copia: o topo anda 0,6 da altura). Conferida na foto `dbarra-1-repouso.png` da `ah4`: na linha do meio do Ki cheio,
	// trechos de 33 e vaos de 4 com o corte de 0,10 (o pixel da beirada lisa entrou; com o corte da `MedirOsGomos` ele fica de fora); na
	// vida, a ponta anda 5 px entre a linha de cima e a de baixo do miolo (sete linhas: 4,2 pela conta, mais o fio que alisa a ponta).
	private const float GomoEsperado = 32f, VaoEsperado = 5f, InclinacaoEsperada = 0.6f;

	/// <summary>A conta do enquadramento do rosto, a do pedido: a altura acesa do corpo vezes a escala fica perto disto (o macaco de 96 px sai a 2x).</summary>
	private const double AlturaVezesEscalaEsperada = 150;

	/// <summary>
	/// AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.
	/// </summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("B0", "PIPELINES, o controle: um material que ninguem desenha monta pipeline (o contador do motor enxerga)"),
		("B1", "PIPELINES: o primeiro ROXO e o primeiro HALO (Ki de baixo de 100% pra uns 130%) nao montam pipeline"),
		("H1", "o painel de status esta em (14,14) e o painel de luta comeca nesse canto, do tamanho dele, a escala 1"),
		("H2", "SEM MOLDURA: um ponto do retangulo do painel fora de todo desenho e o MUNDO"),
		("H3", "a chapa das letras fica ABAIXO do painel de luta, dentro do status, escurece o mundo, e o BP e a % efetivo estao nela"),
		("H4", "o tamanho base do painel de status cabe (ate 417 x 270)"),
		("H5", "o NOME: o do personagem, em cima da faixa, desenhado em letra clara"),
		("H6", "NINGUEM PEGA O MOUSE: nenhum `Control` do painel de status para o clique (o mundo atras dele continua clicavel)"),
		("H7", "o CANTO DE ESCALAR o painel fica no canto de baixo a direita da CHAPA das letras (a caixa que se ve), e nao no ar"),
		("H8", "o canto de escalar ACOMPANHA a chapa das letras quando ela cresce (com o aviso SEM COMIDA ele continua no canto dela)"),
		("P1", "a FAIXA: no degrau da vida, longe de letra e barra, o mundo fica mais escuro e azulado"),
		("P2", "os DOIS DEGRAUS: a ponta direita do degrau da vida e faixa, e logo abaixo dela (fora do degrau de baixo) e mundo"),
		("P3", "a faixa e mais FECHADA EMBAIXO: perto do pe do degrau da vida ela cobre mais o mundo que perto do topo"),
		("P4", "o RASTRO azul: a direita do nome o azul sobe sobre o mundo mais que o vermelho, e ele SOME pra direita"),
		("P5", "o RISCO azul debaixo do busto: e azul, e a ponta (direita) e mais clara que o rabo (esquerda)"),
		("P6", "o risco passa POR CIMA do rosto: onde ele cruza o busto, o pixel e do risco"),
		("V1", "a vida CHEIA a 100%: a linha do meio inteira e verde-agua"),
		("V2", "o DEGRADE da vida: a ponta (90%) e mais clara que o comeco (10%)"),
		("V3", "o BRILHO da vida: no meio da barra a faixa de cima do miolo e mais clara que a de baixo"),
		("V4", "a PROPORCAO da vida: a 50% a fracao verde-agua da foto e 0,50, e o preenchimento e o texto batem com o servidor"),
		("V5", "o TRILHO da vida: a parte vazia e escura (mais que a faixa ao lado)"),
		("V6", "o TRACO do desmaio: em 20% do comprimento, e na foto a coluna dos 20% e mais clara que 5 px ao lado"),
		("V7", "o PALHA aparece: logo depois de cair de 100% pra 60%, o trecho de 65% a 95% e palha e ate 55% e verde-agua"),
		("V8", "o PALHA espera e encolhe: perto de 0,9 s depois ele esta no meio do caminho, e em ate 3 s some (volta o trilho)"),
		("V9", "a vida que SOBE engole o palha: o rastro acompanha o preenchimento, sem palha na foto"),
		("V10", "o NUMERO da vida e o valor arredondado, em cada estado medido"),
		("V11", "a barra que NAO MUDOU nao se redesenha quando a ficha chega (a vida, com o Ki regenerando e as fichas chegando)"),
		("V12", "o RECOMECO: a queda de 85% pra 40% deixa palha, e a mesma queda depois do `Recomecar()` nao deixa"),
		("V13", "a PRIMEIRA VIDA DO CORPO nao e golpe: com o HUD esquecido do corpo a barra desce sem palha; sem esquecer, a mesma descida deixa"),
		("V14", "a INCLINACAO da vida na foto: a ponta da linha de cima do miolo fica a direita da de baixo, 0,6 px por linha (+-1,5), nas duas pontas"),
		("V15", "depois que o palha some a vida PARA de se redesenhar: em 1 s, so um desenho por valor novo que chegou (nunca um por quadro)"),
		("V16", "o DEGRADE E DO COMPRIMENTO: a 50% o ponto dos 45% tem a cor que tinha a 100% (+-0,04), a da paleta nesse ponto"),
		("K1", "o Ki a 50%: os gomos 0 e 1 sao capsulas, o 2 esta enchendo, o 3 e o 4 sao so o traco; sem roxo e sem halo"),
		("K2", "a PROPORCAO do Ki: (capsulas + o amarelo do gomo que enche) / 5 e a razao, a 50% e a 27%"),
		("K3", "abaixo de 100% NAO ha halo e a barra fica PARADA (a foto nao muda, e ela so se redesenha quando chega ficha -- nunca por quadro)"),
		("K4", "o Ki a 100%: CHEIO, os cinco miolos da cor do miolo, sem roxo"),
		("K5", "o HALO: a 100% o pixel acima de uma capsula e mais amarelo que a faixa; a 50% o mesmo ponto e faixa"),
		("K6", "o PULSO: a 100% a luz do halo varia num periodo, a porta do halo passa por baixo de 0,5 e por cima de 0,85, e a barra se redesenha por quadro"),
		("K7", "o CORPO da capsula nao pulsa: a cor de cada miolo fica parada nas mesmas fotos"),
		("K8", "o RELOGIO PARADO de bancada: o halo nao muda e a barra nao se redesenha por quadro; devolvido, volta"),
		("K9", "o ROXO cobre da ESQUERDA: a uns 130% a sobrecarga e (valor-1)/(teto-1), e a fracao roxa da foto e ela, gomo a gomo"),
		("K10", "acima de 100% o amarelo continua CHEIO por baixo e o numero e o cru, na cor de destaque"),
		("K11", "o halo do gomo coberto e ROXO e o do descoberto e AMARELO"),
		("K12", "no TETO de carga o roxo cobre a barra: sobrecarga >= 0,9 e os cinco miolos roxos"),
		("K13", "o QUASE CHEIO: a 99,7% (o numero ja escreve 100%) a barra esta cheia e acesa; a 99,0% ainda nao"),
		("K14", "o FIO DE BRILHO da capsula: a linha clara de cima e mais azulada que a beirada de baixo"),
		("K15", "as PONTAS REDONDAS da capsula: o canto do gomo cheio e faixa, e o meio da linha de cima e capsula"),
		("K16", "CINCO GOMOS na foto: na linha do meio do Ki cheio, cinco trechos de capsula de 32 px e quatro vaos de 5 (+-2), iguais entre si"),
		("F1", "o VIGOR a uns 40%: a fracao verde da foto e a da ficha"),
		("F2", "a NUTRICAO a uns 30%: a fracao laranja da foto e a da ficha"),
		("F3", "as QUATRO CORES pela matiz: vida verde-agua, Ki amarelo, vigor verde, nutricao laranja -- e a nutricao longe do Ki"),
		("F4", "a CASCATA: vida, Ki, vigor e nutricao de cima pra baixo, cada uma mais curta que a de cima, dentro do painel e da janela"),
		("F5", "o TETO: 1 na vida, no vigor e na nutricao, e o trilho de Ki da ficha (> 1) no Ki"),
		("F6", "o numero VERMELHO abaixo de um quinto (o vigor a 10%), e na cor do texto de volta"),
		("F7", "o aviso SEM COMIDA sai na cor da barra de nutricao (o laranja do painel)"),
		("F8", "SO A VIDA TEM PALHA: o vigor e a nutricao que caem do cheio nao deixam palha -- depois do que enche, so o trilho escuro"),
		("L1", "cada barra tem o rotulo certo em MAIUSCULA e o numero num Label separado"),
		("L2", "o LUGAR das legendas: a da vida em cima da ponta direita da barra, as outras a direita, na altura do meio"),
		("L3", "as legendas caem DENTRO da faixa escura (os quatro cantos dentro de um dos degraus)"),
		("L4", "a LETRA: rotulo e numero de 11 px com contorno de 3 e 4 px de vao; o nome de 16 px com contorno de 5"),
		("L5", "nenhuma LEGENDA cobre barra nenhuma: as quatro caixas de letra ficam fora dos quatro corpos de barra"),
		("R1", "o ROSTO existe: tres camadas ou mais, e ele cobre boa parte da janela"),
		("R2", "o rosto e o BONECO: as folhas sao as da pilha de frente do boneco do jogador, na ordem"),
		("R3", "a escala do rosto e 4 (corpo de gente)"),
		("R4", "ENQUADRADO: o topo do que esta aceso no terco de cima da janela, e o meio dele no meio dela (12 px)"),
		("R5", "RECORTADO: entre o pe do painel e a chapa das letras, na coluna do rosto, e mundo (as pernas nao aparecem)"),
		("R6", "PARADO: duas fotos a 0,6 s iguais no rosto, e ele nao se refaz em 2 s"),
		("R7", "MUDA COM A FORMA: no SSJ1 as folhas mudam, continuam as do boneco, o dourado do rosto sobe e ele foi refeito"),
		("R8", "VOLTA: de novo na base, as folhas e a foto do rosto sao as do comeco"),
		("R9", "DE FRENTE: andando e de costas, o rosto continua o mesmo (as folhas e a foto)"),
		("R10", "PIXEL ART SEM BORRAR: o rosto ampliado tem as poucas cores da arte (filtro do pixel mais proximo)"),
		("R11", "a CADENCIA do rosto: parado, ele pergunta ao boneco 8 a 12 vezes em 2 s (cinco por segundo), e nao uma vez por quadro"),
		("R12", "o QUADRO DE FRENTE: cada camada do rosto e o quadro de frente de maior duracao da folha dela no boneco, refeito pelo robo"),
		("R13", "a TINTA chega ao rosto: no SSJ1 a iris do rosto e o verde de olho da forma (a arte do olho e preta), e no repouso nao e"),
		("R14", "o MACACO: no Oozaru o rosto e so a folha do macaco, na escala da conta (abaixo de 4), com o topo no terco de cima; e volta"),
		// (2026-12-21, o pedido 480) A prancha de 46 retratos, cada um com sua propria janela de 104 por 88.
		("R15", "as bases e formas da prancha usam as folhas pedidas e a foto foi gravada"),
		("R16", "os seis corpos humanos ficam a 4x, com a testa e as pupilas no mesmo lugar"),
		("R17", "as pupilas das outras bases ficam centradas em X = 52, mesmo com a cauda de lado"),
		("R18", "as pupilas ficam em Y = 60 e a cabeca cabe acima do risco, inclusive com antenas e cristas"),
		("R19", "as pontas dos chifres largos cabem na foto com os olhos no mesmo lugar"),
		("R20", "a larva e os dois bebes cabem inteiros, centrados acima do risco"),
		("R21", "o Namekuseijin gigante tem o mesmo busto do porte normal"),
		("R22", "Saibaman e Neo Tuffle conservam o rosto da propria folha"),
		// (2026-12-23, o pedido 481) O GoldIcer de 40 px virou o Frost dourado de 32, com os olhos vermelhos e a iris na propria folha.
		("R23", "o Frost dourado por cima de outra forma, sem cor escolhida, mostra os dois olhos vermelhos da folha centrados no painel"),
		("R24", "o Frost dourado de base tinge so a iris da folha, e a forma de arte antiga por cima dele alinha o corpo e a camada de olhos"),
		("R25", "HUD442.1 o chapeu fica sobre o cabelo no retrato, sem apagar o penteado"),
		("R26", "HUD442.2 o bone do Jotaro e o turbante continuam debaixo do cabelo"),
		("R27", "HUD442.3 Naraku, capacete e Henshin escondem o cabelo no boneco e no retrato"),
		("R28", "HUD442.4 sem o capacete voltam a assinatura, as folhas e os pixels do penteado inicial"),
		("R29", "HUD442.5 as duas pranchas do painel e do personagem foram gravadas"),
		("R30", "Janemba preserva as duas pupilas amarelas da folha centradas no painel, sem olhos sobrepostos"),
	];

	private int _ok, _falhou, _eu, _fichas;
	/// <summary>A altura da chapa das letras no repouso (H7), pra H8 ver que ela cresceu com o aviso.</summary>
	private float _alturaDasLetras;
	private readonly HashSet<string> _medidas = [];
	private bool _faunaAntes;

	/// <summary>O fundo liso atras do canto do painel, e a cor dele (cinza-claro, um nada azulado: nenhuma cor do painel). Ver `Percurso`.</summary>
	private CanvasLayer? _fundo;
	private static readonly Color CorDoFundo = new(0.74f, 0.75f, 0.78f);

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;
	private static double Agora => Time.GetTicksMsec() / 1000.0;

	// ---- o que um grupo deixa pro outro ----
	/// <summary>A foto do repouso, a mascara do rosto nela (pixels da foto que somem quando so o rosto some) e a janela dele na foto.</summary>
	private Image? _fotoBase;
	private HashSet<Vector2I> _mascaraBase = [];
	private Rect2I _janelaBase;
	private List<string> _folhasBase = [];
	private int _douradoBase = -1, _verdeBase = -1;

	/// <summary>O halo a 100% (o mais amarelo das fotos do pulso), e acima de cada gomo, a 50%, o que e faixa: a medida e a referencia.</summary>
	private double _amareloDoHalo = double.NaN;
	private double[] _amareloSemHalo = [], _roxoSemHalo = [];

	/// <summary>O ponto so de faixa da regua P1 (px do painel): a referencia do trilho escuro da V5.</summary>
	private Vector2 _pontoDeFaixa;

	/// <summary>A cor da vida a 100% no ponto dos 45% do comprimento (a regua V16 a compara com a vida a 50%).</summary>
	private Color? _vidaA45;

	/// <summary>A V10 junta um pedaco por estado da vida.</summary>
	private readonly List<string> _numerosDaVida = [];
	private bool _numerosDaVidaOk = true;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"{P}  OK   {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.Print($"{P}  FALHA   {nome}   [{detalhe}]"); }
	}

	/// <summary>Uma guarda de palco: o que tem de estar de pe pra regua seguinte medir alguma coisa. Reprovada, conta como falha.</summary>
	private bool Montagem(string nome, bool cond, string detalhe = "")
	{
		Afirmar($"(montagem) {nome}", cond, detalhe);
		return cond;
	}

	private void Regua(string id, bool cond, string detalhe)
	{
		_medidas.Add(id);
		Afirmar($"{id}. {Array.Find(Reguas, r => r.Id == id).Nome}", cond, detalhe);
	}

	private static void Nota(string texto) => GD.Print($"{P}  --   {texto}");

	public override void _Ready() => _ = Rodar();

	// (2026-12-14, o pedido 383) Os numeros sao da arte de frente aberta, em pixels da janela a 100%.
	// A folha de olhos tem duas colunas de 1 por 2. Na foto de gente a caixa delas vai de (44,56) ate (60,64).
	private enum GrupoDeFoto { Humano, Comum, Largo, Miudo, Gigante, Proprio, Ouro, Alto, Janemba }

	private sealed record Amostra(string Nome, GrupoDeFoto Grupo, RostoNoPainel Rosto, Rect2I Janela, string Folha, int Topo, int Largura)
	{
		public Rect2I Corpo, Olhos;
		public bool DuasPupilas, CamadaDeOlhos;
		public int Id480 => Novo480(Folha);
		// (2026-12-23, o pedido 481) Quem tem a iris pintada pela cor da ficha. O Saibaman e o Janemba trazem os olhos prontos na folha, e o
		// dourado por cima de outra forma fica sem cor escolhida, pra mostrar o vermelho dela.
		public bool IrisTingida => Id480 is >= 0 and not (130 or 303) && Grupo != GrupoDeFoto.Ouro;
	}

	// (Ensaio 480) Apenas os humanoides substituidos usam a geometria nova. Os outros mantem as provas do jogo.
	private static int Novo480(string folha) => folha switch
	{
		"Alien 10" => 0,
		"Konatsu" => 5,
		"Base_Skully" => 15,
		"Demon - Form 1" => 16,
		"Makyojin" => 31,
		"Namek Young" => 37,
		"NewBlackFemale" => 38,
		"NewBlackMale" => 39,
		"NewPaleFemale" => 40,
		"NewPaleMale" => 41,
		"NewTanFemale" => 42,
		"NewTanMale" => 43,
		"Spirit Doll" => 44,
		"Kid Buu" => 51,
		"Janemba" => 130,
		"Majin" => 131,
		"Majin1" => 132,
		"Female Majin" => 133,
		"female majin base (small)" => 134,
		"Majin - Form 2" => 135,
		"Majin - Form 3" => 136,
		"Majin - Form 4" => 137,
		"MajinForm5" => 138,
		"Bio Android 1" => 139,
		"Bio Android 2" => 140,
		"Bio Android 3" => 141,
		"Bio Android 6" => 142,
		"Bio Android - Form 5" => 143,
		// (2026-12-23, o pedido 481) O dourado do Frost.
		"GoldIcer" => 144,
		_ => -1,
	};

	// (2026-12-18, o pedido 442) Reutiliza o mesmo boneco e os mesmos espelhos do painel nas oito trocas.
	// Os arquivos esperados independem da classificacao de roupas. A ficha do jogador continua intacta.
	private async Tarefa AcessoriosNoRetrato442()
	{
		const string pasta = "res://Assets/Sprites/Clothes/";
		// (2026-12-21, o pedido 480) Spiked2 da ficha usa o Spikey do Generations no Saiyajin adulto.
		// (2026-12-23, o pedido 481) A folha dele agora mora em Generations/Cabelos.
		const string cabelo = "res://Assets/Sprites/Generations/Cabelos/Adulto/Spikey.png";
		const string anterior = "res://Assets/Sprites/Hair/Hair_Spiked2right.png";
		const int largura = 504, altura = 128;
		var cat = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
		var tela = new SubViewport { Name = "Retratos442", World2D = new World2D() };
		AddChild(tela);
		try
		{
			tela.Size = new Vector2I(largura, altura);
			tela.Disable3D = true;
			tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
			tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
			tela.AddChild(new ColorRect { Color = new Color("192b43"), Size = tela.Size });
			tela.AddChild(new ColorRect { Color = new Color("41627b"), Position = new Vector2(2, 2), Size = new Vector2(largura - 4, altura - 4) });
			var painel = new PainelDeLuta { Position = new Vector2(12, 14) };
			tela.AddChild(painel);
			painel.Vida.Valor = 1;
			painel.Ki.Valor = 0.85;
			painel.Vigor.Valor = 0.94;
			painel.Nutricao.Valor = 0.72;
			var rosto = painel.Rosto;
			var janela = new Rect2I((Vector2I)(painel.Position + rosto.Position), (Vector2I)RostoNoPainel.Janela);
			var modelo = new CharacterVisual { Position = new Vector2(444, 64), Scale = Vector2.One * 3 };
			tela.AddChild(modelo);
			modelo.SetProcess(false);

			(string Titulo, string Arquivo, bool Relogio)[] casos =
			[
				("Penteado original", "", false), ("Chapéu", "ClothesPimpHat", false),
				("Boné do Jotaro", "Clothes_JotaroCap", false), ("Turbante", "Clothes_Turban", false),
				("Naraku", "ClothesNaraku", false), ("Capacete", "Clothes Helmet", false),
				("Henshin!", "Clothes Helmet", true), ("Sem capacete", "", false)
			];
			using var prancha = Image.CreateEmpty(2 * largura, 2 * altura, false, Image.Format.Rgba8);
			var folhas = new List<string>[casos.Length];
			var assinaturas = new long[casos.Length];
			var pixels = new byte[casos.Length][];
			var ordemCerta = new bool[casos.Length];
			int salvas = 0;
			for (int i = 0; i < casos.Length; i++)
			{
				var (titulo, arquivo, relogio) = casos[i];
				var ficha = new Appearance { Cabelo = "Spiked2", CapaceteDoRelogio = relogio };
				ficha.Roupa.Add(new PecaDeRoupa(pasta + "Clothes_TankTopandPants.tres"));
				if (!relogio && arquivo.Length != 0) ficha.Roupa.Add(new PecaDeRoupa(pasta + arquivo + ".tres"));
				modelo.Vestir(cat, ficha, "Saiyan", "Male");
				modelo.SetMotion(Jandirus.Core.World.Facing.South, false);
				painel.Nome.Text = titulo;
				rosto.PosarDeTeste(modelo);
				await Desenhados(3);
				assinaturas[i] = modelo.AssinaturaDeFrente();
				folhas[i] = rosto.FolhasDeTeste;
				int penteado = folhas[i].IndexOf(cabelo);
				// (Ensaio 480) As chaves da ficha continuam as mesmas. As texturas de frente sao as da copia.
				string textura = arquivo switch
				{
					"ClothesPimpHat" or "Clothes_JotaroCap" or "Clothes_Turban" or "ClothesNaraku" or "Clothes Helmet" => arquivo,
					_ => "",
				};
				int peca = folhas[i].IndexOf(Geracoes480.Pasta + "Roupas/Adulto/" + textura + ".png");
				bool fechado = i is 4 or 5 or 6;
				bool ordem = i switch
				{
					1 => peca > penteado,
					2 or 3 => peca >= 0 && peca < penteado,
					4 or 5 or 6 => peca >= 0,
					_ => true
				};
				ordemCerta[i] = ordem && (penteado >= 0) == !fechado && modelo.TemCabeloVisivelDeTeste == !fechado
					&& !folhas[i].Contains(anterior) && folhas[i].Count(f => f == cabelo) == (fechado ? 0 : 1)
					&& folhas[i].Contains(Geracoes480.Pasta + "Roupas/Adulto/Clothes_TankTopandPants.png");

				using var foto = tela.GetTexture().GetImage();
				foto.Convert(Image.Format.Rgba8);
				using var recorte = foto.GetRegion(janela);
				pixels[i] = recorte.GetData();
				prancha.BlitRect(foto, new Rect2I(Vector2I.Zero, tela.Size), new Vector2I(i % 2 * largura, i % 4 / 2 * altura));
				if (i is 3 or 7)
				{
					string nome = i == 3 ? "1-chapeus" : "2-fechados";
					string caminho = ProjectSettings.GlobalizePath($"user://dbarra-442-{nome}.png");
					using var ampliada = prancha.GetRegion(new Rect2I(0, 0, 2 * largura, 2 * altura));
					ampliada.Resize(4 * largura, 4 * altura, Image.Interpolation.Nearest);
					if (ampliada.SavePng(caminho) == Error.Ok) { salvas++; Nota($"foto {caminho}"); }
				}
			}

			bool Mudou(int i) => assinaturas[i] != assinaturas[0] && !pixels[i].SequenceEqual(pixels[0]);
			void Comparar(string id, params int[] indices)
			{
				var erros = indices.Where(i => !ordemCerta[i] || !Mudou(i))
					.Select(i => $"{casos[i].Titulo} [{Nomes(folhas[i])}], ordem e visibilidade {ordemCerta[i]}, mudou {Mudou(i)}").ToList();
				Regua(id, ordemCerta[0] && erros.Count == 0, $"base [{Nomes(folhas[0])}] {string.Join(", ", erros)}");
			}
			Comparar("R25", 1);
			Comparar("R26", 2, 3);
			Comparar("R27", 4, 5, 6);
			Regua("R28", ordemCerta[0] && ordemCerta[7] && assinaturas[7] == assinaturas[0] && folhas[7].SequenceEqual(folhas[0])
				&& pixels[7].SequenceEqual(pixels[0]), $"antes [{Nomes(folhas[0])}], depois [{Nomes(folhas[7])}]");
			Regua("R29", salvas == 2, $"{salvas}/2 pranchas");
		}
		finally { tela.QueueFree(); }
	}

	private async Tarefa FotosDasBases()
	{
		var cat = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
		var tela = new SubViewport { Name = "FotosDasBases", World2D = new World2D() };
		AddChild(tela);
		try
		{
			tela.Size = new Vector2I(728, 968);
			tela.TransparentBg = true;
			tela.Disable3D = true;
			tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
			tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
			tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
			var fundo = new ColorRect { Color = new Color("101a2c"), Size = tela.Size };
			tela.AddChild(fundo);
			var fotos = new List<Amostra>();

			void Posar(string nome, string raca, Appearance ap, string folha, int topo, GrupoDeFoto grupo = GrupoDeFoto.Comum,
					   int largura = 0, string genero = "Male", CorpoDeForma forma = CorpoDeForma.Nenhum)
			{
				var lugar = new Vector2I(12 + fotos.Count % 6 * 120, 12 + fotos.Count / 6 * 120);
				fundo.AddChild(new ColorRect { Color = CorDoFundo, Position = lugar, Size = new Vector2(104, 88) });
				var legenda = new Label
				{
					Text = nome, Position = lugar + new Vector2I(-7, 90), Size = new Vector2(118, 20),
					HorizontalAlignment = HorizontalAlignment.Center, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
				};
				legenda.AddThemeFontSizeOverride("font_size", 13);
				fundo.AddChild(legenda);

				var modelo = new CharacterVisual { Visible = false };
				tela.AddChild(modelo);
				modelo.SetProcess(false);
				// Sem tinta a camada nova e transparente. Usar a cor da ficha nas bases elegiveis para medir a iris.
				// (2026-12-23, o pedido 481) Menos no dourado por cima de outra forma, que mostra o vermelho da propria folha (a R23).
				if (Novo480(folha) >= 0 && grupo != GrupoDeFoto.Ouro) ap.CorOlho = new Jandirus.Core.Appearance.Rgb(48, 124, 160);
				modelo.Vestir(cat, ap, raca, genero);
				if (ap.FormasDeFrost.Count == 3) modelo.CorpoDaForma(Jandirus.Core.Forms.Catalogo.Def("frost6"));
				else if (forma != CorpoDeForma.Nenhum) modelo.CorpoDaForma(forma);
				var rosto = new RostoNoPainel { Position = lugar };
				tela.AddChild(rosto);
				rosto.PosarDeTeste(modelo);
				modelo.QueueFree();
				fotos.Add(new(nome, grupo, rosto, new Rect2I(lugar, new Vector2I(104, 88)), folha, topo, largura));
			}

			string[] tons = ["Pale", "Tan", "Black"];
			foreach (string genero in new[] { "Male", "Female" })
				for (int i = 0; i < tons.Length; i++)
					Posar($"Humano {genero[0]}{i + 1}", "Human", new() { Corpo = i }, $"New{tons[i]}{genero}", 28, GrupoDeFoto.Humano, genero: genero);

			Posar("Majin M1", "Majin", new(), "Majin", 10);
			Posar("Majin M2", "Majin", new() { Corpo = 1 }, "Majin1", 10);
			Posar("Majin antigo", "Majin", new() { Corpo = 2 }, "Kid Buu", 10);
			Posar("Majin F1", "Majin", new(), "Female Majin", 10, genero: "Female");
			Posar("Majin F2", "Majin", new() { Corpo = 1 }, "female majin base (small)", 10, genero: "Female");
			Posar("Majin puro", "Majin", new() { Corpo = 104 }, "MajinForm5", 12, forma: CorpoDeForma.MajinPuro);

			for (int i = 1; i <= 3; i++)
				Posar($"Bio {i}", "BioAndroid", new() { Corpo = i }, $"Bio Android {i}", i == 3 ? 4 : 8);
			Posar("Bio Golden", "BioAndroid", new() { Corpo = 3 }, "Bio Android 6", 4, forma: CorpoDeForma.BioGolden);
			Posar("Bio Max", "BioAndroid", new() { Corpo = 3 }, "Bio Android - Form 5", 4, forma: CorpoDeForma.BioMax);
			Posar("Larva", "BioAndroid", new(), "Cell Larva", 6, GrupoDeFoto.Miudo, 96);

			Posar("Frost", "Frost Demon", new() { FormasDeFrost = ["Frostdemon Form 4"] }, "Frostdemon Form 4", 28);
			Posar("Frost largo", "Frost Demon", new() { FormasDeFrost = ["Changeling 1 Large"] }, "Changeling 1 Large", 18, GrupoDeFoto.Largo, 93);
			Posar("Demon 1", "Demon", new() { Corpo = 1 }, "Demon - Form 1", 20);
			Posar("Demon 2", "Demon", new() { Corpo = 2 }, "Demon4", 12);
			Posar("Demon 3", "Demon", new() { Corpo = 3 }, "DemonForm1", 18, GrupoDeFoto.Largo, 96);
			Posar("Satan", "Demon", new() { Corpo = 4 }, "Satan", 27, GrupoDeFoto.Largo, 84);

			Posar("Namek", "Namekian", new() { Tom = 1 }, "Namek Young", 28);
			Posar("Namek gigante", "Namekian", new() { Tom = 1, Gigante = true }, "Namek Young", 28, GrupoDeFoto.Gigante);
			Posar("Saibaman", "Saibaman", new(), "Saibaman - Form 1", 28, GrupoDeFoto.Proprio, 56);
			Posar("Neo Tuffle", "Tsujin", new() { CorpoDoTuffle = true }, "Bebi 1 Alt", 28, GrupoDeFoto.Proprio, 64);
			Posar("Bebe M", "Human", new() { Bebe = true }, "Baby Boy", 8, GrupoDeFoto.Miudo, 56);
			Posar("Bebe F", "Human", new() { Bebe = true }, "Baby Girl", 8, GrupoDeFoto.Miudo, 56, "Female");

			Posar("Androide", "Android", new(), "GochekAndroid", 8);
			Posar("Alien", "Alien", new() { Corpo = 13 }, "Demon3", 4);
			Posar("Arlian", "Arlian", new(), "Arlian", 12);
			Posar("Spirit Doll", "SpiritDoll", new(), "Spirit Doll", 20);
			Posar("Kai M", "Kai", new(), "Konatsu", 28);
			Posar("Kai F", "Kai", new(), "Alien 10", 28, genero: "Female");
			for (int i = 1; i <= 4; i++)
				Posar($"Majin saga {i}", "Majin", new() { Corpo = 100 + i }, $"Majin - Form {i}", i == 1 ? 16 : 10);
			Posar("Demon", "Demon", new(), "Base_Skully", 28);
			Posar("Makyo", "Makyo", new(), "Makyojin", 28);
			const string normal = "Frostdemon Form 4", ouro = "GoldIcer";
			Posar("Frost a dourado", "Frost Demon", new() { FormasDeFrost = [normal, ouro, normal] }, ouro, 30, GrupoDeFoto.Ouro);
			Posar("Frost dourado", "Frost Demon", new() { FormasDeFrost = [ouro] }, ouro, 30, GrupoDeFoto.Alto);
			Posar("Dourado a Frost", "Frost Demon", new() { FormasDeFrost = [ouro, normal, ouro] }, normal, 28, GrupoDeFoto.Alto);
			Posar("Janemba", "Demon", new() { Corpo = Jandirus.Core.Races.EvolucaoDemonio.PrimeiroCorpo }, "Janemba", 12, GrupoDeFoto.Janemba);

			await Desenhados(3);
			string caminho = ProjectSettings.GlobalizePath("user://dbarra-10-bases.png");
			using var prancha = tela.GetTexture().GetImage();
			bool gravou = prancha != null && !prancha.IsEmpty() && prancha.SavePng(caminho) == Error.Ok;
			if (gravou) Nota($"foto {caminho}");

			// Sem o fundo, a caixa do alfa e a silhueta visivel depois do recorte. Depois apagar so as outras
			// folhas nos espelhos desta prancha. O que sobra e a iris desenhada, sem perguntar ao enquadramento.
			fundo.Visible = false;
			await Desenhados(3);
			using var corpos = tela.GetTexture().GetImage();
			var faltam = new List<string>();
			foreach (var f in fotos)
			{
				using var corpo = corpos.GetRegion(f.Janela);
				f.Corpo = corpo.GetUsedRect();
				string folha = Geracoes480.PngDoCorpo((f.Id480 > 200 ? "V" : "A") + f.Id480);
				var quadros = f.Rosto.QuadrosDeTeste;
				bool confere = f.Id480 == -1
					? f.Rosto.FolhasDeTeste.Any(q => q.EndsWith("/" + f.Folha + ".png", StringComparison.Ordinal))
					: quadros.OfType<AtlasTexture>().Any(q => FolhaDe(q) == folha && q.Region == new Rect2(0, 0, 32, 32));
				if (f.Grupo == GrupoDeFoto.Humano)
				{
					string tom = f.Id480 switch
					{
						40 or 41 => "fbe4c4",
						42 or 43 => "e4b991",
						38 or 39 => "c3936f",
						_ => throw new InvalidOperationException(f.Nome),
					};
					confere &= Distancia(corpo.GetPixel(52, 44), new Color(tom)) < .015f;
				}
				if (!f.Corpo.HasArea() || !confere) faltam.Add($"{f.Nome} pediu {f.Folha} ({f.Id480}), recebeu [{Nomes(f.Rosto.FolhasDeTeste)}]");
				foreach (var espelho in f.Rosto.GetNode<Node2D>("Pilha").GetChildren().OfType<Sprite2D>())
				{
					if (FolhaDe(espelho.Texture).EndsWith("/Eyes_Black.png", StringComparison.Ordinal))
						f.CamadaDeOlhos |= espelho.Visible;
					else espelho.Visible = false;
				}
			}
			Regua("R15", gravou && fotos.Count == 46 && faltam.Count == 0, $"foto {gravou}, {fotos.Count} amostras, faltam [{string.Join(", ", faltam)}]");
			await Desenhados(3);
			using var olhos = tela.GetTexture().GetImage();
			foreach (var f in fotos)
			{
				using var recorte = olhos.GetRegion(f.Janela);
				f.Olhos = recorte.GetUsedRect();
				if (!f.IrisTingida) continue;

				// (2026-12-21, o pedido 480) Os Majins tem uma linha de iris. Na Forma Pura os centros ficam a dois pixels de distancia.
				// (2026-12-23, o pedido 481) O Frost dourado tambem tem uma linha so.
				const int k = 4;
				int meia = f.Id480 switch { 141 or 142 or 143 => 3 * k, 31 or 44 or 138 => 3 * k / 2, _ => 2 * k };
				int altura = f.Id480 is 51 or 144 or >= 131 and <= 138 ? k : 2 * k;
				var esquerda = new Rect2I(52 - meia, 60 - altura / 2, k, altura);
				var direita = new Rect2I(52 + meia - k, 60 - altura / 2, k, altura);
				f.DuasPupilas = f.CamadaDeOlhos && f.Olhos == new Rect2I(52 - meia, 60 - altura / 2, 2 * meia, altura);
				for (int y = esquerda.Position.Y; y < esquerda.End.Y && f.DuasPupilas; y++)
					for (int x = 52 - meia; x < 52 + meia; x++)
					{
						var ponto = new Vector2I(x, y);
						bool dentro = esquerda.HasPoint(ponto) || direita.HasPoint(ponto);
						Color pixel = recorte.GetPixel(x, y);
						f.DuasPupilas &= dentro ? pixel.A > .99f && Distancia(pixel, new Color("307ca0")) < .015f : pixel.A == 0;
					}
				foreach (var espelho in f.Rosto.GetNode<Node2D>("Pilha").GetChildren().OfType<Sprite2D>())
					if (espelho.Visible && espelho.Material is ShaderMaterial m) m.SetShaderParameter("tinta", Vector3.Zero);
			}

			// Sem mudar a geometria nem esconder a iris, a tinta neutra devolve o desenho da base.
			await Desenhados(3);
			using var semTinta = tela.GetTexture().GetImage();
			foreach (var f in fotos)
			{
				if (!f.IrisTingida) continue;
				using var recorte = semTinta.GetRegion(f.Janela);
				f.DuasPupilas &= !recorte.GetUsedRect().HasArea();
			}

			void Conferir(string id, GrupoDeFoto grupo, int esperadas, Func<Amostra, bool> certa)
			{
				var lote = fotos.Where(f => f.Grupo == grupo).ToArray();
				var erros = lote.Where(f => !certa(f)).Select(f => $"{f.Nome} corpo {f.Corpo} olhos {f.Olhos}").ToArray();
				Regua(id, lote.Length == esperadas && erros.Length == 0, $"{lote.Length}/{esperadas} amostras {string.Join(", ", erros)}");
			}

			// Medicoes independentes do alfa das folhas de frente, recortadas na janela do painel.
			// A ponta da cauda nao serve para centralizar a cabeca. Os zooms antigos continuam nas reguas dos monstros.
			static Rect2I Busto(int folha) => folha switch
			{
				0 or 5 or 39 or 41 or 43 => new(24, 32, 56, 56),
				15 => new(16, 24, 72, 64),
				16 or 37 => new(24, 28, 56, 60),
				31 or 44 => new(22, 32, 60, 56), // Makyo e Spirit Doll. Pupilas nas colunas 14 e 16 da arte de frente.
				38 or 40 or 42 => new(28, 32, 48, 56),
				51 or >= 131 and <= 137 => new(24, 10, 56, 78),
				130 => new(20, 12, 84, 76),
				138 => new(22, 10, 60, 78),
				139 => new(16, 8, 72, 80),
				140 => new(24, 12, 56, 76),
				141 or 142 or 143 => new(20, 8, 64, 80),
				144 => new(24, 30, 56, 58),
				_ => throw new InvalidOperationException($"Folha A{folha} sem medida"),
			};
			static bool Enquadrada(Amostra f) => f.Corpo == Busto(f.Id480)
				&& f.Rosto.EscalaDeTeste == (f.Grupo == GrupoDeFoto.Gigante ? 2 : 4);
			// (2026-12-23, o pedido 481) Os dois olhos da propria folha, na foto: a cor enche as duas caixas e nao acende em mais nenhum ponto da janela.
			bool OlhosDaFolha(Amostra f, Color cor, Rect2I esquerdo, Rect2I direito)
			{
				using var recorte = corpos.GetRegion(f.Janela);
				for (int y = 0; y < 88; y++)
					for (int x = 0; x < 104; x++)
					{
						var ponto = new Vector2I(x, y);
						Color pixel = recorte.GetPixel(x, y);
						if ((esquerdo.HasPoint(ponto) || direito.HasPoint(ponto)) != (pixel.A > .99f && Distancia(pixel, cor) < .015f)) return false;
					}
				return true;
			}
			var pupilas = new Rect2I(44, 56, 16, 8);
			Conferir("R16", GrupoDeFoto.Humano, 6, f => f.DuasPupilas && Enquadrada(f));
			Conferir("R17", GrupoDeFoto.Comum, 27, f => f.Id480 >= 0
				? f.DuasPupilas && f.Olhos.Position.X + f.Olhos.End.X == 104
				: f.Olhos.Position.X == 44 && f.Olhos.End.X == 60);
			Conferir("R18", GrupoDeFoto.Comum, 27, f => f.Id480 >= 0
				? f.DuasPupilas && f.Olhos.Position.Y + f.Olhos.End.Y == 120 && Enquadrada(f)
				: f.Olhos.Position.Y == 56 && f.Olhos.End.Y == 64 && f.Corpo.Position.Y == f.Topo);
			Conferir("R19", GrupoDeFoto.Largo, 3, f => f.Olhos == new Rect2I(46, 57, 12, 6) && f.Corpo.Position.Y == f.Topo
				&& f.Corpo.Size.X == f.Largura && f.Corpo.Position.X > 0 && f.Corpo.End.X < 104);
			Conferir("R20", GrupoDeFoto.Miudo, 3, f => !f.Olhos.HasArea() && f.Corpo == new Rect2I(52 - f.Largura / 2, f.Topo, f.Largura, 80 - 2 * f.Topo));
			Conferir("R21", GrupoDeFoto.Gigante, 1, f => f.DuasPupilas && Enquadrada(f)
				&& f.Corpo == fotos.Single(n => n.Nome == "Namek").Corpo && f.Rosto.EscalaDeTeste == 2);
			// (2026-12-23, o pedido 481) A camada de olhos nao pode nem estar na pilha: numa folha nova sem iris ela nao acende ponto nenhum, e a
			// foto sozinha nao a veria.
			Conferir("R22", GrupoDeFoto.Proprio, 2, f => !f.CamadaDeOlhos && !f.Olhos.HasArea()
				&& f.Corpo == new Rect2I(52 - f.Largura / 2, 28, f.Largura, 60));
			Conferir("R23", GrupoDeFoto.Ouro, 1, f => Enquadrada(f) && !f.Olhos.HasArea()
				&& OlhosDaFolha(f, Colors.Red, new Rect2I(44, 58, 4, 4), new Rect2I(56, 58, 4, 4)));
			Conferir("R24", GrupoDeFoto.Alto, 2, f => f.Id480 >= 0 ? f.DuasPupilas && Enquadrada(f)
				: f.Olhos == pupilas && f.Corpo.Position.Y == f.Topo);
			Conferir("R30", GrupoDeFoto.Janemba, 1, f => Enquadrada(f) && !f.CamadaDeOlhos && !f.Olhos.HasArea()
				&& OlhosDaFolha(f, Colors.Yellow, new Rect2I(40, 56, 4, 8), new Rect2I(60, 56, 4, 8)));
		}
		finally { tela.QueueFree(); }
	}

	private async Tarefa Rodar()
	{
		_faunaAntes = Jandirus.Core.Npc.Animais.Ligado;
		try { await Percurso(); }
		catch (Exception e)
		{
			Montagem("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.Print(e.ToString());
		}
		finally { Desmontar(); }
		Fechar();
	}

	/// <summary>Devolve o que o palco mexeu: a chave do relogio, o HUD, o rosto e o risco, a tecla de andar, a fauna e o corpo inteiro.</summary>
	private void Desmontar()
	{
		Barra.RelogioParadoDeTeste = false;
		if (_fundo != null && IsInstanceValid(_fundo)) _fundo.QueueFree();
		Godot.Input.ActionRelease(Teclas.NomeNoMotor("move_up"));
		if (Hud.Instancia is { } hud && IsInstanceValid(hud))
		{
			hud.Visible = true;
			PainelDeLuta p = hud.PainelDeLutaDeTeste;
			if (IsInstanceValid(p))
			{
				p.Rosto.Visible = true;
				if (p.GetNodeOrNull<Control>("Risco") is { } risco) risco.Visible = true;
			}
		}
		Jandirus.Core.Npc.Animais.Ligado = _faunaAntes;
		if (C is { } cli) cli.SheetUpdated -= ContarFicha;
		if (S is { } srv && _eu != 0)
		{
			srv.InteiroNaFoto(_eu);
			srv.KiDeTeste(_eu, 1.0);
		}
	}

	private void Fechar()
	{
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		// O VEREDITO NA ULTIMA LINHA: e com ele que a regex de fim do lancador casa
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	private void ContarFicha(Jandirus.Net.SheetState _) => _fichas++;

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	// (2026-12-18, o pedido 437) O alvo vem do servidor. As cores sao lidas no quadro desenhado, nao na ficha.
	private async Tarefa Silhuetas437(GameClient cli, GameServer srv, Hud hud)
	{
		if (hud.FindChild("Mira", true, false) is not ZonePicker mira || hud.FindChild("Corpo", true, false) is not BodyDoll corpo)
		{
			Afirmar("HUD437.0 o par de paineis", false);
			return;
		}
		// (2026-12-21, o pedido 480) A idade nao cria outra silhueta para um Majin ou para o Janemba.
		// O corpo 51 dos saves e adulto e o 138 da Forma Pura usa a silhueta do Kid Buu.
		bool MesmoCorpo480(int id, int indice)
		{
			foreach (string folha in PaletaCorpo481.Caminhos)
			{
				if (Geracoes480.Numero(folha) != id) continue;
				if (PaletaCorpo481.TemJovem(folha)) return false;
				foreach (bool jovem in new[] { false, true })
				{
					string caminho = Geracoes480.ParaPainel(folha, jovem);
					if (caminho != folha || Silhueta.DaFolha(caminho, false).Numero != indice + 1) return false;
				}
				return true;
			}
			return false;
		}
		int[] indices480 = [120, 28, 29, 27, 30, 112, 113, 114, 115];
		bool iguais480 = MesmoCorpo480(51, 51);
		for (int k = 0; k < indices480.Length; k++) iguais480 &= MesmoCorpo480(130 + k, indices480[k]);
		Afirmar("HUD480.1 Janemba e Majins mantem a silhueta da ficha em ambas as idades", iguais480);
		Afirmar("HUD480.2 Estágios do Bio na mira e nos ferimentos", Enumerable.Range(0, 3).All(i => MesmoCorpo480(139 + i, 107 + i)));
		bool CorEm(Image? img, Control painel, int x, int y, string hex)
		{
			if (img == null) return false;
			Vector2 ponto = painel.GetGlobalTransformWithCanvas() * new Vector2(3 * x + 1.5f, 3 * y + 1.5f) * Fator(img);
			if (!new Rect2I(Vector2I.Zero, img.GetSize()).HasPoint((Vector2I)ponto)) return false;
			return Distancia(img.GetPixelv((Vector2I)ponto), new Color(hex)) < 0.035f;
		}
		// (2026-12-20, o pedido 468) Ler o resultado na tela, inclusive o boneco a 2x da aba Corpo.
		bool Linha(Image? foto, Control painel, int x, int y)
		{
			if (foto == null || !painel.IsVisibleInTree()) return false;
			Vector2 p = painel.GetGlobalTransformWithCanvas() * new Vector2(x + .5f, y + .5f) * Fator(foto);
			if (!new Rect2I(Vector2I.Zero, foto.GetSize()).HasPoint((Vector2I)p)) return false;
			var px = foto.GetPixelv((Vector2I)p);
			return Math.Max(Math.Max(px.R, px.G), px.B) < .38f;
		}
		// (2026-12-20, o pedido 469) O centro da cabeca conserva so a cor do estado. As divisoes ficam entre os membros.
		bool Lisa(Image? foto, Control painel, string tom, int inicio)
		{
			if (foto == null || !painel.IsVisibleInTree()) return false;
			var origem = painel.GetGlobalTransformWithCanvas();
			Vector2 escala = Fator(foto);
			var tela = new Rect2I(Vector2I.Zero, foto.GetSize());
			var esperado = new Color(tom);
			for (int y = inicio; y < inicio + 13; y++)
				for (int x = 38; x < 58; x++)
				{
					var pos = (Vector2I)(origem * new Vector2(x + .5f, y + .5f) * escala);
					if (!tela.HasPoint(pos) || Distancia(foto.GetPixelv(pos), esperado) >= .035f) return false;
				}
			return true;
		}
		bool Contornos(Image? foto, Control painel) =>
			Linha(foto, painel, 35, 50) && Linha(foto, painel, 60, 50) && Linha(foto, painel, 48, 53)
			&& Linha(foto, painel, 48, 65) && Linha(foto, painel, 47, 72);
		int meio = 0, majin = 0;
		try
		{
			cli.SendAlvo(0);
			cli.SendAim(0);
			srv.InteiroNaFoto(_eu);
			await Ate(() => CenaDaChegada.NaTelaDeTeste == null && corpo.CaudaNaTelaDeTeste && mira.PodeMirarRabo, 8);
			await Segundos(.35);
			using var livre = await Foto("437-1-livre");
			Afirmar("HUD469.1 cabeca lisa nos dois paineis", Lisa(livre, mira, "8cd2eb", 22) && Lisa(livre, corpo, "22ee22", 22));
			Afirmar("HUD468.2 ombros, tronco e pernas com a mesma cor continuam separados", Contornos(livre, mira) && Contornos(livre, corpo));
			mira.ClicarDeTeste(15, 23);
			bool cabeca = cli.ZonaMirada == 1;
			mira.ClicarDeTeste(12, 16);
			bool braco = cli.ZonaMirada == 4;
			mira.ClicarDeTeste(13, 16);
			Afirmar("HUD468.3 cabeca e os dois lados do contorno entre braco e torax", cabeca && braco && cli.ZonaMirada == 2);
			cli.SendAim(0);
			Afirmar("HUD437.1 o rabo solto e azul e sua vida e verde", CorEm(livre, mira, 27, 20, "8cd2eb") && CorEm(livre, corpo, 27, 20, "22ee22"));

			meio = srv.PalcoV21_Figurante(_eu, "Halfbreed", "", 3);
			// (2026-12-21, o pedido 480) A segunda base tem a antena comprida que o clique de HUD437.5 deve atingir.
			majin = srv.PalcoV21_Figurante(_eu, "Majin", "", -3, corpo: 1);
			await Ate(() => World.Instancia?.VisualDe(meio) != null && World.Instancia?.VisualDe(majin) != null, 6);
			cli.SendAlvo(meio);
			await Ate(() => mira.PodeMirarRabo, 4);
			mira.ClicarDeTeste(28, 12);
			srv.FerirNaFoto(_eu, "Braco direito", .50);
			srv.FerirNaFoto(_eu, "Mao direita", .50);
			srv.FerirNaFoto(_eu, "Perna esquerda", .70);
			srv.FerirNaFoto(_eu, "Pe esquerdo", .70);
			srv.FerirNaFoto(_eu, "Rabo", .30);
			await Ate(() => cli.Corpo.Exists(p => p.Nome == "Rabo" && p.Vida < 40), 3);
			using var alvo = await Foto("437-2-cauda");
			Afirmar("HUD437.2 a cauda do mestico acende sozinha", cli.ZonaMirada == 6 && CorEm(alvo, mira, 27, 20, "ff453d")
				&& CorEm(alvo, mira, 15, 14, "8cd2eb"));
			Afirmar("HUD437.3 cauda ferida tem sua propria cor", CorEm(alvo, corpo, 27, 20, "ff2200") && CorEm(alvo, corpo, 15, 14, "22ee22"));
			Afirmar("HUD437.4 lados anatomicos e faixas independentes", CorEm(alvo, corpo, 9, 16, "ff8a00") && CorEm(alvo, corpo, 22, 16, "22ee22")
				&& CorEm(alvo, corpo, 12, 25, "22ee22") && CorEm(alvo, corpo, 19, 25, "ffe400"));

			var menu = MenuJogo.Instancia!;
			menu.Abrir();
			try
			{
				menu.IrPara("Body");
				await Desenhados(12);
				using var aba = await Foto("468-9-corpo");
				var grande = menu.PaginaDeTeste("Body")?.FindChildren("*", "", true, false).OfType<BodyDoll>().FirstOrDefault(c => c.IsVisibleInTree());
				Afirmar("HUD469.4 a aba Corpo tambem deixa a cabeca lisa", grande != null && Lisa(aba, grande, "22ee22", 22));
				Afirmar("HUD468.4 a aba Corpo amplia as divisoes e a lesao", grande != null
					&& Contornos(aba, grande) && CorEm(aba, grande, 9, 16, "ff8a00"));
			}
			finally { menu.Fechar(); }
			await Desenhados(4);
			cli.SendAlvo(majin);
			await Ate(() => !mira.PodeMirarRabo && cli.ZonaMirada == 0, 2);
			mira.ClicarDeTeste(28, 12);
			bool semCauda = !mira.PodeMirarRabo && cli.ZonaMirada == 0;
			mira.ClicarDeTeste(16, 30);
			using var outro = await Foto("437-3-majin");
			Afirmar("HUD469.5 mira vermelha lisa no Majin sem trocar o dono",
				Lisa(outro, mira, "ff453d", 28) && Lisa(outro, corpo, "22ee22", 22));
			Afirmar("HUD437.5 troca para o Majin limpa a cauda e permite mirar na antena sem mudar o dono", semCauda && cli.ZonaMirada == 1
				&& CorEm(outro, mira, 15, 2, "ff453d") && CorEm(outro, mira, 15, 14, "ff453d") && corpo.CaudaNaTelaDeTeste);

			cli.SendAlvo(meio);
			mira.ClicarDeTeste(28, 12);
			bool comRabo = cli.ZonaMirada == 6;
			bool perdeu = srv.PalcoV30_RaboPerdido(meio, 600);
			bool soltou = await Ate(() => !mira.PodeMirarRabo && cli.ZonaMirada == 0, 4);
			mira.ClicarDeTeste(28, 12);
			Afirmar("HUD437.6 o alvo perde a cauda sem perder a trava", comRabo && perdeu && soltou && cli.AlvoId == meio && cli.ZonaMirada == 0);
			using var inimigo = await Foto("438-8-inimigo");
			Afirmar("HUD438.4 a cauda do inimigo some da mira sem tirar a minha", soltou && CorEm(inimigo, mira, 27, 20, "172435")
				&& CorEm(inimigo, mira, 15, 14, "8cd2eb") && CorEm(inimigo, corpo, 27, 20, "ff2200"));
			cli.SendAlvo(0);
			srv.InteiroNaFoto(_eu);
			// (2026-12-18, o pedido 438) Dois cortes no mesmo jogador. So o que regenera aparece roxo.
			bool SemTexto() => !corpo.GetChildren().OfType<Label>().Any(l => l.Visible);
			await Ate(() => mira.PodeMirarRabo, 3);
			bool cortou = srv.PalcoV30_RaboPerdido(_eu, 0, definitivo: false);
			bool temporaria = await Ate(() => cli.Corpo.Exists(p => p.Nome == "Rabo" && p.Decepado && !p.Perdido) && !mira.PodeMirarRabo, 3);
			mira.ClicarDeTeste(28, 12);
			using var roxa = await Foto("438-6-temporaria");
			Afirmar("HUD438.1 cauda recuperavel fica roxa sem texto e nao recebe clique", cortou && temporaria && corpo.CaudaNaTelaDeTeste
				&& SemTexto() && cli.ZonaMirada == 0 && CorEm(roxa, corpo, 27, 20, "9b30ff") && CorEm(roxa, mira, 27, 20, "172435"));
			bool regenerou = srv.PalcoV30_TentarRegenerarRabo(_eu);
			bool voltou = await Ate(() => mira.PodeMirarRabo && corpo.CaudaNaTelaDeTeste, 3);
			using var inteira = await Foto("438-7-regenerada");
			Afirmar("HUD438.2 cauda volta a 70% e recebe mira", regenerou && voltou && CorEm(inteira, corpo, 27, 20, "ffe400")
				&& CorEm(inteira, mira, 27, 20, "8cd2eb"));
			srv.InteiroNaFoto(_eu);
			mira.ClicarDeTeste(28, 12);
			bool propria = cli.ZonaMirada == 6 && srv.PalcoV30_RaboPerdido(_eu, 600);
			bool aberta = await Ate(() => cli.Corpo.Exists(p => p.Nome == "Rabo" && p.Decepado) && !mira.PodeMirarRabo, 4);
			using var corte = await Foto("437-4-corte");
			Afirmar("HUD438.3 cauda definitiva ja some com ferida aberta", aberta && cli.Corpo.Exists(p => p.Nome == "Rabo" && p.Perdido)
				&& !srv.PalcoV30_TentarRegenerarRabo(_eu) && !corpo.CaudaNaTelaDeTeste && SemTexto()
				&& CorEm(corte, corpo, 27, 20, "192739") && CorEm(corte, mira, 27, 20, "172435"));
			srv.PalcoV30_PassarOTempoDaFerida(601);
			bool fechou = await Ate(() => SemTexto() && !cli.Corpo.Exists(p => p.Nome == "Rabo"), 4);
			srv.InteiroNaFoto(_eu);
			await Segundos(.35);
			using var fim = await Foto("437-5-cicatriz");
			Afirmar("HUD437.7 a cauda perdida de vez nao volta ao curar", propria && aberta && fechou && !mira.PodeMirarRabo && !corpo.CaudaNaTelaDeTeste
				&& cli.ZonaMirada == 0 && CorEm(fim, mira, 27, 20, "172435") && CorEm(fim, corpo, 27, 20, "192739"));
		}
		finally
		{
			cli.SendAlvo(0);
			cli.SendAim(0);
			srv.PalcoV30_DevolverORabo(_eu);
			srv.InteiroNaFoto(_eu);
			if (meio != 0) srv.PalcoV21_TirarOFigurante(meio);
			if (majin != 0) srv.PalcoV21_TirarOFigurante(majin);
		}
	}

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null && Hud.Instancia != null, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo nasceu e o HUD esta de pe", pronto)) return;
		// ESTE MUNDO E MEU? Com a porta tomada o `--host` nao vira servidor e o cliente entra no mundo de OUTRA sessao -- e este robo fere,
		// transforma e esvazia o corpo (a guarda do `RoboDeMostrador`).
		if (!Montagem("o servidor deste mundo roda neste processo (o `--host` subiu)", S is { Running: true }, "porta tomada: nada foi forcado")) return;
		GameClient cli = C!;
		GameServer srv = S!;
		_eu = cli.LocalId;
		Hud hud = Hud.Instancia!;
		PainelDeLuta p = hud.PainelDeLutaDeTeste;
		cli.SheetUpdated += ContarFicha;

		// O AQUECIMENTO ANTES DE TUDO: o ensaio dos efeitos caindo no meio de uma foto alonga os quadros (a licao do `RoboDoTempoParado`)
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		// O MEIO-DIA E O CEU LIMPO: de noite o mundo escurece e a faixa deixa de se distinguir dele
		cli.SendVerbo("admin_meio_dia");
		srv.EmbateDeFoto_CeuLimpo(_eu);
		Jandirus.Core.Npc.Animais.Ligado = false;
		await EsperarOCeuLimpo();
		await Segundos(2.0);
		Nota($"janela {GetViewport().GetVisibleRect().Size}; trilho de Ki da ficha {cli.Sheet.TrilhoDeKi:0.###}; nome {cli.LocalName}");

		// O FUNDO DO PALCO: um retangulo cinza-claro ATRAS do canto do painel (camada 0: por cima do mundo, por baixo do HUD). A faixa do
		// painel e meio transparente, e o que se mede nela e quanto ela cobre o que esta atras: a grama do campo de teste e escura
		// (luz 0,2-0,26, medida na rodada `ah2`) e tem textura -- a faixa quase nao a escurece, e as reguas da faixa ficavam sem contraste.
		// Com o fundo liso e claro o "mundo" de toda regua e ele. As fotos COM NOME (as que o dono olha) saem sem ele: ver `Foto`.
		_fundo = new CanvasLayer { Name = "FundoDoPalcoDaBarra", Layer = 0 };
		_fundo.AddChild(new ColorRect { Color = CorDoFundo, Size = new Vector2(460, 300), MouseFilter = Control.MouseFilterEnum.Ignore });
		AddChild(_fundo);
		await Desenhados(3);
		Image? comFundo = await FotoDoMundo();
		Color noFundo = comFundo != null ? Media3(comFundo, new Vector2(230, 150)) : default;
		if (!Montagem("o fundo do palco aparece atras do painel (por cima do mundo)", comFundo != null && Distancia(noFundo, CorDoFundo) <= 0.02f,
					  $"no meio do fundo {Rgb(noFundo)}, a cor dele {Rgb(CorDoFundo)}"))
			return;

		await Pipelines(srv, p.Ki);
		await Repouso(cli, srv, hud, p);
		await KiAbaixoDe100(cli, srv, p);
		await AVida(srv, p);
		await VigorENutricao(cli, srv, p);
		await KiAcimaDe100(cli, srv, p);
		await Andando(p);
		await AForma(cli, srv, p);
		await OMacaco(cli, srv, p);
		await FotosDasBases();
		await AcessoriosNoRetrato442();
		await RelogioDoTreino(srv, hud);
		await Silhuetas437(cli, srv, hud);
	}

	// (2026-12-15, o pedido 390) Mesmo jogador, sem reenviar a ficha nem reconstruir o HUD.
	private async Tarefa RelogioDoTreino(GameServer srv, Hud hud)
	{
		Label tempo = hud.RelogioDoTreinoDeTeste;
		try
		{
			srv.AquecerNaFoto(_eu, 0.95, 0);
			await Segundos(0.5);
			bool parcial = !tempo.Visible;
			srv.AquecerNaFoto(_eu, 1, 0);
			bool cheio = await Ate(() => tempo.IsVisibleInTree() && tempo.Text.EndsWith("5:00"), 6);
			await Segundos(1.2);
			Rect2 t = tempo.GetGlobalRect(), e = hud.EfetivoNaTelaDeTeste;
			Afirmar("AQ3. so a barra cheia mostra 5:00 fixo sob o efetivo", parcial && cheio && tempo.Text.EndsWith("5:00")
				&& t.Position.Y >= e.End.Y && Mathf.Abs(t.End.X - e.End.X) < 2, $"{tempo.Text} em {t}, efetivo {e}");
			await Foto("10-aquecimento");
			srv.AquecerNaFoto(_eu, 0, 64000);
			bool corre = await Ate(() => tempo.Text.EndsWith("1:03"), 6) && await Ate(() => tempo.Text.EndsWith("1:02"), 5);
			srv.AquecerNaFoto(_eu, 0, 1600);
			bool fim = await Ate(() => tempo.Text.EndsWith("0:01"), 5) && await Ate(() => !tempo.Visible && tempo.Text == "", 5);
			Afirmar("AQ4. a contagem perde segundos e some ao expirar", corre && fim, $"{tempo.Text}, corre {corre}, fim {fim}");
		}
		finally { srv.AquecerNaFoto(_eu, 0, 0); }
	}

	// =====================================================================
	// B -- os pipelines (o molde da regua A0 do `RoboDaLava`)
	// =====================================================================
	private async Tarefa Pipelines(GameServer srv, Barra ki)
	{
		// (a contagem e do motor inteiro: o robo espera o ensaio e a FILA DE NASCIMENTO da zona esvaziar -- corpo que chega e desenho novo)
		for (int i = 0; i < 80 && srv.PorNascerNoPovoamentoDeTeste > 0; i++) await Segundos(0.5);
		if (!Montagem("o ensaio do aquecimento terminou e a fila de nascimento da zona esvaziou",
					  Aquecimento.Ensaiou && srv.PorNascerNoPovoamentoDeTeste == 0,
					  $"ensaiou {Aquecimento.Ensaiou}; {srv.PorNascerNoPovoamentoDeTeste} por nascer"))
			return;

		// B0: o CONTROLE, na camada do HUD -- um `unshaded` que SUBTRAI, que ninguem desenha
		var controle = new CanvasItemMaterial
		{
			LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
			BlendMode = CanvasItemMaterial.BlendModeEnum.Sub,
		};
		Vector2 meio = GetViewport().GetVisibleRect().Size / 2;
		int doControle = await PipelinesDoPrimeiroDesenho(() => new Sprite2D
		{
			Texture = new AtlasTexture { Atlas = Fogo.Radial(LuzDeKi.RaioDaTextura), Region = new Rect2(64, 64, 32, 32) },
			Material = controle,
			Position = meio,
		});
		Regua("B0", doControle >= 1, $"o controle montou {doControle} pipeline(s) no primeiro desenho");

		// B1: de um Ki abaixo de 100% pra uns 130%: a barra ganha o ROXO e o HALO no mesmo quadro. E desenho a mao, com o material
		// padrao do canvas, que o lobby ja montou: o contador do motor nao pode andar.
		srv.KiDeTeste(_eu, 0.5);
		bool abaixo = await Ate(() => ki.Valor is > 0.4 and < 0.6 && ki.HaloDeTeste == 0f && ki.SobrecargaDeTeste == 0, 3);
		await Desenhados(3);
		await Segundos(0.3);
		ulong antes = Contador();
		srv.KiDeTeste(_eu, 1.3);
		bool acima = await Ate(() => ki.SobrecargaDeTeste > 0 && ki.HaloDeTeste > 0f, 3);
		await Desenhados(3);
		ulong depois = Contador();
		Regua("B1", abaixo && acima && depois == antes,
			  $"abaixo de 100% antes {abaixo}; roxo e halo na tela {acima} (sobrecarga {ki.SobrecargaDeTeste:0.000}, halo {ki.HaloDeTeste:0.00}); "
			  + $"{(long)(depois - antes)} pipeline(s) montada(s) nos 3 quadros");
	}

	/// <summary>
	/// QUANTAS PIPELINES UM PRIMEIRO DESENHO MONTA: o que <paramref name="monta"/> devolve fica na tela, numa camada no lugar da do HUD (a 1),
	/// por tres quadros desenhados -- a contagem do proprio motor antes e depois (a do `RoboDaLava`).
	/// </summary>
	private async System.Threading.Tasks.Task<int> PipelinesDoPrimeiroDesenho(Func<Node> monta)
	{
		var palco = new CanvasLayer { Name = "PalcoDaBarra", Layer = 1 };
		AddChild(palco);
		await Segundos(0.3);
		ulong antes = Contador();
		palco.AddChild(monta());
		await Desenhados(3);
		ulong depois = Contador();
		palco.QueueFree();
		await Segundos(0.3);
		return (int)(depois - antes);
	}

	private static ulong Contador() => RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);

	// =====================================================================
	// O REPOUSO -- tudo a 100%: H, P, L, V1-V3, V14, F3-F5, K4, K6-K8, K14, K16, R1-R6, R10-R12 (e o controle da R13)
	// =====================================================================
	private async Tarefa Repouso(GameClient cli, GameServer srv, Hud hud, PainelDeLuta p)
	{
		bool cheio = await Encher(srv, p);
		Montagem("(repouso) vida, Ki, vigor e nutricao no cheio", cheio, Valores(p));
		await Segundos(0.5);
		Image? foto = await Foto("1-repouso");
		Image? mundo = await FotoDoMundo();
		Image? semRosto = await FotoSemRosto(p);
		if (!Montagem("(repouso) as fotos sairam: com o HUD, sem ele e sem o rosto", foto != null && mundo != null && semRosto != null,
					  "headless nao renderiza: suba com janela"))
			return;

		MedirOPainel(cli, hud, p, foto!, mundo!);
		await MedirOsEnfeites(p, foto!, mundo!);
		MedirAsLegendas(p);
		MedirACheia(srv, p, foto!);
		await MedirOKiCheio(p);
		await MedirORosto(p, foto!, mundo!, semRosto!);
	}

	// ---- H ----
	private void MedirOPainel(GameClient cli, Hud hud, PainelDeLuta p, Image foto, Image mundo)
	{
		Rect2 status = Hud.RetanguloDoStatus ?? default, luta = NaTela(p);
		Regua("H1", Perto(status.Position, new Vector2(14, 14)) && hud.EscalaDoStatusDeTeste == 1f && Perto(luta.Position, new Vector2(14, 14))
					&& Perto(luta.Size, PainelDeLuta.Tamanho),
			  $"status {status}, escala {hud.EscalaDoStatusDeTeste}; painel de luta {luta} (tamanho {PainelDeLuta.Tamanho})");

		// H2: a direita do degrau de baixo e abaixo do degrau da vida, a meio caminho da ponta do painel -- a primeira altura em que o
		// ponto nao cai em letra nenhuma
		Vector2? livre = null;
		for (float y = PainelDeLuta.FaixaDeBaixo[0].Y + 4; y < PainelDeLuta.Tamanho.Y - 2 && livre == null; y += 4)
		{
			float borda = NaReta(PainelDeLuta.FaixaDeBaixo[1], PainelDeLuta.FaixaDeBaixo[2], y);
			var candidato = new Vector2((borda + PainelDeLuta.Tamanho.X) / 2, y);
			if (Livre(p, p.NaTelaDeTeste(candidato)) && !Geometry2D.IsPointInPolygon(candidato, PainelDeLuta.FaixaDeBaixo)
				&& !Geometry2D.IsPointInPolygon(candidato, PainelDeLuta.FaixaDaVida))
				livre = candidato;
		}
		if (livre is { } h2)
		{
			Vector2 t = p.NaTelaDeTeste(h2);
			float d = Distancia(Media3(foto, t), Media3(mundo, t));
			Regua("H2", d <= FolgaDeIgual, $"ponto {h2} do painel (tela {t}): foto {Rgb(Media3(foto, t))}, mundo {Rgb(Media3(mundo, t))}, diferenca {d:0.000}");
		}
		else Regua("H2", false, "nenhum ponto livre a direita do degrau de baixo");

		// H3: a chapa irma do painel de luta
		var chapa = p.GetParent()?.GetNodeOrNull<PanelContainer>("Letras");
		if (chapa != null)
		{
			Rect2 r = NaTela(chapa);
			Vector2 dentro = new(r.Position.X + 3, r.Position.Y + r.Size.Y / 2);
			double queda = Lum(Media3(mundo, dentro)) - Lum(Media3(foto, dentro));
			string bp = hud.TextoDeBpDeTeste, efetivo = hud.TextoDeEfetivoDeTeste;
			Regua("H3", r.Position.Y >= luta.End.Y - 0.5f && status.Grow(0.5f).Encloses(r) && queda >= Escurece
						&& bp.StartsWith("BP ", StringComparison.Ordinal) && efetivo.EndsWith("% efetivo", StringComparison.Ordinal),
				  $"chapa {r}, pe do painel de luta {luta.End.Y}, status {status}; escurece {queda:0.000}; \"{bp}\" / \"{efetivo}\"");
		}
		else Regua("H3", false, "nao ha `PanelContainer` \"Letras\" irmao do painel de luta");

		// H7: a alca de 18 px que escala o painel mora no canto da CHAPA -- o retangulo inteiro do status e 104 px mais largo (o painel
		// de luta), e naquele canto so ha o mundo. O ponto da foto fica a 3 px da beira direita da chapa (dentro da alca, fora das letras).
		Rect2 alca = hud.AlcaDoStatusDeTeste.GetGlobalRect(), letras = Hud.RetanguloDasLetras ?? default;
		_alturaDasLetras = letras.Size.Y;
		Vector2 naAlca = new(letras.End.X - 3, letras.End.Y - 9);
		double quedaNaAlca = Lum(Media3(mundo, naAlca)) - Lum(Media3(foto, naAlca));
		Regua("H7", Perto(alca.End, letras.End) && Perto(alca.Size, new Vector2(18, 18)) && alca.HasPoint(naAlca)
					&& letras.End.X < status.End.X - 50 && quedaNaAlca >= Escurece,
			  $"alca {alca}; a chapa das letras termina em {letras.End}, o status em {status.End}; dentro da alca o mundo escurece {quedaNaAlca:0.000}");

		Vector2 tamanho = hud.BaseDoStatusDeTeste;
		Regua("H4", tamanho.X <= 417 && tamanho.Y <= 270, $"base do status {tamanho}");

		// H5: a porta do Hud E o `Label` do painel. So a porta (o `_nome` do Hud) passaria com o Hud escrevendo num `Label` que ninguem
		// desenha (um `_nome = new Label()` no `MontarEsquerda`, no lugar do `_luta.Nome`): o painel ficaria no "..." de fabrica.
		Rect2 nome = NaTela(p.Nome);
		float topoDaFaixa = p.NaTelaDeTeste(PainelDeLuta.FaixaDaVida[0]).Y;
		int claros = Contar(foto, NaFoto(foto, nome), c => Lum(c) > 0.85);
		Regua("H5", hud.NomeDesenhadoDeTeste == cli.LocalName && p.Nome.Text == cli.LocalName && nome.End.Y <= topoDaFaixa + 2 && claros >= 10,
			  $"desenhado \"{hud.NomeDesenhadoDeTeste}\", no painel \"{p.Nome.Text}\", do cliente \"{cli.LocalName}\"; pe do nome {nome.End.Y}, "
			  + $"topo da faixa {topoDaFaixa}; {claros} pixel(s) claro(s)");

		// H6: a arvore inteira do painel de status (o `PanelContainer` avo do painel de luta: a chapa das letras e irma dele). Um `Control`
		// que para o clique ali taparia o mundo atras do painel -- o painel antigo era todo `Ignore`.
		var param = new List<string>();
		int controles = ContarOsQueParam(p.GetParent()?.GetParent() ?? p, param);
		Regua("H6", controles >= 12 && param.Count == 0,
			  $"{controles} `Control`(s) no painel de status; param o clique: {(param.Count == 0 ? "nenhum" : string.Join(", ", param))}");
	}

	/// <summary>Conta os `Control` debaixo de um no (ele incluso) e anota os que param o clique do mouse (`MouseFilter.Stop`).</summary>
	private static int ContarOsQueParam(Node no, List<string> param)
	{
		int n = 0;
		if (no is Control c)
		{
			n++;
			if (c.MouseFilter == Control.MouseFilterEnum.Stop) param.Add($"{c.Name} ({c.GetType().Name})");
		}
		foreach (Node filho in no.GetChildren()) n += ContarOsQueParam(filho, param);
		return n;
	}

	// ---- P ----
	private async Tarefa MedirOsEnfeites(PainelDeLuta p, Image foto, Image mundo)
	{
		Barra vida = p.Vida;
		// P1: entre o rastro e a vida, a um quarto da barra
		_pontoDeFaixa = new Vector2(vida.Position.X + 0.25f * vida.Size.X, (PainelDeLuta.Rastro[2].Y + vida.Position.Y) / 2);
		Vector2 t1 = p.NaTelaDeTeste(_pontoDeFaixa);
		Color f1 = Media3(foto, t1), m1 = Media3(mundo, t1);
		Regua("P1", Livre(p, t1) && Lum(m1) - Lum(f1) >= Escurece && f1.B > f1.R,
			  $"ponto {_pontoDeFaixa} (livre {Livre(p, t1)}): foto {Rgb(f1)} luz {Lum(f1):0.000}, mundo {Rgb(m1)} luz {Lum(m1):0.000}");

		// P2: na ponta do degrau da vida alem do fim do degrau de baixo, entre o pe da barra e o pe do degrau; e logo abaixo
		float y2 = (vida.Position.Y + vida.Size.Y + PainelDeLuta.FaixaDaVida[2].Y) / 2;
		float x2 = (PainelDeLuta.FaixaDeBaixo[1].X + NaReta(PainelDeLuta.FaixaDaVida[1], PainelDeLuta.FaixaDaVida[2], y2)) / 2;
		Vector2 ponta = new(x2, y2), abaixo = new(x2, PainelDeLuta.FaixaDeBaixo[0].Y + 4);
		Vector2 tp = p.NaTelaDeTeste(ponta), ta = p.NaTelaDeTeste(abaixo);
		bool livres = Livre(p, tp) && Livre(p, ta) && !Geometry2D.IsPointInPolygon(abaixo, PainelDeLuta.FaixaDeBaixo);
		float dAbaixo = Distancia(Media3(foto, ta), Media3(mundo, ta));
		Regua("P2", livres && Faixa(foto, mundo, tp) && dAbaixo <= FolgaDeIgual,
			  $"ponta {ponta}: foto {Rgb(Media3(foto, tp))}, mundo {Rgb(Media3(mundo, tp))}; abaixo {abaixo}: diferenca {dAbaixo:0.000}; livres {livres}");

		// P3: a cobertura (alfa) estimada perto do topo e do pe do degrau da vida, na coluna da P1
		Vector2 topo = new(_pontoDeFaixa.X, PainelDeLuta.FaixaDaVida[0].Y + 2), pe = new(_pontoDeFaixa.X, y2);
		double aTopo = Cobertura(foto, mundo, p.NaTelaDeTeste(topo)), aPe = Cobertura(foto, mundo, p.NaTelaDeTeste(pe));
		Regua("P3", Livre(p, p.NaTelaDeTeste(topo)) && Livre(p, p.NaTelaDeTeste(pe)) && aPe > aTopo + 0.05,
			  $"cobertura estimada: {aTopo:0.00} perto do topo {topo}, {aPe:0.00} perto do pe {pe} (NaN = mundo escuro demais pra estimar)");

		// P4: na linha de baixo do rastro, logo a direita do nome e perto do fim dele
		float yr = PainelDeLuta.Rastro[2].Y - 1;
		Vector2 comeco = new(p.Nome.Position.X + p.Nome.Size.X + 4, yr), fim = new(PainelDeLuta.Rastro[1].X - 10, yr);
		double gComeco = GanhoAzul(foto, mundo, p.NaTelaDeTeste(comeco)), gFim = GanhoAzul(foto, mundo, p.NaTelaDeTeste(fim));
		Regua("P4", Livre(p, p.NaTelaDeTeste(comeco)) && gComeco > 0.03 && gComeco > gFim + 0.03,
			  $"o azul sobre o vermelho, contra o mundo: {gComeco:0.000} em {comeco}, {gFim:0.000} em {fim}");

		// P5: o meio do risco no rabo (o 2o ponto) e perto da ponta (entre o 4o e o 5o)
		Vector2 rabo = NoRisco(PainelDeLuta.Risco[1].X), pontaDoRisco = NoRisco((PainelDeLuta.Risco[3].X + PainelDeLuta.Risco[4].X) / 2);
		Color cr = Pixel(foto, p.NaTelaDeTeste(rabo)), cp = Pixel(foto, p.NaTelaDeTeste(pontaDoRisco));
		Regua("P5", cr.B > cr.R + 0.2f && cp.B > cp.R + 0.2f && Lum(cp) > Lum(cr) + 0.05,
			  $"rabo {rabo} {Rgb(cr)} luz {Lum(cr):0.000}; ponta {pontaDoRisco} {Rgb(cp)} luz {Lum(cp):0.000}");

		// P6: sem o risco, onde o busto aparece debaixo dele (o que some quando o rosto tambem some); com ele, o pixel e o do risco
		await MedirORiscoPorCima(p, foto);
	}

	private async Tarefa MedirORiscoPorCima(PainelDeLuta p, Image foto)
	{
		Control? risco = p.GetNodeOrNull<Control>("Risco");
		if (risco == null) { Regua("P6", false, "nao ha o `Control` \"Risco\" no painel"); return; }
		Image? semRisco, semNada;
		risco.Visible = false;
		try
		{
			semRisco = await Foto();
			p.Rosto.Visible = false;
			try { semNada = await Foto(); }
			finally { p.Rosto.Visible = true; }
		}
		finally { risco.Visible = true; }
		await Desenhados(3);
		if (semRisco == null || semNada == null) { Regua("P6", false, "sem foto"); return; }

		// os centros de pixel do painel dentro da janela do rosto que caem INTEIROS no risco (o ponto e os quatro vizinhos a 0,75 px dentro
		// do contorno dele): o risco e fino, e um pixel da beirada mistura a cor dele com a do busto
		Rect2 janela = new(p.Rosto.Position, RostoNoPainel.Janela);
		Vector2[] contorno = PainelDeLuta.Risco;
		foreach (Vector2 noPainel in Enumerable.Range((int)janela.Position.Y, (int)janela.Size.Y)
					 .SelectMany(y => Enumerable.Range((int)janela.Position.X, (int)janela.Size.X).Select(x => new Vector2(x + 0.5f, y + 0.5f))))
		{
			bool inteiro = true;
			foreach (Vector2 d in (Vector2[])[Vector2.Zero, new(0.75f, 0), new(-0.75f, 0), new(0, 0.75f), new(0, -0.75f)])
				inteiro &= Geometry2D.IsPointInPolygon(noPainel + d, contorno);
			if (!inteiro) continue;
			Vector2 t = p.NaTelaDeTeste(noPainel);
			Color busto = Pixel(semRisco, t);
			if (Distancia(busto, Pixel(semNada, t)) <= LimiarDePixel) continue;
			Color agora = Pixel(foto, t);
			Regua("P6", agora.B > agora.R + 0.2f && Distancia(agora, busto) > 0.15f,
				  $"em {noPainel} do painel: com o risco {Rgb(agora)}, o busto debaixo dele {Rgb(busto)}");
			return;
		}
		Regua("P6", false, "o busto nao chega ao risco dentro da janela do rosto: nao ha onde medir");
	}

	// ---- L ----
	private void MedirAsLegendas(PainelDeLuta p)
	{
		// (o rotulo da nutricao leva acento: e texto que o jogador le -- escrito aqui por escape, o arquivo fica ASCII)
		(Barra Qual, string Rotulo)[] barras =
			[(p.Vida, "VIDA"), (p.Ki, "KI"), (p.Vigor, "VIGOR"), (p.Nutricao, "NUTRI\u00c7\u00c3O")];
		bool l1 = true, l2 = true, l3 = true, l4 = true;
		var d1 = new List<string>();
		var d2 = new List<string>();
		var d3 = new List<string>();
		var d4 = new List<string>();
		var caixas = new List<(string Nome, Rect2 Caixa)>();
		var corpos = new List<(string Nome, Rect2 Corpo)>();
		Vector2[] faixaDaVida = [.. PainelDeLuta.FaixaDaVida.Select(v => p.NaTelaDeTeste(v))];
		Vector2[] faixaDeBaixo = [.. PainelDeLuta.FaixaDeBaixo.Select(v => p.NaTelaDeTeste(v))];
		foreach ((Barra b, string esperado) in barras)
		{
			(Label? rotulo, Label? numero, Control? caixa) = Legenda(b);
			bool certo = rotulo != null && numero != null && caixa != null && rotulo != numero && rotulo.Text == esperado
						 && numero.Text == b.TextoDeTeste && numero.Text.EndsWith('%') && !rotulo.Text.Contains('%');
			l1 &= certo;
			d1.Add($"{b.Name}: \"{rotulo?.Text}\" + \"{numero?.Text}\"");
			if (caixa == null) { l2 = l3 = false; continue; }

			Rect2 r = NaTela(caixa), barra = NaTela(b);
			caixas.Add((b.Name.ToString(), r));
			corpos.Add((b.Name.ToString(), barra));
			bool lugar = b == p.Vida
				? r.End.Y <= barra.Position.Y + 1 && Math.Abs(r.End.X - barra.End.X) <= 2
				: r.Position.X >= barra.End.X + 2 && Math.Abs(r.GetCenter().Y - barra.GetCenter().Y) <= 2;
			l2 &= lugar;
			d2.Add($"{b.Name}: legenda {r}, barra {barra}");

			bool dentro = true;
			foreach (Vector2 canto in (Vector2[])[r.Position, new(r.End.X, r.Position.Y), r.End, new(r.Position.X, r.End.Y)])
				dentro &= Geometry2D.IsPointInPolygon(canto, faixaDaVida) || Geometry2D.IsPointInPolygon(canto, faixaDeBaixo);
			l3 &= dentro;
			if (!dentro) d3.Add($"{b.Name}: legenda {r} sai da faixa");

			// L4: a letra de cada legenda -- o tamanho, o contorno (a faixa e meio transparente) e o vao entre o rotulo e o numero
			if (rotulo != null && numero != null)
			{
				float vao = NaTela(numero).Position.X - NaTela(rotulo).End.X;
				bool letra = Letra(rotulo, 11, 3, 0.8f) && Letra(numero, 11, 3, 0.8f) && Math.Abs(vao - 4) <= 0.5f;
				l4 &= letra;
				if (!letra) d4.Add($"{b.Name}: rotulo {DaLetra(rotulo)}, numero {DaLetra(numero)}, vao {vao:0.0}");
			}
			else l4 = false;
		}
		Regua("L1", l1, string.Join("; ", d1));
		Regua("L2", l2, string.Join("; ", d2));
		Regua("L3", l3, d3.Count == 0 ? "os cantos das quatro legendas caem nos degraus" : string.Join("; ", d3));
		// L5: nenhuma legenda por cima de barra -- nem da dela (a da vida mora em cima da ponta: 1 px de encosto vale), nem das vizinhas
		List<string> cobertas = [.. from c in caixas from b in corpos where c.Caixa.Grow(-1).Intersects(b.Corpo)
									select $"a legenda de {c.Nome} sobre a barra {b.Nome}"];
		Regua("L5", caixas.Count == barras.Length && cobertas.Count == 0,
			  cobertas.Count == 0 ? $"{caixas.Count} legendas, nenhuma sobre o corpo de uma barra" : string.Join("; ", cobertas));
		bool doNome = Letra(p.Nome, 16, 5, 0.9f);
		Regua("L4", l4 && doNome, (d4.Count == 0 ? "as oito letras das legendas: 11 px, contorno 3 a 0,8, vao de 4" : string.Join("; ", d4))
								  + $"; o nome {DaLetra(p.Nome)}");
	}

	/// <summary>A letra de um `Label` e a pedida: o tamanho, a largura do contorno e a opacidade dele (o que o tema e os ajustes do no dao).</summary>
	private static bool Letra(Label l, int tamanho, int contorno, float opacidade) =>
		l.GetThemeFontSize("font_size") == tamanho && l.GetThemeConstant("outline_size") == contorno
		&& Math.Abs(l.GetThemeColor("font_outline_color").A - opacidade) <= 0.01f;

	private static string DaLetra(Label l) =>
		$"{l.GetThemeFontSize("font_size")} px, contorno {l.GetThemeConstant("outline_size")} a {l.GetThemeColor("font_outline_color").A:0.00}";

	// ---- V1-V3, F3-F5 ----
	private void MedirACheia(GameServer srv, PainelDeLuta p, Image foto)
	{
		Barra vida = p.Vida;
		LinhaNaFoto linha = LinhaDoMeio(foto, vida);
		double verde = Parte(linha, 0, 1, VerdeAgua, Jandirus.Core.Combat.Regras.LimiarQuebra, pularPontas: true);
		Regua("V1", vida.PreenchimentoDeTeste == 1 && verde >= 0.99,
			  $"preenchimento {vida.PreenchimentoDeTeste:0.000}; {verde:P1} da linha do meio verde-agua (fora o traco)");

		Color dez = Pixel(foto, NaRazao(vida, 0.1)), noventa = Pixel(foto, NaRazao(vida, 0.9));
		Regua("V2", Lum(noventa) > Lum(dez) + 0.05, $"a 10% {Rgb(dez)} luz {Lum(dez):0.000}; a 90% {Rgb(noventa)} luz {Lum(noventa):0.000}");

		// V3: o brilho e branco a 0,3 por cima do terco de cima: a luz vira 0,7 L + 0,3, e sobe 0,3 (1 - L). A 50% do comprimento a barra
		// tem luz 0,81 (o degrade no meio, 100,240,201): o brilho soma ~0,056 (a `ah4` mediu 0,051: 0,868 contra 0,817). Pedir +0,05 era
		// pedir o efeito inteiro, no fio; +0,03 e mais da metade dele, e sem o brilho a diferenca e ~0 (o degrade nao muda na altura).
		Color cima = Pixel(foto, NaRazao(vida, 0.5, 0.15f)), baixo = Pixel(foto, NaRazao(vida, 0.5, 0.8f));
		Regua("V3", Lum(cima) > Lum(baixo) + 0.03, $"a 50%: em cima {Rgb(cima)} luz {Lum(cima):0.000}; embaixo {Rgb(baixo)} luz {Lum(baixo):0.000}");

		MedirAInclinacao(vida, foto);
		// (a cor dos 45% na linha do meio, abaixo do brilho: a V16 a compara com a vida a 50%)
		_vidaA45 = Pixel(foto, NaRazao(vida, 0.45));

		AnotarONumeroDaVida(srv, vida, "100%");

		// F3: um ponto cheio de cada barra (o miolo do primeiro gomo no Ki)
		float hVida = Pixel(foto, NaRazao(vida, 0.3)).H * 360, hKi = Media(foto, NaFotoDentro(foto, p.Ki.MioloDoGomoNaTelaDeTeste(0))).H * 360;
		float hVigor = Pixel(foto, NaRazao(p.Vigor, 0.3)).H * 360, hNutricao = Pixel(foto, NaRazao(p.Nutricao, 0.3)).H * 360;
		Regua("F3", hVida is >= 150 and <= 185 && hKi is >= 42 and <= 64 && hVigor is >= 75 and <= 125 && hNutricao is >= 15 and <= 40
					&& Math.Abs(hKi - hNutricao) >= 12,
			  $"matiz: vida {hVida:0}, Ki {hKi:0}, vigor {hVigor:0}, nutricao {hNutricao:0} (graus)");

		Barra[] ordem = [p.Vida, p.Ki, p.Vigor, p.Nutricao];
		Rect2 painel = NaTela(p), janela = GetViewport().GetVisibleRect();
		bool cascata = true;
		for (int i = 0; i < ordem.Length; i++)
		{
			Rect2 r = NaTela(ordem[i]);
			cascata &= painel.Grow(0.5f).Encloses(r) && janela.Encloses(r);
			if (i > 0)
			{
				Rect2 deCima = NaTela(ordem[i - 1]);
				cascata &= r.Position.Y >= deCima.End.Y - 0.5f && r.Size.X < deCima.Size.X;
			}
		}
		Regua("F4", cascata, string.Join("; ", ordem.Select(b => $"{b.Name} {NaTela(b)}")));

		double trilho = C?.Sheet.TrilhoDeKi ?? double.NaN;
		Regua("F5", p.Vida.TetoDeTeste == 1 && p.Vigor.TetoDeTeste == 1 && p.Nutricao.TetoDeTeste == 1 && p.Ki.TetoDeTeste == trilho && trilho > 1,
			  $"teto: vida {p.Vida.TetoDeTeste}, Ki {p.Ki.TetoDeTeste} (ficha {trilho}), vigor {p.Vigor.TetoDeTeste}, nutricao {p.Nutricao.TetoDeTeste}");
	}

	/// <summary>
	/// V14 -- A INCLINACAO NA FOTO. Pega o `Desvio`/`NoMiolo` do `Barra.cs` (a constante `Inclinacao` e o `Desvio * (1 - y / Size.Y)` da
	/// ponta): a porta `TrilhoNaTelaDeTeste` usa a MESMA conta, entao uma barra reta (inclinacao 0) ou invertida passava em toda regua que
	/// le a linha do meio. Aqui a regua e a foto: a vida cheia, na linha de cima e na de baixo do miolo, a primeira e a ultima coluna
	/// verde-agua. O topo anda `InclinacaoEsperada` px por linha pra direita, nas duas pontas (+-1,5 px: o fio de 1 px que alisa a ponta e
	/// o brilho de cima mudam o pixel da beirada em meio px pra cada lado -- a `ah4` mediu 5 contra os 4,2 da conta).
	/// </summary>
	private void MedirAInclinacao(Barra vida, Image foto)
	{
		Rect2 tr = vida.TrilhoNaTelaDeTeste, caixa = NaTela(vida);
		Vector2 k = Fator(foto);
		int cima = (int)Math.Floor(tr.Position.Y * k.Y), baixo = (int)Math.Ceiling(tr.End.Y * k.Y) - 1;
		int x0 = Math.Max(0, (int)Math.Floor((caixa.Position.X - 2) * k.X)), x1 = Math.Min(foto.GetWidth() - 1, (int)Math.Ceiling((caixa.End.X + 2) * k.X));
		if (cima < 0 || baixo >= foto.GetHeight() || baixo - cima < 3)
		{
			Regua("V14", false, $"as linhas do miolo ({cima} e {baixo}) nao cabem na foto");
			return;
		}
		(int Esq, int Dir) Pontas(int y)
		{
			int esq = -1, dir = -1;
			for (int x = x0; x <= x1; x++)
			{
				if (!VerdeAgua(foto.GetPixel(x, y))) continue;
				if (esq < 0) esq = x;
				dir = x;
			}
			return (esq, dir);
		}
		(int Esq, int Dir) deCima = Pontas(cima), deBaixo = Pontas(baixo);
		// a conta em px da foto: 0,6 px de x por px de altura da tela, nas linhas que a foto separa
		double esperado = InclinacaoEsperada * (baixo - cima) / k.Y * k.X;
		int andouEsq = deCima.Esq - deBaixo.Esq, andouDir = deCima.Dir - deBaixo.Dir;
		Regua("V14", deCima.Esq >= 0 && deBaixo.Esq >= 0 && Math.Abs(andouEsq - esperado) <= 1.5 && Math.Abs(andouDir - esperado) <= 1.5,
			  $"linha {cima}: verde-agua de {deCima.Esq} a {deCima.Dir}; linha {baixo}: de {deBaixo.Esq} a {deBaixo.Dir}; a ponta esquerda andou "
			  + $"{andouEsq} px e a direita {andouDir} (a conta: {esperado:0.0})");
	}

	/// <summary>
	/// K16 -- OS CINCO GOMOS NA FOTO. Pega o `Gomos`, o `VaoDoGomo` e o `LarguraDoGomo` do `Barra.cs`: as portas `GomoNaTelaDeTeste` e
	/// `MioloDoGomoNaTelaDeTeste` fazem a MESMA conta, entao quatro gomos ou o vao 0 passavam em toda regua que le um gomo pela porta. Aqui a
	/// regua e a linha do meio do retangulo da barra na foto, de ponta a ponta: os trechos de capsula (a cor da capsula ou a do miolo, as
	/// da paleta, a `FolgaDoMiolo`) e os vaos entre eles. Por dentro a capsula e cor chapada (os dois poligonos nao tem antisserrilhado, e o
	/// fio que alisa o contorno e da mesma cor); o pixel da BEIRADA LISA e mistura com o que esta atras, e foi ele que a `ah4` mediu a 0,098
	/// do miolo (162,156,51: o amarelo meio coberto sobre o chao escuro) -- com o corte de 0,10 ele entrava ou nao conforme o fundo. A
	/// 0,06 ele fica de fora, e tambem o pixel escuro do rosto debaixo do halo do gomo 0 (149,137,36 no pico: 0,078 do miolo). O halo no
	/// vao, na conta dos tres aneis no pico do pulso, fica a 0,15 do miolo. A folga de 2 px e a do pixel da beirada.
	/// </summary>
	private void MedirOsGomos(PainelDeLuta p, Image foto)
	{
		Rect2 r = NaTela(p.Ki);
		float escala = NaTela(p).Size.X / PainelDeLuta.Tamanho.X, kx = Fator(foto).X;
		double gomo = GomoEsperado * escala * kx, vao = VaoEsperado * escala * kx;
		List<Color> linha = Linha(foto, r.Position.X - 4, r.End.X + 4, r.Position.Y + r.Size.Y / 2);
		var trechos = new List<int>();
		var vaos = new List<int>();
		int corrida = 0, buraco = 0;
		foreach (Color c in linha)
		{
			if (Distancia(c, KiEsperado) <= FolgaDoMiolo || Distancia(c, MioloDoKiEsperado) <= FolgaDoMiolo)
			{
				if (corrida == 0 && trechos.Count > 0) vaos.Add(buraco);
				corrida++;
				buraco = 0;
			}
			else
			{
				if (corrida > 0) trechos.Add(corrida);
				corrida = 0;
				buraco++;
			}
		}
		if (corrida > 0) trechos.Add(corrida);
		bool cinco = trechos.Count == 5 && vaos.Count == 4;
		bool larguras = cinco && trechos.Max() - trechos.Min() <= 2 && vaos.Max() - vaos.Min() <= 2
						&& trechos.All(t => Math.Abs(t - gomo) <= 2) && vaos.All(v => Math.Abs(v - vao) <= 2);
		Regua("K16", cinco && larguras,
			  $"{trechos.Count} trecho(s) de capsula [{string.Join(" ", trechos)}] e {vaos.Count} vao(s) [{string.Join(" ", vaos)}] "
			  + $"(esperados 5 de {gomo:0.#} e 4 de {vao:0.#}, +-2)");
	}

	// ---- K4, K6, K7, K8 (e a medida da K5 a 100%) ----
	private async Tarefa MedirOKiCheio(PainelDeLuta p)
	{
		Barra ki = p.Ki;
		Image? foto = await Foto();
		if (foto == null) return;
		var miolos = Enumerable.Range(0, Barra.Gomos).Select(i => MioloMedio(foto, ki, i)).ToList();
		Regua("K4", ki.PreenchimentoDeTeste == 1 && ki.SobrecargaDeTeste == 0 && miolos.All(c => Distancia(c, MioloDoKiEsperado) <= FolgaDoMiolo),
			  $"valor {ki.Valor:0.0000}; preenchimento {ki.PreenchimentoDeTeste}; sobrecarga {ki.SobrecargaDeTeste}; miolos "
			  + string.Join(" ", miolos.Select(Rgb)) + $" (o miolo e {Rgb(MioloDoKiEsperado)})");
		MedirOsGomos(p, foto);

		// K14: o fio de brilho mora 2,5 px abaixo do topo da capsula, de ponta a ponta do trecho reto: ali a beirada amarela fica meio
		// branca (o azul dela sobe); 2,5 px acima do pe a beirada e a cor crua da capsula
		Rect2 doMeio = ki.GomoNaTelaDeTeste(2);
		Color fio = Pixel(foto, new Vector2(doMeio.GetCenter().X, doMeio.Position.Y + 2.5f));
		Color beirada = Pixel(foto, new Vector2(doMeio.GetCenter().X, doMeio.End.Y - 2.5f));
		Regua("K14", fio.B > beirada.B + 0.2f && Distancia(beirada, KiEsperado) <= 0.12f,
			  $"no gomo 2: a linha de cima {Rgb(fio)}, a beirada de baixo {Rgb(beirada)} (a capsula e {Rgb(KiEsperado)})");

		// OITO FOTOS A 0,3 S: um periodo do pulso (2,4 s)
		Vector2 halo = PontoDoHalo(ki, 0);
		var luzes = new List<double>();
		var amarelos = new List<double>();
		var halos = new List<float>();
		var cores = new List<Color[]>();
		int d0 = ki.DesenhosDeTeste;
		double t0 = Agora;
		for (int i = 0; i < 8; i++)
		{
			double ti = Agora;
			Image? f = await Foto();
			if (f == null) break;
			halos.Add(ki.HaloDeTeste);
			Color c = Pixel(f, halo);
			luzes.Add(Lum(c));
			amarelos.Add(Amarelidade(c));
			cores.Add([.. Enumerable.Range(0, Barra.Gomos).Select(g => MioloMedio(f, ki, g))]);
			await EsperarAte(ti + 0.3);
		}
		double porSegundo = (ki.DesenhosDeTeste - d0) / Math.Max(Agora - t0, 1e-3);
		if (luzes.Count == 8)
		{
			_amareloDoHalo = amarelos.Max();
			Regua("K6", luzes.Max() - luzes.Min() > 0.04 && halos.Min() < 0.5f && halos.Max() > 0.85f && porSegundo >= 20,
				  $"luz do halo de {luzes.Min():0.000} a {luzes.Max():0.000}; porta do halo de {halos.Min():0.00} a {halos.Max():0.00}; "
				  + $"{porSegundo:0.0} desenhos por segundo");
			float pior = 0;
			for (int g = 0; g < Barra.Gomos; g++)
				for (int i = 1; i < cores.Count; i++) pior = Math.Max(pior, Distancia(cores[i][g], cores[0][g]));
			Regua("K7", pior < 0.02f, $"o miolo que mais andou entre as oito fotos andou {pior:0.000}");
		}

		// K8: o relogio parado (devolvido SEMPRE)
		float h0, h1;
		double parado;
		try
		{
			Barra.RelogioParadoDeTeste = true;
			await Desenhados(2);
			h0 = ki.HaloDeTeste;
			int dp = ki.DesenhosDeTeste;
			double tp = Agora;
			await Segundos(1.0);
			h1 = ki.HaloDeTeste;
			parado = (ki.DesenhosDeTeste - dp) / Math.Max(Agora - tp, 1e-3);
		}
		finally { Barra.RelogioParadoDeTeste = false; }
		await Desenhados(2);
		float h2 = ki.HaloDeTeste;
		int dv = ki.DesenhosDeTeste;
		double tv = Agora;
		await Segundos(1.0);
		float h3 = ki.HaloDeTeste;
		double solto = (ki.DesenhosDeTeste - dv) / Math.Max(Agora - tv, 1e-3);
		Regua("K8", h0 > 0 && h1 == h0 && parado < 10 && h3 != h2 && solto >= 20,
			  $"parado: halo {h0:0.0000} -> {h1:0.0000}, {parado:0.0} desenhos/s; devolvido: halo {h2:0.0000} -> {h3:0.0000}, {solto:0.0} desenhos/s");
	}

	// ---- R1-R6 ----
	private async Tarefa MedirORosto(PainelDeLuta p, Image foto, Image mundo, Image semRosto)
	{
		RostoNoPainel rosto = p.Rosto;
		Rect2 janelaTela = NaTela(rosto);
		_janelaBase = NaFoto(foto, janelaTela);
		_fotoBase = foto;
		_mascaraBase = MascaraDoRosto(foto, semRosto, _janelaBase);
		_folhasBase = rosto.FolhasDeTeste;
		_douradoBase = Contar(foto, _mascaraBase, Dourado);
		int area = _janelaBase.Size.X * _janelaBase.Size.Y;
		Regua("R1", rosto.CamadasDeTeste >= 3 && area > 0 && _mascaraBase.Count >= 0.2 * area,
			  $"{rosto.CamadasDeTeste} camada(s); o rosto cobre {_mascaraBase.Count} de {area} pixels da janela");

		List<string>? doBoneco = FolhasDoBoneco();
		Regua("R2", doBoneco != null && doBoneco.Count > 0 && doBoneco.SequenceEqual(_folhasBase),
			  $"rosto [{Nomes(_folhasBase)}]; boneco [{Nomes(doBoneco ?? new List<string>())}]");

		Regua("R3", rosto.EscalaDeTeste == 4f, $"escala {rosto.EscalaDeTeste}");

		MedirOQuadroDeFrente(rosto);

		// O CONTROLE DA R13 (medida no SSJ1, na `AForma`): no repouso a iris do rosto e a da folha, quase preta -- o verde do olho do Super
		// Saiyajin nao esta no rosto
		_verdeBase = Contar(foto, _mascaraBase, OlhoDoSsj);

		// R10: a arte do boneco tem poucas cores (o corpo, o cabelo, os olhos, a roupa); ampliada pelo pixel mais proximo continua com
		// elas, e um filtro que borrasse criaria uma cor nova em cada beirada de pixel -- centenas
		var cores = new HashSet<uint>();
		foreach (Vector2I px in _mascaraBase) cores.Add(foto.GetPixel(px.X, px.Y).ToRgba32());
		Regua("R10", _mascaraBase.Count > 0 && cores.Count <= 64, $"{cores.Count} cor(es) diferentes nos {_mascaraBase.Count} pixels do rosto");

		if (_mascaraBase.Count > 0)
		{
			int topo = _mascaraBase.Min(m => m.Y), esq = _mascaraBase.Min(m => m.X), dir = _mascaraBase.Max(m => m.X);
			Vector2 k = Fator(foto);
			double alturaDoTopo = (topo - _janelaBase.Position.Y) / (double)_janelaBase.Size.Y;
			double meio = (esq + dir + 1) / 2.0 / k.X, meioDaJanela = janelaTela.GetCenter().X;
			Regua("R4", alturaDoTopo < 1 / 3.0 && Math.Abs(meio - meioDaJanela) <= 12,
				  $"topo do aceso a {alturaDoTopo:P0} da janela; meio dele em x {meio:0.0}, o da janela {meioDaJanela:0.0}");
		}
		else Regua("R4", false, "o rosto nao tem pixel aceso");

		// R5: a tira entre o pe do painel de luta e a chapa, na coluna do rosto
		Rect2 luta = NaTela(p);
		float ateAChapa = p.GetParent()?.GetNodeOrNull<Control>("Letras") is { } chapa ? NaTela(chapa).Position.Y : luta.End.Y;
		var tira = new Rect2(janelaTela.Position.X, luta.End.Y, janelaTela.Size.X, ateAChapa - luta.End.Y);
		Rect2I tiraNaFoto = NaFoto(foto, tira);
		int mudados = 0, total = 0;
		ForEachPixel(tiraNaFoto, foto, (x, y) => { total++; if (Distancia(foto.GetPixel(x, y), mundo.GetPixel(x, y)) > LimiarDePixel) mudados++; });
		Regua("R5", total > 0 && mudados <= 0.02 * total, $"tira {tira}: {mudados} de {total} pixels diferem do mundo");

		// R6: parado
		int refeitos = rosto.RefeitosDeTeste;
		double t0 = Agora;
		Image? a = await Foto();
		await Segundos(0.6);
		Image? b = await Foto();
		await EsperarAte(t0 + 2.0);
		double iguais = a != null && b != null ? Iguais(a, b, _mascaraBase) : 0;
		Regua("R6", iguais >= 0.99 && rosto.RefeitosDeTeste == refeitos,
			  $"{iguais:P1} dos pixels do rosto iguais em 0,6 s; refeito {rosto.RefeitosDeTeste - refeitos} vez(es) em 2 s");

		// R11: A CADENCIA. Pega o `SegundosEntreConferidas` (0,2 s) e o `_ateConferir` do `RostoNoPainel._Process`: sem eles o rosto
		// pergunta ao boneco a cada quadro (a assinatura da pilha inteira, uma centena de vezes por segundo). A conta: a cada pergunta o
		// prazo volta a 0,2 s e so vence no quadro seguinte, entao o periodo e 0,2 s mais ate um quadro -- 9 a 10 em 2 s a 30 quadros/s ou
		// mais. A janela e SEM foto (uma foto alonga o quadro e come uma pergunta).
		int conferidas0 = rosto.ConferidasDeTeste;
		double t11 = Agora;
		await Segundos(2.0);
		int conferidas = rosto.ConferidasDeTeste - conferidas0;
		Regua("R11", conferidas is >= 8 and <= 12,
			  $"{conferidas} pergunta(s) ao boneco em {Agora - t11:0.00} s, a {Engine.GetFramesPerSecond():0} quadros/s");
	}

	/// <summary>
	/// R12 -- O QUADRO DE FRENTE, refeito pelo robo. Pega o `QuadroDeFrente` do `CharacterVisual.Rosto.cs`: o `default_south` (e nao o
	/// `default_north`, de costas) e, nele, o quadro de MAIOR duracao (o 3o do `1, 1, 1, 30` do corpo: os tres primeiros sao a piscada).
	/// Cada camada do rosto (`QuadrosDeTeste`) tem de ser o quadro que o robo acha na folha da camada do boneco com o mesmo atlas.
	/// O CABELO, O RABO E OS OLHOS NAO TEM `default_south` (so o corpo tem: medido nos `.tres`), e a producao cai no `walk_south`; o
	/// robo desce a mesma escada (`DeFrente`), e e o corpo que separa a pose certa da errada.
	/// (2026-12-23, o pedido 481) Nas folhas novas o corpo, o cabelo e os olhos tem o `default_south`, de UM quadro: a pose continua medida nelas, e
	/// a escolha do quadro mais longo passou pra um corpo de arte antiga que ainda pisca (o Jiren, no fim).
	/// </summary>
	private void MedirOQuadroDeFrente(RostoNoPainel rosto)
	{
		List<Texture2D?> quadros = rosto.QuadrosDeTeste;
		bool ok = quadros.Count > 0 && quadros.Count == _folhasBase.Count;
		var d = new List<string>();
		foreach (Texture2D? q in quadros)
		{
			string folha = FolhaDe(q);
			var camada = CamadaDoBoneco(folha);
			Texture2D? esperado = camada?.SpriteFrames is { } f ? DeFrente(f) : null;
			// A frente de Generations usa a curva comprida de Tail.tres. (2026-12-23, o pedido 481) Desde a revisao 10 da cauda ela sai pela esquerda
			// da tela, como na folha do Generations: uma camada so, com a raiz atras do corpo e sem espelho.
			if (camada?.SpriteFrames?.ResourcePath == CharacterVisual.SpriteDoRabo &&
				World.Instancia?.BonecoDoJogador is { } boneco &&
				boneco.CamadasDeTeste().Any(c => c.Nome=="corpo" && c.Sprite.SpriteFrames.HasMeta("g480")))
			{
				esperado = camada.SpriteFrames.GetFrameTexture("walk_north",0);
				var frente = new List<CharacterVisual.CamadaDeFrente>();
				boneco.PilhaDeFrente(frente);
				ok &= frente.Count(p => p.FrenteCauda != null) == 1 && !frente.Exists(p => p.EspelhoCauda);
			}
			bool igual = q != null && esperado != null && MesmoQuadro(q, esperado);
			ok &= igual;
			d.Add($"{System.IO.Path.GetFileName(folha)}: {Regiao(q)} (o de frente {Regiao(esperado)})");
		}

		// (2026-12-23, o pedido 481) A PISCADA FICOU NA ARTE ANTIGA, que ainda e corpo de Alien: no Jiren os tres primeiros quadros do `default_south`
		// fecham os olhos (`1, 1, 1, 30`), e o de frente tem de ser o quarto.
		var antigo = new CharacterVisual { Visible = false };
		AddChild(antigo);
		antigo.SetProcess(false);
		var cat = VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
		antigo.Vestir(cat, new Appearance { Corpo = 15 }, "Alien", "Male");
		var pilha = new List<CharacterVisual.CamadaDeFrente>();
		antigo.PilhaDeFrente(pilha);
		antigo.QueueFree();
		Texture2D? aberto = pilha.Find(p => p.Conduz).Quadro;
		ok &= aberto is AtlasTexture jiren && jiren.Region == new Rect2(32, 96, 32, 32) && FolhaDe(jiren).EndsWith("/Jiren.png", StringComparison.Ordinal);
		d.Add($"{System.IO.Path.GetFileName(FolhaDe(aberto))}: {Regiao(aberto)} (o de olhos abertos (32, 96), (32, 32))");
		Regua("R12", ok, string.Join("; ", d));
	}

	/// <summary>
	/// O QUADRO DE FRENTE DE UMA FOLHA, pela conta do robo: a primeira animacao que existe na escada `default_south` -> `walk_south` ->
	/// `default` -> `walk` (a do `Escolher` do boneco), e nela o quadro de MAIOR duracao, o primeiro no empate.
	/// </summary>
	private static Texture2D? DeFrente(SpriteFrames f)
	{
		foreach (string anim in (string[])["default_south", "walk_south", "default", "walk"])
		{
			if (!f.HasAnimation(anim)) continue;
			int n = f.GetFrameCount(anim), melhor = 0;
			if (n == 0) return null;
			for (int i = 1; i < n; i++)
				if (f.GetFrameDuration(anim, i) > f.GetFrameDuration(anim, melhor)) melhor = i;
			return f.GetFrameTexture(anim, melhor);
		}
		return null;
	}

	/// <summary>A camada do boneco do jogador cuja folha (o atlas do quadro de frente) e esta -- escondida ou nao.</summary>
	private static AnimatedSprite2D? CamadaDoBoneco(string folha) =>
		World.Instancia?.BonecoDoJogador?.GetChildren().OfType<AnimatedSprite2D>()
			.FirstOrDefault(s => s.SpriteFrames is { } f && DeFrente(f) is { } q && FolhaDe(q) == folha);

	/// <summary>O caminho da folha de um quadro (o atlas dele), como o rosto as nomeia.</summary>
	private static string FolhaDe(Texture2D? t) => (t is AtlasTexture a ? a.Atlas : t)?.ResourcePath ?? "";

	/// <summary>Dois quadros sao o mesmo: o mesmo recorte da mesma folha.</summary>
	private static bool MesmoQuadro(Texture2D a, Texture2D b) =>
		a is AtlasTexture x && b is AtlasTexture y ? FolhaDe(x) == FolhaDe(y) && x.Region == y.Region : ReferenceEquals(a, b);

	private static string Regiao(Texture2D? t) => t is AtlasTexture a ? $"{a.Region}" : t == null ? "nenhum" : "inteiro";

	// =====================================================================
	// O KI ABAIXO DE 100% -- K1, K2, K3, K5
	// =====================================================================
	private async Tarefa KiAbaixoDe100(GameClient cli, GameServer srv, PainelDeLuta p)
	{
		Barra ki = p.Ki;
		srv.KiDeTeste(_eu, 0.5);
		// A REGENERACAO ANDA abaixo de 100%: o Ki que chega e o do alvo mais o que o tique regenerou (a folga do `RoboDoMenuLeve`)
		bool chegou = await Ate(() => Math.Abs(ki.Valor - 0.5) <= 0.02 && ki.Valor == cli.Sheet.RazaoDeKi, 3);
		Image? foto = await Foto("2-ki-50");
		// (o Ki REGENERA e a ficha chega a 5 Hz: tudo o que a K1 compara com a foto e lido AQUI, no quadro dela. Lido depois da foto do
		// mundo, o preenchimento ja podia ser o da ficha seguinte -- 0,5001 contra 0,5010: a K1 oscilou uma vez em dez rodadas, 2026-12-01)
		double v = ki.Valor, cheioNaFoto = ki.PreenchimentoDeTeste, sobreNaFoto = ki.SobrecargaDeTeste;
		float haloNaFoto = ki.HaloDeTeste;
		Image? mundo = await FotoDoMundo();
		if (!Montagem("(Ki a 50%) o Ki chegou a 50% e as fotos sairam", chegou && foto != null && mundo != null, $"Ki {v:0.0000}"))
			return;

		// K1: o estado de cada gomo, pelo valor que a barra desenhou
		var d1 = new List<string>();
		bool k1 = Math.Abs(cheioNaFoto - 0.5) <= 0.02 && cheioNaFoto == Math.Clamp(v, 0, 1) && sobreNaFoto == 0 && haloNaFoto == 0f;
		for (int i = 0; i < Barra.Gomos; i++)
		{
			Rect2 g = ki.GomoNaTelaDeTeste(i);
			float meio = g.Position.Y + g.Size.Y / 2;
			Vector2 topo = new(g.GetCenter().X, g.Position.Y + 1);
			double doGomo = v * Barra.Gomos - i;
			bool ok;
			if (doGomo >= 1)
			{
				Color miolo = MioloMedio(foto!, ki, i), beirada = Pixel(foto!, new Vector2(g.Position.X + 2.5f, meio));
				ok = Distancia(miolo, MioloDoKiEsperado) <= FolgaDoMiolo && Distancia(beirada, KiEsperado) <= 0.12f;
				d1.Add($"gomo {i} capsula: miolo {Rgb(miolo)}, beirada {Rgb(beirada)}");
			}
			else if (doGomo > 0)
			{
				Color esq = Pixel(foto!, new Vector2(g.Position.X + 0.125f * g.Size.X, meio));
				Color dir = Pixel(foto!, new Vector2(g.Position.X + 0.875f * g.Size.X, meio));
				ok = Amarelo(esq) && Lum(dir) < 0.12 && Faixa(foto!, mundo!, topo);
				d1.Add($"gomo {i} enchendo: quarto esquerdo {Rgb(esq)}, direito {Rgb(dir)}, em cima {Rgb(Media3(foto!, topo))}");
			}
			else
			{
				Color c = Pixel(foto!, new Vector2(g.GetCenter().X, meio));
				ok = Lum(c) < 0.12 && !Amarelo(c) && Faixa(foto!, mundo!, topo);
				d1.Add($"gomo {i} vazio: meio {Rgb(c)}, em cima {Rgb(Media3(foto!, topo))}");
			}
			k1 &= ok;
		}
		Regua("K1", k1, $"Ki {v:0.0000}; preenchimento {cheioNaFoto:0.0000}, sobrecarga {sobreNaFoto}, halo {haloNaFoto}; "
						+ string.Join("; ", d1));

		// K15: o gomo 1 e capsula -- o canto do retangulo dele fica FORA da ponta redonda (faixa, sem halo a 50%), e o meio da linha de
		// cima e capsula. (O gomo 1, e nao o 0: o canto do 0 cai dentro da janela do rosto, e um corpo mais largo o pintaria.)
		Rect2 g1 = ki.GomoNaTelaDeTeste(1);
		Color noCanto = Pixel(foto!, g1.Position + new Vector2(0.5f, 0.5f)), noMeioDeCima = Pixel(foto!, new Vector2(g1.GetCenter().X, g1.Position.Y + 0.5f));
		Regua("K15", !Amarelo(noCanto) && Lum(noCanto) < 0.25 && Amarelo(noMeioDeCima),
			  $"o canto do gomo 1 {Rgb(noCanto)} luz {Lum(noCanto):0.000}; o meio da linha de cima {Rgb(noMeioDeCima)}");

		double medido50 = ProporcaoDoKi(foto!, ki);
		double v50 = v;

		// K5: a 50% o ponto do halo e faixa, e a 100% ele ficou mais amarelo
		_amareloSemHalo = [.. Enumerable.Range(0, Barra.Gomos).Select(i => Amarelidade(Pixel(foto!, PontoDoHalo(ki, i))))];
		_roxoSemHalo = [.. Enumerable.Range(0, Barra.Gomos).Select(i => Roxidade(Pixel(foto!, PontoDoHalo(ki, i))))];
		Vector2 halo = PontoDoHalo(ki, 0);
		// (num PIXEL so, e nao na media 3x3: a 2 px da capsula a media pega o fio amarelo que alisa a beirada dela -- medido na `ah3`)
		Regua("K5", !double.IsNaN(_amareloDoHalo) && FaixaNoPixel(foto!, mundo!, halo) && _amareloDoHalo > _amareloSemHalo[0] + 0.08,
			  $"acima do gomo 0: amarelo {_amareloDoHalo:0.000} a 100% (o maior das fotos do pulso), {_amareloSemHalo[0]:0.000} a 50%; "
			  + $"a 50% e faixa: {FaixaNoPixel(foto!, mundo!, halo)} ({Rgb(Pixel(foto!, halo))} sobre {Rgb(Pixel(mundo!, halo))})");

		// K3: seis fotos a 0,25 s -- a barra com 6 px de folga nao muda, sem halo, e ela nao se redesenha por quadro. (Tres quadros
		// desenhados antes de contar: o HUD acabou de voltar da foto do mundo, e voltar a aparecer redesenha cada barra uma vez.)
		await Desenhados(3);
		Rect2I trecho = NaFoto(foto!, NaTela(ki).Grow(6));
		var medias = new List<Color>();
		var halos = new List<float>();
		int d0 = ki.DesenhosDeTeste, fichas0 = _fichas, daVida0 = p.Vida.DesenhosDeTeste;
		double t0 = Agora, kiDe = ki.Valor, vidaDe = p.Vida.Valor;
		for (int i = 0; i < 6; i++)
		{
			double ti = Agora;
			Image? f = await Foto();
			if (f == null) break;
			medias.Add(Media(f, trecho));
			halos.Add(ki.HaloDeTeste);
			await EsperarAte(ti + 0.25);
		}
		double segundos = Agora - t0;
		int desenhos = ki.DesenhosDeTeste - d0;
		float andou = medias.Count == 0 ? 1 : medias.Max(m => Distancia(m, medias[0]));
		// (o Ki REGENERA abaixo de 100%, entao a ficha chega umas cinco vezes por segundo com um valor novo, e a barra se redesenha a
		// cada uma -- o teto e "uma vez por ficha", com uma de folga pra a que chegou em cima da primeira leitura; por QUADRO seriam
		// dezenas por segundo)
		int fichas = _fichas - fichas0;
		Regua("K3", medias.Count == 6 && andou < 0.01f && halos.All(h => h == 0f) && desenhos <= fichas + 1,
			  $"a barra andou {andou:0.0000} em {segundos:0.00} s; halo {string.Join("/", halos.Select(h => h.ToString("0.00")))}; "
			  + $"{desenhos} desenho(s) pra {fichas} ficha(s) que chegaram; Ki {kiDe:0.0000} -> {ki.Valor:0.0000}");

		// V11: na mesma janela a vida nao mudou -- e o `Hud` a escreveu de novo a cada ficha. Ela nao pode ter se redesenhado.
		int daVida = p.Vida.DesenhosDeTeste - daVida0;
		Regua("V11", fichas >= 2 && p.Vida.Valor == vidaDe && daVida == 0,
			  $"{fichas} ficha(s) chegaram em {segundos:0.00} s; a vida ficou em {p.Vida.Valor:0.000} (era {vidaDe:0.000}) e se redesenhou {daVida} vez(es)");

		// K2, o segundo valor
		srv.KiDeTeste(_eu, 0.27);
		bool chegou27 = await Ate(() => Math.Abs(ki.Valor - 0.27) <= 0.02 && ki.Valor == cli.Sheet.RazaoDeKi, 3);
		Image? foto27 = await Foto();
		double v27 = ki.Valor;
		double medido27 = foto27 != null ? ProporcaoDoKi(foto27, ki) : double.NaN;
		Regua("K2", chegou27 && Math.Abs(medido50 - v50) <= 0.03 && Math.Abs(medido27 - v27) <= 0.03,
			  $"a {v50:0.000}: medido {medido50:0.000}; a {v27:0.000}: medido {medido27:0.000}");

		bool cheio = await Encher(srv, p);
		Montagem("(Ki a 50%) de volta ao cheio", cheio, Valores(p));

		await OQuaseCheio();
	}

	/// <summary>
	/// K13 -- O QUASE CHEIO, numa barra de Ki DE VERDADE fora do HUD: o Ki do corpo nao para em 99,7% (a regeneracao o leva a 100% antes
	/// da ficha seguinte), e o que se mede e o desenho da barra pra aquele valor. O jeito do defeito `corte-em-100` da `--diagbancada`.
	/// </summary>
	private async Tarefa OQuaseCheio()
	{
		var palco = new CanvasLayer { Name = "PalcoDoQuaseCheio", Layer = 1 };
		AddChild(palco);
		try
		{
			Vector2 tela = GetViewport().GetVisibleRect().Size;
			var barra = new Barra(Barra.Jeito.Ki, "KI", 180, Tema.KiDeLuta, Tema.KiDeLutaFundo) { Position = new Vector2(tela.X / 2 - 90, tela.Y * 0.25f) };
			palco.AddChild(barra);

			barra.Valor = 0.997;
			Image? quase = await Foto();
			float haloQuase = barra.HaloDeTeste;
			string textoQuase = barra.TextoDeTeste;
			double cheioQuase = barra.PreenchimentoDeTeste;
			Color ultimoQuase = quase != null ? MioloMedio(quase, barra, Barra.Gomos - 1) : default;

			barra.Valor = 0.99;
			Image? ainda = await Foto();
			float haloAinda = barra.HaloDeTeste;
			Color ultimoAinda = ainda != null ? MioloMedio(ainda, barra, Barra.Gomos - 1) : default;
			// (a 99% o ultimo gomo tem de ser o FIO amarelo quase inteiro, e nao um gomo apagado: quatro capsulas + 0,95 = 0,99)
			double proporcaoAinda = ainda != null ? ProporcaoDoKi(ainda, barra) : 0;

			Regua("K13", quase != null && ainda != null && Math.Abs(proporcaoAinda - 0.99) <= 0.03
						 && haloQuase > 0f && textoQuase == "100%" && cheioQuase == 1 && Distancia(ultimoQuase, MioloDoKiEsperado) <= FolgaDoMiolo
						 && haloAinda == 0f && barra.TextoDeTeste == "99%" && barra.PreenchimentoDeTeste == 0.99
						 && Distancia(ultimoAinda, MioloDoKiEsperado) > 0.2f,
				  $"a 99,7%: \"{textoQuase}\", preenchimento {cheioQuase}, halo {haloQuase:0.00}, o miolo do ultimo gomo {Rgb(ultimoQuase)} "
				  + $"(o da capsula e {Rgb(MioloDoKiEsperado)}); a 99,0%: \"{barra.TextoDeTeste}\", preenchimento {barra.PreenchimentoDeTeste}, "
				  + $"halo {haloAinda:0.00}, o ultimo gomo {Rgb(ultimoAinda)}, proporcao na foto {proporcaoAinda:0.000}");
		}
		finally { palco.QueueFree(); }
	}

	/// <summary>
	/// V12 -- O RECOMECO, numa barra de vida DE VERDADE fora do HUD: a queda de 85% pra 40% deixa palha (o controle), e a MESMA queda
	/// depois do `Recomecar()` nao deixa -- e o que o `Hud` pede quando a vida passa da media da ficha pra pior parte do corpo.
	/// </summary>
	private async Tarefa ORecomeco()
	{
		var palco = new CanvasLayer { Name = "PalcoDoRecomeco", Layer = 1 };
		AddChild(palco);
		try
		{
			Vector2 tela = GetViewport().GetVisibleRect().Size;
			var barra = new Barra(Barra.Jeito.Vida, "VIDA", 244, Tema.VidaDeLuta, Tema.VidaDeLutaClara) { Position = new Vector2(tela.X / 2 - 122, tela.Y * 0.25f) };
			palco.AddChild(barra);

			barra.Valor = 0.85;
			barra.Valor = 0.40;
			double rastroDoGolpe = barra.RastroDeTeste;
			barra.Valor = 0.85;   // (a vida que volta engole o palha: o segundo ensaio comeca do mesmo lugar)
			barra.Recomecar();
			barra.Valor = 0.40;
			Image? foto = await Foto();
			double palha = foto != null ? Parte(LinhaDoMeio(foto, barra), 0.45, 0.80, Palha) : 1;
			Regua("V12", rastroDoGolpe >= 0.849 && barra.RastroDeTeste == barra.PreenchimentoDeTeste && barra.PreenchimentoDeTeste == 0.40
						 && foto != null && palha == 0,
				  $"a queda de 85% pra 40%: rastro {rastroDoGolpe:0.000} (o palha); a mesma depois do recomeco: rastro {barra.RastroDeTeste:0.000}, "
				  + $"preenchimento {barra.PreenchimentoDeTeste:0.000}, {palha:P0} palha de 45% a 80% na foto");
		}
		finally { palco.QueueFree(); }
	}

	/// <summary>(capsulas + a fracao amarela do gomo que enche) / 5, medido na foto: capsula = o miolo da cor do miolo.</summary>
	private double ProporcaoDoKi(Image foto, Barra ki)
	{
		int capsulas = 0;
		while (capsulas < Barra.Gomos && Distancia(MioloMedio(foto, ki, capsulas), MioloDoKiEsperado) <= FolgaDoMiolo) capsulas++;
		if (capsulas == Barra.Gomos) return 1;
		Rect2 g = ki.GomoNaTelaDeTeste(capsulas);
		List<Color> linha = Linha(foto, g.Position.X, g.End.X, g.Position.Y + g.Size.Y / 2);
		// o trilho (`05080e` quase opaco) fica abaixo de 0,07 de luz; a faixa nas pontas do gomo, acima (ela deixa passar 12% do mundo)
		int amarelo = linha.Count(Amarelo), escuro = linha.Count(c => Lum(c) < 0.07 && !Amarelo(c));
		return (capsulas + (amarelo + escuro == 0 ? 0 : amarelo / (double)(amarelo + escuro))) / Barra.Gomos;
	}

	// =====================================================================
	// A VIDA -- V4-V13, V15, V16 (pelo TORSO, e nunca abaixo de 25%: abaixo de 20% o corpo desmaia)
	// =====================================================================
	private async Tarefa AVida(GameServer srv, PainelDeLuta p)
	{
		Barra vida = p.Vida;
		bool cheio = await Encher(srv, p);
		if (!Montagem("(vida) o corpo inteiro, sem palha", cheio, Valores(p))) return;

		// V7: de 100% pra 60% -- a foto sai antes de o palha comecar a encolher (0,45 s)
		srv.FerirNaFoto(_eu, "Torso", 0.6);
		bool caiu = await Ate(() => vida.Valor <= 0.605, 3);
		double queda = Agora;
		Image? palha = await Foto("4-vida-palha");
		double rastroLogo = vida.RastroDeTeste, depoisDe = Agora - queda;
		if (caiu && palha != null)
		{
			LinhaNaFoto l = LinhaDoMeio(palha, vida);
			double ehPalha = Parte(l, 0.65, 0.95, Palha), ehVerde = Parte(l, 0, 0.55, VerdeAgua, Jandirus.Core.Combat.Regras.LimiarQuebra, pularPontas: true);
			Regua("V7", rastroLogo >= 0.99 && ehPalha >= 0.95 && ehVerde >= 0.99,
				  $"{depoisDe:0.00} s depois da queda: rastro {rastroLogo:0.000}, preenchimento {vida.PreenchimentoDeTeste:0.000}; de 65% a 95% "
				  + $"{ehPalha:P0} palha; ate 55% {ehVerde:P0} verde-agua");
			AnotarONumeroDaVida(srv, vida, "60%");
		}
		else Regua("V7", false, $"a vida caiu {caiu} (valor {vida.Valor:0.000}); foto {palha != null}");

		// V8: o palha espera e encolhe
		await EsperarAte(queda + 0.9);
		double rastro09 = vida.RastroDeTeste, preenchimento09 = vida.PreenchimentoDeTeste;
		bool sumiu = await Ate(() => vida.RastroDeTeste <= vida.PreenchimentoDeTeste + 1e-6, 3);
		double sumiuEm = Agora - queda;
		Image? semPalha = await Foto();
		double trilho = semPalha != null ? Parte(LinhaDoMeio(semPalha, vida), 0.65, 0.95, c => Lum(c) < 0.1) : 0;
		Regua("V8", rastro09 is >= 0.62 and <= 0.98 && rastro09 > preenchimento09 && sumiu && trilho >= 0.95,
			  $"0,9 s depois: rastro {rastro09:0.000} (preenchimento {preenchimento09:0.000}); alcancou em {sumiuEm:0.00} s; "
			  + $"de 65% a 95% {trilho:P0} trilho escuro");

		// V15: O PALHA SUMIU E A BARRA PAROU. Pega o `else if (!Acesa) { SetProcess(false); return; }` do `Barra._Process`: sem ele o
		// relogio da vida, ligado pela queda, nunca desliga, e a barra se redesenha a cada quadro pra sempre (uma centena por segundo, sem
		// nada na tela mudar). A vida do corpo REGENERA uns decimos por segundo e a ficha a traz a 5 Hz -- cada valor novo e um desenho
		// legitimo --, entao o teto e um desenho por valor novo visto, contado quadro a quadro.
		int desenhos15 = vida.DesenhosDeTeste, valores15 = 0, quadros15 = 0;
		double valor15 = vida.Valor, t15 = Agora;
		while (Agora < t15 + 1.0)
		{
			await Quadros(1);
			quadros15++;
			if (vida.Valor == valor15) continue;
			valores15++;
			valor15 = vida.Valor;
		}
		int redesenhos15 = vida.DesenhosDeTeste - desenhos15;
		Regua("V15", sumiu && quadros15 >= 20 && redesenhos15 <= valores15 && !vida.IsProcessing(),
			  $"o palha sumiu {sumiu}; em {Agora - t15:0.00} s ({quadros15} quadros) a vida se redesenhou {redesenhos15} vez(es) pra {valores15} "
			  + $"valor(es) novo(s); o relogio dela continua ligado: {vida.IsProcessing()}");

		// V9: (a) fere pra 30% e cura LOGO, ainda com o palha esperando; (b) fere pra 30%, espera o palha sumir, e cura pra 80%:
		// o rastro tem de subir junto -- senao a proxima queda nao deixa palha
		srv.InteiroNaFoto(_eu);
		await Ate(() => vida.Valor >= 0.999 && vida.RastroDeTeste >= 0.999, 3);
		srv.FerirNaFoto(_eu, "Torso", 0.3);
		bool a30 = await Ate(() => vida.Valor <= 0.305, 3);
		srv.InteiroNaFoto(_eu);
		bool aCurou = await Ate(() => vida.Valor >= 0.999, 3);
		Image? fa = await Foto();
		bool a = a30 && aCurou && fa != null && Math.Abs(vida.RastroDeTeste - vida.PreenchimentoDeTeste) < 1e-9
				 && Parte(LinhaDoMeio(fa, vida), 0, 1, Palha) == 0;
		string da = $"(a) 30% e cura logo: rastro {vida.RastroDeTeste:0.000}, preenchimento {vida.PreenchimentoDeTeste:0.000}";
		srv.FerirNaFoto(_eu, "Torso", 0.3);
		bool b30 = await Ate(() => vida.Valor <= 0.305, 3) && await Ate(() => vida.RastroDeTeste <= vida.PreenchimentoDeTeste + 1e-6, 4);
		srv.FerirNaFoto(_eu, "Torso", 0.8);
		bool b80 = await Ate(() => vida.Valor >= 0.795, 3);
		Image? fb = await Foto();
		double rastroB = vida.RastroDeTeste, preenchimentoB = vida.PreenchimentoDeTeste;
		double palhaB = fb != null ? Parte(LinhaDoMeio(fb, vida), 0.83, 0.97, Palha) : 1;
		bool b = b30 && b80 && fb != null && Math.Abs(rastroB - preenchimentoB) < 1e-6 && palhaB == 0;
		Regua("V9", a && b, $"{da}; (b) 30%, o palha some, e sobe pra 80%: rastro {rastroB:0.000}, preenchimento {preenchimentoB:0.000}, "
							+ $"{palhaB:P0} palha de 83% a 97%");

		// V4, V5, V6: a 50%, sem palha
		srv.FerirNaFoto(_eu, "Torso", 0.5);
		bool a50 = await Ate(() => vida.Valor <= 0.505, 3) && await Ate(() => vida.RastroDeTeste <= vida.PreenchimentoDeTeste + 1e-6, 4);
		Image? f50 = await Foto("5-vida-50");
		double servidor = srv.PiorNucleoNaFoto(_eu);
		if (a50 && f50 != null)
		{
			LinhaNaFoto l = LinhaDoMeio(f50, vida);
			double fracao = FracaoAteOFim(l, VerdeAgua);
			double resto = Parte(l, 0, Math.Max(fracao - 0.01, 0), VerdeAgua, Jandirus.Core.Combat.Regras.LimiarQuebra, pularPontas: true);
			double texto = Numero(vida.TextoDeTeste);
			Regua("V4", Math.Abs(fracao - 0.50) <= 0.02 && resto >= 0.99 && Math.Abs(vida.PreenchimentoDeTeste - servidor) <= 0.006
						&& Math.Abs(texto - servidor * 100) <= 1,
				  $"fracao verde-agua da foto {fracao:0.000} ({resto:P0} verde ate ela); preenchimento {vida.PreenchimentoDeTeste:0.000}; "
				  + $"texto \"{vida.TextoDeTeste}\"; servidor {servidor:0.000}");

			// V5: mais escuro que a faixa ao lado E escuro pelo valor: o trilho e o `05080e` quase opaco (luz < 0,07, o mesmo corte da
			// `ProporcaoDoKi`; a `ah4` mediu 0,045). Sem o trilho a parte vazia mostraria a faixa de tras -- que tambem e mais escura que o
			// ponto da P1, la no topo do degrau, onde ela e mais aberta.
			Color vazio = Pixel(f50, NaRazao(vida, 0.75)), faixa = Media3(f50, p.NaTelaDeTeste(_pontoDeFaixa));
			Regua("V5", Lum(vazio) < Lum(faixa) - 0.02 && Lum(vazio) < 0.07,
				  $"o trilho a 75% {Rgb(vazio)} luz {Lum(vazio):0.000} (teto 0,07); a faixa ao lado {Rgb(faixa)} luz {Lum(faixa):0.000}");

			// V16: o degrade e do COMPRIMENTO INTEIRO (o `_cor.Lerp(_clara, cheio)` do `DesenharACorrida`): a barra pela metade mostra a metade
			// escura dele, e o ponto dos 45% tem a MESMA cor de quando ela estava cheia -- e a da paleta nesse ponto (22e6bc -> a6fbd6 a
			// 0,45 = 93,239,200). Com o degrade espremido no pedaco cheio, ali cairia a cor dos 90% (153,249,211): 0,24 de distancia.
			Color a45 = Pixel(f50, NaRazao(vida, 0.45)), daPaleta = VidaEsperada.Lerp(VidaClaraEsperada, 0.45f);
			Regua("V16", _vidaA45 is { } cheia45 && Distancia(a45, cheia45) <= 0.04f && Distancia(a45, daPaleta) <= 0.04f,
				  $"a 45% do comprimento: com a vida a 50% {Rgb(a45)}, com ela cheia {(_vidaA45 is { } c ? Rgb(c) : "?")}, a paleta {Rgb(daPaleta)}");

			(double traco, double aoLado) = TracoNaFoto(f50, vida.TrilhoNaTelaDeTeste, 0.2);
			Regua("V6", Math.Abs(vida.LimiarDeTeste - 0.2) < 0.001 && traco > aoLado + 25,
				  $"traco em {vida.LimiarDeTeste:0.000}; luz {traco:0} na coluna dos 20%, {aoLado:0} a 5 px dos lados");
			AnotarONumeroDaVida(srv, vida, "50%");
		}
		else
		{
			string porque = $"a vida chegou a 50% sem palha: {a50} (valor {vida.Valor:0.000}, rastro {vida.RastroDeTeste:0.000}); foto {f50 != null}";
			Regua("V4", false, porque);
			Regua("V5", false, porque);
			Regua("V6", false, porque);
			Regua("V16", false, porque);
		}
		Regua("V10", _numerosDaVidaOk && _numerosDaVida.Count == 3, string.Join("; ", _numerosDaVida));

		// V13: A PRIMEIRA VIDA DO CORPO NAO E GOLPE (o achado da revisao do pedido). No login a barra vale a media da ficha ate o corpo
		// chegar, e a pior parte dele pode ser bem menor. Aqui, com o corpo a 50% e sem palha: a barra e escrita a 90% (a "media" de
		// antes) e a ficha seguinte a traz de volta aos 50%. Sem mais nada isso e uma queda, e deixa palha (o CONTROLE). Com o HUD
		// esquecido do corpo (`EsquecerOCorpoDeTeste`: a proxima vida do corpo e a primeira), a MESMA descida nao deixa.
		// (A DESCIDA E "A FICHA ESCREVEU DE NOVO" -- a barra abaixo de 60% --, e nao "de volta a 50,5%": a vida do corpo regenera uns
		// decimos por segundo e o `S2C.Corpo` arredonda ao inteiro, e a segunda descida chega uns 3 s depois dos 50% -- ja podendo ser 51%.)
		if (a50 && Hud.Instancia is { } hud)
		{
			vida.Valor = 0.9;
			bool desceu = await Ate(() => vida.Valor < 0.6, 3);
			double rastroDoControle = vida.RastroDeTeste;
			bool assentou = await Ate(() => vida.RastroDeTeste <= vida.PreenchimentoDeTeste + 1e-6, 4);
			hud.EsquecerOCorpoDeTeste();
			vida.Valor = 0.9;
			bool desceuDeNovo = await Ate(() => vida.Valor < 0.6, 3);
			Regua("V13", desceu && rastroDoControle >= 0.89 && assentou && desceuDeNovo
						 && Math.Abs(vida.RastroDeTeste - vida.PreenchimentoDeTeste) < 1e-9,
				  $"o controle (a barra de 90% pra 50% pela ficha): rastro {rastroDoControle:0.000}; com o HUD esquecido do corpo: rastro "
				  + $"{vida.RastroDeTeste:0.000}, preenchimento {vida.PreenchimentoDeTeste:0.000}");
		}
		else Regua("V13", false, $"a vida nao chegou a 50% sem palha ({a50}), ou nao ha HUD");

		await ORecomeco();

		bool devolvido = await Encher(srv, p);
		Montagem("(vida) o corpo inteiro de volta", devolvido, Valores(p));
	}

	/// <summary>A V10: o numero escrito e o valor arredondado, e bate com o servidor (com a folga de um ponto do arredondamento).</summary>
	private void AnotarONumeroDaVida(GameServer srv, Barra vida, string estado)
	{
		double n = Numero(vida.TextoDeTeste), servidor = srv.PiorNucleoNaFoto(_eu);
		bool ok = Math.Abs(n - vida.Valor * 100) <= 0.5 && Math.Abs(n - servidor * 100) <= 1;
		_numerosDaVidaOk &= ok;
		_numerosDaVida.Add($"{estado}: \"{vida.TextoDeTeste}\" (valor {vida.Valor:0.0000}, servidor {servidor:0.0000})");
	}

	// =====================================================================
	// O VIGOR E A NUTRICAO -- F1, F2, F6-F8
	// =====================================================================
	private async Tarefa VigorENutricao(GameClient cli, GameServer srv, PainelDeLuta p)
	{
		Barra vigor = p.Vigor, nutricao = p.Nutricao;
		srv.VigorDeTeste(_eu, 0.4);
		srv.EstomagoDeTeste(_eu, 15);
		bool chegou = await Ate(() => Math.Abs(vigor.Valor - 0.4) <= 0.03 && nutricao.Valor is > 0.2 and < 0.4, 3);

		// F8: SO A VIDA TEM PALHA. Pega o `_jeito == Jeito.Vida` do `Barra.TemPalha`: sem ele a barra fina que cai do cheio desenha o
		// palha de onde estava (o rastro dela fica em 1, ver o relatorio) ate onde chegou, e ele encolhe meio comprimento por segundo
		// desde a queda (so a vida espera). A foto sai logo -- uns cinco quadros depois de o valor chegar, quando o palha falso ainda iria
		// ate perto do fim --, e depois do que enche (com 3% de folga pra beirada) a linha do meio tem de ser so trilho escuro.
		Image? logo = chegou ? await Foto() : null;
		if (logo != null)
		{
			double deVigor = Math.Min(vigor.PreenchimentoDeTeste + 0.03, 0.98), deNutricao = Math.Min(nutricao.PreenchimentoDeTeste + 0.03, 0.98);
			LinhaNaFoto lv = LinhaDoMeio(logo, vigor), ln = LinhaDoMeio(logo, nutricao);
			double palhaV = Parte(lv, deVigor, 0.98, Palha), palhaN = Parte(ln, deNutricao, 0.98, Palha);
			double trilhoV = Parte(lv, deVigor, 0.98, c => Lum(c) < 0.1), trilhoN = Parte(ln, deNutricao, 0.98, c => Lum(c) < 0.1);
			Regua("F8", palhaV == 0 && palhaN == 0 && trilhoV >= 0.95 && trilhoN >= 0.95,
				  $"vigor {vigor.PreenchimentoDeTeste:0.000} (rastro {vigor.RastroDeTeste:0.000}): de {deVigor:0.00} a 0,98 {palhaV:P0} palha e "
				  + $"{trilhoV:P0} trilho; nutricao {nutricao.PreenchimentoDeTeste:0.000} (rastro {nutricao.RastroDeTeste:0.000}): {palhaN:P0} palha e "
				  + $"{trilhoN:P0} trilho");
		}
		else Regua("F8", false, $"vigor {vigor.Valor:0.000} e nutricao {nutricao.Valor:0.000} chegaram {chegou}; foto {logo != null}");

		Image? foto = await Foto("6-vigor-nutricao-baixos");
		if (chegou && foto != null)
		{
			double verde = FracaoAteOFim(LinhaDoMeio(foto, vigor), Verde), laranja = FracaoAteOFim(LinhaDoMeio(foto, nutricao), Laranja);
			Regua("F1", Math.Abs(verde - cli.Sheet.RazaoDeVigor) <= 0.03 && Math.Abs(verde - vigor.Valor) <= 0.03,
				  $"fracao verde da foto {verde:0.000}; ficha {cli.Sheet.RazaoDeVigor:0.000}; barra {vigor.Valor:0.000}");
			Regua("F2", Math.Abs(laranja - cli.Sheet.RazaoDeNutricao) <= 0.03 && Math.Abs(laranja - nutricao.Valor) <= 0.03,
				  $"fracao laranja da foto {laranja:0.000}; ficha {cli.Sheet.RazaoDeNutricao:0.000}; barra {nutricao.Valor:0.000}");
		}
		else
		{
			string porque = $"vigor {vigor.Valor:0.000} e nutricao {nutricao.Valor:0.000} chegaram {chegou}; foto {foto != null}";
			Regua("F1", false, porque);
			Regua("F2", false, porque);
		}

		// F6: o numero do vigor a 10% e de volta
		srv.VigorDeTeste(_eu, 0.1);
		bool baixo = await Ate(() => vigor.Valor < 0.2, 3);
		await Desenhados(1);
		Color corBaixa = Legenda(vigor).Numero?.GetThemeColor("font_color") ?? default;
		srv.VigorDeTeste(_eu, 1.0);
		bool alto = await Ate(() => vigor.Valor is >= 0.95 and <= 1, 3);
		await Desenhados(1);
		Color corAlta = Legenda(vigor).Numero?.GetThemeColor("font_color") ?? default;
		Regua("F6", baixo && alto && corBaixa.IsEqualApprox(PerigoEsperado) && corAlta.IsEqualApprox(TextoEsperado),
			  $"a {(baixo ? "10%" : "?")}: {Rgb(corBaixa)} (perigo {Rgb(PerigoEsperado)}); de volta: {Rgb(corAlta)} (texto {Rgb(TextoEsperado)})");

		// F7: o estomago VAZIO com o vigor fora do cheio -> a linha "SEM COMIDA" na chapa das letras, na cor da barra de nutricao
		srv.VigorDeTeste(_eu, 0.5, 0);
		Hud hud = Hud.Instancia!;
		bool avisou = await Ate(() => hud.AvisosDoCorpoDeTeste.Contains(Hud.AvisoDeSemComida), 3);
		await Desenhados(1);
		Label? aviso = hud.FindChild("AvisosDoCorpo", true, false)?.GetChildren().OfType<Label>()
			.FirstOrDefault(l => l.Visible && l.Text == Hud.AvisoDeSemComida);
		Color corDoAviso = aviso?.GetThemeColor("font_color") ?? default;
		Regua("F7", avisou && aviso != null && corDoAviso.IsEqualApprox(NutricaoEsperada),
			  $"o aviso apareceu {avisou} (nutricao {nutricao.Valor:0.000}, vigor {vigor.Valor:0.000}); cor {Rgb(corDoAviso)} "
			  + $"(a da barra de nutricao e {Rgb(NutricaoEsperada)})");

		// H8: com a linha do aviso a chapa das letras CRESCEU, e o canto de escalar tem de ter ido junto (a alca mora no canto da
		// chapa: se ela so ouvisse o painel de status, podia ficar no canto de antes)
		Rect2 alcaComAviso = hud.AlcaDoStatusDeTeste.GetGlobalRect(), letrasComAviso = Hud.RetanguloDasLetras ?? default;
		Regua("H8", avisou && letrasComAviso.Size.Y >= _alturaDasLetras + 8 && Perto(alcaComAviso.End, letrasComAviso.End),
			  $"a chapa das letras tinha {_alturaDasLetras:0.#} px de altura e com o aviso tem {letrasComAviso.Size.Y:0.#}; ela termina em "
			  + $"{letrasComAviso.End} e a alca em {alcaComAviso.End}");

		bool cheio = await Encher(srv, p);
		Montagem("(vigor e nutricao) de volta ao cheio", cheio, Valores(p));
	}

	// =====================================================================
	// O KI ACIMA DE 100% -- K9, K10, K11, K12 (o excesso escorre sem a tecla: as portas sao lidas no quadro da foto)
	// =====================================================================
	private async Tarefa KiAcimaDe100(GameClient cli, GameServer srv, PainelDeLuta p)
	{
		Barra ki = p.Ki;
		double teto = cli.Sheet.TrilhoDeKi;
		// uns 130%, e nunca acima de 3/4 do caminho ate o teto: o ultimo gomo tem de ficar descoberto
		double alvo = Math.Min(1.30, 1 + 0.75 * (teto - 1));
		double posto = srv.KiDeTeste(_eu, alvo);
		bool chegou = await Ate(() => ki.SobrecargaDeTeste > 0 && ki.Valor == cli.Sheet.RazaoDeKi, 3);
		Image? foto = await Foto("3-ki-roxo");
		double v = ki.Valor, t = ki.Teto, s = ki.SobrecargaDeTeste, ficha = cli.Sheet.RazaoDeKi, preenchimento = ki.PreenchimentoDeTeste;
		string texto = ki.TextoDeTeste;
		Color corDoNumero = Legenda(ki).Numero?.GetThemeColor("font_color") ?? default;
		if (!Montagem("(Ki acima de 100%) o Ki passou de 100% e a foto saiu", chegou && foto != null, $"pedido {alvo:0.000}, o servidor deixou {posto:0.000}"))
			return;

		// K9: a fracao roxa, gomo a gomo, na linha do meio de cada gomo
		var fracoes = new double[Barra.Gomos];
		for (int i = 0; i < Barra.Gomos; i++)
		{
			Rect2 g = ki.GomoNaTelaDeTeste(i);
			List<Color> linha = Linha(foto!, g.Position.X, g.End.X, g.Position.Y + g.Size.Y / 2);
			int roxo = linha.Count(Roxo), amarelo = linha.Count(Amarelo);
			fracoes[i] = roxo + amarelo == 0 ? 0 : roxo / (double)(roxo + amarelo);
		}
		double medida = fracoes.Sum() / Barra.Gomos;
		bool daEsquerda = fracoes[0] > fracoes[^1];
		for (int i = 1; i < Barra.Gomos; i++) daEsquerda &= fracoes[i] <= fracoes[i - 1] + 0.1;
		Regua("K9", Math.Abs(s - (v - 1) / (t - 1)) <= 0.001 && Math.Abs(v - ficha) <= 0.03 && Math.Abs(medida - s) <= 0.05 && daEsquerda,
			  $"valor {v:0.0000}, teto {t:0.000}, sobrecarga {s:0.0000} (a conta da {(v - 1) / (t - 1):0.0000}); ficha {ficha:0.0000}; "
			  + $"roxo medido {medida:0.000} [{string.Join(" ", fracoes.Select(f => f.ToString("0.00")))}]");

		// K10: o gomo depois do corte (o primeiro que o roxo nao alcanca) continua amarelo por baixo
		int descoberto = (int)Math.Ceiling(s * Barra.Gomos);
		Color mioloDescoberto = descoberto < Barra.Gomos ? MioloMedio(foto!, ki, descoberto) : default;
		double numero = Numero(texto);
		Regua("K10", preenchimento == 1 && descoberto < Barra.Gomos && Distancia(mioloDescoberto, MioloDoKiEsperado) <= FolgaDoMiolo
					 && Math.Abs(numero - v * 100) <= 0.5 && numero > 100 && corDoNumero.IsEqualApprox(DestaqueEsperado),
			  $"preenchimento {preenchimento}; miolo do gomo {descoberto} {Rgb(mioloDescoberto)}; numero \"{texto}\" na cor {Rgb(corDoNumero)} "
			  + $"(destaque {Rgb(DestaqueEsperado)})");

		// K11: seis fotos -- o mais roxo e o mais amarelo acima do primeiro gomo (coberto) e do descoberto
		double roxoCoberto = double.MinValue, amareloCoberto = double.MinValue, roxoDescoberto = double.MinValue, amareloDescoberto = double.MinValue;
		int fotos = 0;
		for (int i = 0; i < 6 && descoberto < Barra.Gomos && _amareloSemHalo.Length == Barra.Gomos; i++)
		{
			double ti = Agora;
			Image? f = await Foto();
			if (f == null) break;
			fotos++;
			Color c0 = Pixel(f, PontoDoHalo(ki, 0)), cd = Pixel(f, PontoDoHalo(ki, descoberto));
			roxoCoberto = Math.Max(roxoCoberto, Roxidade(c0));
			amareloCoberto = Math.Max(amareloCoberto, Amarelidade(c0));
			roxoDescoberto = Math.Max(roxoDescoberto, Roxidade(cd));
			amareloDescoberto = Math.Max(amareloDescoberto, Amarelidade(cd));
			await EsperarAte(ti + 0.3);
		}
		if (fotos == 6)
			Regua("K11", roxoCoberto > _roxoSemHalo[0] + 0.06 && amareloCoberto <= _amareloSemHalo[0] + 0.03
						 && amareloDescoberto > _amareloSemHalo[descoberto] + 0.06 && roxoDescoberto <= _roxoSemHalo[descoberto] + 0.03,
				  $"acima do gomo 0 (coberto): roxo {roxoCoberto:0.000}, amarelo {amareloCoberto:0.000} (sem halo {_roxoSemHalo[0]:0.000} / "
				  + $"{_amareloSemHalo[0]:0.000}); acima do gomo {descoberto} (descoberto): roxo {roxoDescoberto:0.000}, amarelo {amareloDescoberto:0.000} "
				  + $"(sem halo {_roxoSemHalo[descoberto]:0.000} / {_amareloSemHalo[descoberto]:0.000})");
		else Regua("K11", false, $"{fotos} foto(s); gomo descoberto {descoberto}; a referencia sem halo da fase de 50% existe: {_amareloSemHalo.Length == Barra.Gomos}");

		// K12: no teto
		double noTeto = srv.KiDeTeste(_eu, teto);
		bool subiu = await Ate(() => ki.SobrecargaDeTeste >= 0.9, 3);
		Image? fotoDoTeto = await Foto();
		double sTeto = ki.SobrecargaDeTeste;
		List<Color> miolos = fotoDoTeto != null ? [.. Enumerable.Range(0, Barra.Gomos).Select(i => MioloMedio(fotoDoTeto, ki, i))] : new List<Color>();
		Regua("K12", subiu && sTeto >= 0.9 && miolos.Count == Barra.Gomos && miolos.All(c => Distancia(c, MioloRoxoEsperado) <= 0.08f),
			  $"pedido {teto:0.000}, o servidor deixou {noTeto:0.000}; sobrecarga {sTeto:0.000}; miolos {string.Join(" ", miolos.Select(Rgb))} "
			  + $"(o roxo do miolo e {Rgb(MioloRoxoEsperado)})");

		bool cheio = await Encher(srv, p);
		Montagem("(Ki acima de 100%) de volta ao cheio, e o corpo inteiro (o excesso acima do teto seguro fere)", cheio, Valores(p));
	}

	// =====================================================================
	// R9 -- andando e de costas
	// =====================================================================
	private async Tarefa Andando(PainelDeLuta p)
	{
		if (_fotoBase == null || _mascaraBase.Count == 0) { Regua("R9", false, "sem o rosto do repouso pra comparar"); return; }
		StringName cima = Teclas.NomeNoMotor("move_up");
		Vector2 de = World.Instancia?.PosicaoLocal ?? default;
		Image? andando, deCostas;
		List<string> folhasAndando;
		Godot.Input.ActionPress(cima);
		try
		{
			await Segundos(0.5);
			andando = await Foto();
			folhasAndando = p.Rosto.FolhasDeTeste;
			await Segundos(0.3);
		}
		finally { Godot.Input.ActionRelease(cima); }
		float andou = (World.Instancia?.PosicaoLocal ?? de).DistanceTo(de);
		await Segundos(0.6);
		deCostas = await Foto();
		double igualAndando = andando != null ? Iguais(andando, _fotoBase, _mascaraBase) : 0;
		double igualDeCostas = deCostas != null ? Iguais(deCostas, _fotoBase, _mascaraBase) : 0;
		Regua("R9", andou >= 8 && folhasAndando.SequenceEqual(_folhasBase) && p.Rosto.FolhasDeTeste.SequenceEqual(_folhasBase)
					&& igualAndando >= 0.97 && igualDeCostas >= 0.97,
			  $"andou {andou:0} px pra cima (a tecla `move_up`); o rosto igual ao do repouso em {igualAndando:P1} andando e {igualDeCostas:P1} de costas; "
			  + $"folhas iguais {folhasAndando.SequenceEqual(_folhasBase)}/{p.Rosto.FolhasDeTeste.SequenceEqual(_folhasBase)}");
	}

	// =====================================================================
	// R7, R8, R13 -- a forma (por ultimo; a forma entra SEM CENA: ver o palco no comeco do metodo)
	// =====================================================================
	private async Tarefa AForma(GameClient cli, GameServer srv, PainelDeLuta p)
	{
		RostoNoPainel rosto = p.Rosto;
		int refeitos = rosto.RefeitosDeTeste;
		Jandirus.Core.Forms.FormaDef? ssj1 = Jandirus.Core.Forms.Catalogo.Def(Jandirus.Core.Forms.Catalogo.IdSsj1);
		if (ssj1 == null || srv.FormaDeTeste(_eu) is not { } estado)
		{
			Regua("R7", false, "sem o Super Saiyajin no catalogo, ou sem o estado de forma do corpo no servidor");
			Regua("R13", false, "a R7 nao montou");
			Regua("R8", false, "a R7 nao montou");
			return;
		}
		// A FORMA JA ESTREADA E MEIO DOMINADA, pra entrar SEM CENA (o palco da familia C16 do `RoboDaCutscene`: com a estreia vista e 50% de
		// maestria ou mais a forma entra direto). A cinematica de estreia do Super Saiyajin passa de um minuto -- na rodada `ah2` o boneco
		// ainda estava de cabelo preto 75 s depois do `admin_forma` --, e o que se mede aqui e o rosto do painel, nao a cena.
		estado.Liberar(ssj1.Id);
		estado.EstreiaVista.Add(ssj1.IdRede);
		estado.Maestria.Por(ssj1.Id, 60);
		cli.SendVerbo("admin_forma", ssj1.Id);
		bool forma = await Ate(() => srv.FormaDoCorpoDeTeste(_eu) == ssj1.Id, 5);
		bool cena = forma && await Ate(() => !srv.EmCenaDeTeste(_eu) && !Transformacao.PrendendoOCorpo, 45);
		await Segundos(0.5);
		bool assentou = cena && await RostoAssentado(rosto, 10);
		Image? foto = await Foto("7-ssj1");
		Image? semRosto = await FotoSemRosto(p);
		List<string> folhas = rosto.FolhasDeTeste;
		List<string>? doBoneco = FolhasDoBoneco();
		if (foto != null && semRosto != null && assentou)
		{
			HashSet<Vector2I> mascara = MascaraDoRosto(foto, semRosto, _janelaBase);
			int dourado = Contar(foto, mascara, Dourado);
			Regua("R7", !folhas.SequenceEqual(_folhasBase) && doBoneco != null && doBoneco.SequenceEqual(folhas) && _douradoBase >= 0
						&& dourado > _douradoBase + 30 && rosto.RefeitosDeTeste > refeitos,
				  $"folhas [{Nomes(folhas)}] (base [{Nomes(_folhasBase)}]); "
				  + $"iguais as do boneco {doBoneco?.SequenceEqual(folhas)}; dourado {_douradoBase} -> {dourado}; refeito {rosto.RefeitosDeTeste - refeitos} vez(es)");

			// R13: A TINTA DA CAMADA CHEGA AO ESPELHO. Pega o `TingirEspelho` do `RostoNoPainel.Refazer`. No Saiyajin da bancada a tinta do
			// corpo, do cabelo e do rabo e a NENHUMA (soma zero: a pele palida ja e a arte do `NewPaleMale`), entao no repouso o rosto sem a
			// tinta sai igual -- a pele nao mede nada. A camada que a forma TINGE e o olho: a `Eyes_Black` e preta, e no SSJ1 o
			// `TingirOlhos` soma o verde da escada no material. Sao 4 pixels de iris no quadro (14,12 / 17,12 / 14,13 / 17,13, os mesmos da
			// iris azul do corpo, e o olho desenha por cima do cabelo): 64 pixels de tela a 4x. Pede-se metade (em pixels da foto: o fator
			// foto/tela ao quadrado), a mais que no repouso (o controle, iris preta). Sem a tinta o espelho do olho fica sem material e a iris
			// sai preta: zero.
			// (2026-12-23, o pedido 481) Na arte nova a camada de olhos e a iris da folha do corpo, montada em preto pelo `Geracoes480` com o caminho
			// da `Eyes_Black`, nos mesmos 4 pixels. Sem a tinta ela fica transparente e aparece a iris escura da folha: zero tambem.
			Vector2 k = Fator(foto);
			int verde = Contar(foto, mascara, OlhoDoSsj);
			double metade = 32 * k.X * k.Y;
			Regua("R13", _verdeBase >= 0 && verde >= _verdeBase + metade,
				  $"{verde} pixel(s) do verde de olho do SSJ1 {Rgb(OlhoDoSsjEsperado)} no rosto (no repouso {_verdeBase}; pede {metade:0} a mais; "
				  + "a iris inteira a 4x e 64 de tela)");
		}
		else
		{
			string porque = $"a forma veio {forma} (no servidor: \"{srv.FormaDoCorpoDeTeste(_eu)}\"), a cena acabou {cena}, o rosto assentou {assentou}; "
							+ $"fotos {foto != null}/{semRosto != null}";
			Regua("R7", false, porque);
			Regua("R13", false, porque);
		}

		cli.SendVerbo("admin_forma", Jandirus.Core.Forms.Catalogo.IdBase);
		bool base_ = await Ate(() => srv.FormaDoCorpoDeTeste(_eu) == Jandirus.Core.Forms.Catalogo.IdBase, 5)
					 && await Ate(() => !srv.EmCenaDeTeste(_eu) && !Transformacao.PrendendoOCorpo, 30);
		await Segundos(0.5);
		bool assentouBase = base_ && await RostoAssentado(rosto, 10);
		Image? fotoBase = await Foto("8-base-de-novo");
		Image? semRostoBase = await FotoSemRosto(p);
		if (fotoBase != null && semRostoBase != null && assentouBase && _fotoBase != null)
		{
			HashSet<Vector2I> mascara = MascaraDoRosto(fotoBase, semRostoBase, _janelaBase);
			var comum = new HashSet<Vector2I>(mascara);
			comum.IntersectWith(_mascaraBase);
			int uniao = mascara.Count + _mascaraBase.Count - comum.Count;
			double sobreposicao = uniao == 0 ? 0 : comum.Count / (double)uniao, iguais = Iguais(fotoBase, _fotoBase, comum);
			Regua("R8", rosto.FolhasDeTeste.SequenceEqual(_folhasBase) && sobreposicao >= 0.95 && iguais >= 0.97,
				  $"folhas de volta {rosto.FolhasDeTeste.SequenceEqual(_folhasBase)}; o rosto cobre os mesmos pixels em {sobreposicao:P1} e "
				  + $"{iguais:P1} deles tem a cor do comeco");
		}
		else Regua("R8", false, $"voltou a base {base_}, o rosto assentou {assentouBase}; fotos {fotoBase != null}/{semRostoBase != null}");

		bool cheio = await Encher(srv, p);
		Montagem("(forma) de volta ao cheio", cheio, Valores(p));
	}

	// =====================================================================
	// R14 -- o macaco (DEPOIS da R8: e a ultima fase, e devolve o corpo a base)
	// =====================================================================
	/// <summary>
	/// O OOZARU, A FOLHA GRANDE. Pega tres linhas da producao: o `ReferenceEquals(s, condutor)` + `Escondida` da `PilhaDeFrente` (no macaco
	/// so o corpo da forma entra -- o corpo, o rabo, o cabelo e os olhos estao escondidos), o `Clamp(Round(AlturaVezesEscala / altura), 1,
	/// EscalaDeGente)` do `Enquadrar` (o macaco de 96 px nao cabe a 4x) e o topo na folga do cabelo vezes a escala. Com o `EscalaDeGente`
	/// cravado o macaco sairia a 4x (so o peito na janela); com o corpo escondido no rosto, o Saiyajin por baixo do macaco.
	///
	/// A FERA PELO CAMINHO DO JOGO: `admin_forma oozaru` entra no `VirarFera` (o `AdminForcarForma`), que toca a cena do macaco (a linha
	/// do Oozaru e cena cheia em qualquer maestria). O que o palco acerta antes: a LUA CHEIA no ceu (`admin_lua_cheia`, o de producao: sem
	/// lua o `TickDoOozaru` desfaz a fera no tique seguinte -- `AFonteDaFera`), e a fera DOMINADA (maestria 100: sem prazo de controle, o
	/// corpo nao ganha cerebro e nao sai batendo no meio das fotos). O rabo o Saiyajin da bancada tem (o `Tail.png` da R2).
	/// </summary>
	private async Tarefa OMacaco(GameClient cli, GameServer srv, PainelDeLuta p)
	{
		RostoNoPainel rosto = p.Rosto;
		// A FOLHA DO MACACO PELO CATALOGO, e nao pelo rosto: a entrada `oozaru`, o corpo dela, o `.tres` e o atlas do quadro de frente
		Jandirus.Core.Forms.FormaDef? def = Jandirus.Core.Forms.Catalogo.Def(Jandirus.Core.Forms.Oozaru.IdRegular);
		string? tres = def != null ? CorposDeForma.Caminho(def.Corpo, "") : null;
		string folhaDoMacaco = tres != null && ResourceLoader.Load<SpriteFrames>(tres) is { } fm && DeFrente(fm) is { } qm ? FolhaDe(qm) : "";
		if (folhaDoMacaco.Length == 0 || srv.FormaDeTeste(_eu) is not { } estado || _fotoBase == null || _mascaraBase.Count == 0)
		{
			Regua("R14", false, $"a folha do macaco \"{folhaDoMacaco}\" (de {tres}); estado de forma no servidor {srv.FormaDeTeste(_eu) != null}; "
								+ $"o rosto do repouso existe {_fotoBase != null && _mascaraBase.Count > 0}");
			return;
		}
		static bool EhMacaco() => World.Instancia?.BonecoDoJogador is { EhCriatura: true };

		estado.Maestria.Por(Jandirus.Core.Forms.Oozaru.IdRegular, 100);
		cli.SendVerbo("admin_lua_cheia");
		cli.SendVerbo("admin_forma", Jandirus.Core.Forms.Oozaru.IdRegular);
		bool virou = await Ate(EhMacaco, 45);
		bool cena = virou && await Ate(() => !srv.EmCenaDeTeste(_eu) && !Transformacao.PrendendoOCorpo, 45);
		await Segundos(0.5);
		bool assentou = cena && await RostoAssentado(rosto, 10);
		// (2026-12-15, o pedido 390) A faixa de 92 px da chegada de um chefe cobre a foto. A R14 continua exigindo o rosto inteiro.
		assentou = assentou && await Ate(() => CenaDaChegada.NaTelaDeTeste == null, 10);
		Image? foto = await Foto("9-macaco");
		Image? semRosto = await FotoSemRosto(p);
		bool aindaMacaco = EhMacaco();
		List<string> folhas = rosto.FolhasDeTeste;
		float escala = rosto.EscalaDeTeste;

		// (b) A ESCALA PELA CONTA, com a altura medida pelo robo: o quadro de frente do macaco (a camada do boneco com a folha dele), a
		// altura acesa da imagem do quadro (`GetUsedRect`) vezes a escala da camada
		AnimatedSprite2D? camada = CamadaDoBoneco(folhaDoMacaco);
		Image? img = (camada?.SpriteFrames is { } f ? DeFrente(f) : null)?.GetImage();
		double altura = camada != null && img != null && !img.IsEmpty() ? img.GetUsedRect().Size.Y * camada.Scale.Y : 0;
		double esperada = altura > 0 ? Math.Clamp(Math.Round(AlturaVezesEscalaEsperada / altura), 1, 4) : double.NaN;

		// (c) NA FOTO: o topo do que acende no terco de cima da janela, e o rosto nao e mais o de gente (os pixels do rosto do repouso
		// nao tem mais a cor do repouso)
		HashSet<Vector2I> mascara = foto != null && semRosto != null ? MascaraDoRosto(foto, semRosto, _janelaBase) : new HashSet<Vector2I>();
		double alturaDoTopo = mascara.Count > 0 ? (mascara.Min(m => m.Y) - _janelaBase.Position.Y) / (double)_janelaBase.Size.Y : 1;
		double comoAntes = foto != null ? Iguais(foto, _fotoBase, _mascaraBase) : 1;

		bool a = folhas.Count == 1 && folhas[0] == folhaDoMacaco;
		bool b = escala < 4f && escala == esperada;
		bool c = mascara.Count > 0 && alturaDoTopo < 1 / 3.0 && comoAntes < 0.5;
		string noMacaco = $"virou {virou}, a cena acabou {cena}, o rosto assentou {assentou}, ainda macaco nas fotos {aindaMacaco}; "
						  + $"(a) folhas [{Nomes(folhas)}] (a do macaco {System.IO.Path.GetFileName(folhaDoMacaco)}); "
						  + $"(b) escala {escala} (a conta: 150 / {altura:0.#} px acesos -> {esperada}); "
						  + $"(c) topo do aceso a {alturaDoTopo:P0} da janela, {comoAntes:P0} do rosto do repouso com a cor de antes";

		// E A VOLTA: `admin_forma base` desfaz a fera (o `DesfazerOozaru`), e o rosto volta as folhas e a escala do comeco
		cli.SendVerbo("admin_forma", Jandirus.Core.Forms.Catalogo.IdBase);
		bool voltou = await Ate(() => !EhMacaco(), 10) && await Ate(() => !srv.EmCenaDeTeste(_eu) && !Transformacao.PrendendoOCorpo, 30);
		await Segundos(0.5);
		bool assentouBase = voltou && await RostoAssentado(rosto, 10);
		bool deVolta = assentouBase && rosto.EscalaDeTeste == 4f && rosto.FolhasDeTeste.SequenceEqual(_folhasBase);
		cli.SendVerbo("admin_meio_dia");

		Regua("R14", assentou && aindaMacaco && a && b && c && deVolta,
			  $"{noMacaco}; de volta: desfez {voltou}, assentou {assentouBase}, escala {rosto.EscalaDeTeste}, folhas [{Nomes(rosto.FolhasDeTeste)}]");

		bool cheio = await Encher(srv, p);
		Montagem("(macaco) de volta ao cheio", cheio, Valores(p));
	}

	/// <summary>O rosto parou de se refazer por um segundo e desenha as folhas do boneco -- a cena acabou de vestir o corpo.</summary>
	private async System.Threading.Tasks.Task<bool> RostoAssentado(RostoNoPainel rosto, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			int r = rosto.RefeitosDeTeste;
			await Segundos(1.0);
			if (r == rosto.RefeitosDeTeste && FolhasDoBoneco() is { Count: > 0 } doBoneco && doBoneco.SequenceEqual(rosto.FolhasDeTeste)) return true;
		}
		return false;
	}

	// =====================================================================
	// O PALCO
	// =====================================================================
	/// <summary>Vida, Ki, vigor e nutricao no cheio, o corpo inteiro e sem palha. O Ki exato em 100% (a regeneracao para no `MaxKi`).</summary>
	private async System.Threading.Tasks.Task<bool> Encher(GameServer srv, PainelDeLuta p)
	{
		srv.InteiroNaFoto(_eu);
		srv.KiDeTeste(_eu, 1.0);
		srv.VigorDeTeste(_eu, 1.0);
		srv.EstomagoDeTeste(_eu, 50);
		return await Ate(() => p.Vida.Valor >= 0.999 && p.Vida.RastroDeTeste >= 0.999 && p.Ki.Valor >= 1 && p.Ki.Valor < 1.002
								   && p.Vigor.Valor >= 0.98 && p.Nutricao.Valor >= 0.95, 5);
	}

	private static string Valores(PainelDeLuta p) =>
		$"vida {p.Vida.Valor:0.000} (rastro {p.Vida.RastroDeTeste:0.000}), Ki {p.Ki.Valor:0.0000}, vigor {p.Vigor.Valor:0.000}, nutricao {p.Nutricao.Valor:0.000}";

	/// <summary>Dois segundos seguidos sem clima ativo, ate 10 s (a do `RoboDaLava`).</summary>
	private async Tarefa EsperarOCeuLimpo()
	{
		int limpos = 0;
		for (int i = 0; i < 20 && limpos < 4; i++)
		{
			limpos = World.Instancia?.TempoQueFaz is { Ativo: true } ? 0 : limpos + 1;
			await Segundos(0.5);
		}
	}

	/// <summary>As folhas da pilha de frente do boneco do jogador, de baixo pra cima, como o rosto as nomeia.</summary>
	private static List<string>? FolhasDoBoneco()
	{
		if (World.Instancia?.BonecoDoJogador is not { } boneco) return null;
		var pilha = new List<CharacterVisual.CamadaDeFrente>();
		boneco.PilhaDeFrente(pilha);
		return [.. pilha.Select(c => (c.Quadro is AtlasTexture a ? a.Atlas : c.Quadro)?.ResourcePath ?? "")];
	}

	/// <summary>Os nomes de arquivo de uma lista de folhas, pro log.</summary>
	private static string Nomes(List<string> folhas) => string.Join(", ", folhas.Select(f => System.IO.Path.GetFileName(f)));

	/// <summary>O rotulo, o numero e a caixa da legenda de uma barra (o `HBoxContainer` filho dela, com os dois `Label`).</summary>
	private static (Label? Rotulo, Label? Numero, Control? Caixa) Legenda(Barra b)
	{
		foreach (Node n in b.GetChildren())
		{
			if (n is not HBoxContainer caixa) continue;
			List<Label> letras = [.. caixa.GetChildren().OfType<Label>()];
			return (letras.ElementAtOrDefault(0), letras.ElementAtOrDefault(1), caixa);
		}
		return (null, null, null);
	}

	/// <summary>O que o painel desenha por cima do fundo e nao e enfeite: o nome, o rosto, as barras e as legendas (na tela).</summary>
	private static bool Livre(PainelDeLuta p, Vector2 tela)
	{
		var ocupados = new List<Rect2> { NaTela(p.Nome), NaTela(p.Rosto) };
		foreach (Barra b in (Barra[])[p.Vida, p.Ki, p.Vigor, p.Nutricao])
		{
			ocupados.Add(NaTela(b));
			if (Legenda(b).Caixa is { } caixa) ocupados.Add(NaTela(caixa));
		}
		// UM pixel de folga: o ponto da ponta do degrau da vida (P2) mora entre o pe da barra e o pe do degrau, 3 px de altura
		return !ocupados.Any(r => r.Grow(1).HasPoint(tela));
	}

	/// <summary>O x de uma reta (de dois pontos) numa altura.</summary>
	private static float NaReta(Vector2 a, Vector2 b, float y) => a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);

	/// <summary>O MEIO DO RISCO nesta coluna (px do painel): entre o contorno de cima (os pontos 0 a 4) e o de baixo (4 a 7 e de volta ao 0).</summary>
	private static Vector2 NoRisco(float x)
	{
		Vector2[] r = PainelDeLuta.Risco;
		float cima = NaPolilinha([r[0], r[1], r[2], r[3], r[4]], x), baixo = NaPolilinha([r[4], r[5], r[6], r[7], r[0]], x);
		return new Vector2(x, (cima + baixo) / 2);
	}

	/// <summary>O y de uma polilinha numa coluna (NaN fora dela).</summary>
	private static float NaPolilinha(Vector2[] pontos, float x)
	{
		for (int i = 0; i + 1 < pontos.Length; i++)
		{
			Vector2 a = pontos[i], b = pontos[i + 1];
			if (x >= Math.Min(a.X, b.X) && x <= Math.Max(a.X, b.X) && a.X != b.X) return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
		}
		return float.NaN;
	}

	// =====================================================================
	// A FOTO
	// =====================================================================
	/// <summary>
	/// A FOTO FIRME: tres quadros desenhados depois do que se mexeu, e uma foto cujo quadro desenhou os MESMOS valores que as portas dizem
	/// agora (a ficha chega a 5 Hz no meio de qualquer espera: a foto so vale se nada mudou entre o quadro dela e a leitura). Com nome, salva o
	/// quadro inteiro e o painel ampliado.
	/// </summary>
	private async System.Threading.Tasks.Task<Image?> Foto(string? nome = null)
	{
		// A FOTO DO DONO PRIMEIRO, com o MUNDO de verdade atras do painel: o fundo do palco some por dois quadros desenhados
		if (nome != null && _fundo != null)
		{
			_fundo.Visible = false;
			try
			{
				await Desenhados(2);
				if (Tela() is { } doDono) Salvar(doDono, nome);
			}
			finally { _fundo.Visible = true; }
			nome = null;
		}
		await Desenhados(3);
		Image? img = null;
		for (int tentativa = 0; tentativa < 10; tentativa++)
		{
			string antes = Assinatura();
			await Quadros(1);
			img = Tela();
			if (Assinatura() == antes) break;
		}
		if (img != null && nome != null) Salvar(img, nome);
		return img;
	}

	private static string Assinatura()
	{
		if (Hud.Instancia?.PainelDeLutaDeTeste is not { } p) return "";
		return $"{p.Vida.Valor:R}|{p.Ki.Valor:R}|{p.Ki.Teto:R}|{p.Vigor.Valor:R}|{p.Nutricao.Valor:R}|{p.Rosto.RefeitosDeTeste}";
	}

	/// <summary>O MUNDO atras do painel: a mesma tela com o HUD escondido (tres quadros desenhados), e o HUD de volta.</summary>
	private async System.Threading.Tasks.Task<Image?> FotoDoMundo()
	{
		Hud hud = Hud.Instancia!;
		hud.Visible = false;
		try
		{
			await Desenhados(3);
			await Quadros(1);
			return Tela();
		}
		finally { hud.Visible = true; }
	}

	/// <summary>A tela com SO o rosto escondido: o que muda entre ela e a foto e o rosto.</summary>
	private async System.Threading.Tasks.Task<Image?> FotoSemRosto(PainelDeLuta p)
	{
		p.Rosto.Visible = false;
		try { return await Foto(); }
		finally { p.Rosto.Visible = true; }
	}

	private Image? Tela()
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) return null;
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	/// <summary>O quadro inteiro, e o painel de status com 12 px de folga ampliado 3x (vizinho mais proximo: nao inventa cor).</summary>
	private void Salvar(Image img, string nome)
	{
		string cheia = ProjectSettings.GlobalizePath($"user://dbarra-{nome}.png");
		img.SavePng(cheia);
		if (Hud.RetanguloDoStatus is { } status && NaFoto(img, status.Grow(12)) is { Size: { X: > 0, Y: > 0 } } recorte)
		{
			Image painel = img.GetRegion(recorte);
			painel.Resize(painel.GetWidth() * 3, painel.GetHeight() * 3, Image.Interpolation.Nearest);
			painel.SavePng(ProjectSettings.GlobalizePath($"user://dbarra-{nome}-painel.png"));
		}
		Nota($"foto {cheia} (+ o painel ampliado 3x)");
	}

	// =====================================================================
	// AS CONTAS
	// =====================================================================
	/// <summary>Um `Control` na tela (pixel da janela, ja com a escala).</summary>
	private static Rect2 NaTela(Control c)
	{
		Transform2D t = c.GetGlobalTransformWithCanvas();
		Vector2 a = t * Vector2.Zero, b = t * c.Size;
		return new Rect2(a, b - a);
	}

	/// <summary>O fator da foto sobre a tela (a janela pode nao ser 1280x720) -- o do `RoboDaCutscene.TrechoDaBarraDeKi`.</summary>
	private Vector2 Fator(Image img)
	{
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		return new Vector2(img.GetWidth() / visivel.X, img.GetHeight() / visivel.Y);
	}

	private Rect2I NaFoto(Image img, Rect2 tela)
	{
		Vector2 k = Fator(img);
		int x0 = Math.Clamp((int)Math.Floor(tela.Position.X * k.X), 0, img.GetWidth()), y0 = Math.Clamp((int)Math.Floor(tela.Position.Y * k.Y), 0, img.GetHeight());
		int x1 = Math.Clamp((int)Math.Ceiling(tela.End.X * k.X), 0, img.GetWidth()), y1 = Math.Clamp((int)Math.Ceiling(tela.End.Y * k.Y), 0, img.GetHeight());
		return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
	}

	/// <summary>Como <see cref="NaFoto"/>, arredondando PRA DENTRO: so os pixels inteiros do retangulo (o miolo de um gomo sem a beirada).</summary>
	private Rect2I NaFotoDentro(Image img, Rect2 tela)
	{
		Vector2 k = Fator(img);
		int x0 = (int)Math.Ceiling(tela.Position.X * k.X), y0 = (int)Math.Ceiling(tela.Position.Y * k.Y);
		int x1 = (int)Math.Floor(tela.End.X * k.X), y1 = (int)Math.Floor(tela.End.Y * k.Y);
		return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
	}

	private Vector2I Px(Image img, Vector2 tela)
	{
		Vector2 k = Fator(img);
		return new Vector2I(Math.Clamp((int)(tela.X * k.X), 0, img.GetWidth() - 1), Math.Clamp((int)(tela.Y * k.Y), 0, img.GetHeight() - 1));
	}

	private Color Pixel(Image img, Vector2 tela)
	{
		Vector2I p = Px(img, tela);
		return img.GetPixel(p.X, p.Y);
	}

	/// <summary>A media 3x3 em volta de um ponto da tela: o chao tem textura.</summary>
	private Color Media3(Image img, Vector2 tela) => Media(img, new Rect2I(Px(img, tela) - Vector2I.One, new Vector2I(3, 3)));

	private static Color Media(Image img, Rect2I r)
	{
		float sr = 0, sg = 0, sb = 0;
		int n = 0;
		ForEachPixel(r, img, (x, y) =>
		{
			Color c = img.GetPixel(x, y);
			sr += c.R; sg += c.G; sb += c.B; n++;
		});
		return n == 0 ? Colors.Black : new Color(sr / n, sg / n, sb / n);
	}

	private static void ForEachPixel(Rect2I r, Image img, Action<int, int> faz)
	{
		for (int y = Math.Max(r.Position.Y, 0); y < Math.Min(r.End.Y, img.GetHeight()); y++)
			for (int x = Math.Max(r.Position.X, 0); x < Math.Min(r.End.X, img.GetWidth()); x++)
				faz(x, y);
	}

	private static int Contar(Image img, Rect2I r, Func<Color, bool> cor)
	{
		int n = 0;
		ForEachPixel(r, img, (x, y) => { if (cor(img.GetPixel(x, y))) n++; });
		return n;
	}

	private static int Contar(Image img, HashSet<Vector2I> pixels, Func<Color, bool> cor) => pixels.Count(px => cor(img.GetPixel(px.X, px.Y)));

	/// <summary>A cor media do miolo de um gomo, so com os pixels inteiros dele.</summary>
	private Color MioloMedio(Image img, Barra ki, int gomo) => Media(img, NaFotoDentro(img, ki.MioloDoGomoNaTelaDeTeste(gomo)));

	/// <summary>Dois pixels acima do meio de um gomo: fora da capsula, dentro dos aneis do halo.</summary>
	private static Vector2 PontoDoHalo(Barra ki, int gomo)
	{
		Rect2 g = ki.GomoNaTelaDeTeste(gomo);
		return new Vector2(g.GetCenter().X, g.Position.Y - 2);
	}

	/// <summary>O ponto da tela na razao `r` do comprimento e na fracao `t` da altura do miolo (a da porta `TrilhoNaTelaDeTeste`).</summary>
	private static Vector2 NaRazao(Barra b, double r, float t = 0.5f)
	{
		Rect2 tr = b.TrilhoNaTelaDeTeste;
		return new Vector2(tr.Position.X + (float)r * tr.Size.X, tr.Position.Y + t * tr.Size.Y);
	}

	/// <summary>Uma linha de pixels da foto, entre dois x da tela, numa altura da tela.</summary>
	private List<Color> Linha(Image img, float x0, float x1, float y)
	{
		Vector2 k = Fator(img);
		int py = Math.Clamp((int)(y * k.Y), 0, img.GetHeight() - 1);
		int a = Math.Clamp((int)Math.Floor(x0 * k.X), 0, img.GetWidth() - 1), b = Math.Clamp((int)Math.Ceiling(x1 * k.X) - 1, a, img.GetWidth() - 1);
		var cores = new List<Color>(b - a + 1);
		for (int x = a; x <= b; x++) cores.Add(img.GetPixel(x, py));
		return cores;
	}

	/// <summary>A linha do meio do miolo de uma barra comprida na foto, e de onde ela parte (pra achar a coluna de uma razao).</summary>
	private sealed record LinhaNaFoto(List<Color> Cores, int X0, float Kx, Rect2 Trilho)
	{
		public int Indice(double r) => (int)((Trilho.Position.X + r * Trilho.Size.X) * Kx) - X0;
	}

	private LinhaNaFoto LinhaDoMeio(Image img, Barra b)
	{
		Rect2 tr = b.TrilhoNaTelaDeTeste;
		Vector2 k = Fator(img);
		return new LinhaNaFoto(Linha(img, tr.Position.X, tr.End.X, tr.Position.Y + tr.Size.Y / 2),
							   Math.Clamp((int)Math.Floor(tr.Position.X * k.X), 0, img.GetWidth() - 1), k.X, tr);
	}

	/// <summary>Ate onde a linha tem esta cor: o ultimo pixel dela, em fracao do comprimento (o traco no meio do cheio nao a corta).</summary>
	private static double FracaoAteOFim(LinhaNaFoto l, Func<Color, bool> cor)
	{
		int ultimo = -1;
		for (int i = 0; i < l.Cores.Count; i++)
			if (cor(l.Cores[i])) ultimo = i;
		return l.Cores.Count == 0 ? 0 : (ultimo + 1) / (double)l.Cores.Count;
	}

	/// <summary>
	/// A PARTE dos pixels entre duas razoes que tem esta cor -- fora os 3 px em volta do traco em <paramref name="traco"/> (quando ha), e com
	/// <paramref name="pularPontas"/> fora o primeiro e o ultimo pixel da linha (a ponta inclinada mistura a cor com a moldura).
	/// </summary>
	private static double Parte(LinhaNaFoto l, double de, double ate, Func<Color, bool> cor, double traco = -1, bool pularPontas = false)
	{
		int a = Math.Max(pularPontas ? 1 : 0, l.Indice(de)), b = Math.Min(l.Cores.Count - (pularPontas ? 2 : 1), l.Indice(ate));
		int iTraco = traco >= 0 ? l.Indice(traco) : -1000;
		int n = 0, sim = 0;
		for (int i = a; i <= b; i++)
		{
			if (Math.Abs(i - iTraco) <= 3) continue;
			n++;
			if (cor(l.Cores[i])) sim++;
		}
		return n == 0 ? 0 : sim / (double)n;
	}

	/// <summary>
	/// O TRACO DO LIMIAR NA FOTO (a conta do `RoboDaCabeca.TracoNaFoto`): a luz da coluna do traco (um pixel de folga pra cada lado) e a do
	/// preenchimento cinco pixels ao lado, na linha do meio -- com o trilho passado da tela pra foto.
	/// </summary>
	private (double Traco, double AoLado) TracoNaFoto(Image img, Rect2 trilhoNaTela, double limiar)
	{
		Vector2 k = Fator(img);
		var trilho = new Rect2(trilhoNaTela.Position * k, trilhoNaTela.Size * k);
		int w = img.GetWidth(), h = img.GetHeight();
		int y = Math.Clamp((int)(trilho.Position.Y + trilho.Size.Y / 2), 0, h - 1);
		int x = (int)Math.Round(trilho.Position.X + trilho.Size.X * limiar);
		double Luz(int px)
		{
			Color c = img.GetPixel(Math.Clamp(px, 0, w - 1), y);
			return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) * 255;
		}
		return (Math.Max(Luz(x), Math.Max(Luz(x - 1), Luz(x + 1))), (Luz(x - 5) + Luz(x + 5)) / 2);
	}

	/// <summary>Os pixels da janela que MUDAM quando so o rosto some: o rosto desenhado.</summary>
	private static HashSet<Vector2I> MascaraDoRosto(Image com, Image sem, Rect2I janela)
	{
		var m = new HashSet<Vector2I>();
		ForEachPixel(janela, com, (x, y) => { if (Distancia(com.GetPixel(x, y), sem.GetPixel(x, y)) > LimiarDePixel) m.Add(new Vector2I(x, y)); });
		return m;
	}

	/// <summary>A parte destes pixels que tem a mesma cor (+-0,03) nas duas fotos.</summary>
	private static double Iguais(Image a, Image b, HashSet<Vector2I> pixels) =>
		pixels.Count == 0 ? 0 : pixels.Count(px => Distancia(a.GetPixel(px.X, px.Y), b.GetPixel(px.X, px.Y)) <= FolgaDeIgual) / (double)pixels.Count;

	/// <summary>FAIXA neste ponto: a foto e pelo menos 0,12 mais escura que o mundo atras dela, e azulada.</summary>
	private bool Faixa(Image foto, Image mundo, Vector2 tela)
	{
		Color f = Media3(foto, tela), m = Media3(mundo, tela);
		return Lum(m) - Lum(f) >= Escurece && f.B > f.R;
	}

	/// <summary>Como a <see cref="Faixa"/>, num pixel so: colado numa capsula a media 3x3 pega o fio da beirada dela.</summary>
	private bool FaixaNoPixel(Image foto, Image mundo, Vector2 tela)
	{
		Color f = Pixel(foto, tela), m = Pixel(mundo, tela);
		return Lum(m) - Lum(f) >= Escurece && f.B > f.R;
	}

	/// <summary>Quanto a faixa cobre o mundo neste ponto (o alfa estimado pela luminancia: 0 = mundo, 1 = so faixa). NaN com mundo escuro.</summary>
	private double Cobertura(Image foto, Image mundo, Vector2 tela)
	{
		double m = Lum(Media3(mundo, tela)), f = Lum(Media3(foto, tela)), faixa = Lum(FaixaEsperada);
		return m - faixa < 0.1 ? double.NaN : (m - f) / (m - faixa);
	}

	/// <summary>O quanto o azul subiu sobre o mundo menos o quanto o vermelho subiu: o rastro azul por cima.</summary>
	private double GanhoAzul(Image foto, Image mundo, Vector2 tela)
	{
		Color f = Media3(foto, tela), m = Media3(mundo, tela);
		return (f.B - m.B) - (f.R - m.R);
	}

	private static double Numero(string texto) =>
		double.TryParse(texto.Replace("%", "").Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
			? v : double.NaN;

	private static double Lum(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
	private static double Amarelidade(Color c) => (c.R + c.G) / 2 - c.B;
	private static double Roxidade(Color c) => c.B - c.G;
	private static float Distancia(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
	private static bool Perto(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) <= 0.5f && Math.Abs(a.Y - b.Y) <= 0.5f;
	private static string Rgb(Color c) => $"({(int)(c.R * 255)},{(int)(c.G * 255)},{(int)(c.B * 255)})";

	// AS CORES DAS BARRAS, pela paleta do pedido (2026-12-01): cada uma separa a cor da barra das outras tres, do trilho escuro e da faixa.
	private static bool VerdeAgua(Color c) => c.G - c.R > 0.2f && c.B - c.R > 0.1f && c.G > 0.6f;
	private static bool Verde(Color c) => c.G - c.R > 0.12f && c.G - c.B > 0.3f && c.G > 0.55f;
	private static bool Laranja(Color c) => c.R - c.G > 0.15f && c.G - c.B > 0.15f && c.R > 0.7f;
	private static bool Amarelo(Color c) => c.G - c.B > 0.3f && c.R > 0.45f && Math.Abs(c.R - c.G) < 0.25f;
	private static bool Roxo(Color c) => c.B - c.G > 0.3f && c.R - c.G > 0.1f;
	private static bool Palha(Color c) => Distancia(c, PalhaEsperada) <= 0.1f;

	/// <summary>
	/// O VERDE DO OLHO DO SSJ1, a 0,08: o rosto nao tem outro verde (a pele fbe4c4 / deb387, o cabelo dourado, o marrom do rabo, a
	/// esclerotica fffbf0 / c0c0c0 e a iris 292929 da folha, que o olho cobre), e o pixel da arte ampliada pelo vizinho mais proximo e chapado.
	/// </summary>
	private static bool OlhoDoSsj(Color c) => Distancia(c, OlhoDoSsjEsperado) <= 0.08f;
	private static bool Dourado(Color c) => c.H * 360 is >= 40 and <= 62 && c.S >= 0.45f && c.V >= 0.55f;

	// =====================================================================
	// AS ESPERAS
	// =====================================================================
	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	/// <summary>Espera N quadros DESENHADOS (a tela pode pular desenho num quadro de processo).</summary>
	private async Tarefa Desenhados(int n)
	{
		long alvo = Engine.GetFramesDrawn() + n;
		while (Engine.GetFramesDrawn() < alvo) await Quadros(1);
	}

	private async Tarefa Segundos(double s) => await EsperarAte(Agora + s);

	private async Tarefa EsperarAte(double instante)
	{
		while (Agora < instante) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}
}
