using System.Collections;
using Godot;
using Jandirus.Core.World;
using Jandirus.Server;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA LAVA (`--diaglava`, os pedidos 273 e 275). O dono, no 273 (2026-11-30): *"faca o sprite de lava/magma ter luz propria pois sinto
/// q em planetas vulcanicos eles estao mt escuros , a lava deveria ter animacao do sprite q ta faltando e a luz propria tb"*; no 275
/// (2026-12-01): *"a luz da lava poderia ter o mesmo efeito de iluminacao das tochas e fogo, iluminando a regiao em volta usando o proprio
/// node de iluminacao do godot"*.
///
/// Mede na TELA a lava com luz propria (`LavaAcesa`), a lava gerada animada (a paleta do Vulcanico pedindo a tira `Waters__anim`) e a LUZ
/// EM VOLTA DELA (`LuzDaLava`), num Vulcanico SORTEADO e num pre-feito, os dois a meia-noite do lugar, de ceu limpo e sem bicho nem povo:
///   H.  o tileset foi aceso uma vez so: chamar o `LavaAcesa.Preparar` de novo com ele nao refaz nada;
///   P.  (2026-12-01, a terceira versao) o `Fogo` NOVO nasce como as tochas: os tres campos do 275 (`Mascara`, `Escala`, `Sombra`) com o
///       valor que deixa a tocha como era (sem mascara, escala 1, sombra ligada);
///   A0. o AQUECIMENTO: o primeiro TILE de lava desenhado (uma camada de uma celula, com a tira) nao monta pipeline nenhuma (o ensaio a
///       montou no lobby), e um material que ninguem desenhou monta -- o controle de que a contagem do motor enxerga;
///   (montagem) o mundo e Vulcanico com noite; ha na tela celulas de lava, de chao COLADO nela (ate 1,5 tile do centro da lava mais perto),
///       do MEIO (2,5 a 3,5) e de cinza ALEM DO ALCANCE (6+; o alcance da luz e 4); a lava esta pintada com a TIRA; e meia-noite e o ceu limpo;
///   L4. CUSTO (2a versao: POR BLOCO): uma luz de lava por bloco de 64x64 celulas com lava ao alcance -- os blocos contados AQUI pela lava
///       do terreno --, nenhum bloco com duas;
///   L10. (a terceira versao parte a L4 em tres) A CONTA: todas as celulas de lava do terreno na mascara, a 4 texels por tile (2 em zona de
///       lado maior que 512), montadas abaixo do teto da zona;
///   L8. e O JEITO de cada luz: do tamanho de UM bloco, no centro dele, Add, sem sombra, sem tremor, `ff5a1e`, forca 0,85;
///   L5. A MASCARA: em cada celula medida e numa grade de cada bloco aceso, o texel da luz que cobre o ponto e o perfil do `Fogo`
///       (`1 - d / 4 tiles`) pela lava mais perto, contada aqui de novo, pelo terreno -- nos pontos em que o perfil nao e zero;
///   L9. (a terceira versao parte a L5 em duas) e ALEM DO ALCANCE: onde o perfil e zero o texel e zero (ponto de bloco sem luz da zero), e
///       nenhum ponto tem duas luzes;
///   A1. a luz da lava ACENDE sem montar pipeline (o corpo chega com ela apagada pela chave de teste; ela acende na frente do robo);
///   C.  LUZ PROPRIA (VIROU no 275): a lava fica clara (luminancia media >= 0,45) e o cinza ALEM DO ALCANCE escuro (<= 0,06) -- foto
///       `lava-noite.png`. No 273 o cinza era o que ficava a 2+ tiles da lava; com a luz em volta, ele so e escuro alem dela;
///   L1. A LAVA ILUMINA EM VOLTA: o GANHO de cada grupo (a foto acesa sobre a apagada pela chave, menos um) e maior no colado que no meio,
///       e zero no alem do alcance, que continua escuro;
///   L6. SUAVE DENTRO DO TILE: no chao colado na lava por um lado, a metade de perto da lava ganha mais luz que a metade de longe (com um
///       texel por tile as duas ganhariam igual -- a regua que pega o degrau de 32 px);
///   L2. CONTRA-EXEMPLO na mesma corrida: com o `LuzDaLava.ApagadaDeTeste` o colado cai pra foto do jogo do 273, e volta ao desligar -- foto
///       `lava-noite-sem-luz-da-lava.png`;
///   D.  CONTRA-EXEMPLO do 273: com as duas chaves (`LavaAcesa.ApagadaDeTeste` e a da luz: o jogo de antes do 273) a lava cai pra menos de
///       0,25 -- a regua C reprovaria -- e volta ao desligar -- foto `lava-noite-apagada.png`;
///   L7. NAO PULSA: nas seis fotos da meia-noite a 0,25 s, o ganho do chao colado varia menos de 2% (com o tremor das tochas, +-9,5%, ele
///       andaria 5% ou mais em 1,25 s);
///   E.  ANIMA: em seis fotos a 0,25 s, mais de 20% dos pixels da lava mudam entre alguma dupla, a meia-noite e ao meio-dia, e menos de
///       1% dos do cinza alem do alcance -- o controle do cinza vale pelo do meio-dia, com o chao claro;
///   G.  ao MEIO-DIA a lava fica onde estava a meia-noite (+-0,05: ela nao segue o dia) e o cinza sobe -- foto `lava-dia.png`;
///   L3. o CORPO ao lado da lava e iluminado: os pixels do boneco (os que somem quando ele some) ficam mais claros com a luz que sem ela;
///   F1. no PRE-FEITO (Vegeta: o unico pre-feito com lava E noite -- o Inferno e o Makyo Star nao anoitecem), a meia-noite, as duas folhas
///       de lava ficam claras e o chao alem do alcance escuro -- foto `lava-prefeito-noite.png`;
///   F2. o contra-exemplo do 273 la (as duas chaves): a lava das duas folhas cai, e volta;
///   F3. e la, ao meio-dia, a lava anima e o chao nao;
///   F4..F10, F13..F15. la, o mesmo da luz em volta: ilumina (F4), contra-exemplo (F5), o corpo (F6), as luzes por bloco (F7: os blocos
///       (3,1) e (4,1)), a conta delas com as 392 celulas do `.pedacos` (F15), o jeito delas (F14), a mascara (F8 o perfil, F13 alem do
///       alcance), suave dentro do tile (F10); e F9: o bloco do BERCO de Vegeta (a celula (126,218) do `manifest.json`, longe da lava) NAO tem luz de lava
///       -- a prova de que a luz nao gasta vaga de luz longe da lava;
///   F12. (2026-12-01, a terceira versao) e as TOCHAS de Vegeta continuam como antes do 275: as 25 do `z03_Vegeta.luz` na arvore, todo
///       `Fogo` sem mascara com sombra ligada, `TextureScale` 1 e a radial do raio dele (o mesmo objeto do cache);
///   F11, F16, F17. (2026-12-01, a terceira versao) no INFERNO, so pela conta (como a V): uma luz por bloco com lava ao alcance -- la a
///       regiao da lava e o mapa inteiro, 8x8 blocos, e 20 deles ficam APAGADOS (44 acesos, contado em Python no `z09_Hell.pedacos`): a unica
///       zona do robo em que a pergunta "o bloco acende?" decide alguma coisa --, a conta delas (F16) e o jeito (F17);
///   V, V2, V3. o Vulcanico GRANDE (o de maior lado com noite nos 400 sistemas da seed de fabrica): as luzes por bloco (V), a conta com
///       toda a lava e a montagem no teto de tempo (V2) e o jeito delas a 2 texels por tile (V3);
///   V4, V5, F18, F19. (2026-12-01, a quarta versao: pontos cegos ditos pela critica final) A MASCARA tambem no grande (a 2 texels por
///       tile) e no Inferno, na grade de cada bloco aceso: o perfil (V4, F18) e o alem do alcance (V5, F19). E a P passou a ler a chave de
///       teste da luz da lava ANTES de o robo a escrever: ela nasce desligada;
///   Z.  depois das zonas de lava, num mundo gerado de AGUA e de volta na Terra: nenhuma luz de lava, e a conta dela zerada.
/// Regua que nao chegou a rodar sai FALHA ("SEM MEDIDA") no veredito, e nunca verde.
///
/// OS LIMIARES DO 273 SAIRAM DA ARTE (lida com PIL em 2026-11-30): a tira do "7" tem luminancia media 0,684 nos cinco quadros, e de um quadro
/// pro outro 83% a 87% dos pixels mudam; as linhas da `Lava2017__anim` e os cinco tiles animados da `Lava2017` vao de 0,43 a 0,57, com 72% a
/// 91% dos pixels mudando; o `ash` da planicie e 0,078 e parado; o chao de Vegeta em volta da lava escolhida, 0,27 a 0,61. MEDIDO NA TELA no
/// 273 (rodada `ag4`, 2026-12-01, sem a luz em volta): no Vulcanico a lava 0,695 e o cinza 0,020, apagada 0,158; em Vegeta 0,506 e 0,505, o
/// chao 0,092, apagadas 0,071 e 0,069. A lua anda de corrida pra corrida: os tetos tem folga pra LUA CHEIA (meia-noite de 0,136 a 0,261).
///
/// OS LIMIARES DO 275 SAO CONTA, AINDA NAO MEDIDA (2026-12-01): o ganho e a luz que a lava soma sobre a que o ambiente da, e nao depende da
/// arte do chao (o colado e praia, o longe e cinza: comparar a luminancia crua confundiria a arte com a luz). A meia-noite de lua nova o
/// ambiente `1b2242` tem luminancia 0,136, e a luz `ff5a1e` x 0,85 soma 0,403 x o perfil num chao cinza: ganho ~2,96 x perfil -- ~2,1 no
/// colado (perfil ~0,7 no miolo), ~0,74 no meio (~0,25), 0 alem; com a lua cheia, a metade. Os limiares (0,5; 0,1; 1,4x; 0,05) tem folga
/// pra lua cheia. DENTRO DO TILE (L6/F10), na celula com a lava encostada de um lado, o perfil medio da metade de perto sobre o da de longe
/// (no miolo de 60%) e 1,118 a 4 texels por tile, 1,183 a 2 e 1,000 a 1 (contado em Python): o limiar e 1,05. O PULSO (L7) sem tremor e
/// so o ruido da foto: o limite de 2% fica abaixo do minimo de 5% que o tremor das tochas daria em 1,25 s (o `sin(2,7 t)` anda 3,4 rad).
/// MEDIDO NA TELA na rodada `ag8` (2026-12-01, lua nas fases 5 a 7): ganho do colado 1,247 e do meio 0,401 no Vulcanico, 1,324 e 0,463
/// em Vegeta, o alem +0,000 nos dois; dentro do tile 1,131x e 1,122x; o pulso 0,01%; o corpo 1,314 e 1,543.
///
/// O CORPO E ACOSTUMADO A GRAVIDADE do palco (`CravarMaestriaDeGravidadeDeTeste`): Vegeta e 10x, um sorteado pode passar de 2x e o
/// Vulcanico grande pode chegar a 80x.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13120 --horateste 0.5 --semfauna --diaglava --raca Human --conta bancada_lava_cn --nome Magma
/// </summary>
public partial class RoboDaLava : Node
{
	private const int T = ZoneCollision.TileSize;

	/// <summary>O pre-feito do trecho F, e o arquivo das celulas dele (lido aqui so pra ESCOLHER o lugar e contar a lava: a tela e quem e medida).</summary>
	private const string ZonaPreFeita = "Vegeta";
	private const string PedacosDaZonaPreFeita = "res://Assets/Maps/z03_Vegeta.pedacos";

	/// <summary>O catalogo das zonas pre-feitas: o tamanho de Vegeta (que decide a resolucao e corta os blocos) e o berco dela (a regua F9).</summary>
	private const string Manifesto = "res://Assets/Maps/manifest.json";

	/// <summary>
	/// (2026-12-01, a terceira versao) O INFERNO da regua F11: o arquivo das celulas dele, lido aqui so pra contar a lava (84.427 celulas,
	/// a caixa e o mapa inteiro). O corpo chega no berco do catalogo; a regua e so de conta, sem foto (o Inferno nao anoitece).
	/// </summary>
	private const string PedacosDoInferno = "res://Assets/Maps/z09_Hell.pedacos";

	/// <summary>As tochas do `z03_Vegeta.luz` (contadas em 2026-12-01: 25, todas de raio 88 e com tremor) -- a regua F12 pede todas na arvore.</summary>
	private const int TochasDeVegeta = 25;

	/// <summary>A maestria de gravidade do corpo do palco: folga sobre os 10x de Vegeta e os ate 80x do Vulcanico grande.</summary>
	private const double MaestriaDoPalco = 100;

	private const double LavaDeNoiteMinima = 0.45, CinzaDeNoiteMaximo = 0.06, ApagadaMaxima = 0.25, FolgaDoDia = 0.05, CinzaSobeNoDia = 0.03;
	private const double LavaPreFeitaMinima = 0.30, ChaoPreFeitoMaximo = 0.22;
	private const double AnimaMinimo = 0.20, ParadoMaximo = 0.01;

	/// <summary>Os grupos do chao, pela distancia (em tiles) do centro da celula ao centro da lava mais perto. O alcance da luz e 4.</summary>
	private const double ColadoAte = 1.5, MeioDe = 2.5, MeioAte = 3.5, LongeDe = 6;

	/// <summary>O ganho minimo do colado e do meio, quanto o colado ganha a mais que o meio, e o maximo do alem do alcance -- ver o cabecalho.</summary>
	private const double GanhoColadoMinimo = 0.5, GanhoMeioMinimo = 0.1, ColadoSobreMeio = 1.4, GanhoLongeMaximo = 0.05;

	/// <summary>Com a chave de novo, o colado volta a foto apagada (+-5%); sem ela, volta a ganhar pelo menos 80% do que ganhava.</summary>
	private const double CaiAte = 0.05, VoltaMinima = 0.8;

	/// <summary>O boneco: o ganho minimo, o limiar de pixel que separa boneco de chao, e quantos pixels ele tem de ter na foto.</summary>
	private const double GanhoDoCorpoMinimo = 0.3, LimiarDoCorpo = 0.02;
	private const int PixelsDoCorpo = 300;

	/// <summary>
	/// O TETO DA MONTAGEM DAS LUZES, em ms -- PROPOSTO pela conta (2026-12-01, a segunda versao), sem medida ainda: a mascara e ~11 milhoes
	/// de passos no Inferno e ~14 num Vulcanico de 1000 com lava espalhada (porte em Python, `scripts/vagas_e_gerado.py`: 171 blocos acesos),
	/// e cada bloco aceso cria uma textura (256x256 ou 128x128 em L8) e um node. No C# de depuracao da bancada (2 a 4x mais lento) a conta da
	/// 50 a 150 ms no pior caso. MEDIDO na rodada `ag7` (2026-12-01, build de depuracao): 21,9 ms no Vulcanico de 223x223 (16 luzes, 4 por
	/// tile), 9,4 ms em Vegeta (2 luzes) e 161,7 ms no Vulcanico de 980x980 (256 luzes, 2 por tile); na `ag8`, 21,9, 9,9 e 176,4 ms. Os
	/// tetos sao ~2,5x o medido: um pra zona de ate 512 de lado com pouca lava, outro pra a maior.
	/// O DO INFERNO (a terceira versao, 2026-12-01): a mascara dele e 2048x2048 a 4 por tile (a do grande, a 2) com 44 fatias de 256x256
	/// (2,9 milhoes de texels, contra 4,2 do grande). MEDIDO na rodada `ag9`: 102,3 ms (84.427 celulas, 44 luzes); o teto e ~2,5x isso.
	/// </summary>
	private const double TetoDaMontagemMs = 60, TetoDaMontagemGrandeMs = 400, TetoDaMontagemDoInfernoMs = 250;

	/// <summary>A luz da lava no `LightCatalog` (`Tools/AssetPipeline/LightCatalog.cs:42`), escrita aqui de novo: a regua nao le o que mede.</summary>
	private const string CorDaLava = "ff5a1e";
	private const int RaioDaLava = 128;
	private const float ForcaDaLava = 0.85f;

	/// <summary>Quanto o texel da mascara pode diferir do perfil contado aqui (de 0 a 255): o arredondamento.</summary>
	private const int FolgaDaMascara = 3;

	/// <summary>
	/// OS BLOCOS, escritos aqui de novo: o lado (64 celulas, o do `.pedacos`), o lado de zona ate o qual a mascara sai a 4 texels por tile
	/// (acima, a 2), e o passo da grade de celulas que a regua da mascara confere em cada bloco aceso (16 x 16 pontos por bloco).
	/// </summary>
	private const int LadoDoBloco = 64, LadoDaZonaFina = 512, PassoDaGrade = 4;

	/// <summary>Dentro do tile colado: o ganho da metade de perto da lava sobre o da de longe (ver o cabecalho: 1,118 contado a 4 por tile).</summary>
	private const double PertoSobreLonge = 1.05;

	/// <summary>Quanto as duas metades tem de diferir em distancia da lava (em tiles) pra celula entrar na regua: a lava encostada da 0,5.</summary>
	private const double MetadesSeparadas = 0.4;

	/// <summary>O quanto o ganho do colado pode andar entre as seis fotos (o maior menos o menor, sobre a media): sem tremor, so ruido.</summary>
	private const double PulsoMaximo = 0.02;

	/// <summary>A diferenca (no canal que mais mudou) a partir da qual um pixel conta como mudado -- a do `RoboDoVento`.</summary>
	private const float Limiar = 0.1f;

	private const int Fotos = 6;
	private const double Intervalo = 0.25;

	/// <summary>Quantas celulas de lava e de cinza alem do alcance tem de estar inteiras na tela pra medida valer; do colado e do meio, duas.</summary>
	private const int MinimoDeCelulas = 4;
	private const int MinimoPerto = 2;

	/// <summary>Ate onde (em tiles) a conta da distancia procura lava em volta de um ponto; alem disso a distancia e infinita.</summary>
	private const int Busca = 7;

	/// <summary>Quantos Vulcanicos (de lado ate 320) o robo gera atras de um posto, antes de desistir.</summary>
	private const int MundosTentados = 12;

	/// <summary>
	/// AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.
	/// </summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("H", "o tileset foi aceso UMA vez: chamar o `LavaAcesa.Preparar` de novo com ele nao refaz nada"),
		("P", "o `Fogo` NOVO nasce como as tochas: sem mascara, `Escala` 1 e sombra ligada -- e a chave de teste da luz da lava nasce DESLIGADA"),
		("A0", "AQUECIMENTO: o primeiro TILE de lava desenhado nao monta pipeline (o ensaio montou), e o controle monta"),
		("L4", "CUSTO no gerado: uma luz de lava POR BLOCO de 64 com lava ao alcance, nenhum bloco com duas"),
		("L10", "CUSTO no gerado, A CONTA: toda a lava do terreno na mascara, os texels por tile da zona e a montagem abaixo do teto"),
		("L8", "JEITO no gerado: cada luz de lava do tamanho de UM bloco, no centro dele, Add, sem sombra, sem tremor, `ff5a1e`, 0,85"),
		("L5", "A MASCARA no gerado: em cada celula medida e na grade de cada bloco, o perfil do `Fogo` pela lava mais perto"),
		("L9", "A MASCARA no gerado, ALEM DO ALCANCE: onde o perfil e zero o texel e zero, e nenhum ponto tem duas luzes"),
		("A1", "AQUECIMENTO da luz da lava: ha luz de lava acesa, e o primeiro quadro com ela nao monta pipeline"),
		("C", "**LUZ PROPRIA**: a meia-noite a lava gerada fica clara e o cinza ALEM DO ALCANCE da luz dela escuro"),
		("L1", "**A LAVA ILUMINA EM VOLTA**: o chao colado ganha mais luz que o do meio, e o alem do alcance nenhuma, e continua escuro"),
		("L6", "SUAVE DENTRO DO TILE: no chao colado, a metade de perto da lava ganha mais luz que a de longe"),
		("L2", "CONTRA-EXEMPLO (`LuzDaLava.ApagadaDeTeste`, o jogo do 273): o chao colado cai pra foto apagada, e volta ao desligar"),
		("D", "CONTRA-EXEMPLO (as duas chaves, o jogo de antes do 273): a lava cai -- a regua C reprovaria -- e volta ao desligar"),
		("L7", "NAO PULSA: em seis fotos a 0,25 s o ganho do chao colado varia menos de 2%"),
		("E", "**A LAVA GERADA ANIMA**: os pixels dela mudam entre as fotos, e os do cinza nao"),
		("G", "ao MEIO-DIA a lava fica como a meia-noite (nao segue o dia) e o cinza sobe"),
		("L3", "o CORPO ao lado da lava e iluminado: o boneco fica mais claro com a luz que sem ela"),
		("F7", "PRE-FEITO, CUSTO: uma luz por bloco com lava ao alcance (as do Vulcanico sairam), nenhum bloco com duas"),
		("F15", "PRE-FEITO, A CONTA: toda a lava do `.pedacos` na mascara, os texels por tile da zona e a montagem abaixo do teto"),
		("F14", "PRE-FEITO, JEITO: cada luz de lava do tamanho de UM bloco, no centro dele, Add, sem sombra, sem tremor, `ff5a1e`, 0,85"),
		("F9", "PRE-FEITO: o bloco do BERCO, sem lava por perto, NAO tem luz de lava (a luz nao gasta vaga longe da lava)"),
		("F8", "PRE-FEITO, A MASCARA: o perfil do `Fogo` pela lava mais perto"),
		("F13", "PRE-FEITO, A MASCARA ALEM DO ALCANCE: onde o perfil e zero o texel e zero, e nenhum ponto tem duas luzes"),
		("F12", "PRE-FEITO: as TOCHAS continuam como antes (todas as do `.luz` na arvore, com sombra, `TextureScale` 1 e a radial do raio delas)"),
		("F1", "PRE-FEITO a meia-noite: as duas folhas de lava (`Lava2017`, `Lava2017__anim`) claras, o chao alem do alcance escuro"),
		("F4", "PRE-FEITO: a lava ilumina em volta (o colado ganha mais que o meio, o alem do alcance nada)"),
		("F10", "PRE-FEITO: suave dentro do tile (a metade de perto da lava ganha mais que a de longe)"),
		("F5", "PRE-FEITO, CONTRA-EXEMPLO da luz: apagada, o colado cai; volta ao desligar"),
		("F2", "PRE-FEITO, CONTRA-EXEMPLO do 273 (as duas chaves): a lava das duas folhas cai, e volta ao desligar"),
		("F3", "PRE-FEITO: a lava anima e o chao nao"),
		("F6", "PRE-FEITO: o corpo ao lado da lava e iluminado"),
		("F11", "INFERNO, CUSTO: uma luz por bloco com lava ao alcance, e os blocos da regiao da lava sem ela ao alcance APAGADOS, nenhum com duas"),
		("F16", "INFERNO, A CONTA: toda a lava do `.pedacos` na mascara, os texels por tile da zona e a montagem abaixo do teto"),
		("F17", "INFERNO, JEITO: cada luz de lava do tamanho de UM bloco, no centro dele, Add, sem sombra, sem tremor, `ff5a1e`, 0,85"),
		("F18", "INFERNO, A MASCARA: na grade de cada bloco aceso, o perfil do `Fogo` pela lava mais perto"),
		("F19", "INFERNO, A MASCARA ALEM DO ALCANCE: onde o perfil e zero o texel e zero, e nenhum ponto tem duas luzes"),
		("V", "o Vulcanico GRANDE: as luzes por bloco com lava ao alcance (a 2 texels por tile), nenhum bloco com duas"),
		("V2", "o Vulcanico GRANDE, A CONTA: toda a lava do terreno na mascara, 2 texels por tile e a montagem abaixo do teto"),
		("V3", "o Vulcanico GRANDE, JEITO: cada luz de lava do tamanho de UM bloco a 2 texels por tile, no centro dele, Add, sem sombra, sem tremor"),
		("V4", "o Vulcanico GRANDE, A MASCARA a 2 texels por tile: na grade de cada bloco aceso, o perfil do `Fogo` pela lava mais perto"),
		("V5", "o Vulcanico GRANDE, A MASCARA ALEM DO ALCANCE: onde o perfil e zero o texel e zero, e nenhum ponto tem duas luzes"),
		("Z", "zona SEM lava (um mundo gerado de agua, e a Terra) depois das de lava: nenhuma luz de lava, e a conta dela zerada"),
	];

	private int _ok, _falhou;
	private readonly HashSet<string> _medidas = [];
	private IEnumerator? _roteiro;
	private double _espera = 3.0;
	private bool _acabou;
	private bool _faunaAntes;

	/// <summary>Uma celula medida: a camada que a pinta, o tile dela e o retangulo do MIOLO dela na foto.</summary>
	private readonly record struct Celula(TileMapLayer Camada, Vector2I C, int Fonte, Vector2I Quadro, Rect2I Tela);

	/// <summary>O posto: onde o corpo fica, as celulas de cada grupo na janela, e a celula colada na lava onde o corpo e medido.</summary>
	private sealed record Posto((int X, int Y) Corpo, List<Vector2I> Lava, List<Vector2I> Colado, List<Vector2I> Meio, List<Vector2I> Longe,
							   Vector2I Beira);

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"[lava]   OK   {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.PrintErr($"[lava]   FALHA {nome}   [{detalhe}]"); }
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

	public override void _Process(double delta)
	{
		if (_acabou) return;
		if (GameClient.Instance is not { Connected: true } || World.Instancia?.PosicaoLocal == null) return;

		_espera -= delta;
		if (_espera > 0) return;

		_roteiro ??= Roteiro().GetEnumerator();
		if (!_roteiro.MoveNext())
		{
			_acabou = true;
			Desmontar();
			foreach ((string id, string nome) in Reguas)
				if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
			GD.Print(_falhou == 0 ? $"\n[lava] ===== TUDO OK ({_ok} reguas) =====" : $"\n[lava] ===== {_falhou} FALHA(S) =====");
			return;
		}
		_espera = _roteiro.Current is double d ? d : 0;
	}

	/// <summary>A fauna de antes do palco (o `--semfauna` ja a desliga na linha de comando): e ela que volta no fim.</summary>
	public override void _Ready() => _faunaAntes = Jandirus.Core.Npc.Animais.Ligado;

	public override void _ExitTree() => Desmontar();

	/// <summary>Devolve o que o palco mexeu: as duas chaves da lava, o boneco, o desenho do clima e a fauna.</summary>
	private void Desmontar()
	{
		LavaAcesa.ApagadaDeTeste = false;
		LuzDaLava.ApagadaDeTeste = false;
		if (World.Instancia?.VisualLocalDeTeste is { } visual) visual.Visible = true;
		DevolverAInterface();
		ClimaNaTelaVisivel(true);
		Jandirus.Core.Npc.Animais.Ligado = _faunaAntes;
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private IEnumerable Roteiro()
	{
		GameClient cli = GameClient.Instance!;
		if (GameServer.Instance is not { } srv) { Montagem("o robo roda no modo host", false, "sem servidor no processo"); yield break; }
		Jandirus.Core.Npc.Animais.Ligado = false;
		CatalogoDeTiles indice = CatalogoDeTiles.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/tiles.json"));

		// ---- H: UMA VEZ POR TILESET ----
		// (o tileset e o do CACHE do motor -- o mesmo objeto que o `World` segura e acendeu --, e nao o que o `LavaAcesa` diz que acendeu: se
		// ele esquecesse de anotar o tileset, a segunda chamada percorreria tudo de novo. E ela so e feita se algo JA foi aceso: o robo nao
		// conserta o defeito que mede.)
		int vezes = LavaAcesa.VezesQueAcendeu, acesos = LavaAcesa.TilesAcesos;
		TileSet? doCache = ResourceLoader.Load<TileSet>("res://Assets/Maps/tileset.tres");
		if (vezes > 0) LavaAcesa.Preparar(doCache, indice);
		bool oMesmo = doCache != null && ReferenceEquals(doCache, LavaAcesa.Preparado);
		Regua("H", oMesmo && vezes == 1 && LavaAcesa.VezesQueAcendeu == 1 && acesos > 0 && LavaAcesa.TilesAcesos == acesos,
			  $"acendeu {LavaAcesa.VezesQueAcendeu} vez(es) (antes da 2a chamada: {vezes}); {LavaAcesa.TilesAcesos} tile(s) de lava (antes: {acesos}); "
			  + $"o tileset do cache e o que foi aceso: {oMesmo}");

		// ---- P: O FOGO NOVO E O DAS TOCHAS (2026-12-01, a terceira versao) ----
		// (os tres campos que o 275 pos no `Fogo` so mudam a luz da lava, que os escreve; a tocha do `.luz` nao os escreve e vive do valor
		// que eles tem ao nascer. Um `Fogo` fora da arvore: o `_Ready` nao roda, e ele sai pelo `Free` -- o do `RoboDaChama`)
		// (2026-12-01, a quarta versao: achado da critica final) E A CHAVE DE TESTE NASCE DESLIGADA: o robo so ESCREVIA a
		// `LuzDaLava.ApagadaDeTeste` (liga antes do primeiro pouso com lava, desliga depois) -- se ela nascesse ligada a corrida saia igual,
		// com a luz da lava apagada pra sempre no jogo, onde ninguem a escreve. Lida AQUI, antes de qualquer escrita do robo.
		var novo = new Fogo();
		bool chaveDesligada = !LuzDaLava.ApagadaDeTeste;
		Regua("P", novo.Mascara == null && Mathf.IsEqualApprox(novo.Escala, 1f) && novo.Sombra && chaveDesligada,
			  $"mascara {(novo.Mascara == null ? "nenhuma" : novo.Mascara.GetType().Name)}, escala {novo.Escala}, sombra {novo.Sombra}; "
			  + $"a chave de teste da luz da lava nasce {(chaveDesligada ? "desligada" : "LIGADA")}");
		novo.Free();

		// ---- A0: O AQUECIMENTO (na Terra, onde nao ha lava: o primeiro desenho com o material e o do robo) ----
		// (a contagem e do motor inteiro: o robo espera o ensaio e a FILA DE NASCIMENTO da zona esvaziar -- corpo que chega e desenho novo)
		for (int i = 0; i < 120 && !Aquecimento.Ensaiou; i++) yield return 0.5;
		for (int i = 0; i < 80 && srv.PorNascerNoPovoamentoDeTeste > 0; i++) yield return 0.5;
		if (Montagem("o ensaio do aquecimento terminou e a fila de nascimento da zona esvaziou", Aquecimento.Ensaiou && srv.PorNascerNoPovoamentoDeTeste == 0,
					 $"ensaiou {Aquecimento.Ensaiou}; {srv.PorNascerNoPovoamentoDeTeste} por nascer"))
		{
			int doControle = 0, daLava = 0;
			var controle = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded, BlendMode = CanvasItemMaterial.BlendModeEnum.Sub };
			foreach (object o in PipelinesDoPrimeiroDesenho(onde => new Sprite2D
					 {
						 Texture = new AtlasTexture { Atlas = Fogo.Radial(LuzDeKi.RaioDaTextura), Region = new Rect2(64, 64, T, T) },
						 Material = controle,
						 Position = onde,
					 }, n => doControle = n))
				yield return o;
			// O TILE DE VERDADE: uma camada de uma celula com a tira da lava, do tileset aceso -- o desenho que a chegada num Vulcanico faz
			(int Fonte, int X, int Y)? daTira = indice.Achar("Waters__anim", "7");
			foreach (object o in PipelinesDoPrimeiroDesenho(onde =>
					 {
						 var camada = new TileMapLayer { TileSet = LavaAcesa.Preparado, Position = onde };
						 if (daTira is { } q) camada.SetCell(Vector2I.Zero, q.Fonte, new Vector2I(q.X, q.Y));
						 return camada;
					 }, n => daLava = n))
				yield return o;
			Regua("A0", daTira != null && LavaAcesa.Preparado != null && doControle >= 1 && daLava == 0,
				  $"o tile de lava montou {daLava} pipeline(s) no primeiro desenho; o controle (`unshaded` que SUBTRAI, que ninguem desenha) montou {doControle}");
		}

		// (onde a corrida comecou -- a Terra, sem lava: e pra la que a regua Z volta no fim)
		ZoneKey inicio = cli.Zone;
		Vector2 ondeComecou = World.Instancia!.PosicaoLocal ?? Vector2.Zero;

		// (2026-12-01, a segunda versao) O GRANDE VEM ANTES DE VEGETA: os vetores da conta do `LuzDaLava` sao reaproveitados entre zonas e
		// so crescem, e e depois do mundo de 1000 que um vetor sujo da zona anterior (a lava, a mascara, o dx^2 sem limpar) cairia em cima da
		// lava de Vegeta -- a F8 mede isso. Na ordem do 273 Vegeta vinha depois de um mundo menor, e o vetor nascia novo (zerado).
		foreach (object o in Sorteado(srv, cli, indice)) yield return o;
		DevolverAInterface();
		foreach (object o in Grande(srv, cli)) yield return o;
		DevolverAInterface();
		foreach (object o in PreFeito(srv, cli, indice)) yield return o;
		DevolverAInterface();
		// (2026-12-01, a terceira versao) O INFERNO DEPOIS DE VEGETA: a F8 continua medindo Vegeta logo depois do grande (ver acima)
		foreach (object o in Inferno(srv, cli, indice)) yield return o;
		foreach (object o in SemLava(srv, cli, inicio, ondeComecou)) yield return o;
	}

	/// <summary>O Vulcanico SORTEADO: as reguas do 273 (C, D, E, G) e as da luz em volta no gerado (L1 a L5, A1).</summary>
	private IEnumerable Sorteado(GameServer srv, GameClient cli, CatalogoDeTiles indice)
	{
		(PlanetaNoEspaco Mundo, TerrenoGerado Terreno, Posto Posto)? achado = null;
		foreach (PlanetaNoEspaco p in MundosDaLava().Take(MundosTentados))
		{
			TerrenoGerado tt = GeradorDeTerreno.Gerar(MundoProcedural.DaSeed(p.Seed, p.Nome).Parametros());
			if (PostoNoGerado(tt) is { } pp) { achado = (p, tt, pp); break; }
			yield return 0.0;
		}
		if (achado is not { } a)
		{
			Montagem($"ha um Vulcanico com dia e noite e lado ate 320, com lava de um lado e cinza aberto ate {LongeDe}+ tiles do outro, na seed de fabrica",
					 false, $"nenhum nos {MundosTentados} primeiros dos 400 sistemas olhados");
			yield break;
		}
		(PlanetaNoEspaco mundo, TerrenoGerado t, Posto posto) = a;
		MundoProcedural ficha = MundoProcedural.DaSeed(mundo.Seed, mundo.Nome);
		RelogioDoPlaneta relogio = Ceu.DaSeed(mundo.Seed);
		ZoneKey zona = ZoneKey.Procedural(mundo.Nome, mundo.Seed);
		GD.Print($"[lava] o mundo: {mundo.Nome} (seed {mundo.Seed}) -- {ficha.Descricao()}; dia de {relogio.SegundosPorDia:0} s; zoom {Boot.Config.Zoom}");

		// A1: o corpo CHEGA com a luz da lava apagada pela chave -- ela acende na frente do robo, que conta as pipelines desse quadro
		LuzDaLava.ApagadaDeTeste = true;
		srv.CravarMaestriaDeGravidadeDeTeste(cli.LocalId, MaestriaDoPalco);
		for (int i = 0; i < 60 && !srv.ProceduralDeFoto_Pousar(cli.LocalId, mundo.Nome, mundo.Seed); i++) yield return 0.25;
		for (int i = 0; i < 40 && !cli.Zone.Equals(zona); i++) yield return 0.25;
		yield return 4.0;
		if (!Montagem($"o corpo pousou em {mundo.Nome} e o cliente montou o mundo", cli.Zone.Equals(zona), cli.Zone.ToString())) yield break;
		if (!Montagem("o mundo e VULCANICO e tem dia e noite", ficha.Bioma == BiomaDeTerreno.Vulcanico && relogio.TemNoite && relogio.TemDia,
					  $"{ficha.Bioma}, noite {relogio.TemNoite}, dia {relogio.TemDia}"))
			yield break;

		int sairam = srv.PalcoC_SemPovo(cli.LocalId);
		srv.ProceduralDeFoto_Levar(cli.LocalId, posto.Corpo.X, posto.Corpo.Y);
		GD.Print($"[lava] o corpo em ({posto.Corpo.X},{posto.Corpo.Y}); na janela {posto.Lava.Count} de lava, {posto.Colado.Count} colada(s), "
				 + $"{posto.Meio.Count} do meio, {posto.Longe.Count} de cinza alem do alcance; {sairam} corpo(s) sem cliente tirados da zona");
		yield return 3.0;

		srv.CravarMeiaNoiteDaLava(cli.LocalId);
		ClimaNaTelaVisivel(false);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		foreach (object o in EsperarPintadas(posto.Lava.Concat(posto.Colado).Concat(posto.Meio).Concat(posto.Longe))) yield return o;

		List<Celula> lava = NaTela(posto.Lava), colado = NaTela(posto.Colado), meio = NaTela(posto.Meio), longe = NaTela(posto.Longe);
		(int Fonte, int X, int Y)? tira = indice.Achar("Waters__anim", "7");
		(int Fonte, int X, int Y)? ash = indice.Achar(t.VisualDaClasse(ClasseDeTerreno.Planicie));
		if (!Montagem($"ha {MinimoDeCelulas}+ celulas de lava, {MinimoPerto}+ coladas, {MinimoPerto}+ do meio e {MinimoDeCelulas}+ de cinza alem do alcance "
					  + "inteiras no miolo da tela",
					  lava.Count >= MinimoDeCelulas && colado.Count >= MinimoPerto && meio.Count >= MinimoPerto && longe.Count >= MinimoDeCelulas,
					  $"{lava.Count}, {colado.Count}, {meio.Count} e {longe.Count} (de {posto.Lava.Count}, {posto.Colado.Count}, {posto.Meio.Count} e "
					  + $"{posto.Longe.Count} na janela do mapa)"))
			yield break;
		// (esta guarda NAO corta a corrida: com a lava pintada por outro tile -- a paleta de antes, o quadro parado da `Waters` -- as reguas
		// C e E medem na TELA o defeito que o dono via: a lava escura e parada)
		Montagem("a lava esta pintada com a TIRA animada (`Waters__anim` \"7\") e o cinza com a planicie da paleta",
				 tira is { } ti && ash is { } ah && lava.All(c => c.Fonte == ti.Fonte && c.Quadro == new Vector2I(ti.X, ti.Y))
				 && longe.All(c => c.Fonte == ah.Fonte && c.Quadro == new Vector2I(ah.X, ah.Y)),
				 $"indice: tira {Texto(tira)}, cinza {Texto(ash)}; pintado: lava {Pintado(lava)}, cinza {Pintado(longe)}");
		// (como a de cima, esta guarda nao corta: sem tile aceso as reguas da luz medem na tela a lava escura)
		Montagem("a camada do chao usa o tileset que foi aceso (o mesmo objeto)", lava.All(c => ReferenceEquals(c.Camada.TileSet, LavaAcesa.Preparado)),
				 $"{LavaAcesa.TilesAcesos} tile(s) acesos");
		if (!Montagem("e MEIA-NOITE neste mundo e o ceu desenhado esta limpo", EMeiaNoite(), OCeu()))
			yield break;

		// ---- L4 e L5: AS LUZES QUE NASCERAM (ainda apagadas pela chave) ----
		bool EhLavaGerada(int x, int y) => t.ClasseEm(x, y) == ClasseDeTerreno.Agua;
		Custo("L4", "L10", "L8", LavaDoGerado(t), t.Largura, t.Altura, TetoDaMontagemMs);
		Mascara("L5", "L9", [.. lava, .. colado, .. meio, .. longe], EhLavaGerada, PorTile(t.Largura, t.Altura));

		// ---- A FOTO APAGADA (o jogo do 273), e A1: a luz acende ----
		if (Tela("noite-sem-luz-da-lava") == null) { Montagem("a tela fotografa (rode com janela)", false, "o viewport devolveu imagem vazia"); yield break; }
		EsconderAInterface();
		yield return 0.3;
		if (Tela(null) is not { } apagada) { Montagem("a tela fotografa sem a interface", false, "o viewport devolveu imagem vazia"); yield break; }
		ulong antes = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
		LuzDaLava.ApagadaDeTeste = false;
		ulong desenhados = (ulong)Engine.GetFramesDrawn();
		while ((ulong)Engine.GetFramesDrawn() < desenhados + 3) yield return 0.0;
		ulong depois = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
		int acesas = LuzesDeLava().Count;
		Regua("A1", acesas > 0 && depois == antes,
			  $"{acesas} luz(es) de lava acenderam e o motor montou {depois - antes} pipeline(s) nos tres quadros seguintes (o controle da A0 prova que a "
			  + "conta enxerga)");

		// ---- C: LUZ PROPRIA, e L1: A LUZ EM VOLTA ----
		DevolverAInterface();
		yield return 0.3;
		Tela("noite");
		EsconderAInterface();
		yield return 0.3;
		if (Tela(null) is not { } noite) { Montagem("a tela fotografa sem a interface", false, "o viewport devolveu imagem vazia"); yield break; }
		double lavaNoite = Luminancia(noite, lava), cinzaNoite = Luminancia(noite, longe);
		Regua("C", lavaNoite >= LavaDeNoiteMinima && cinzaNoite >= 0 && cinzaNoite <= CinzaDeNoiteMaximo,
			  $"lava {lavaNoite:0.000} (>= {LavaDeNoiteMinima}), cinza alem do alcance {cinzaNoite:0.000} (<= {CinzaDeNoiteMaximo}); material no tile: "
			  + (MaterialDoTile(lava[0]) is { } m ? m.GetType().Name : "nenhum") + $"; {OCeu()}");
		(bool ilumina, string comoIlumina, double ganhoColado) = IluminaEmVolta(noite, apagada, colado, meio, longe, CinzaDeNoiteMaximo);
		Regua("L1", ilumina, comoIlumina);
		(bool suave, string comoSuave) = SuaveNoTile(noite, apagada, colado, EhLavaGerada);
		Regua("L6", suave, comoSuave);

		// ---- L2: O CONTRA-EXEMPLO DA LUZ ----
		LuzDaLava.ApagadaDeTeste = true;
		yield return 0.5;
		Image? outraApagada = Tela(null);
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		Image? deVolta = Tela(null);
		double cai = outraApagada != null ? Ganho(outraApagada, apagada, colado) : double.NaN;
		double volta = deVolta != null ? Ganho(deVolta, apagada, colado) : double.NaN;
		Regua("L2", ganhoColado > 0 && Math.Abs(cai) <= CaiAte && volta >= VoltaMinima * ganhoColado,
			  $"o colado, sobre a foto apagada: com a chave de novo {cai:+0.000;-0.000} (+-{CaiAte}); sem ela {volta:0.000} (>= {VoltaMinima} x {ganhoColado:0.000})");

		// ---- D: O CONTRA-EXEMPLO DO 273 (as duas chaves: sem a luz em volta a lava APAGADA seria iluminada pela propria luz) ----
		LavaAcesa.ApagadaDeTeste = true;
		LuzDaLava.ApagadaDeTeste = true;
		DevolverAInterface();
		yield return 0.5;
		Tela("noite-apagada");
		EsconderAInterface();
		yield return 0.3;
		double lavaApagada = Tela(null) is { } imgA ? Luminancia(imgA, lava) : -1;
		LavaAcesa.ApagadaDeTeste = false;
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		double lavaDeVolta = Tela(null) is { } imgV ? Luminancia(imgV, lava) : -1;
		Regua("D", lavaApagada >= 0 && lavaApagada < ApagadaMaxima && lavaDeVolta >= LavaDeNoiteMinima,
			  $"apagada {lavaApagada:0.000} (< {ApagadaMaxima}; a regua C pede >= {LavaDeNoiteMinima}), de volta {lavaDeVolta:0.000}");

		// ---- E: ANIMA (as fotos da meia-noite; a regua fecha ao meio-dia, com o chao claro: e ali que o controle do cinza tem forca) ----
		var fotos = new List<Image>();
		for (int i = 0; i < Fotos; i++) { if (Tela(null) is { } f) fotos.Add(f); yield return Intervalo; }
		double mudouLava = MaisMudado(fotos, lava), mudouCinzaDeNoite = MaisMudado(fotos, longe);

		// ---- L7: NAO PULSA (as mesmas seis fotos, as duas chaves desligadas, sobre a foto apagada pela chave da luz) ----
		List<double> ganhos = [.. fotos.Select(foto => Ganho(foto, apagada, colado))];
		double media = ganhos.Count > 0 ? ganhos.Average() : double.NaN;
		double pulso = media > 0 ? (ganhos.Max() - ganhos.Min()) / media : double.NaN;
		Regua("L7", fotos.Count == Fotos && pulso < PulsoMaximo,
			  $"o ganho do colado nas {fotos.Count} fotos: {string.Join(" ", ganhos.Select(g => g.ToString("0.000")))}; anda {pulso:P2} da media "
			  + $"{media:0.000} (< {PulsoMaximo:P0})");

		// ---- G: O MEIO-DIA ----
		DevolverAInterface();
		srv.CravarMeioDiaDaVariedade(cli.LocalId);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		if (Montagem("e MEIO-DIA neste mundo e o ceu desenhado esta limpo", EMeioDia(), OCeu()))
		{
			Tela("dia");
			EsconderAInterface();
			yield return 0.3;
			Image? dia = Tela(null);
			double lavaDia = dia != null ? Luminancia(dia, lava) : -1, cinzaDia = dia != null ? Luminancia(dia, longe) : -1;
			Regua("G", Math.Abs(lavaDia - lavaNoite) <= FolgaDoDia && cinzaDia >= cinzaNoite + CinzaSobeNoDia,
				  $"lava {lavaNoite:0.000} a meia-noite e {lavaDia:0.000} ao meio-dia (+-{FolgaDoDia}); cinza {cinzaNoite:0.000} -> {cinzaDia:0.000} "
				  + $"(sobe >= {CinzaSobeNoDia})");

			var fotosDoDia = new List<Image>();
			for (int i = 0; i < Fotos; i++) { if (Tela(null) is { } f) fotosDoDia.Add(f); yield return Intervalo; }
			double mudouLavaDeDia = MaisMudado(fotosDoDia, lava), mudouCinza = MaisMudado(fotosDoDia, longe);
			Regua("E", fotos.Count == Fotos && fotosDoDia.Count == Fotos && mudouLava > AnimaMinimo && mudouLavaDeDia > AnimaMinimo
					   && mudouCinzaDeNoite < ParadoMaximo && mudouCinza < ParadoMaximo,
				  $"lava: ate {mudouLava:P1} dos pixels mudam entre duas fotos a meia-noite e {mudouLavaDeDia:P1} ao meio-dia (> {AnimaMinimo:P0}); "
				  + $"cinza: {mudouCinzaDeNoite:P2} e {mudouCinza:P2} (< {ParadoMaximo:P0}); {fotos.Count} + {fotosDoDia.Count} fotos");
		}

		// ---- L3: O CORPO NA BEIRA DA LAVA, a meia-noite de novo ----
		DevolverAInterface();
		srv.CravarMeiaNoiteDaLava(cli.LocalId);
		srv.ProceduralDeFoto_Levar(cli.LocalId, posto.Beira.X, posto.Beira.Y);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		yield return 2.0;
		if (Montagem($"e MEIA-NOITE de novo e o corpo esta na beira da lava ({posto.Beira.X},{posto.Beira.Y})", EMeiaNoite(), OCeu()))
			foreach (object o in MedirOCorpo("L3", LavaDoGerado(t))) yield return o;
	}

	/// <summary>O trecho F: Vegeta a meia-noite, com as duas folhas de lava e o chao em volta na tela.</summary>
	private IEnumerable PreFeito(GameServer srv, GameClient cli, CatalogoDeTiles indice)
	{
		int f61 = indice.Atlas("Lava2017")?.Fonte ?? -1, f147 = indice.Atlas("Lava2017__anim")?.Fonte ?? -1;
		PedacosDoMapa? mapa = Godot.FileAccess.FileExists(PedacosDaZonaPreFeita)
			? PedacosDoMapa.Ler(Godot.FileAccess.GetFileAsBytes(PedacosDaZonaPreFeita)) : null;
		ZoneEntry? entrada = Godot.FileAccess.FileExists(Manifesto) ? ZoneCatalog.Parse(Godot.FileAccess.GetFileAsString(Manifesto)).Get(ZonaPreFeita) : null;
		if (!Montagem($"o indice conhece as duas folhas de lava, o `{PedacosDaZonaPreFeita}` se le e o catalogo tem {ZonaPreFeita} com o berco",
					  f61 >= 0 && f147 >= 0 && mapa != null && entrada is { W: > 0, H: > 0, Berco: not null },
					  $"fontes {f61} e {f147}; {ZonaPreFeita} {entrada?.W}x{entrada?.H}, berco {entrada?.Berco}"))
			yield break;
		HashSet<(int X, int Y)> todaLava = LavaDoPreFeito(mapa!, f61, f147, out Dictionary<(int X, int Y), int> chao, out HashSet<(int X, int Y)> cima);
		if (PostoNoPreFeito(srv, chao, cima, todaLava, f61, f147) is not { } posto)
		{
			Montagem($"ha chao andavel em {ZonaPreFeita} com as duas folhas de lava, chao colado, do meio e alem do alcance em volta, sem nada que tape "
					 + "a visao nem teto perto", false);
			yield break;
		}

		ZoneKey zona = ZoneKey.Premade(ZonaPreFeita);
		if (!Montagem($"o corpo viajou pra {ZonaPreFeita} pelo `MoveToZone` de producao",
					  srv.ViajarNaFotoDaMuda(cli.LocalId, ZonaPreFeita, posto.Corpo.X, posto.Corpo.Y), $"posto ({posto.Corpo.X},{posto.Corpo.Y})"))
			yield break;
		for (int i = 0; i < 40 && !cli.Zone.Equals(zona); i++) yield return 0.25;
		yield return 4.0;
		if (!Montagem($"o cliente montou {ZonaPreFeita}", cli.Zone.Equals(zona), cli.Zone.ToString())) yield break;
		srv.PalcoC_SemPovo(cli.LocalId);
		srv.CravarMeiaNoiteDaLava(cli.LocalId);
		ClimaNaTelaVisivel(false);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		foreach (object o in EsperarPintadas(posto.Lava.Concat(posto.Colado).Concat(posto.Meio).Concat(posto.Longe))) yield return o;

		List<Celula> lava = NaTela(posto.Lava), colado = NaTela(posto.Colado), meio = NaTela(posto.Meio), longe = NaTela(posto.Longe);
		List<Celula> de61 = [.. lava.Where(c => c.Fonte == f61)], de147 = [.. lava.Where(c => c.Fonte == f147)];
		if (!Montagem($"ha 2+ celulas de cada folha de lava, {MinimoPerto}+ de chao colado, {MinimoPerto}+ do meio e {MinimoDeCelulas}+ alem do alcance "
					  + "inteiras no miolo da tela",
					  de61.Count >= 2 && de147.Count >= 2 && colado.Count >= MinimoPerto && meio.Count >= MinimoPerto && longe.Count >= MinimoDeCelulas,
					  $"`Lava2017` {de61.Count}, `Lava2017__anim` {de147.Count}, colado {colado.Count}, meio {meio.Count}, alem {longe.Count} (de "
					  + $"{posto.Lava.Count}, {posto.Colado.Count}, {posto.Meio.Count} e {posto.Longe.Count} no mapa)"))
			yield break;
		Montagem("a camada do chao usa o tileset que foi aceso (o mesmo objeto)", lava.All(c => ReferenceEquals(c.Camada.TileSet, LavaAcesa.Preparado)));
		if (!Montagem($"e MEIA-NOITE em {ZonaPreFeita} e o ceu desenhado esta limpo", EMeiaNoite(), OCeu())) yield break;

		// ---- F7, F9 e F8: AS LUZES DESTE MAPA ----
		bool EhLavaDoMapa(int x, int y) => todaLava.Contains((x, y));
		Custo("F7", "F15", "F14", todaLava, entrada!.W, entrada.H, TetoDaMontagemMs);
		BlocoSemLuz("F9", new Vector2I(entrada.Berco!.Value.Cx, entrada.Berco.Value.Cy), BlocosComLuz(todaLava, entrada.W, entrada.H));
		Mascara("F8", "F13", [.. lava, .. colado, .. meio, .. longe], EhLavaDoMapa, PorTile(entrada.W, entrada.H));

		// ---- F12: AS TOCHAS DO `.luz` CONTINUAM COMO ANTES (2026-12-01, a terceira versao) ----
		// (o `Fogo` sem mascara: o que o 275 nao pode ter mexido -- a sombra que barra a luz na parede, a escala 1 e a radial do raio dela,
		// o mesmo objeto do cache do `Fogo.Radial`)
		List<(Fogo Fogo, PointLight2D Luz)> tochas = LuzesDeFogo(false);
		int comoAntes = tochas.Count(q => q.Luz.ShadowEnabled && Mathf.IsEqualApprox(q.Luz.TextureScale, 1f)
										 && ReferenceEquals(q.Luz.Texture, Fogo.Radial(q.Fogo.Raio)));
		Regua("F12", tochas.Count >= TochasDeVegeta && comoAntes == tochas.Count,
			  $"{tochas.Count} tocha(s) na arvore (>= {TochasDeVegeta}, as do `z03_Vegeta.luz`); {comoAntes} com sombra, escala 1 e a radial do raio delas");

		// ---- F1: LUZ PROPRIA ----
		if (Tela("prefeito-noite") == null) { Montagem("a tela fotografa (rode com janela)", false); yield break; }
		EsconderAInterface();
		yield return 0.3;
		if (Tela(null) is not { } noite) { Montagem("a tela fotografa sem a interface", false); yield break; }
		double l61 = Luminancia(noite, de61), l147 = Luminancia(noite, de147), lLonge = Luminancia(noite, longe);
		Regua("F1", l61 >= LavaPreFeitaMinima && l147 >= LavaPreFeitaMinima && lLonge >= 0 && lLonge <= ChaoPreFeitoMaximo,
			  $"`Lava2017` {l61:0.000} e `Lava2017__anim` {l147:0.000} (>= {LavaPreFeitaMinima}); chao alem do alcance {lLonge:0.000} "
			  + $"(<= {ChaoPreFeitoMaximo}); {OCeu()}");

		// ---- F4 e F5: A LUZ EM VOLTA, e o contra-exemplo dela ----
		LuzDaLava.ApagadaDeTeste = true;
		yield return 0.5;
		Image? semLuz = Tela(null);
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		Image? comLuz = Tela(null);
		if (semLuz != null)
		{
			(bool ilumina, string comoIlumina, double ganhoColado) = IluminaEmVolta(noite, semLuz, colado, meio, longe, ChaoPreFeitoMaximo);
			Regua("F4", ilumina, comoIlumina);
			(bool suave, string comoSuave) = SuaveNoTile(noite, semLuz, colado, EhLavaDoMapa);
			Regua("F10", suave, comoSuave);
			double volta = comLuz != null ? Ganho(comLuz, semLuz, colado) : double.NaN;
			Regua("F5", ganhoColado >= GanhoColadoMinimo && volta >= VoltaMinima * ganhoColado,
				  $"o colado ganha {ganhoColado:0.000} sobre a foto apagada (>= {GanhoColadoMinimo}); sem a chave de novo, {volta:0.000} "
				  + $"(>= {VoltaMinima} x)");
		}

		// ---- F2: O CONTRA-EXEMPLO DO 273 (as duas chaves) ----
		LavaAcesa.ApagadaDeTeste = true;
		LuzDaLava.ApagadaDeTeste = true;
		yield return 0.5;
		Image? apagada = Tela(null);
		LavaAcesa.ApagadaDeTeste = false;
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		Image? volta2 = Tela(null);
		double a61 = apagada != null ? Luminancia(apagada, de61) : -1, a147 = apagada != null ? Luminancia(apagada, de147) : -1;
		double v61 = volta2 != null ? Luminancia(volta2, de61) : -1, v147 = volta2 != null ? Luminancia(volta2, de147) : -1;
		Regua("F2", a61 >= 0 && a61 < ApagadaMaxima && a147 >= 0 && a147 < ApagadaMaxima && v61 >= LavaPreFeitaMinima && v147 >= LavaPreFeitaMinima,
			  $"apagada: {a61:0.000} e {a147:0.000} (< {ApagadaMaxima}); de volta: {v61:0.000} e {v147:0.000}");

		// ---- F3: ANIMA (ao meio-dia: com o chao claro o controle "o chao nao mexe" tem forca) ----
		DevolverAInterface();
		srv.CravarMeioDiaDaVariedade(cli.LocalId);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		if (Montagem($"e MEIO-DIA em {ZonaPreFeita} e o ceu desenhado esta limpo", EMeioDia(), OCeu()))
		{
			EsconderAInterface();
			yield return 0.3;
			var fotos = new List<Image>();
			for (int i = 0; i < Fotos; i++) { if (Tela(null) is { } f) fotos.Add(f); yield return Intervalo; }
			double mudouLava = MaisMudado(fotos, lava), mudouChao = MaisMudado(fotos, longe);
			Regua("F3", fotos.Count == Fotos && mudouLava > AnimaMinimo && mudouChao < ParadoMaximo,
				  $"lava: ate {mudouLava:P1} (> {AnimaMinimo:P0}); chao alem do alcance: {mudouChao:P2} (< {ParadoMaximo:P0}); {fotos.Count} fotos, ao meio-dia");
		}

		// ---- F6: O CORPO NA BEIRA DA LAVA ----
		DevolverAInterface();
		srv.CravarMeiaNoiteDaLava(cli.LocalId);
		srv.ProceduralDeFoto_Levar(cli.LocalId, posto.Beira.X, posto.Beira.Y);
		foreach (object o in EsperarOCeuLimpo()) yield return o;
		yield return 2.0;
		if (Montagem($"e MEIA-NOITE de novo em {ZonaPreFeita} e o corpo esta na beira da lava ({posto.Beira.X},{posto.Beira.Y})", EMeiaNoite(), OCeu()))
			foreach (object o in MedirOCorpo("F6", todaLava)) yield return o;
	}

	/// <summary>O trecho V: o Vulcanico de maior lado, pela conta das luzes e pela mascara delas (nada na tela). Roda antes de Vegeta (ver o `Roteiro`).</summary>
	private IEnumerable Grande(GameServer srv, GameClient cli)
	{
		if (MundoGrande() is not { } grande)
		{
			Montagem("ha um Vulcanico com noite nos 400 sistemas da seed de fabrica", false);
			yield break;
		}
		MundoProcedural ficha = MundoProcedural.DaSeed(grande.Seed, grande.Nome);
		ZoneKey zona = ZoneKey.Procedural(grande.Nome, grande.Seed);
		GD.Print($"[lava] o Vulcanico grande: {grande.Nome} (seed {grande.Seed}) -- {ficha.Descricao()}");
		for (int i = 0; i < 120 && !srv.ProceduralDeFoto_Pousar(cli.LocalId, grande.Nome, grande.Seed); i++) yield return 0.25;
		for (int i = 0; i < 80 && !cli.Zone.Equals(zona); i++) yield return 0.25;
		yield return 4.0;
		if (!Montagem($"o corpo pousou em {grande.Nome} e o cliente montou o mundo", cli.Zone.Equals(zona), cli.Zone.ToString())) yield break;

		TerrenoGerado terreno = GeradorDeTerreno.Gerar(ficha.Parametros());
		HashSet<(int X, int Y)> lavaDoGrande = LavaDoGerado(terreno);
		Custo("V", "V2", "V3", lavaDoGrande, terreno.Largura, terreno.Altura, TetoDaMontagemGrandeMs);
		// (2026-12-01, a quarta versao: ponto cego dito pela critica final) A MASCARA A 2 TEXELS POR TILE nunca era comparada com o perfil --
		// so os blocos, a conta e o jeito. Sem celula na tela (aqui nada e fotografado): a grade de cada bloco aceso.
		Mascara("V4", "V5", [], (x, y) => lavaDoGrande.Contains((x, y)), PorTile(terreno.Largura, terreno.Altura));
	}

	/// <summary>
	/// O trecho F11 (2026-12-01, a terceira versao): o INFERNO, pela conta das luzes e pela mascara delas (nada na tela). Nas outras zonas do robo todo bloco
	/// da regiao da lava acende, e a pergunta "este bloco tem texel aceso?" nunca decide nada; la a regiao e o mapa inteiro e 20 dos 64
	/// blocos ficam apagados -- e a unica medida da linha que apaga o bloco sem lava ao alcance.
	/// </summary>
	private IEnumerable Inferno(GameServer srv, GameClient cli, CatalogoDeTiles indice)
	{
		int f61 = indice.Atlas("Lava2017")?.Fonte ?? -1, f147 = indice.Atlas("Lava2017__anim")?.Fonte ?? -1;
		PedacosDoMapa? mapa = Godot.FileAccess.FileExists(PedacosDoInferno) ? PedacosDoMapa.Ler(Godot.FileAccess.GetFileAsBytes(PedacosDoInferno)) : null;
		ZoneEntry? entrada = Godot.FileAccess.FileExists(Manifesto)
			? ZoneCatalog.Parse(Godot.FileAccess.GetFileAsString(Manifesto)).Get(Alem.ZonaDoInferno) : null;
		if (!Montagem($"o `{PedacosDoInferno}` se le e o catalogo tem o {Alem.ZonaDoInferno} com o berco",
					  f61 >= 0 && f147 >= 0 && mapa != null && entrada is { W: > 0, H: > 0, Berco: not null },
					  $"fontes {f61} e {f147}; {Alem.ZonaDoInferno} {entrada?.W}x{entrada?.H}, berco {entrada?.Berco}"))
			yield break;
		HashSet<(int X, int Y)> todaLava = LavaDoPreFeito(mapa!, f61, f147, out _, out _);

		// (a gravidade de la e 10x: a maestria do palco, de novo, pra a chegada nao depender de o sorteado ter rodado)
		srv.CravarMaestriaDeGravidadeDeTeste(cli.LocalId, MaestriaDoPalco);
		ZoneKey zona = ZoneKey.Premade(Alem.ZonaDoInferno);
		MarcoDeBerco berco = entrada!.Berco!.Value;
		if (!Montagem($"o corpo viajou pro {Alem.ZonaDoInferno} pelo `MoveToZone` de producao",
					  srv.ViajarNaFotoDaMuda(cli.LocalId, Alem.ZonaDoInferno, berco.Cx, berco.Cy), $"berco ({berco.Cx},{berco.Cy})"))
			yield break;
		for (int i = 0; i < 40 && !cli.Zone.Equals(zona); i++) yield return 0.25;
		yield return 4.0;
		if (!Montagem($"o cliente montou o {Alem.ZonaDoInferno}", cli.Zone.Equals(zona), cli.Zone.ToString())) yield break;
		Custo("F11", "F16", "F17", todaLava, entrada.W, entrada.H, TetoDaMontagemDoInfernoMs);
		// (2026-12-01, a quarta versao) e A MASCARA do Inferno, que nenhuma regua lia: a grade de cada bloco aceso contra o perfil.
		Mascara("F18", "F19", [], (x, y) => todaLava.Contains((x, y)), PorTile(entrada.W, entrada.H));
	}

	/// <summary>
	/// O trecho Z: depois das zonas de lava, um mundo gerado de AGUA (o primeiro nao Vulcanico da seed de fabrica) e a Terra, onde a corrida
	/// comecou -- em nenhum dos dois ha luz de lava, e a conta dela esta zerada.
	/// </summary>
	private IEnumerable SemLava(GameServer srv, GameClient cli, ZoneKey inicio, Vector2 ondeComecou)
	{
		bool passa = true;
		string onde = "";
		if (MundoDeAgua() is { } agua)
		{
			ZoneKey zona = ZoneKey.Procedural(agua.Nome, agua.Seed);
			for (int i = 0; i < 60 && !srv.ProceduralDeFoto_Pousar(cli.LocalId, agua.Nome, agua.Seed); i++) yield return 0.25;
			for (int i = 0; i < 40 && !cli.Zone.Equals(zona); i++) yield return 0.25;
			yield return 3.0;
			bool montou = cli.Zone.Equals(zona), zerada = Zerada(out string conta);
			passa &= montou && zerada;
			onde = $"{agua.Nome} ({MundoProcedural.DaSeed(agua.Seed, agua.Nome).Bioma}, montado {montou}): {conta}; ";
		}
		else
		{
			passa = false;
			onde = "nenhum mundo gerado de agua na seed de fabrica; ";
		}

		bool viajou = inicio.Kind == ZoneKey.KindPremade
					  && srv.ViajarNaFotoDaMuda(cli.LocalId, inicio.Name, (int)(ondeComecou.X / T), (int)(ondeComecou.Y / T));
		for (int i = 0; i < 40 && viajou && !cli.Zone.Equals(inicio); i++) yield return 0.25;
		yield return 3.0;
		bool voltou = viajou && cli.Zone.Equals(inicio), zeradaLa = Zerada(out string contaLa);
		passa &= voltou && zeradaLa;
		Regua("Z", passa, onde + $"{inicio} (de volta {voltou}): {contaLa}");
	}

	/// <summary>A conta da luz da lava na zona de agora: nenhuma luz e tudo zerado? Em texto, o que sobrou.</summary>
	private bool Zerada(out string conta)
	{
		int luzes = LuzesDeLava().Count;
		bool zerada = luzes == 0 && LuzDaLava.Luzes == 0 && LuzDaLava.Blocos.Count == 0 && LuzDaLava.Celulas == 0 && LuzDaLava.MontagemMs == 0
					  && LuzDaLava.TexelsPorTile == 0;
		conta = $"{luzes} luz(es) de lava na arvore ({LuzDaLava.Luzes} na conta, {LuzDaLava.Blocos.Count} bloco(s)), {LuzDaLava.Celulas} celula(s), "
				+ $"{LuzDaLava.MontagemMs:0.0} ms, {LuzDaLava.TexelsPorTile} por tile";
		return zerada;
	}

	// =====================================================================
	// AS MEDIDAS DA LUZ EM VOLTA
	// =====================================================================
	/// <summary>As luzes de lava da arvore: o `PointLight2D` de todo `Fogo` que tem mascara.</summary>
	private List<(Fogo Fogo, PointLight2D Luz)> LuzesDeLava() => LuzesDeFogo(true);

	/// <summary>
	/// O `PointLight2D` de todo `Fogo` da arvore: os de lava (com mascara) ou, com <paramref name="deLava"/> falso, as tochas do `.luz` (a
	/// terceira versao, 2026-12-01: a regua F12).
	/// </summary>
	private List<(Fogo Fogo, PointLight2D Luz)> LuzesDeFogo(bool deLava)
	{
		var saida = new List<(Fogo Fogo, PointLight2D Luz)>();
		if (GetTree()?.Root is not { } raiz) return saida;
		foreach (Node n in raiz.FindChildren("*", nameof(PointLight2D), true, false))
			if (n is PointLight2D l && l.GetParent() is Fogo f && (f.Mascara != null) == deLava) saida.Add((f, l));
		return saida;
	}

	/// <summary>Texels por tile pelo lado da zona, escrito aqui de novo: 4 ate <see cref="LadoDaZonaFina"/> celulas, 2 acima.</summary>
	private static int PorTile(int largura, int altura) => Math.Max(largura, altura) <= LadoDaZonaFina ? 4 : 2;

	/// <summary>O retangulo que uma luz cobre no mundo: a textura que o motor tem vezes o `TextureScale`, centrada no node.</summary>
	private static Rect2 RetanguloDaLuz(PointLight2D l)
	{
		Vector2 tam = (l.Texture?.GetSize() ?? Vector2.Zero) * l.TextureScale;
		return new Rect2(l.GlobalPosition - tam / 2f, tam);
	}

	/// <summary>
	/// OS BLOCOS QUE TEM DE ACENDER, contados aqui pela lava do lugar e nao pela luz: um bloco de 64x64 celulas (cortado na borda do mapa)
	/// acende quando o texel dele mais perto do centro de alguma celula de lava tem perfil acima de zero. A grade de texels e separavel, entao
	/// o texel mais perto e o mais perto em cada eixo. Conferido contra a forca bruta em Python (`scripts/confere_blocos.py`).
	/// </summary>
	private static HashSet<Vector2I> BlocosComLuz(HashSet<(int X, int Y)> lava, int largura, int altura)
	{
		int porTile = PorTile(largura, altura), alcance = RaioDaLava / T, ultimoX = (largura - 1) / LadoDoBloco, ultimoY = (altura - 1) / LadoDoBloco;
		double MaisPerto(double p, int bloco) =>
			bloco * LadoDoBloco + (Math.Clamp(Math.Floor((p - bloco * LadoDoBloco) * porTile), 0, LadoDoBloco * porTile - 1) + 0.5) / porTile;
		var acesos = new HashSet<Vector2I>();
		foreach ((int x, int y) in lava)
			for (int by = Math.Max(0, y - alcance) / LadoDoBloco; by <= Math.Min(ultimoY, (y + alcance) / LadoDoBloco); by++)
				for (int bx = Math.Max(0, x - alcance) / LadoDoBloco; bx <= Math.Min(ultimoX, (x + alcance) / LadoDoBloco); bx++)
				{
					double dx = MaisPerto(x + 0.5, bx) - (x + 0.5), dy = MaisPerto(y + 0.5, by) - (y + 0.5);
					if (Math.Round(255 * (1 - Math.Sqrt(dx * dx + dy * dy) * T / RaioDaLava)) > 0) acesos.Add(new Vector2I(bx, by));
				}
		return acesos;
	}

	/// <summary>
	/// O CUSTO E O JEITO DAS LUZES: uma por bloco que tem de acender (<see cref="BlocosComLuz"/>), nem mais nem menos, e nenhum bloco com
	/// duas; cada uma como as tochas (Add) mas sem sombra e sem tremor, com a cor e a forca do `LightCatalog` escritas AQUI, a textura de
	/// UM bloco (`64 x texels por tile`) esticada por `32 / texels por tile` e o node no centro do bloco (lidos no node: o tamanho da textura
	/// e o `TextureScale` que o motor usa); a conta do `LuzDaLava` igual a arvore; todas as celulas de lava; e a montagem abaixo do teto.
	/// (2026-12-01, a terceira versao) Em TRES reguas, nas quatro zonas: <paramref name="id"/> os blocos (o conjunto, nenhum com duas, a conta
	/// das luzes), <paramref name="idDaConta"/> as celulas, os texels por tile e o tempo, e <paramref name="idDoJeito"/> cada luz -- um defeito
	/// na cor nao se confunde com um bloco a mais, nem uma celula a menos com um bloco a menos (e cada troca da matriz acha a regua dela).
	/// </summary>
	private void Custo(string id, string idDaConta, string idDoJeito, HashSet<(int X, int Y)> lava, int largura, int altura, double teto)
	{
		int porTile = PorTile(largura, altura);
		HashSet<Vector2I> esperados = BlocosComLuz(lava, largura, altura);
		var lado = new Vector2(LadoDoBloco * porTile, LadoDoBloco * porTile);
		List<(Fogo Fogo, PointLight2D Luz)> luzes = LuzesDeLava();
		var naArvore = new HashSet<Vector2I>();
		int duplas = 0;
		string errada = "";
		foreach ((Fogo f, PointLight2D l) in luzes)
		{
			var bloco = new Vector2I(Mathf.FloorToInt(l.GlobalPosition.X / (LadoDoBloco * T)), Mathf.FloorToInt(l.GlobalPosition.Y / (LadoDoBloco * T)));
			if (!naArvore.Add(bloco)) duplas++;
			Vector2 lido = l.Texture?.GetSize() ?? Vector2.Zero;
			bool certa = l.BlendMode == Light2D.BlendModeEnum.Add && !l.ShadowEnabled
						 && l.Color.IsEqualApprox(new Color(CorDaLava)) && Mathf.IsEqualApprox(l.Energy, ForcaDaLava) && !f.Tremula
						 && lido == lado && Mathf.IsEqualApprox(l.TextureScale, (float)T / porTile)
						 && l.GlobalPosition == (new Vector2(bloco.X, bloco.Y) + new Vector2(0.5f, 0.5f)) * LadoDoBloco * T;
			if (!certa && errada.Length == 0)
				errada = $"a do bloco ({bloco.X},{bloco.Y}) esta errada: {l.BlendMode}, sombra {l.ShadowEnabled}, cor {l.Color.ToHtml(false)}, "
						 + $"energia {l.Energy}, tremula {f.Tremula}, textura {lido.X}x{lido.Y} a escala {l.TextureScale}, centro {l.GlobalPosition} "
						 + $"(contado aqui: {lado.X}x{lado.Y} a {T / porTile}, no centro do bloco)";
		}
		bool blocos = duplas == 0 && naArvore.SetEquals(esperados) && luzes.Count == esperados.Count && LuzDaLava.Luzes == esperados.Count
					  && LuzDaLava.Blocos.ToHashSet().SetEquals(esperados);
		bool conta = lava.Count > 0 && LuzDaLava.Celulas == lava.Count && LuzDaLava.TexelsPorTile == porTile && LuzDaLava.MontagemMs > 0
					 && LuzDaLava.MontagemMs < teto;
		string dosBlocos = $"{luzes.Count} luz(es) de lava na arvore ({duplas} num bloco ja contado), {LuzDaLava.Luzes} na conta, {esperados.Count} "
						   + $"bloco(s) contados aqui (os mesmos: {naArvore.SetEquals(esperados)}; na conta do `LuzDaLava`: "
						   + $"{LuzDaLava.Blocos.ToHashSet().SetEquals(esperados)})";
		string daConta = $"{LuzDaLava.Celulas} celula(s) na mascara (a lava do lugar: {lava.Count}); {LuzDaLava.TexelsPorTile} texel(s) por tile "
						 + $"({porTile}); montada em {LuzDaLava.MontagemMs:0.0} ms (< {teto})";
		string doJeito = errada.Length > 0 ? errada : $"as {luzes.Count} do jeito certo ({lado.X}x{lado.Y} a {T / porTile}, no centro do bloco)";
		Regua(id, blocos, dosBlocos);
		Regua(idDaConta, conta, daConta);
		// (sem luz nenhuma o jeito nao foi medido: reprova, e nao passa de graca)
		Regua(idDoJeito, luzes.Count > 0 && errada.Length == 0, doJeito);
	}

	/// <summary>
	/// O BLOCO SEM LAVA NAO TEM LUZ: o bloco desta celula nao esta entre os que tem de acender (a montagem do palco: a celula e longe da
	/// lava), nenhuma luz de lava cobre o centro dela e a conta do `LuzDaLava` nao o lista -- com luzes de lava acesas em outro lugar da zona.
	/// </summary>
	private void BlocoSemLuz(string id, Vector2I celula, HashSet<Vector2I> esperados)
	{
		var bloco = new Vector2I(celula.X / LadoDoBloco, celula.Y / LadoDoBloco);
		var ponto = new Vector2(celula.X + 0.5f, celula.Y + 0.5f) * T;
		List<(Fogo Fogo, PointLight2D Luz)> luzes = LuzesDeLava();
		int cobrem = luzes.Count(q => RetanguloDaLuz(q.Luz).HasPoint(ponto));
		Regua(id, !esperados.Contains(bloco) && luzes.Count > 0 && cobrem == 0 && !LuzDaLava.Blocos.Contains(bloco),
			  $"a celula ({celula.X},{celula.Y}), bloco ({bloco.X},{bloco.Y}): tem de acender pela conta daqui {esperados.Contains(bloco)}; "
			  + $"{cobrem} de {luzes.Count} luz(es) de lava a cobrem; na conta do `LuzDaLava`: {LuzDaLava.Blocos.Contains(bloco)}");
	}

	/// <summary>
	/// A MASCARA NA CELULA, em cada celula medida e numa grade (uma a cada <see cref="PassoDaGrade"/>) de cada bloco aceso: pela luz que
	/// cobre o centro dela (a posicao, o `TextureScale` e a textura que o motor tem), o texel sob esse centro; e, contado aqui pela lava do
	/// lugar, o perfil do `Fogo` (`1 - d / 4 tiles`) no centro DESSE texel. Ponto que luz nenhuma cobre tem de dar zero no texel em que a
	/// grade de <paramref name="porTile"/> o poria; ponto coberto por duas luzes reprova.
	/// (2026-12-01, a terceira versao) Em DUAS reguas: <paramref name="id"/> nos pontos em que o perfil contado aqui nao e zero (a forma da
	/// luz), <paramref name="idAlem"/> nos em que e zero (luz nenhuma alem do alcance) e nos de duas luzes.
	/// </summary>
	private void Mascara(string id, string idAlem, List<Celula> celulas, Func<int, int, bool> ehLava, int porTile)
	{
		var luzes = new List<(Rect2 Onde, float Escala, Image Img)>();
		foreach ((Fogo Fogo, PointLight2D Luz) q in LuzesDeLava())
		{
			if (q.Luz.Texture?.GetImage() is not { } img || img.IsEmpty())
			{
				Regua(id, false, "a textura de uma luz de lava nao se le");
				Regua(idAlem, false, "a textura de uma luz de lava nao se le");
				return;
			}
			luzes.Add((RetanguloDaLuz(q.Luz), q.Luz.TextureScale, img));
		}
		var pontos = new List<Vector2I>(celulas.Select(c => c.C));
		foreach ((Rect2 Onde, float Escala, Image Img) q in luzes)
			for (int gy = PassoDaGrade / 2; gy < LadoDoBloco; gy += PassoDaGrade)
				for (int gx = PassoDaGrade / 2; gx < LadoDoBloco; gx += PassoDaGrade)
					pontos.Add(new Vector2I(Mathf.FloorToInt(q.Onde.Position.X / T) + gx, Mathf.FloorToInt(q.Onde.Position.Y / T) + gy));

		int pior = 0, piorAlem = 0, duplas = 0, noPerfil = 0;
		string ondePior = "", ondePiorAlem = "";
		foreach (Vector2I c in pontos)
		{
			var centro = new Vector2(c.X + 0.5f, c.Y + 0.5f) * T;
			List<(Rect2 Onde, float Escala, Image Img)> cobrem = [.. luzes.Where(q => q.Onde.HasPoint(centro))];
			if (cobrem.Count > 1) duplas++;
			int lido = 0;
			Vector2 texel;
			if (cobrem.Count > 0)
			{
				(Rect2 onde, float escala, Image img) = cobrem[0];
				int u = (int)MathF.Floor((centro.X - onde.Position.X) / escala), v = (int)MathF.Floor((centro.Y - onde.Position.Y) / escala);
				texel = (onde.Position + new Vector2(u + 0.5f, v + 0.5f) * escala) / T;
				if (u >= 0 && v >= 0 && u < img.GetWidth() && v < img.GetHeight()) lido = (int)Math.Round(img.GetPixel(u, v).R * 255);
			}
			else
				texel = new Vector2((MathF.Floor((c.X + 0.5f) * porTile) + 0.5f) / porTile, (MathF.Floor((c.Y + 0.5f) * porTile) + 0.5f) / porTile);
			double d = DistanciaDaLava(ehLava, texel.X, texel.Y);
			int esperado = d < RaioDaLava / (double)T ? (int)Math.Round(255 * (1 - d * T / RaioDaLava)) : 0;
			if (esperado > 0)
			{
				noPerfil++;
				if (Math.Abs(lido - esperado) > pior) { pior = Math.Abs(lido - esperado); ondePior = $" em ({c.X},{c.Y}): {lido} x {esperado}"; }
			}
			else if (lido > piorAlem) { piorAlem = lido; ondePiorAlem = $" em ({c.X},{c.Y}): {lido}"; }
		}
		string quantos = $"{pontos.Count} ponto(s) ({celulas.Count} na tela, o resto na grade de {luzes.Count} bloco(s)), {noPerfil} com perfil acima de zero";
		Regua(id, luzes.Count > 0 && pontos.Count > celulas.Count && noPerfil > 0 && pior <= FolgaDaMascara,
			  $"{quantos}; a maior diferenca entre o texel e o perfil e {pior} (<= {FolgaDaMascara}){ondePior}");
		Regua(idAlem, luzes.Count > 0 && pontos.Count - noPerfil > 0 && piorAlem <= FolgaDaMascara && duplas == 0,
			  $"{quantos}; o maior texel onde o perfil e zero e {piorAlem} (<= {FolgaDaMascara}){ondePiorAlem}; {duplas} ponto(s) com duas luzes");
	}

	/// <summary>O ganho de luz de um grupo: a luminancia da foto acesa sobre a da apagada, menos um. NaN sem medida.</summary>
	private static double Ganho(Image acesa, Image apagada, List<Celula> celulas) => Ganho(acesa, apagada, celulas.Select(c => c.Tela).ToList());

	private static double Ganho(Image acesa, Image apagada, List<Rect2I> pedacos)
	{
		double a = Luminancia(acesa, pedacos), b = Luminancia(apagada, pedacos);
		return a < 0 || b <= 0 ? double.NaN : a / b - 1;
	}

	/// <summary>
	/// SUAVE DENTRO DO TILE: em cada celula colada com lava encostada de um lado (as duas metades a <see cref="MetadesSeparadas"/>+ tile de
	/// diferenca da lava mais perto, contada aqui), o miolo e cortado ao meio no sentido da lava; o ganho das metades de perto, somadas, sobre
	/// o das de longe e pelo menos <see cref="PertoSobreLonge"/>. Com um texel por tile as duas metades leriam o mesmo texel.
	/// </summary>
	private static (bool Passa, string Detalhe) SuaveNoTile(Image acesa, Image apagada, List<Celula> colado, Func<int, int, bool> ehLava)
	{
		var perto = new List<Rect2I>();
		var longe = new List<Rect2I>();
		foreach (Celula c in colado)
			foreach (Vector2I lado in new[] { new Vector2I(1, 0), new Vector2I(-1, 0), new Vector2I(0, 1), new Vector2I(0, -1) })
			{
				double cx = c.C.X + 0.5, cy = c.C.Y + 0.5;
				if (!ehLava(c.C.X + lado.X, c.C.Y + lado.Y)
					|| DistanciaDaLava(ehLava, cx - lado.X * 0.25, cy - lado.Y * 0.25) - DistanciaDaLava(ehLava, cx + lado.X * 0.25, cy + lado.Y * 0.25)
					   < MetadesSeparadas)
					continue;
				Rect2I r = c.Tela;
				int mw = r.Size.X / 2, mh = r.Size.Y / 2;
				// (a primeira metade e a de cima ou a da esquerda; a lava a direita ou embaixo faz da segunda a de perto)
				Rect2I primeira = lado.X != 0 ? new Rect2I(r.Position.X, r.Position.Y, mw, r.Size.Y) : new Rect2I(r.Position.X, r.Position.Y, r.Size.X, mh);
				Rect2I segunda = lado.X != 0
					? new Rect2I(r.Position.X + mw, r.Position.Y, r.Size.X - mw, r.Size.Y)
					: new Rect2I(r.Position.X, r.Position.Y + mh, r.Size.X, r.Size.Y - mh);
				bool segundaPerto = lado.X > 0 || lado.Y > 0;
				perto.Add(segundaPerto ? segunda : primeira);
				longe.Add(segundaPerto ? primeira : segunda);
				break;
			}
		double gp = Ganho(acesa, apagada, perto), gl = Ganho(acesa, apagada, longe);
		return (perto.Count > 0 && gl > 0 && gp >= PertoSobreLonge * gl,
				$"{perto.Count} celula(s) colada(s) com a lava de um lado; ganho da metade de perto {gp:0.000}, da de longe {gl:0.000}: "
				+ $"{gp / gl:0.000}x (>= {PertoSobreLonge}); {OCeu()}");
	}

	/// <summary>
	/// A LAVA ILUMINA EM VOLTA: o colado ganha pelo menos <see cref="GanhoColadoMinimo"/> e <see cref="ColadoSobreMeio"/> vezes o meio, o meio
	/// pelo menos <see cref="GanhoMeioMinimo"/>, o alem do alcance nada (+-<see cref="GanhoLongeMaximo"/>) e continua escuro.
	/// </summary>
	private static (bool Passa, string Detalhe, double GanhoColado) IluminaEmVolta(Image acesa, Image apagada, List<Celula> colado, List<Celula> meio,
																				List<Celula> longe, double longeMaximo)
	{
		double gc = Ganho(acesa, apagada, colado), gm = Ganho(acesa, apagada, meio), gl = Ganho(acesa, apagada, longe);
		double lc = Luminancia(acesa, colado), lm = Luminancia(acesa, meio), ll = Luminancia(acesa, longe);
		bool passa = gc >= GanhoColadoMinimo && gm >= GanhoMeioMinimo && gc >= ColadoSobreMeio * gm && Math.Abs(gl) <= GanhoLongeMaximo
					 && ll >= 0 && ll <= longeMaximo;
		return (passa, $"ganho: colado {gc:0.000} (>= {GanhoColadoMinimo} e >= {ColadoSobreMeio} x o meio), meio {gm:0.000} (>= {GanhoMeioMinimo}), "
					   + $"alem do alcance {gl:+0.000;-0.000} (+-{GanhoLongeMaximo}); luminancia acesa {lc:0.000} / {lm:0.000} / {ll:0.000} "
					   + $"(o alem <= {longeMaximo}); {OCeu()}", gc);
	}

	/// <summary>
	/// O BONECO NA BEIRA DA LAVA: os pixels dele sao os que mudam quando ele some (o `CharacterVisual` do corpo local escondido por um
	/// instante), num quadrado de tres tiles em volta dele e FORA das celulas de <paramref name="lava"/>; e o ganho e o da foto com a luz
	/// sobre a com a chave.
	/// </summary>
	private IEnumerable MedirOCorpo(string id, HashSet<(int X, int Y)> lava)
	{
		if (World.Instancia is not { } mundo || mundo.VisualLocalDeTeste is not { } visual || mundo.PosicaoLocalDeTeste is not { } pos)
		{
			Regua(id, false, "sem o boneco local");
			yield break;
		}
		EsconderAInterface();
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		Image? com = Tela(null);
		visual.Visible = false;
		yield return 0.3;
		Image? sem = Tela(null);
		bool sumiu = !visual.IsVisibleInTree();
		visual.Visible = true;
		yield return 0.3;
		Image? acesa = Tela(null);
		LuzDaLava.ApagadaDeTeste = true;
		yield return 0.5;
		Image? apagada = Tela(null);
		LuzDaLava.ApagadaDeTeste = false;
		yield return 0.5;
		Image? deVolta = Tela(null);

		Transform2D tela = mundo.GetViewport().GetCanvasTransform();
		List<Vector2I> boneco = com != null && sem != null ? Boneco(com, sem, tela, pos, lava) : [];
		double a = Media(acesa, boneco), b = Media(apagada, boneco), v = Media(deVolta, boneco);
		double ganho = b > 0 ? a / b - 1 : double.NaN, volta = b > 0 ? v / b - 1 : double.NaN;
		Regua(id, sumiu && boneco.Count >= PixelsDoCorpo && ganho >= GanhoDoCorpoMinimo && volta >= VoltaMinima * ganho,
			  $"{boneco.Count} pixel(s) de boneco (>= {PixelsDoCorpo}; sumiu ao esconder: {sumiu}); luminancia com a luz {a:0.000}, com a chave {b:0.000}, "
			  + $"de volta {v:0.000}: ganho {ganho:0.000} (>= {GanhoDoCorpoMinimo}) e {volta:0.000}; {OCeu()}");
		DevolverAInterface();
	}

	/// <summary>
	/// Os pixels que mudam entre a foto com o boneco e a sem ele, num quadrado de tres tiles de lado e quatro de altura em volta dele -- FORA
	/// das celulas de lava: a lava ao lado anima (86% dos pixels dela mudam entre duas fotos), e na rodada `ag7` (2026-12-01) ela entrou na
	/// conta como "boneco" (14.958 pixels de luminancia 0,586: era lava, que luz nenhuma muda, e o ganho saiu 0,044).
	/// </summary>
	private static List<Vector2I> Boneco(Image com, Image sem, Transform2D tela, Vector2 pos, HashSet<(int X, int Y)> lava)
	{
		var saida = new List<Vector2I>();
		Vector2 meio = tela * pos;
		float pxPorTile = tela.Scale.X * T;
		Transform2D praOMundo = tela.AffineInverse();
		int x0 = Math.Max(0, (int)(meio.X - 1.5f * pxPorTile)), x1 = Math.Min(com.GetWidth(), (int)(meio.X + 1.5f * pxPorTile));
		int y0 = Math.Max(0, (int)(meio.Y - 3f * pxPorTile)), y1 = Math.Min(com.GetHeight(), (int)(meio.Y + 1f * pxPorTile));
		for (int y = y0; y < y1; y++)
			for (int x = x0; x < x1; x++)
			{
				Vector2 noMundo = praOMundo * new Vector2(x + 0.5f, y + 0.5f);
				if (lava.Contains(((int)Math.Floor(noMundo.X / T), (int)Math.Floor(noMundo.Y / T)))) continue;
				Color a = com.GetPixel(x, y), b = sem.GetPixel(x, y);
				if (Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > LimiarDoCorpo) saida.Add(new Vector2I(x, y));
			}
		return saida;
	}

	/// <summary>A luminancia media (Rec.709) destes pixels. -1 sem foto ou sem pixel.</summary>
	private static double Media(Image? img, List<Vector2I> pixels)
	{
		if (img == null || pixels.Count == 0) return -1;
		double soma = 0;
		foreach (Vector2I p in pixels)
		{
			Color c = img.GetPixel(p.X, p.Y);
			soma += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
		}
		return soma / pixels.Count;
	}

	// =====================================================================
	// O PALCO
	// =====================================================================
	/// <summary>
	/// OS MUNDOS DA LAVA: os Vulcanicos da seed de fabrica (`GameServer.SementeLegada`, o universo do `RoboDeFotoDoProcedural`) com noite e dia
	/// e lado ate 320, na ordem dos sistemas -- os mesmos em toda rodada. O robo usa o primeiro que tem posto. Funcao pura.
	/// </summary>
	private static IEnumerable<PlanetaNoEspaco> MundosDaLava()
	{
		for (int i = 2; i <= 400; i++)
		{
			if (Sistemas.Do(GameServer.SementeLegada, i * 2, i * 3 + 1) is not { Ancorado: false } sistema) continue;
			foreach (PlanetaNoEspaco p in sistema.Planetas())
			{
				if (p.Premade) continue;
				MundoProcedural m = MundoProcedural.DaSeed(p.Seed, p.Nome);
				RelogioDoPlaneta r = Ceu.DaSeed(p.Seed);
				if (m.Bioma == BiomaDeTerreno.Vulcanico && r.TemNoite && r.TemDia && m.Lado <= 320) yield return p;
			}
		}
	}

	/// <summary>O VULCANICO GRANDE: o de maior lado, com noite, nos mesmos 400 sistemas; empate fica com o primeiro. Funcao pura.</summary>
	private static PlanetaNoEspaco? MundoGrande()
	{
		PlanetaNoEspaco? maior = null;
		int lado = 0;
		for (int i = 2; i <= 400; i++)
		{
			if (Sistemas.Do(GameServer.SementeLegada, i * 2, i * 3 + 1) is not { Ancorado: false } sistema) continue;
			foreach (PlanetaNoEspaco p in sistema.Planetas())
			{
				if (p.Premade) continue;
				MundoProcedural m = MundoProcedural.DaSeed(p.Seed, p.Nome);
				if (m.Bioma == BiomaDeTerreno.Vulcanico && Ceu.DaSeed(p.Seed).TemNoite && m.Lado > lado) { maior = p; lado = m.Lado; }
			}
		}
		return maior;
	}

	/// <summary>
	/// O PRIMEIRO MUNDO GERADO DE AGUA (nao Vulcanico, lado ate 320) dos mesmos 400 sistemas: o lago dele e `Agua` como a lava, e a paleta
	/// diz que nao e lava. Funcao pura.
	/// </summary>
	private static PlanetaNoEspaco? MundoDeAgua()
	{
		for (int i = 2; i <= 400; i++)
		{
			if (Sistemas.Do(GameServer.SementeLegada, i * 2, i * 3 + 1) is not { Ancorado: false } sistema) continue;
			foreach (PlanetaNoEspaco p in sistema.Planetas())
			{
				if (p.Premade) continue;
				MundoProcedural m = MundoProcedural.DaSeed(p.Seed, p.Nome);
				if (!GeradorDeTerreno.Paleta(m.Bioma).LiquidoEhLava && m.Lado <= 320) return p;
			}
		}
		return null;
	}

	/// <summary>As celulas de lava do terreno (a classe `Agua` do Vulcanico) -- contadas aqui, e nao pela luz.</summary>
	private static HashSet<(int X, int Y)> LavaDoGerado(TerrenoGerado t)
	{
		var lava = new HashSet<(int X, int Y)>();
		for (int y = 0; y < t.Altura; y++)
			for (int x = 0; x < t.Largura; x++)
				if (t.ClasseEm(x, y) == ClasseDeTerreno.Agua) lava.Add((x, y));
		return lava;
	}

	/// <summary>
	/// A JANELA MEDIDA em volta do corpo, em celulas: cinco pra cada lado e duas pra cima, uma pra baixo -- cabe no miolo da tela de 1280x720 no
	/// zoom 3 (96 px por tile: o miolo de 60% da celula de dx = 5 acaba a 509 px do meio, e o miolo da tela a 512). O corpo (a celula dele e as
	/// duas de cima, com a vizinha de cada lado) fica de fora. Celula que nao couber na tela de verdade o `NaTela` descarta.
	/// </summary>
	private static IEnumerable<(int Dx, int Dy)> Janela()
	{
		for (int dy = -2; dy <= 1; dy++)
			for (int dx = -5; dx <= 5; dx++)
				if (Math.Abs(dx) > 1 || dy > 0) yield return (dx, dy);
	}

	/// <summary>
	/// A DISTANCIA (em tiles) do ponto (<paramref name="px"/>, <paramref name="py"/>), em tiles, ao CENTRO da celula de lava mais perto,
	/// procurando ate <see cref="Busca"/> tiles; alem disso, infinita. Forca bruta: a conta da regua nao e a da producao.
	/// </summary>
	private static double DistanciaDaLava(Func<int, int, bool> ehLava, double px, double py)
	{
		double melhor = double.PositiveInfinity;
		int cx = (int)Math.Floor(px), cy = (int)Math.Floor(py);
		for (int y = cy - Busca; y <= cy + Busca; y++)
			for (int x = cx - Busca; x <= cx + Busca; x++)
				if (ehLava(x, y)) melhor = Math.Min(melhor, Math.Sqrt((x + 0.5 - px) * (x + 0.5 - px) + (y + 0.5 - py) * (y + 0.5 - py)));
		return melhor;
	}

	/// <summary>Terra em que se anda e sem nada em cima (a do `RoboDeFotoDoProcedural`).</summary>
	private static bool Livre(TerrenoGerado t, int x, int y) =>
		t.ClasseEm(x, y) is ClasseDeTerreno.Praia or ClasseDeTerreno.Planicie or ClasseDeTerreno.Colina
		&& t.CoberturaEm(x, y) == CoberturaDeTerreno.Nada && !t.Colisao.BlockedCell(x, y);

	/// <summary>
	/// ONDE POR O CORPO NO VULCANICO: o chao livre mais perto do pouso com, na janela, lava, chao COLADO nela, do MEIO e cinza (a planicie)
	/// ALEM DO ALCANCE da luz -- lava de um lado e chao aberto ate 6+ tiles do outro --, uma celula livre colada na lava (a um tile do centro
	/// dela) pro boneco, e sem montanha nem cobertura num retangulo maior que a tela: parede e copa projetam a sombra do `Visao`.
	/// </summary>
	private static Posto? PostoNoGerado(TerrenoGerado t)
	{
		bool EhLava(int x, int y) => t.ClasseEm(x, y) == ClasseDeTerreno.Agua;
		for (int r = 2; r < Math.Max(t.Largura, t.Altura); r++)
			for (int dy = -r; dy <= r; dy++)
				for (int dx = -r; dx <= r; dx++)
				{
					if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
					int x = t.SpawnCelX + dx, y = t.SpawnCelY + dy;
					if (x < 10 || y < 10 || x >= t.Largura - 10 || y >= t.Altura - 10 || !Livre(t, x, y)) continue;
					List<Vector2I> lava = [];
					foreach ((int jx, int jy) in Janela())
						if (EhLava(x + jx, y + jy)) lava.Add(new Vector2I(x + jx, y + jy));
					if (lava.Count < MinimoDeCelulas) continue;
					bool aberto = true;
					for (int ey = y - 5; ey <= y + 5 && aberto; ey++)
						for (int ex = x - 7; ex <= x + 7 && aberto; ex++)
							aberto = t.ClasseEm(ex, ey) != ClasseDeTerreno.Montanha && t.CoberturaEm(ex, ey) == CoberturaDeTerreno.Nada;
					if (!aberto) continue;

					List<Vector2I> colado = [], meio = [], longe = [];
					Vector2I? beira = null;
					foreach ((int jx, int jy) in Janela())
					{
						int cx = x + jx, cy = y + jy;
						if (EhLava(cx, cy)) continue;
						double d = DistanciaDaLava(EhLava, cx + 0.5, cy + 0.5);
						if (d <= ColadoAte)
						{
							colado.Add(new Vector2I(cx, cy));
							if (beira == null && d <= 1.01 && Livre(t, cx, cy)) beira = new Vector2I(cx, cy);
						}
						else if (d >= MeioDe && d <= MeioAte) meio.Add(new Vector2I(cx, cy));
						else if (d >= LongeDe && t.ClasseEm(cx, cy) == ClasseDeTerreno.Planicie) longe.Add(new Vector2I(cx, cy));
					}
					if (beira is { } b && colado.Count >= MinimoPerto && meio.Count >= MinimoPerto && longe.Count >= MinimoDeCelulas)
						return new Posto((x, y), lava, colado, meio, longe, b);
				}
		return null;
	}

	/// <summary>
	/// A LAVA DO PRE-FEITO pelas celulas do `.pedacos` (o chao inteiro, sem esperar o pintor): as celulas de lava da camada `Chao`, e de
	/// saida o chao inteiro (celula -> fonte) e o que tem algo por cima (as outras camadas).
	/// </summary>
	private static HashSet<(int X, int Y)> LavaDoPreFeito(PedacosDoMapa mapa, int f61, int f147, out Dictionary<(int X, int Y), int> chao,
														  out HashSet<(int X, int Y)> cima)
	{
		chao = new Dictionary<(int X, int Y), int>();
		cima = new HashSet<(int X, int Y)>();
		var lava = new HashSet<(int X, int Y)>();
		int iChao = Array.IndexOf(mapa.Camadas, "Chao");
		if (iChao < 0) return lava;
		for (int py = mapa.Cy0; py < mapa.Cy1; py++)
			for (int px = mapa.Cx0; px < mapa.Cx1; px++)
				for (int k = 0; k < mapa.Camadas.Length; k++)
				{
					if (!mapa.Achar(px, py, k, out int inicio, out int n)) continue;
					for (int i = 0; i < n; i++)
					{
						CelulaDePedaco c = mapa.Celula(inicio, i);
						if (k != iChao) { cima.Add((c.X, c.Y)); continue; }
						chao[(c.X, c.Y)] = c.Fonte;
						if (c.Fonte == f61 || c.Fonte == f147) lava.Add((c.X, c.Y));
					}
				}
		return lava;
	}

	/// <summary>
	/// ONDE POR O CORPO NO PRE-FEITO: chao sem nada por cima e andavel no mapa do SERVIDOR, com 2+ celulas de cada folha de lava, 2+ de chao
	/// colado, 2+ do meio e 4+ alem do alcance na janela, uma celula colada andavel pro boneco, e sem nada que TAPE A VISAO (o plano `.vis`) nem
	/// teto num retangulo maior que a tela. Pedra que so barra o passo nao conta. Contado com Python no `.pedacos`, `.col`, `.agua`, `.vis` e
	/// `.dentro` em 2026-12-01: 7 postos abertos servem, todos em volta do lago (243..271, 75..86), e o primeiro na ordem daqui e o (246,75),
	/// com 2 + 2 celulas de lava, 6 coladas, 3 do meio e 10 alem; o (248,77) do 273 nao serve (0 celula alem de 6 tiles na janela). A nota e o
	/// menor dos quatro grupos perto; empate pela posicao, pra a escolha ser a mesma em toda rodada.
	/// </summary>
	private static Posto? PostoNoPreFeito(GameServer srv, Dictionary<(int X, int Y), int> chao, HashSet<(int X, int Y)> cima,
										  HashSet<(int X, int Y)> todaLava, int f61, int f147)
	{
		// A DISTANCIA DE CADA CELULA PERTO DA LAVA, de uma vez (392 x 225 contas): perguntar celula a celula seriam milhoes no quadro do robo
		var perto = new Dictionary<(int X, int Y), double>();
		foreach ((int X, int Y) l in todaLava)
			for (int yy = l.Y - Busca; yy <= l.Y + Busca; yy++)
				for (int xx = l.X - Busca; xx <= l.X + Busca; xx++)
				{
					double d = Math.Sqrt((xx - l.X) * (xx - l.X) + (yy - l.Y) * (yy - l.Y));
					if (!perto.TryGetValue((xx, yy), out double ja) || d < ja) perto[(xx, yy)] = d;
				}
		double Distancia((int X, int Y) q) => perto.TryGetValue(q, out double d) ? d : double.PositiveInfinity;

		var candidatos = new List<(int Nota, Posto Posto)>();
		var vistos = new HashSet<(int X, int Y)>();
		foreach ((int X, int Y) l in todaLava.OrderBy(q => q.Y).ThenBy(q => q.X))
			for (int dy = -2; dy <= 2; dy++)
				for (int dx = -5; dx <= 5; dx++)
				{
					(int X, int Y) p = (l.X + dx, l.Y + dy);
					if (!vistos.Add(p) || !chao.ContainsKey(p) || todaLava.Contains(p) || cima.Contains(p)) continue;
					List<Vector2I> lava = [], colado = [], meio = [], longe = [];
					int n61 = 0, n147 = 0;
					foreach ((int jx, int jy) in Janela())
					{
						(int X, int Y) q = (p.X + jx, p.Y + jy);
						if (cima.Contains(q) || !chao.TryGetValue(q, out int f)) continue;
						if (todaLava.Contains(q))
						{
							lava.Add(new Vector2I(q.X, q.Y));
							if (f == f61) n61++; else n147++;
							continue;
						}
						double d = Distancia(q);
						if (d <= ColadoAte) colado.Add(new Vector2I(q.X, q.Y));
						else if (d >= MeioDe && d <= MeioAte) meio.Add(new Vector2I(q.X, q.Y));
						else if (d >= LongeDe) longe.Add(new Vector2I(q.X, q.Y));
					}
					if (n61 < 2 || n147 < 2 || colado.Count < MinimoPerto || meio.Count < MinimoPerto || longe.Count < MinimoDeCelulas) continue;
					int nota = Math.Min(Math.Min(n61, n147), Math.Min(colado.Count, meio.Count));
					candidatos.Add((nota, new Posto(p, lava, colado, meio, longe, default)));
				}

		ZoneKey zona = ZoneKey.Premade(ZonaPreFeita);
		foreach (Posto c in candidatos.OrderByDescending(k => k.Nota).ThenBy(k => k.Posto.Corpo.Y).ThenBy(k => k.Posto.Corpo.X).Select(k => k.Posto))
		{
			(bool bloqueia, _, bool agua) = srv.CelulaNaFotoDaMuda(ZonaPreFeita, c.Corpo.X, c.Corpo.Y);
			if (bloqueia || agua) continue;
			bool aberto = true;
			for (int ey = c.Corpo.Y - 5; ey <= c.Corpo.Y + 5 && aberto; ey++)
				for (int ex = c.Corpo.X - 7; ex <= c.Corpo.X + 7 && aberto; ex++)
					aberto = !srv.CelulaOpacaNaFotoDaLava(ZonaPreFeita, ex, ey) && !srv.CelulaSobTetoDeTeste(zona, ex, ey);
			if (!aberto) continue;
			foreach (Vector2I b in c.Colado)
			{
				(bool bb, _, bool ba) = srv.CelulaNaFotoDaMuda(ZonaPreFeita, b.X, b.Y);
				if (!bb && !ba && Distancia((b.X, b.Y)) <= 1.01) return c with { Beira = b };
			}
		}
		return null;
	}

	/// <summary>O tile pintado nesta celula, numa camada de CHAO da zona montada. Nulo = nada pintado ainda.</summary>
	private static (TileMapLayer Camada, int Fonte, Vector2I Quadro)? PintadaNoChao(Vector2I c)
	{
		foreach (TileMapLayer l in World.Instancia!.CamadasDoCenarioDeTeste)
		{
			if (!IsInstanceValid(l) || !l.Name.ToString().StartsWith("Chao", StringComparison.Ordinal)) continue;
			int fonte = l.GetCellSourceId(c);
			if (fonte >= 0) return (l, fonte, l.GetCellAtlasCoords(c));
		}
		return null;
	}

	/// <summary>
	/// O DESENHO ASSENTA: o pintor de pedacos entrega o chao em levas, e a medida espera ate toda celula escolhida estar pintada (ate 10 s),
	/// e meio segundo a mais pro quadro desenhar.
	/// </summary>
	private static IEnumerable EsperarPintadas(IEnumerable<Vector2I> celulas)
	{
		List<Vector2I> todas = [.. celulas];
		for (int i = 0; i < 40 && todas.Any(c => PintadaNoChao(c) == null); i++) yield return 0.25;
		yield return 0.5;
	}

	/// <summary>
	/// AS CELULAS NA FOTO: a camada e o tile de cada uma, e o MIOLO dela na tela (60% do lado, centrado: a borda do tile e a vizinha nao
	/// entram) pela transformacao da camada (`GetGlobalTransformWithCanvas`, a conta do `RoboDoVento`). Fica de fora a que nao esta pintada
	/// e a que nao cabe inteira no miolo da tela (o HUD mora nas beiradas).
	/// </summary>
	private List<Celula> NaTela(List<Vector2I> celulas)
	{
		Vector2 tam = GetViewport().GetVisibleRect().Size;
		var miolo = new Rect2I(128, 96, (int)tam.X - 256, (int)tam.Y - 96 - 160);
		var saida = new List<Celula>();
		foreach (Vector2I c in celulas)
		{
			if (PintadaNoChao(c) is not { } p) continue;
			Vector2 meio = p.Camada.MapToLocal(c);
			Transform2D xf = p.Camada.GetGlobalTransformWithCanvas();
			Vector2 a = xf * (meio - new Vector2(T / 2f, T / 2f)), b = xf * (meio + new Vector2(T / 2f, T / 2f));
			float borda = (b.X - a.X) * 0.2f;
			var r = new Rect2I((int)(a.X + borda), (int)(a.Y + borda), (int)(b.X - a.X - 2 * borda), (int)(b.Y - a.Y - 2 * borda));
			if (r.Size.X <= 0 || r.Position.X < miolo.Position.X || r.Position.Y < miolo.Position.Y || r.End.X > miolo.End.X || r.End.Y > miolo.End.Y)
				continue;
			saida.Add(new Celula(p.Camada, c, p.Fonte, p.Quadro, r));
		}
		return saida;
	}

	/// <summary>O material que o tileset pos no tile desta celula (o que o `LavaAcesa` acendeu, ou nenhum).</summary>
	private static Material? MaterialDoTile(Celula c) =>
		(c.Camada.TileSet?.GetSource(c.Fonte) as TileSetAtlasSource)?.GetTileData(c.Quadro, 0)?.Material;

	/// <summary>
	/// QUANTAS PIPELINES UM PRIMEIRO DESENHO MONTA: o que <paramref name="monta"/> devolve (posto onde o corpo esta) fica na tela por tres
	/// quadros desenhados -- a contagem do proprio motor antes e depois.
	/// </summary>
	private IEnumerable PipelinesDoPrimeiroDesenho(Func<Vector2, Node2D> monta, Action<int> devolve)
	{
		var palco = new Node2D { Name = "PalcoDaLava", ZIndex = 50 };
		World.Instancia!.AddChild(palco);
		yield return 0.3;
		ulong antes = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
		palco.AddChild(monta(World.Instancia!.PosicaoLocal ?? Vector2.Zero));
		ulong desenhados = (ulong)Engine.GetFramesDrawn();
		while ((ulong)Engine.GetFramesDrawn() < desenhados + 3) yield return 0.0;
		ulong depois = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
		palco.QueueFree();
		devolve((int)(depois - antes));
		yield return 0.3;
	}

	/// <summary>
	/// Espera o ceu DESENHADO ficar limpo: dois segundos seguidos sem clima ativo (o pedido ao servidor demora a assentar). Ate 10 s (era 30:
	/// a terceira versao, 2026-12-01 -- com as seis esperas no teto o roteiro passava dos 420 s da bancada e a corrida morria sem veredito;
	/// a guarda de meia-noite/meio-dia que vem depois reprova o ceu sujo com o nome dela).
	/// </summary>
	private static IEnumerable EsperarOCeuLimpo()
	{
		int limpos = 0;
		for (int i = 0; i < 20 && limpos < 4; i++)
		{
			limpos = World.Instancia?.TempoQueFaz is { Ativo: true } ? 0 : limpos + 1;
			yield return 0.5;
		}
	}

	/// <summary>A distancia da hora do lugar ate <paramref name="alvo"/>, em fracao de dia, dando a volta na meia-noite.</summary>
	private static double LongeDaHora(double alvo)
	{
		if (World.Instancia?.Ceu is not { } ceu) return 1;
		double d = Math.Abs(ceu.Hora - Math.Floor(ceu.Hora) - alvo);
		return Math.Min(d, 1 - d);
	}

	private static bool CeuLimpo => World.Instancia?.TempoQueFaz is not { Ativo: true };

	private static bool EMeiaNoite() =>
		World.Instancia?.Ceu is { Noite: true } && LongeDaHora(Jandirus.Core.World.Ceu.MeiaNoite) <= 0.05 && Iluminacao.Escuridao >= 0.6 && CeuLimpo;

	private static bool EMeioDia() =>
		World.Instancia?.Ceu is { Noite: false } && LongeDaHora(Jandirus.Core.World.Ceu.MeioDia) <= 0.05 && Iluminacao.Escuridao <= 0.3 && CeuLimpo;

	private static string OCeu() =>
		World.Instancia?.Ceu is { } c
			? $"hora {c.Hora - Math.Floor(c.Hora):0.000}, noite {c.Noite}, lua fase {c.Fase}; escuridao {Iluminacao.Escuridao:0.00}; ceu limpo {CeuLimpo}"
			: "sem ceu";

	/// <summary>As camadas de interface que o palco tirou da tela, cada uma com a visibilidade de antes -- pra devolver igual.</summary>
	private readonly List<(CanvasLayer Camada, bool Antes)> _interfaceEscondida = [];

	/// <summary>
	/// A MEDIDA E SEM A INTERFACE: toda `CanvasLayer` da arvore (o painel de vida, o chat, o painel da mira e da lua, os avisos) sai da
	/// tela; o mundo -- as camadas de tile e o `CanvasModulate` do dia -- nao mora em nenhuma. Medido na rodada `ag3` (2026-11-30), com a
	/// interface por cima de parte das celulas: a lava dava 0,617 a meia-noite e 0,670 ao meio-dia (o painel da lua so aparece de noite), e
	/// o cinza 0,097 (a letra do chat sobre o chao preto).
	/// </summary>
	private void EsconderAInterface()
	{
		if (_interfaceEscondida.Count > 0 || GetTree()?.Root is not { } raiz) return;
		foreach (Node n in raiz.FindChildren("*", nameof(CanvasLayer), true, false))
		{
			if (n is not CanvasLayer camada) continue;
			_interfaceEscondida.Add((camada, camada.Visible));
			camada.Visible = false;
		}
	}

	private void DevolverAInterface()
	{
		foreach ((CanvasLayer camada, bool antes) in _interfaceEscondida)
			if (IsInstanceValid(camada)) camada.Visible = antes;
		_interfaceEscondida.Clear();
	}

	/// <summary>O desenho do clima (o que cai e o veu) some ou volta -- o do `RoboDoVento`: a medida e da lava, e nao do veu por cima dela.</summary>
	private void ClimaNaTelaVisivel(bool visivel)
	{
		if (GetTree()?.Root.FindChild("Clima", true, false) is not ClimaNaTela clima) return;
		clima.Visible = visivel;
		foreach (Node n in clima.GetChildren())
			if (n is CanvasLayer camada) camada.Visible = visivel;
	}

	// =====================================================================
	// A FOTO E AS CONTAS
	// =====================================================================
	/// <summary>A tela agora; com nome, salva tambem em `user://lava-NOME.png`. Nulo sem janela.</summary>
	private Image? Tela(string? nome)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) return null;
		if (nome != null)
		{
			string caminho = ProjectSettings.GlobalizePath($"user://lava-{nome}.png");
			img.SavePng(caminho);
			GD.Print($"[lava] foto {caminho}");
		}
		return img;
	}

	/// <summary>A luminancia media (Rec.709, 0 a 1) dos miolos destas celulas na foto.</summary>
	private static double Luminancia(Image img, List<Celula> celulas) => Luminancia(img, celulas.Select(c => c.Tela).ToList());

	/// <summary>A luminancia media (Rec.709, 0 a 1) destes pedacos da foto. -1 sem pixel.</summary>
	private static double Luminancia(Image img, List<Rect2I> pedacos)
	{
		double soma = 0;
		long n = 0;
		foreach (Rect2I r in pedacos)
			for (int y = r.Position.Y; y < Math.Min(img.GetHeight(), r.End.Y); y++)
				for (int x = r.Position.X; x < Math.Min(img.GetWidth(), r.End.X); x++)
				{
					Color p = img.GetPixel(x, y);
					soma += 0.2126 * p.R + 0.7152 * p.G + 0.0722 * p.B;
					n++;
				}
		return n == 0 ? -1 : soma / n;
	}

	/// <summary>A MAIOR fracao de pixels destas celulas que muda entre duas fotos quaisquer (no canal que mais mudou, acima do limiar).</summary>
	private static double MaisMudado(List<Image> fotos, List<Celula> celulas)
	{
		double maior = 0;
		for (int i = 0; i < fotos.Count; i++)
			for (int j = i + 1; j < fotos.Count; j++)
			{
				long mudou = 0, n = 0;
				foreach (Celula c in celulas)
					for (int y = c.Tela.Position.Y; y < c.Tela.End.Y; y++)
						for (int x = c.Tela.Position.X; x < c.Tela.End.X; x++)
						{
							Color a = fotos[i].GetPixel(x, y), b = fotos[j].GetPixel(x, y);
							if (Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > Limiar) mudou++;
							n++;
						}
				if (n > 0) maior = Math.Max(maior, mudou / (double)n);
			}
		return maior;
	}

	private static string Texto((int Fonte, int X, int Y)? t) => t is { } v ? $"fonte {v.Fonte} ({v.X},{v.Y})" : "ausente";

	private static string Pintado(List<Celula> celulas) =>
		string.Join(" ", celulas.Select(c => (c.Fonte, c.Quadro)).Distinct().Select(q => $"fonte {q.Fonte} ({q.Quadro.X},{q.Quadro.Y})"));
}
