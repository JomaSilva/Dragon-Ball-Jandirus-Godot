using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;
using Tarefas = System.Threading.Tasks;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA VELHICE (`--diagvelhice`, o pedido 281, 2026-12-02). O dono: *"quando personagem chega sai do apice de idade dele (a depender
/// da raca, como saiyajin q o apice sai dps dos 80) , o cabelo dele fica branco"*, e a ficha que diz o que a velhice faz.
///
/// NO MUNDO, COM O SERVIDOR DESTE PROCESSO (`--host`). A IDADE DO MEU CORPO ANDA PELO RELOGIO DE PRODUCAO: o robo soma no
/// `AdiantoDaIdadeDeTeste` e o `TickFichas` envelhece (relogio -> `ContarAIdade` -> `EnvelhecerMeses` -> gancho `AIdadeMudou` ->
/// `ReapresentarOCorpo` -> `S2C.PeerLook` com o bit 16 do segundo byte de marcas -> `Appearance.CabeloDeVelho` -> o boneco). O palco
/// (`GameServer.VelhicePalco.cs`) so poe a idade num ponto conhecido pela juventude de producao (`PorIdade`), veste o cabelo ruivo, forja
/// os corpos alheios e mata o robo sem a viagem. Por grupos:
///   V1-V2.   O JOVEM (18): a ficha (a fase, sem velhice) e o cartao da idade (o que falta em horas e minutos, e a nota).
///   V3.      O CORPO ALHEIO: o Humano de 60 aparece de cabelo grisalho e o de 30 nao.
///   V4.      O SAIYAJIN (cabelo natural, sem tinta): no auge (80) nada; aos 81, grisalho.
///   V5.      O HUMANO NO AUGE EXATO (50): nada (o `>` estrito, ponta a ponta), e a ficha diz "no auge".
///   V6-V9.   PASSOU DO AUGE (51): a tinta do cabelo vira o cinza e o resto do boneco nao muda; a regua de PIXEL num palco isolado; o
///            `Copiar()` da aparencia; a posse do Neo Tuffle manda sobre a velhice.
///   V10-V12. A FICHA: depois do auge, no fim da vida (75), e o morto velho.
///   V13.     A JUVENTUDE das Esferas devolve a cor ruiva, o fio sem a marca e a foto do boneco de antes.
///   V14-V30. (2026-12-06, o pedido 304) O CINZA NA FOTO; A SOBRANCELHA NA COR DO CABELO SO NA FORMA QUE MEXE NO CABELO -- as guardas da
///            base (a ruiva parada e no passo, a grisalha: nada muda, e o traco e o tom da arte), o Saiyajin forjado posto em SSJ (parado e
///            no passo), em SSJ3 (a pele), no Lendario (o corpo musculoso a vista, parado e no passo) e de volta a base (a arte), a matiz do
///            Blue e a soma do SSG (a cor na foto), as mascaras do aquecimento, a ficha trocada dentro da forma e a pelagem do SSJ4 sem
///            mascara, o careca em SSJ3 (a pele, parado e meditando) e em SSJ (a arte), o grisalho nos penteados de arte clara, a foto do
///            corpo (a miragem) e o velho na forma que troca o cabelo.
///            A sobrancelha e medida por DIFERENCA: o corpo preso num quadro (`QuadroDoCorpoPresoDeTeste`), fotografado com o efeito e sem
///            ele (`ApagarSobrancelhaDeTeste`); o que muda tem de ser EXATAMENTE os pixels escritos aqui, a mao, dos desenhos das folhas.
///            (2026-12-23, o pedido 481) AS FOLHAS NOVAS NAO PISCAM: a V16, a V19 e a V24, que mediam o olho fechado, medem o passo. Ver
///            <see cref="Instante"/>.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// A CONTA ESPERADA E ESCRITA AQUI, A MAO, e nao lida da producao: o grisalho (165, 165, 165 na tela; no cabelo do Goku, de arte 1, 1, 1, a
/// tinta e 164), o Tuffle (196, 196, 204), 6 h por ano e 36 min por mes, o ganho e o Ki 0,75, o poder de 0,90 no lifespan do Humano (desde
/// 2026-12-03, o pedido 282) e os 10% do sorteio. Os decimais da ficha sao formatados pela MESMA interpolacao da tela (`{0.75:0.##}`): o
/// separador depende da cultura do processo.
///
/// O DADO DA VELHICE FICA FORCADO (0,999: ninguem morre) desde o primeiro quadro em que o servidor existe -- a conta da bancada volta de
/// cada rodada com a idade que o relogio de verdade lhe deu, e pode ja estar no fim da vida -- e o `Desmontar` devolve tudo: o dado, o
/// adianto do relogio da idade, os corpos forjados, o morto revivido e a idade de 18 com o carimbo em "agora".
///
/// AS FOTOS PRO DONO (`user://dvelhice-<n>-<nome>.png`, a tela inteira, de dia, o meu corpo no meio):
///   1-humano-antes ............. eu (Humano de 18) de cabelo RUIVO forte;
///   2-humano-cabelo-grisalho ... eu aos 51, o MESMO penteado em cinza, e o resto do corpo igual a foto 1;
///   3-saiyajin-antes ........... o Saiyajin de 80 a direita, cabelo PRETO (o natural);
///   4-saiyajin-cabelo-grisalho . o mesmo Saiyajin aos 81, cabelo grisalho;
///   5-ficha-velhice ............ a aba Stats aos 51: a linha "Idade" com a fase do declinio, a linha "Velhice" e a pilula "0.75x idade";
///   6-ficha-fim-da-vida ........ a aba Stats aos 75: a linha "Fim da vida" em vermelho, com o poder 0.9x e os 10% de chance por hora;
///   7-mundo-sua-idade .......... a aba World, cartao Calendario: "18 anos e 3 meses", faz 19 em 4 h 12 min, e a nota das 6 horas;
///   8-o-outro-de-cabelo-grisalho o Humano de 60 a direita de cabelo grisalho, o de 30 a esquerda ruivo, e eu (18) ruivo no meio;
///   9-ruivo-sobrancelha-da-arte ............... (o pedido 304) eu aos 18, cabelo ruivo, parado: a sobrancelha e a escura da arte (a base
///                                               nao a pinta). (A 10 era a mesma de olho fechado: saiu com o piscar -- 2026-12-23, o pedido 481);
///   11-grisalho-sobrancelha-da-arte ........... eu aos 51: o cabelo grisalho e a sobrancelha da arte;
///   12-ssj-sobrancelha-parado ................. o Saiyajin forjado a direita, em Super Saiyajin: a sobrancelha dourada;
///   13-ssj-sobrancelha-no-passo ............... o mesmo, preso no segundo quadro do andar (a cabeca um pixel abaixo);
///   14-ssj3-sem-sobrancelha ................... o mesmo em Super Saiyajin 3: no lugar da sobrancelha, a pele da testa;
///   15-lendario-sobrancelha-parado ............ o mesmo no Legendary (o corpo musculoso): a sobrancelha verde do cabelo;
///   16-lendario-sobrancelha-no-passo .......... o mesmo, preso no segundo quadro do andar;
///   17-de-volta-a-base-sobrancelha-da-arte .... o mesmo de volta a base: a sobrancelha escura da arte;
///   18-roxas-grisalho ......................... um Humano de 60 de `Hair_Roxas` (arte cinza 5f5f5f) a direita: o cabelo grisalho, e nao branco.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13137 --campoteste 8 --horateste 0.5 --semfauna --diagvelhice --raca Human
///         --conta bancada_dvelhice_cn --nome Anciao
/// </summary>
public partial class RoboDaVelhice : Node
{
	private const string P = "[dvelhice] ";

	// ---- A CONTA ESPERADA, A MAO (2026-12-02, o pedido 281) ----
	/// <summary>
	/// O grisalho do cabelo de quem passou do auge (2026-12-06, o pedido 304; ate ali o branco 236, 236, 240, que a V14 cobra que nao volte),
	/// e o cinza do Neo Tuffle -- os do pedido, e nao as constantes da producao.
	/// </summary>
	private static readonly Vector3 Cinza = new(165 / 255f, 165 / 255f, 165 / 255f), CinzaDoTuffle = new(196 / 255f, 196 / 255f, 204 / 255f),
		BrancoAntigo = new(236 / 255f, 236 / 255f, 240 / 255f);

	/// <summary>
	/// (2026-12-23, o pedido 481) O cabelo do Goku: o tom mais frequente da folha nova (1, 1, 1, contado no `Cabelos/Adulto/Goku.png`) e a tinta do
	/// velho nele, o que FALTA a arte pra chegar ao cinza -- 165 - 1 = 164 em cada canal. (O preto da arte antiga era 0, e a tinta, o cinza inteiro.)
	/// </summary>
	private static readonly Vector3 ArteDoGoku = new(1 / 255f, 1 / 255f, 1 / 255f), GrisalhoDoGoku = new(164 / 255f, 164 / 255f, 164 / 255f);

	/// <summary>
	/// (2026-12-06, o pedido 304) O tom mais frequente da arte do cabelo de Super Saiyajin do Goku (o dourado escuro), contado no PNG. (2026-12-23, o
	/// pedido 481) O da folha nova, o `Cabelos/Adulto/Goku_SSj.png`; no `Hair_GokuSSj` era (148, 140, 8).
	/// </summary>
	private static readonly Vector3 DouradoDaArte = new(173 / 255f, 91 / 255f, 41 / 255f);

	/// <summary>(2026-12-23, o pedido 481) O fim do caminho das folhas que o cabelo do Goku veste no Super Saiyajin e no 3 (`CabeloDeTeste`).</summary>
	private const string CabeloSsj = "/Cabelos/Adulto/Goku_SSj.png", CabeloSsj3 = "/Cabelos/Adulto/Goku_SSj3.png";

	/// <summary>
	/// (2026-12-06, o pedido 304) O `Hair_Roxas`: o tom dominante da arte (95, 95, 95, medido no PNG) e a tinta do velho, o que falta dele
	/// ao cinza -- 165 - 95 = 70 em cada canal.
	/// </summary>
	private static readonly Vector3 ArteDoRoxas = new(95 / 255f, 95 / 255f, 95 / 255f), GrisalhoDoRoxas = new(70 / 255f, 70 / 255f, 70 / 255f);

	/// <summary>
	/// ONDE A MEDIDA DA SOBRANCELHA PRENDE O CORPO, virado pro sul: a animacao e o quadro dela.
	/// (2026-12-23, o pedido 481) O PISCAR NAO EXISTE MAIS: a parada das folhas novas tem um quadro so (a guarda do `SobrancelhaNoPalco` avisa se
	/// ele voltar), e todo corpo com sobrancelha (os 16 do `sobrancelhas.json`) ganhou folha nova -- nao sobrou um de arte antiga em que medir o olho
	/// fechado, o quadro 1 do `default_south`. O que as reguas dele cobram, a pintura ANDAR COM O TRACO quando o desenho muda, se mede no PASSO: no
	/// quadro 1 do `walk_south` a cabeca desce um pixel. O olho fechado que o desenho ainda tem e o de quem medita.
	/// </summary>
	private readonly record struct Instante(string Animacao, int Quadro)
	{
		public override string ToString() => $"{Animacao}:{Quadro}";
	}

	private static readonly Instante Parado = new("default_south", 0), NoPasso = new("walk_south", 1), Meditando = new("meditate", 0);

	/// <summary>O cabelo de antes: um ruivo forte (a diferenca tem de se ver na foto), num penteado que o Humano e o Saiyajin vestem.</summary>
	private static readonly Rgb Ruivo = new(200, 40, 20);
	private const string Penteado = "Goku";

	/// <summary>1 ano de idade = 6 h de relogio; 1 mes = 36 min.</summary>
	private const long MsPorAno = 6L * 3_600_000, MsPorMes = 36L * 60_000;

	/// <summary>A folga do relogio: 30 s alem da conta, pra o relogio de verdade que corre entre as linhas nao mudar o mes contado.</summary>
	private const long FolgaDoRelogio = 30_000;

	/// <summary>Quanto o cabelo pode levar pra mudar na tela depois do relogio andar (o tique e de 5 Hz; o pacote e confiavel).</summary>
	private const double PrazoDoCabelo = 3;

	/// <summary>As idades do Humano: o jovem, o auge exato (50), um ano depois, o lifespan (75); e os corpos alheios.</summary>
	private const int Jovem = 18, AugeHumano = 50, LifespanHumano = 75, AlheioVelho = 60, AlheioMoco = 30, AugeSaiyajin = 80;

	/// <summary>A folga de tinta (o uniform e um `float`): bem abaixo de 1/255.</summary>
	private const float FolgaDeTinta = 0.002f;

	/// <summary>O minimo de pixels desenhados no palco isolado pra regua de pixel dizer alguma coisa, e o minimo que a cor de antes muda.</summary>
	private const int MinimoDesenhado = 300, MinimoDoCabelo = 30;

	private static readonly string[] FotosDoDono =
	[
		"1-humano-antes", "2-humano-cabelo-grisalho", "3-saiyajin-antes", "4-saiyajin-cabelo-grisalho", "5-ficha-velhice",
		"6-ficha-fim-da-vida", "7-mundo-sua-idade", "8-o-outro-de-cabelo-grisalho", "9-ruivo-sobrancelha-da-arte",
		"11-grisalho-sobrancelha-da-arte", "12-ssj-sobrancelha-parado", "13-ssj-sobrancelha-no-passo", "14-ssj3-sem-sobrancelha",
		"15-lendario-sobrancelha-parado", "16-lendario-sobrancelha-no-passo", "17-de-volta-a-base-sobrancelha-da-arte", "18-roxas-grisalho",
	];

	/// <summary>AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.</summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("V1", "A FICHA DO JOVEM: 'Idade' = '18 anos  ·  ainda crescendo', sem 'Velhice', sem 'Fim da vida' e sem a pilula da idade"),
		("V2", "O CARTAO DA IDADE: 'Sua idade' aos 18 e 0 meses (6 h 00 min) e 3 meses depois (4 h 12 min), e a nota das 6 horas de relogio"),
		("V3", "O CORPO ALHEIO: o Humano de 60 perto de mim aparece de cabelo grisalho, e o de 30 de cabelo ruivo"),
		("V4", "O SAIYAJIN (cabelo natural, sem tinta) ENCANECE: aos 80 tinta nenhuma e sem a marca; aos 81, o cinza e a marca"),
		("V5", "O HUMANO NO AUGE EXATO (50) NAO EMBRANQUECE: a tinta ruiva, o fio sem a marca, e a ficha diz '50 anos  ·  no auge'"),
		("V6", "O MEU CABELO ENCANECE: 50 -> 51 pelo relogio, em ate 3 s a tinta (164, 164, 164) em soma e o resto do boneco igual"),
		("V7", "A FOTO DO GRISALHO: o boneco da ficha que chegou e, pixel a pixel, o vestido a mao de tinta (164, 164, 164) sem a marca"),
		("V8", "O `Copiar()` DA APARENCIA LEVA A MARCA DE VELHO (ligada e desligada), e o cinza da producao e (165, 165, 165)"),
		("V9", "A POSSE MANDA: com a marca do Tuffle e a de velho o cabelo e o cinza do Tuffle (196, 196, 204); so com a de velho, o grisalho"),
		("V10", "A FICHA DEPOIS DO AUGE: '51 anos  ·  em declínio', 'Velhice' 0.75x e 0.75x, a pilula '0.75x idade' e a dica 'e idade'"),
		("V11", "A FICHA NO FIM DA VIDA (75): 'Fim da vida' = 'poder 0.9x  ·  10% de chance de morrer por hora'"),
		("V12", "A FICHA DO MORTO VELHO: 'Velhice' com 'ganho de BP 1x' e o Ki 0.75x, e sem 'Fim da vida'"),
		("V13", "A JUVENTUDE DEVOLVE A COR: de 75 a 18 pelas Esferas, a tinta ruiva, o fio sem a marca e a foto do boneco de antes"),
		("V14", "O CINZA NA FOTO: no palco isolado o velho tem ao menos 30 px (165, 165, 165) a mais que o jovem ruivo, e nenhum do branco antigo"),
		("V15", "O RUIVO DA BASE NAO PINTA A SOBRANCELHA, PARADO: o modo 0 armado, e nada muda (a da arte, na linha 11)"),
		("V16", "O RUIVO DA BASE NAO PINTA A SOBRANCELHA, NO PASSO: o modo 0 armado, e nada muda (a da arte, que desceu pra linha 12)"),
		("V17", "O GRISALHO NAO PINTA A SOBRANCELHA: aos 51, o modo 0 armado, e nada muda (a da arte)"),
		("V18", "O SAIYAJIN FORJADO EM SSJ, PARADO: a cor (173, 91, 41) no modo 1, e mudam SO (13,11) e (18,11)"),
		("V19", "O SAIYAJIN EM SSJ, NO PASSO: a mesma cor no modo 1, e mudam SO (13,12) e (18,12) -- a pintura desce com a cabeca"),
		("V20", "O SSJ3 SEM SOBRANCELHA: modo 2, e mudam SO (13,11) e (18,11), que saem como a pele de cima"),
		("V21", "AS MASCARAS NASCEM NO AQUECIMENTO: quem leu o `sobrancelhas.json` primeiro foi a partida do processo, e ha 16 (13 + 3 musculosas)"),
		("V22", "NA MATIZ E NA SOMA (no palco): o Blue -- a tinta x (luminancia de (173, 91, 41) x 2) -- e o SSG -- a arte (1, 1, 1) + a tinta"),
		("V23", "O LENDARIO, PARADO: o corpo musculoso a vista, as duas camadas no modo 1 com a cor do cabelo, e mudam SO (13,11) e (18,11)"),
		("V24", "O LENDARIO, NO PASSO: o musculoso anda com o corpo, e mudam SO (13,12) e (18,12)"),
		("V25", "DE VOLTA A BASE, A SOBRANCELHA DA ARTE: o corpo musculoso sai, o modo 0 armado, e nada muda"),
		("V26", "A FICHA TROCADA NA FORMA E A PELAGEM (palco): no Lendario, do jovem claro ao adulto moreno as mascaras seguem as folhas; no SSJ4, o 0"),
		("V27", "O CARECA NA FORMA (palco): em SSJ3 o modo 2, e o traco sai como a pele de cima, parado e meditando; em SSJ o modo 0 e a arte"),
		("V28", "O GRISALHO NA ARTE CLARA: velho de `Hair_Roxas` na tinta (70, 70, 70) e o tom dominante a 165 na foto; `Hair_Raphtalia` sem tinta"),
		("V29", "A FOTO DO CORPO LEVA A SOBRANCELHA (palco): a copia do corpo do `Fotografar` arma o modo, a cor e a mascara do original (SSJ)"),
		("V30", "O VELHO NA FORMA QUE TROCA O CABELO (palco): o SSJ usa o ouro sem tinta por cima, o pleno e a base conservam o cinza original"),
	];

	private int _ok, _falhou, _eu, _consultasDoDado, _vezes;
	private bool _ouvindo;
	private readonly HashSet<string> _medidas = [];
	private readonly HashSet<string> _fotosGravadas = [];

	/// <summary>A ULTIMA APARENCIA que o fio trouxe de cada corpo (o `S2C.PeerLook` lido pelo `GameClient` de producao), e a ordem dela.</summary>
	private readonly Dictionary<int, (Appearance Ap, string Raca, string Genero, int Vez)> _looks = [];

	private SubViewport? _palco;
	private Node2D? _raizDoPalco;
	private static readonly Vector2 CentroDoPalco = new(400, 300);
	private static readonly Color FundoDoPalco = new(0.5f, 0.5f, 0.5f);

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;
	private static double Agora => Time.GetTicksMsec() / 1000.0;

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

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Montagem("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.Print(e.ToString());
		}
		finally { Desmontar(); }
		Fechar();
	}

	/// <summary>O DADO DE BANCADA: ninguem morre de velhice nesta rodada, e cada consulta e contada (a nota do fim diz quantas).</summary>
	private double Dado()
	{
		_consultasDoDado++;
		return 0.999;
	}

	/// <summary>
	/// DEVOLVE TUDO: o menu fechado, os corpos forjados fora, o adianto do relogio da idade em zero, o robo vivo e jovem (18, com o
	/// carimbo do relogio em "agora" -- depois do adianto zerado, senao o carimbo ficaria horas no futuro), e so por fim o dado de volta.
	/// </summary>
	private void Desmontar()
	{
		if (MenuJogo.Instancia is { } menu && IsInstanceValid(menu) && menu.Visible) menu.Fechar();
		if (_ouvindo && C is { } cli) cli.PeerLooked -= AoVerFicha;
		_ouvindo = false;
		if (S is { } srv)
		{
			srv.PalcoVelhice_Limpar();
			srv.AdiantoDaIdadeDeTeste = 0;
			if (_eu != 0)
			{
				if (srv.PalcoVelhice_Ficha(_eu) is { Morto: true }) srv.PalcoVelhice_Morto(_eu, false);
				srv.PalcoVelhice_Juventude(_eu, Jovem);
			}
			srv.DadoDaVelhiceDeTeste = null;
		}
		if (_palco != null && IsInstanceValid(_palco)) _palco.QueueFree();
	}

	private void Fechar()
	{
		Nota($"o dado da velhice foi consultado {_consultasDoDado} vez(es) nesta rodada");
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		// O VEREDITO NA ULTIMA LINHA: e com ele que a regex de fim do lancador casa
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	private void AoVerFicha(int quem, string nome, string raca, string genero, Appearance ap, Jandirus.Core.Social.TipoDeFusao? fusao) =>
		_looks[quem] = (ap, raca, genero, ++_vezes);

	private int VezDe(int id) => _looks.TryGetValue(id, out var l) ? l.Vez : 0;

	/// <summary>A marca de velho no ULTIMO pacote de aparencia deste corpo (nulo: nenhum pacote chegou desde que o robo ouve).</summary>
	private bool? MarcaNoFio(int id) => _looks.TryGetValue(id, out var l) ? l.Ap.CabeloDeVelho : null;

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		// O DADO ANTES DE TUDO: o corpo da conta de bancada pode entrar ja no fim da vida
		bool comServidor = await Ate(() => S != null, 60);
		if (S is { } s0) s0.DadoDaVelhiceDeTeste = Dado;
		if (!Montagem("o servidor deste processo existe e o dado da velhice esta forcado (0,999)", comServidor)) return;
		// AS REGUAS DE PIXEL PRECISAM DE JANELA: headless nao desenha
		if (!Montagem("a janela desenha (nao e headless)", DisplayServer.GetName() != "headless", $"servidor de tela `{DisplayServer.GetName()}`")) return;
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null && Hud.Instancia != null
									  && World.Instancia?.CorpoDeTeste(C!.LocalId) != null && MenuJogo.Instancia != null, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo nasceu, o meu corpo esta na tela e o HUD e o menu estao de pe", pronto)) return;
		if (!Montagem("o servidor deste mundo roda neste processo (o `--host` subiu)", S is { Running: true }, "porta tomada: nada foi forcado")) return;
		if (!Montagem("o catalogo visual existe (o palco isolado veste bonecos com ele)", VistosDeGente.Catalogo != null)) return;
		GameClient cli = C!;
		GameServer srv = S!;
		_eu = cli.LocalId;
		cli.PeerLooked += AoVerFicha;
		_ouvindo = true;

		bool aquecido = await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		if (!Montagem("em 45 s o aquecimento terminou e ensaiou", aquecido, $"terminou {Aquecimento.Terminou}, ensaiou {Aquecimento.Ensaiou}")) return;
		if (!Montagem("o ceu esta limpo e de dia na tela ha 2 s", await CeuClaro(srv), $"noite {Iluminacao.ForcaDaNoite():0.00}")) return;
		bool vazia = await Ate(() => srv.PorNascerNoPovoamentoDeTeste == 0, 40);
		if (!Montagem("em 40 s a fila do povoamento da zona esvaziou", vazia, $"{srv.PorNascerNoPovoamentoDeTeste} corpo(s) ainda na fila")) return;
		MontarOPalcoIsolado();

		Foto? antes = await OJovem(cli, srv);
		await OSaiyajin(srv);
		await OCorpoAlheio(srv);
		await OsBonecosAMao();
		Foto? velho = await OAuge(cli, srv, antes);
		await OFimDaVida(cli, srv);
		await OMorto(cli, srv);
		await AJuventude(cli, srv, antes, velho != null);
		await OSaiyajinTransformado(srv);
		await OGrisalhoNaArteClara(srv);

		var faltam = FotosDoDono.Where(f => !_fotosGravadas.Contains(f)).ToList();
		Montagem($"as {FotosDoDono.Length} fotos pro dono foram gravadas nesta rodada", faltam.Count == 0,
				 faltam.Count == 0 ? string.Join(", ", FotosDoDono.Select(f => $"dvelhice-{f}.png")) : "faltam: " + string.Join(", ", faltam));
	}

	// =====================================================================
	// V1, V2 -- o jovem
	// =====================================================================
	/// <summary>
	/// O ROBO AOS 18, DE CABELO RUIVO. Prende a fase da linha "Idade" e a ausencia das linhas da velhice (`MenuJogo.Stats`), e o cartao
	/// "Sua idade" com a nota (`MenuJogo.Mundo`): as horas e os minutos sao os de (10 - meses) x 36 min, contados aqui a mao. Os 3 meses
	/// andam pelo relogio de producao. Devolve a foto do boneco jovem no palco isolado (a de antes, da V7 e da V13).
	/// </summary>
	private async Tarefas.Task<Foto?> OJovem(GameClient cli, GameServer srv)
	{
		int ficou = srv.PalcoVelhice_Juventude(_eu, Jovem);
		int vez0 = VezDe(_eu);
		bool vestiu = srv.PalcoVelhice_VestirCabelo(_eu, Penteado, Ruivo);
		bool chegou = await Ate(() => cli.Atributos.Idade == Jovem && cli.Atributos.MesesDaIdade == 0 && VezDe(_eu) > vez0
									  && MarcaNoFio(_eu) == false && TintaE(VisualDe(_eu), DeRgb(Ruivo)), 8);
		if (!Montagem($"(jovem) a juventude de producao me pos em {Jovem} anos e 0 meses, de cabelo {Penteado} ruivo, no servidor, na ficha e no boneco",
					  ficou == Jovem && vestiu && chegou,
					  $"ficou {ficou}; ficha {cli.Atributos.Idade} anos e {cli.Atributos.MesesDaIdade} meses; marca no fio {MarcaNoFio(_eu)}; cabelo {Cabelo(_eu)}"))
			return null;
		await Segundos(1.0);
		await FotoDoDono("1-humano-antes");
		Foto? antes = await FotoDoBoneco(_eu, "(jovem)");
		await ASobrancelhaRuiva();

		// ---- V1: a ficha do jovem ----
		if (await AbrirAba("Stats") is { } pg)
		{
			MenuJogo menu = MenuJogo.Instancia!;
			string? idade = menu.ValorDesenhado("Stats", "Idade");
			List<string> linhas = LinhasDaPagina(pg), pilulas = PilulasDaPagina(pg);
			Regua("V1", idade == $"{Jovem} anos  ·  ainda crescendo" && !linhas.Contains("Velhice") && !linhas.Contains("Fim da vida")
						&& !pilulas.Any(p => p.EndsWith("x idade", StringComparison.Ordinal)),
				  $"Idade '{idade}'; linhas da velhice: {string.Join(", ", linhas.Where(l => l is "Velhice" or "Fim da vida"))}; "
				  + $"pilulas [{string.Join(" | ", pilulas)}]");
		}
		else Regua("V1", false, "a pagina de Stats nao abriu");

		// ---- V2: o cartao da idade, aos 0 meses e 3 meses depois ----
		if (await AbrirAba("World") is { } pw)
		{
			MenuJogo menu = MenuJogo.Instancia!;
			string? zero = menu.ValorDesenhado("World", "Sua idade");
			srv.AdiantoDaIdadeDeTeste += 3 * MsPorMes + FolgaDoRelogio;
			bool andou = await Ate(() => cli.Atributos.MesesDaIdade == 3 && cli.Atributos.Idade == Jovem, 5);
			menu.ForcarRedesenho();
			await Quadros(3);
			pw = menu.PaginaDeTeste("World") ?? pw;
			string? tres = menu.ValorDesenhado("World", "Sua idade");
			string nota = Rotulos(pw).Select(l => l.Text).FirstOrDefault(t => t.Contains("A idade anda", StringComparison.Ordinal)) ?? "(sem a nota)";
			Regua("V2", zero == $"{Jovem} anos e 0 meses -- faz {Jovem + 1} em até 6 h 00 min" && andou
						&& tres == $"{Jovem} anos e 3 meses -- faz {Jovem + 1} em até 4 h 12 min"
						&& nota.Contains("A idade anda 1 ano a cada 6 horas de relógio, mesmo com você fora do jogo", StringComparison.Ordinal)
						&& nota.EndsWith("-- e mais depressa na Sala do Tempo.", StringComparison.Ordinal),
				  $"aos 0 meses '{zero}'; o relogio andou 3 meses: {andou}; aos 3 meses '{tres}'; nota '{nota}'");
			if (LinhaDaPagina(pw, "Sua idade") is { } linhaDaIdade && Ancestral<ScrollContainer>(linhaDaIdade) is { } rol)
				rol.EnsureControlVisible(linhaDaIdade);
			await Quadros(3);
			await FotoDoDono("7-mundo-sua-idade");
		}
		else Regua("V2", false, "a pagina de World nao abriu");
		MenuJogo.Instancia?.Fechar();
		await Quadros(3);
		return antes;
	}

	// =====================================================================
	// V4 -- o Saiyajin
	// =====================================================================
	/// <summary>
	/// UM SAIYAJIN FORJADO NO AUGE (80) a direita, de cabelo natural (o desenho, sem tinta). Prende, ponta a ponta, o `>` estrito do bit no
	/// pacote pro Saiyajin, a leitura do bit no `GameClient` e o ramo do branco ANTES do `CabeloNatural` no `CharacterVisual.BaseDaFicha`
	/// (depois dele, o Saiyajin ficaria sem tinta). Os 81 sao escritos pelo palco (o relogio so envelhece jogador).
	/// </summary>
	private async Tarefa OSaiyajin(GameServer srv)
	{
		const float T = ZoneCollision.TileSize;
		int sai = srv.PalcoVelhice_Forjar(_eu, new Vec2(3 * T, 0), "Bardock", "Saiyan", AugeSaiyajin, Penteado, null);
		bool nasceu = sai != 0 && await Ate(() => VisualDe(sai) is { TemCabeloDeTeste: true } && MarcaNoFio(sai) != null, 10);
		if (!Montagem($"(saiyajin) o Saiyajin de {AugeSaiyajin} nasceu a direita, com cabelo, e o pacote de aparencia dele chegou", nasceu,
					  $"id {sai}; cabelo {Cabelo(sai)}"))
		{
			srv.PalcoVelhice_Limpar();
			return;
		}
		await Segundos(1.5);   // a roupa assenta
		bool semTinta = TintaE(VisualDe(sai), Vector3.Zero);
		bool? marcaAntes = MarcaNoFio(sai);
		string cabeloAntes = Cabelo(sai);
		await FotoDoDono("3-saiyajin-antes");

		int vez0 = VezDe(sai);
		bool escreveu = srv.PalcoVelhice_IdadeDoForjado(sai, AugeSaiyajin + 1);
		double t0 = Agora;
		bool grisalho = escreveu && await Ate(() => VezDe(sai) > vez0 && MarcaNoFio(sai) == true && TintaE(VisualDe(sai), GrisalhoDoGoku), PrazoDoCabelo);
		double t = Agora - t0;
		Regua("V4", semTinta && marcaAntes == false && grisalho,
			  $"aos {AugeSaiyajin}: marca {marcaAntes}, cabelo {cabeloAntes}; aos {AugeSaiyajin + 1}: "
			  + (grisalho ? $"grisalho em {t:0.00} s" : $"NAO em {PrazoDoCabelo:0} s: marca {MarcaNoFio(sai)}, cabelo {Cabelo(sai)}"));
		await Segundos(0.8);
		await FotoDoDono("4-saiyajin-cabelo-grisalho");
		srv.PalcoVelhice_Limpar();
		await Segundos(0.5);
	}

	// =====================================================================
	// V3 -- o corpo alheio
	// =====================================================================
	/// <summary>
	/// DOIS HUMANOS DE CABELO RUIVO, um de 60 a direita e um de 30 a esquerda, apresentados pela producao (`TrocarAparencias`). Prende o bit
	/// no pacote de corpo alheio (a idade do outro nao vem ao cliente: so a marca) e a leitura dele no `GameClient`.
	/// </summary>
	private async Tarefa OCorpoAlheio(GameServer srv)
	{
		const float T = ZoneCollision.TileSize;
		int velho = srv.PalcoVelhice_Forjar(_eu, new Vec2(3 * T, 0), "Kame", "Human", AlheioVelho, Penteado, Ruivo);
		int moco = srv.PalcoVelhice_Forjar(_eu, new Vec2(-3 * T, 0), "Yamcha", "Human", AlheioMoco, Penteado, Ruivo);
		bool nasceram = velho != 0 && moco != 0
						&& await Ate(() => VisualDe(velho) is { TemCabeloDeTeste: true } && VisualDe(moco) is { TemCabeloDeTeste: true }
										   && MarcaNoFio(velho) != null && MarcaNoFio(moco) != null, 10);
		if (!Montagem($"(alheio) os Humanos de {AlheioVelho} e de {AlheioMoco} nasceram ao meu lado, com cabelo, e os pacotes chegaram", nasceram,
					  $"ids {velho}, {moco}"))
		{
			srv.PalcoVelhice_Limpar();
			return;
		}
		bool certo = await Ate(() => TintaE(VisualDe(velho), GrisalhoDoGoku) && TintaE(VisualDe(moco), DeRgb(Ruivo)), PrazoDoCabelo);
		Regua("V3", certo && MarcaNoFio(velho) == true && MarcaNoFio(moco) == false && TintaE(VisualDe(_eu), DeRgb(Ruivo)),
			  $"o de {AlheioVelho}: marca {MarcaNoFio(velho)}, cabelo {Cabelo(velho)}; o de {AlheioMoco}: marca {MarcaNoFio(moco)}, "
			  + $"cabelo {Cabelo(moco)}; o meu (18) {Cabelo(_eu)}");
		await Segundos(1.5);
		await FotoDoDono("8-o-outro-de-cabelo-grisalho");
		srv.PalcoVelhice_Limpar();
		await Segundos(0.5);
	}

	// =====================================================================
	// V8, V9 -- os bonecos vestidos a mao
	// =====================================================================
	/// <summary>
	/// A APARENCIA E O BONECO SEM O SERVIDOR. Prende o `CabeloDeVelho = CabeloDeVelho` do `Appearance.Copiar()` e o valor do
	/// `Appearance.CinzaDaVelhice` (V8), e a ORDEM dos ramos do cabelo no `CharacterVisual.BaseDaFicha`: o do Tuffle antes do de velho (V9).
	/// O controle da V9 e o mesmo boneco so com a marca de velho: o branco -- a regua sabe ver a diferenca.
	/// </summary>
	private async Tarefa OsBonecosAMao()
	{
		var marcada = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo, CabeloDeVelho = true };
		var limpa = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo };
		Rgb b = Appearance.CinzaDaVelhice;
		Regua("V8", marcada.Copiar().CabeloDeVelho && !limpa.Copiar().CabeloDeVelho && b.R == 165 && b.G == 165 && b.B == 165,
			  $"copia da marcada {marcada.Copiar().CabeloDeVelho}, da limpa {limpa.Copiar().CabeloDeVelho}; cinza da producao ({b.R}, {b.G}, {b.B})");

		var posse = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo, CabeloDeVelho = true, CabeloDoTuffle = true };
		(Vector3 Tinta, int Modo)? comPosse = await TintaDoBoneco(posse, "Human");
		(Vector3 Tinta, int Modo)? soVelho = await TintaDoBoneco(marcada, "Human");
		Regua("V9", comPosse is { Modo: 0 } p && Perto(p.Tinta, CinzaDoTuffle) && soVelho is { Modo: 0 } v && Perto(v.Tinta, GrisalhoDoGoku),
			  $"com as duas marcas {Texto(comPosse)}; so com a de velho {Texto(soVelho)}");

		// ---- V21: as mascaras da sobrancelha nasceram no aquecimento (2026-12-06, o pedido 304) ----
		// (2026-12-23, o pedido 481) Estas 16 sao da arte antiga, que nenhum corpo veste mais. A da folha nova nasce no primeiro corpo que a veste,
		// na thread principal, e o detalhe diz quanto custou a do jovem (J41) -- informacao, e nao regua.
		int prontas = Geracoes480.NaPrateleira;
		ulong t0 = Time.GetTicksUsec();
		Geracoes480.Sobrancelha("J41");
		string daNova = Geracoes480.NaPrateleira == prontas ? "ja estava pronta" : $"montada agora em {(Time.GetTicksUsec() - t0) / 1000.0:0.0} ms";
		Regua("V21", Sobrancelhas.QuemLeuPrimeiroDeTeste == "o aquecimento" && Sobrancelhas.MascarasDeTeste == 16,
			  $"quem leu primeiro: '{Sobrancelhas.QuemLeuPrimeiroDeTeste}'; mascaras montadas: {Sobrancelhas.MascarasDeTeste}; a da folha nova J41 {daNova}");

		// ---- V22: a sobrancelha na matiz (o Blue tinge a arte dourada em matiz) e na soma (o SSG tinge o penteado preto) ----
		(bool tintaCerta, string tinta) = await ASobrancelhaNaMatizENaSoma();
		Regua("V22", tintaCerta, tinta);

		// ---- V26: a pele trocada dentro do Lendario e a pelagem do SSJ4 ----
		(bool trocaCerta, string troca) = await APeleTrocadaNaForma();
		Regua("V26", trocaCerta, troca);

		// ---- V27: o careca em SSJ3 (a pele) e em SSJ (a arte) ----
		(bool carecaCerto, string careca) = await OCarecaNaForma();
		Regua("V27", carecaCerto, careca);

		// ---- V29: a foto do corpo (a miragem simples do Zanzoken) leva a sobrancelha ----
		(bool fotoCerta, string foto) = await ASobrancelhaNaFoto();
		Regua("V29", fotoCerta, foto);

		// ---- V30: o velho em SSJ, no pleno e de volta ao grisalho da base ----
		(bool velhoCerto, string velhoNaForma) = await OVelhoNaFormaQueTrocaOCabelo();
		Regua("V30", velhoCerto, velhoNaForma);
	}

	// =====================================================================
	// V5, V6, V7, V10 -- o auge
	// =====================================================================
	/// <summary>
	/// O AUGE EXATO E O ANO DEPOIS. Aos 50 (pela juventude de producao) o palco pede o pacote de aparencia de novo (o mesmo cabelo): o bit
	/// sai da idade de AGORA, e o `>` estrito o deixa apagado (V5). Depois o relogio de producao anda 1 ano: o gancho reapresenta o corpo e o
	/// cabelo vira o branco, so ele (V6); a foto do boneco no palco isolado e a do vestido a mao (V7); a ficha (V10). Devolve a foto do velho.
	/// </summary>
	private async Tarefas.Task<Foto?> OAuge(GameClient cli, GameServer srv, Foto? antes)
	{
		int ficou = srv.PalcoVelhice_Juventude(_eu, AugeHumano);
		bool naFicha = await Ate(() => cli.Atributos.Idade == AugeHumano, 5);
		int vez0 = VezDe(_eu);
		bool vestiu = srv.PalcoVelhice_VestirCabelo(_eu, Penteado, Ruivo);
		bool pacote = await Ate(() => VezDe(_eu) > vez0, 5);
		await Segundos(1.0);
		string? idade50 = null;
		bool semVelhice = false;
		if (await AbrirAba("Stats") is { } pg)
		{
			idade50 = MenuJogo.Instancia!.ValorDesenhado("Stats", "Idade");
			semVelhice = !LinhasDaPagina(pg).Contains("Velhice");
		}
		MenuJogo.Instancia?.Fechar();
		await Quadros(3);
		Regua("V5", ficou == AugeHumano && naFicha && vestiu && pacote && MarcaNoFio(_eu) == false && TintaE(VisualDe(_eu), DeRgb(Ruivo))
					&& idade50 == $"{AugeHumano} anos  ·  no auge" && semVelhice,
			  $"ficou {ficou}, ficha {cli.Atributos.Idade}; pacote novo {pacote}, marca {MarcaNoFio(_eu)}; cabelo {Cabelo(_eu)}; "
			  + $"Idade '{idade50}', sem 'Velhice' {semVelhice}");

		// ---- V6: o relogio passa do auge ----
		if (VisualDe(_eu) is not { } vis)
		{
			Montagem("(auge) o meu boneco existe", false, "nulo");
			return null;
		}
		string resto = OResto(vis);
		int vez1 = VezDe(_eu);
		srv.AdiantoDaIdadeDeTeste += MsPorAno + FolgaDoRelogio;
		double t0 = Agora;
		bool grisalho = await Ate(() => VezDe(_eu) > vez1 && MarcaNoFio(_eu) == true && TintaE(VisualDe(_eu), GrisalhoDoGoku), PrazoDoCabelo);
		double t = Agora - t0;
		string restoDepois = VisualDe(_eu) is { } v2 ? OResto(v2) : "(sem boneco)";
		Regua("V6", grisalho && restoDepois == resto && srv.PalcoVelhice_Ficha(_eu) is { Idade: AugeHumano + 1 },
			  (grisalho ? $"grisalho em {t:0.00} s" : $"NAO em {PrazoDoCabelo:0} s: marca {MarcaNoFio(_eu)}, cabelo {Cabelo(_eu)}")
			  + $"; servidor {srv.PalcoVelhice_Ficha(_eu)}; o resto antes [{resto}]" + (restoDepois == resto ? " igual depois" : $", depois [{restoDepois}]"));

		// ---- V7: a foto do grisalho, no palco isolado ----
		Foto? velho = await FotoDoBoneco(_eu, "(velho)");
		Foto? aMao = null;
		if (_looks.TryGetValue(_eu, out var l))
		{
			Appearance vestida = l.Ap.Copiar();
			vestida.CabeloDeVelho = false;
			// (2026-12-18, o pedido 449) A cor livre 165 agora pinta o cinza da folha. O grisalho continua somando a arte original o que falta a
			// ela (2026-12-23, o pedido 481: 164). Construir a referencia no palco, sem usar a marca nem o seletor de cor.
			vestida.CorCabelo = null;
			aMao = await FotografarNoPalco(vestida, l.Raca, l.Genero, grisalhoAMao: true);
		}
		if (velho != null && aMao != null && antes != null)
		{
			Comparacao igual = Comparar(velho, aMao), mudou = Comparar(velho, antes);
			Regua("V7", velho.Pose == aMao.Pose && igual.Desenho >= MinimoDesenhado && igual.Diferentes == 0 && mudou.Diferentes >= MinimoDoCabelo,
				  $"o da ficha contra o vestido a mao: {igual}; contra o de antes (ruivo): {mudou}; poses {(velho.Pose == aMao.Pose ? "iguais" : "DIFERENTES")}");
		}
		else Regua("V7", false, $"faltou foto do palco isolado: a do velho {velho != null}, a vestida a mao {aMao != null}, a de antes {antes != null}");

		// ---- V14: o cinza na foto (2026-12-06, o pedido 304): pixels do grisalho a mais que no jovem, e nenhum do branco antigo ----
		if (velho != null && antes != null)
		{
			int cinzaVelho = Contar(velho, Cinza), cinzaJovem = Contar(antes, Cinza), brancoVelho = Contar(velho, BrancoAntigo);
			Regua("V14", cinzaVelho - cinzaJovem >= MinimoDoCabelo && brancoVelho == 0,
				  $"px (165, 165, 165): o velho {cinzaVelho}, o jovem {cinzaJovem}; px do branco antigo (236, 236, 240) no velho: {brancoVelho}");
		}
		else Regua("V14", false, $"faltou foto do palco isolado: a do velho {velho != null}, a de antes {antes != null}");

		// ---- V17: o grisalho nao pinta a sobrancelha ----
		await ASobrancelhaGrisalha();

		// ---- V10: a ficha depois do auge ----
		await FotoDoDono("2-humano-cabelo-grisalho");
		bool fichaNova = await Ate(() => cli.Atributos.Idade == AugeHumano + 1 && Math.Abs(cli.Atributos.IdadeMult - 0.75f) < 0.001f, 5);
		if (await AbrirAba("Stats") is { } ps)
		{
			MenuJogo menu = MenuJogo.Instancia!;
			string? idade = menu.ValorDesenhado("Stats", "Idade"), velhice = menu.ValorDesenhado("Stats", "Velhice");
			List<string> linhas = LinhasDaPagina(ps), pilulas = PilulasDaPagina(ps);
			string dica = LinhaDaPagina(ps, "Ganho de BP")?.TooltipText ?? "(sem a linha 'Ganho de BP')";
			string pilula = $"{0.75f:0.##}x idade";
			Regua("V10", fichaNova && idade == $"{AugeHumano + 1} anos  ·  em declínio"
						 && velhice == $"ganho de BP {0.75:0.##}x  ·  custo de Ki {0.75:0.##}x" && pilulas.Contains(pilula)
						 && dica.Contains(pilula, StringComparison.Ordinal) && dica.Contains("vigor e idade", StringComparison.Ordinal)
						 && dica.EndsWith("depois do auge da raça a idade vale 0,75x", StringComparison.Ordinal)
						 && !linhas.Contains("Fim da vida"),
				  $"ficha lenta {cli.Atributos.Idade} anos, ganho da idade {cli.Atributos.IdadeMult:0.###}; Idade '{idade}'; Velhice '{velhice}'; "
				  + $"pilulas [{string.Join(" | ", pilulas)}]; 'Fim da vida' {linhas.Contains("Fim da vida")}; dica '{dica}'");
			if (LinhaDaPagina(ps, "Velhice") is { } linha && Ancestral<ScrollContainer>(linha) is { } rol) rol.EnsureControlVisible(linha);
			await Quadros(3);
			await FotoDoDono("5-ficha-velhice");
		}
		else Regua("V10", false, "a pagina de Stats nao abriu");
		MenuJogo.Instancia?.Fechar();
		await Quadros(3);
		return velho;
	}

	// =====================================================================
	// V11 -- o fim da vida
	// =====================================================================
	/// <summary>
	/// 24 ANOS PELO RELOGIO DE PRODUCAO (51 -> 75, o lifespan do Humano). Prende a linha "Fim da vida": o poder e o efeito INTEIRO da idade
	/// (2026-12-03, o pedido 282: 0,90, o peso do lifespan sozinho -- a curva antiga do velho, que o levava a 0,875, saiu) e a chance de
	/// 10%. O dado continua forcado: o sorteio de verdade e acaso.
	/// </summary>
	private async Tarefa OFimDaVida(GameClient cli, GameServer srv)
	{
		srv.AdiantoDaIdadeDeTeste += (LifespanHumano - AugeHumano - 1) * MsPorAno + FolgaDoRelogio;
		bool chegou = await Ate(() => cli.Atributos.Idade == LifespanHumano, 5);
		if (await AbrirAba("Stats") is { } pg)
		{
			MenuJogo menu = MenuJogo.Instancia!;
			string? idade = menu.ValorDesenhado("Stats", "Idade"), fim = menu.ValorDesenhado("Stats", "Fim da vida");
			Regua("V11", chegou && idade == $"{LifespanHumano} anos  ·  no fim da vida"
						 && fim == $"poder {0.9:0.##}x  ·  10% de chance de morrer por hora",
				  $"servidor {srv.PalcoVelhice_Ficha(_eu)}; Idade '{idade}'; Fim da vida '{fim}'");
			if (LinhaDaPagina(pg, "Fim da vida") is { } linha && Ancestral<ScrollContainer>(linha) is { } rol) rol.EnsureControlVisible(linha);
			await Quadros(3);
			await FotoDoDono("6-ficha-fim-da-vida");
		}
		else Regua("V11", false, "a pagina de Stats nao abriu");
		MenuJogo.Instancia?.Fechar();
		await Quadros(3);
	}

	// =====================================================================
	// V12 -- o morto velho
	// =====================================================================
	/// <summary>
	/// O ROBO MORRE AOS 75 (pelo palco, sem a viagem). Prende o `f.Morto ? 1 : GanhoDaIdade` da linha "Velhice" e o `!f.Morto` da linha
	/// "Fim da vida": o morto perde os debuffs da velhice e fica com o desconto de Ki. Depois ele revive.
	/// </summary>
	private async Tarefa OMorto(GameClient cli, GameServer srv)
	{
		bool morreu = srv.PalcoVelhice_Morto(_eu, true) && await Ate(() => cli.Sheet.Morto, 5);
		if (morreu && await AbrirAba("Stats") is { } pg)
		{
			MenuJogo menu = MenuJogo.Instancia!;
			string? velhice = menu.ValorDesenhado("Stats", "Velhice");
			bool semFim = !LinhasDaPagina(pg).Contains("Fim da vida");
			Regua("V12", velhice == $"ganho de BP {1.0:0.##}x  ·  custo de Ki {0.75:0.##}x" && semFim,
				  $"servidor {srv.PalcoVelhice_Ficha(_eu)}; Velhice '{velhice}'; sem 'Fim da vida' {semFim}");
		}
		else Regua("V12", false, morreu ? "a pagina de Stats nao abriu" : "o robo nao morreu no servidor ou a ficha nao chegou em 5 s");
		MenuJogo.Instancia?.Fechar();
		srv.PalcoVelhice_Morto(_eu, false);
		Montagem("(morto) o robo reviveu, no servidor e na ficha", await Ate(() => !cli.Sheet.Morto, 5), $"servidor {srv.PalcoVelhice_Ficha(_eu)}");
		await Quadros(3);
	}

	// =====================================================================
	// V13 -- a juventude
	// =====================================================================
	/// <summary>
	/// A JUVENTUDE DAS ESFERAS (`PorIdade`) de 75 a 18: o gancho ve o auge cruzado pra baixo e reapresenta o corpo. Prende o ramo "descendo"
	/// do gancho e o boneco que volta a cor da ficha -- a foto do boneco no palco isolado e, pixel a pixel, a do jovem do comeco.
	/// </summary>
	private async Tarefa AJuventude(GameClient cli, GameServer srv, Foto? antes, bool envelheceu)
	{
		if (!Montagem("(juventude) o robo passou do auge nesta rodada (a volta so mede alguma coisa depois da ida)", envelheceu)) return;
		int vez0 = VezDe(_eu);
		int ficou = srv.PalcoVelhice_Juventude(_eu, Jovem);
		double t0 = Agora;
		bool voltou = await Ate(() => VezDe(_eu) > vez0 && MarcaNoFio(_eu) == false && TintaE(VisualDe(_eu), DeRgb(Ruivo)), PrazoDoCabelo);
		double t = Agora - t0;
		Foto? depois = voltou ? await FotoDoBoneco(_eu, "(juventude)") : null;
		Comparacao c = depois != null && antes != null ? Comparar(depois, antes) : default;
		Regua("V13", ficou == Jovem && voltou && depois != null && antes != null && depois.Pose == antes.Pose && c.Desenho >= MinimoDesenhado
					 && c.Diferentes == 0,
			  $"ficou {ficou}; " + (voltou ? $"ruivo em {t:0.00} s" : $"NAO em {PrazoDoCabelo:0} s: marca {MarcaNoFio(_eu)}, cabelo {Cabelo(_eu)}")
			  + $"; contra a foto de antes: {(depois != null && antes != null ? c.ToString() : "sem uma das fotos")}");
	}

	// =====================================================================
	// V15-V20, V22-V26 -- a sobrancelha (2026-12-06, o pedido 304)
	// =====================================================================
	/// <summary>Um pixel do QUADRO do corpo, como a mao os escreve: coluna e linha na celula de 32.</summary>
	private readonly record struct Px(int X, int Y)
	{
		public override string ToString() => $"({X},{Y})";
	}

	/// <summary>
	/// A JANELA DA CARA que a medida le: colunas 12..19, linhas 10..14 -- o miolo da cabeca virada pro sul, longe do contorno que a aura da
	/// forma pinta (so a borda da silhueta).
	/// </summary>
	private static readonly Px[] Cara = [.. Enumerable.Range(10, 5).SelectMany(y => Enumerable.Range(12, 8).Select(x => new Px(x, y)))];

	/// <summary>
	/// OS PIXELS DA SOBRANCELHA, A MAO, das folhas novas (2026-12-23, o pedido 481) -- os mesmos no Homem, na Mulher e no musculoso, nas tres
	/// peles: parado o traco esta na linha 11, e no passo a cabeca desce um pixel e o leva pra 12. A franja do `Goku_SSj` e a do `Goku_SSj3` cobrem
	/// as duas pontas (as colunas 12 e 19); a do `Goku` nao cobre nenhuma. A pele de referencia e (15,14), entre os olhos, descoberta em todos os
	/// casos, e (18,10) e a testa por cima do traco que os dois cabelos dourados deixam a vista (as quatro da linha 10 tem o mesmo tom).
	/// </summary>
	private static readonly Px[] Traco = [new(12, 11), new(13, 11), new(18, 11), new(19, 11)], TracoEmSsj = [new(13, 11), new(18, 11)],
		TracoNoPasso = [new(12, 12), new(13, 12), new(18, 12), new(19, 12)], TracoNoPassoEmSsj = [new(13, 12), new(18, 12)];

	private static readonly Px Pele = new(15, 14), Testa = new(18, 10);

	private static Px Acima(Px p) => new(p.X, p.Y - 1);

	/// <summary>As folhas novas de que os pixels acima foram escritos, pelo id da meta `g480`: o Homem e a Mulher nas tres peles, e o musculoso.</summary>
	private static readonly string[] FolhasDoMolde = ["A41", "A43", "A39", "A40", "A42", "A38"],
		FolhasDoMusculoso = ["AMusculo", "AMusculo43", "AMusculo39"];

	/// <summary>
	/// O que a medida da sobrancelha leu: os pixels da cara que mudam com o efeito, a cor de cada um com ele e sem ele, a pose, em que
	/// animacao e quadro estava o corpo da forma (o musculoso; "-" sem ele), e o id da folha do corpo que esta A VISTA.
	/// </summary>
	private sealed record Sobrancelha(HashSet<Px> Mudaram, Dictionary<Px, Color> Com, Dictionary<Px, Color> Sem, string Pose, string Forma,
									  string Folha)
	{
		public string Lista() => Mudaram.Count == 0 ? "nenhum" : string.Join(" ", Mudaram.OrderBy(p => p.Y).ThenBy(p => p.X));
	}

	/// <summary>O que o material de uma camada de corpo arma na sobrancelha (<see cref="Armou"/>).</summary>
	private readonly record struct Armacao(int Modo, Vector3 Cor, bool MascaraDaFolha)
	{
		public override string ToString() => $"modo {Modo} {De255(Cor)} mascara da folha {MascaraDaFolha}";
	}

	private static string De255(Vector3 c) => $"({c.X * 255:0.#}, {c.Y * 255:0.#}, {c.Z * 255:0.#})";

	/// <summary>A camada do boneco com este nome (`CharacterVisual.CamadasDeTeste`), ou nulo sem ela.</summary>
	private static AnimatedSprite2D? Camada(CharacterVisual v, string nome) => v.CamadasDeTeste().FirstOrDefault(c => c.Nome == nome).Sprite;

	/// <summary>(2026-12-23, o pedido 481) O id da folha nova que a camada veste (`A41`, `AMusculo39`): a meta `g480`. Vazio na arte antiga.</summary>
	private static string IdDaFolha(AnimatedSprite2D? s) => s?.SpriteFrames?.GetMeta("g480", "").AsString() ?? "";

	/// <summary>
	/// O QUE ESTA ARMADO NO MATERIAL DE UMA CAMADA DE CORPO, e se a mascara e a da folha que ela veste AGORA. (2026-12-23, o pedido 481) Perguntado
	/// ao caminho que o jogo usa: a mascara da folha nova sai do desenho dela, pelo id (`Geracoes480.Sobrancelha`), a escolha do
	/// `PintarSobrancelhaEm`. O `CharacterVisual.SobrancelhaDeTeste` ainda procura a do `sobrancelhas.json`, que so existe na arte antiga. Nulo sem
	/// a camada.
	/// </summary>
	private static Armacao? Armou(CharacterVisual v, string camada = "corpo")
	{
		if (Camada(v, camada) is not { Material: ShaderMaterial m } s) return null;
		bool daFolha = Mascara(m) is { } posta && Geracoes480.Sobrancelha(IdDaFolha(s)) is { } dela && posta.GetInstanceId() == dela.GetInstanceId();
		return new Armacao(m.GetShaderParameter("sobrancelha_modo").AsInt32(), m.GetShaderParameter("sobrancelha_cor").AsVector3(), daFolha);
	}

	/// <summary>
	/// A BASE NAO PINTA A SOBRANCELHA (o complemento do pedido 304: so a forma que mexe no cabelo pinta): o boneco do palco isolado vestido
	/// com o pacote do meu corpo (Humano de 18, cabelo ruivo em soma) arma o modo 0, e nada muda entre a foto com o efeito e sem ele, parado
	/// (V15) e no passo (V16); e a foto pro dono, o meu corpo no mundo (so parado: o andar do meu corpo e da tecla, a cada quadro).
	/// </summary>
	private async Tarefa ASobrancelhaRuiva()
	{
		(Sobrancelha? parado, Sobrancelha? passo, Armacao? armada) = await SobrancelhaNoPalco("(ruiva)", noPassoTambem: true);
		Regua("V15", NaArte(parado, armada, Traco, FolgaDoPalco), $"armada {armada}; " + Detalhe(parado, Traco));
		Regua("V16", NaArte(passo, armada, TracoNoPasso, FolgaDoPalco), $"armada {armada}; " + Detalhe(passo, TracoNoPasso));
		await FotoPresa(VisualDe(_eu), Parado, "9-ruivo-sobrancelha-da-arte");
	}

	/// <summary>O GRISALHO NAO PINTA A SOBRANCELHA (V17): o mesmo boneco do palco, agora com o pacote do meu corpo aos 51, parado.</summary>
	private async Tarefa ASobrancelhaGrisalha()
	{
		(Sobrancelha? parado, _, Armacao? armada) = await SobrancelhaNoPalco("(grisalha)", noPassoTambem: false);
		Regua("V17", NaArte(parado, armada, Traco, FolgaDoPalco), $"armada {armada}; " + Detalhe(parado, Traco));
		await FotoPresa(VisualDe(_eu), Parado, "11-grisalho-sobrancelha-da-arte");
	}

	/// <summary>
	/// A GUARDA DA ARTE: o modo 0 armado (com a mascara da folha, que o modo 0 nao le), nenhum pixel da cara muda entre a foto com o efeito
	/// e sem ele, o traco da folha esta no lugar e escuro (<see cref="CaraNoLugar"/>) e, na foto COM o efeito, cada pixel dele e o TOM DA
	/// ARTE escrito a mao (<see cref="ArteDoTraco"/>) -- a sobrancelha que se ve e a do desenho, e nao so "igual nas duas fotos".
	/// </summary>
	private static bool NaArte(Sobrancelha? m, Armacao? armada, Px[] traco, int folga) =>
		m != null && armada is { Modo: 0, MascaraDaFolha: true } && m.Mudaram.Count == 0 && CaraNoLugar(m, traco)
		&& FolhasDoMolde.Contains(m.Folha) && traco.All(p => !Longe(m.Com[p], ArteDoTraco, folga));

	/// <summary>(2026-12-23, o pedido 481) O TOM DA ARTE NO TRACO, A MAO: (41, 41, 41) nas seis folhas do molde e nas tres do musculoso.</summary>
	private static readonly Color ArteDoTraco = Color.Color8(41, 41, 41);

	/// <summary>
	/// As folgas de cor, em 255: 2 no palco isolado, que nao tem luz, e 12 no mundo (a V25), onde o meio-dia escurece a arte em 14% e o traco
	/// chega a tela em (35, 35, 35). O que a guarda separa fica longe disso: o dourado (173, 91, 41) do SSJ, o grisalho (165) e o ruivo da ficha.
	/// </summary>
	private const int FolgaDoPalco = 2, FolgaDoMundo = 12;

	/// <summary>
	/// O SAIYAJIN FORJADO POSTO EM SSJ, EM SSJ3, NO LENDARIO E DE VOLTA A BASE PELO SERVIDOR (`PalcoVelhice_Forma`, o `EntrarNaForma` de
	/// producao): o anuncio vai a zona e o cliente veste a forma no boneco alheio. Medido NO MUNDO, no boneco dele: o que esta armado no
	/// material (a cor e o modo) e a diferenca na tela -- a luz do dia nao e neutra, e por isso a cor exata e cobrada pelo uniform e o lugar
	/// pela diferenca.
	/// </summary>
	private async Tarefa OSaiyajinTransformado(GameServer srv)
	{
		const float T = ZoneCollision.TileSize;
		// (2026-12-23, o pedido 482) do lado esquerdo: desde o 481 o posto de viagem fica ao lado do guia, em cima da cabeca de quem posa a direita
		int sai = srv.PalcoVelhice_Forjar(_eu, new Vec2(-3 * T, 0), "Kakarotto", "Saiyan", Jovem, Penteado, null);
		bool nasceu = sai != 0 && await Ate(() => VisualDe(sai) is { TemCabeloDeTeste: true } && MarcaNoFio(sai) != null, 10);
		if (!Montagem("(ssj) o Saiyajin de 18 nasceu a esquerda, com cabelo, e o pacote de aparencia dele chegou", nasceu, $"id {sai}; cabelo {Cabelo(sai)}"))
		{
			srv.PalcoVelhice_Limpar();
			return;
		}
		try
		{
			// ---- V18, V19: o Super Saiyajin ----
			bool ssj = srv.PalcoVelhice_Forma(sai, "ssj1")
					   && await Ate(() => VisualDe(sai)?.CabeloDeTeste.EndsWith(CabeloSsj, StringComparison.Ordinal) == true, 5);
			bool claro = await CeuClaro(srv);
			if (!Montagem("(ssj) o servidor o pos em Super Saiyajin, o boneco dele vestiu o `Goku_SSj` e o ceu esta claro", ssj && claro,
						  $"cabelo {Cabelo(sai)}; noite {Iluminacao.ForcaDaNoite():0.00}") || VisualDe(sai) is not { } vis)
				return;
			await Segundos(1.0);
			string armada = Armada(vis);
			// (2026-12-20, o pedido 477) Somente o SSJ comum muda aqui. Blue e Lendario usam a referencia original.
			bool dourada = Armou(vis) is { Modo: 1, MascaraDaFolha: true } s && Perto(s.Cor, DouradoDaArte);
			Sobrancelha? parado = await MedirSobrancelha(vis, Parado, noPalco: false);
			Regua("V18", dourada && parado != null && parado.Mudaram.SetEquals(TracoEmSsj) && CaraNoLugar(parado, TracoEmSsj),
				  $"armada {armada}; " + Detalhe(parado, TracoEmSsj));
			await FotoPresa(vis, Parado, "12-ssj-sobrancelha-parado");
			Sobrancelha? passo = await MedirSobrancelha(vis, NoPasso, noPalco: false);
			Regua("V19", dourada && passo != null && passo.Mudaram.SetEquals(TracoNoPassoEmSsj) && CaraNoLugar(passo, TracoNoPassoEmSsj),
				  $"armada {armada}; " + Detalhe(passo, TracoNoPassoEmSsj));
			await FotoPresa(vis, NoPasso, "13-ssj-sobrancelha-no-passo");

			// ---- V20: o Super Saiyajin 3 ----
			bool ssj3 = srv.PalcoVelhice_Forma(sai, "ssj3")
						&& await Ate(() => VisualDe(sai)?.CabeloDeTeste.EndsWith(CabeloSsj3, StringComparison.Ordinal) == true, 5);
			claro = await CeuClaro(srv);
			if (!Montagem("(ssj3) o servidor o pos em Super Saiyajin 3, o boneco dele vestiu o `Goku_SSj3` e o ceu esta claro", ssj3 && claro,
						  $"cabelo {Cabelo(sai)}; noite {Iluminacao.ForcaDaNoite():0.00}") || VisualDe(sai) is not { } vis3)
				return;
			await Segundos(1.0);
			bool pele = Armou(vis3) is { Modo: 2, MascaraDaFolha: true };
			Sobrancelha? parado3 = await MedirSobrancelha(vis3, Parado, noPalco: false);
			// A PELE DE CIMA, lida no (18,10): a franja do SSJ3 cobre o (13,10), que na folha tem o mesmo tom. (O olho fechado esta na V27.)
			bool comoAPele = parado3 != null && TracoEmSsj.All(p => !Longe(parado3.Com[p], parado3.Com[Testa], 8));
			Regua("V20", pele && parado3 != null && parado3.Mudaram.SetEquals(TracoEmSsj) && CaraNoLugar(parado3, TracoEmSsj) && comoAPele,
				  $"armada {Armada(vis3)}; {Detalhe(parado3, TracoEmSsj)}; a pele de cima {Testa}=" + (parado3 == null ? "-" : Rgb8(parado3.Com[Testa])));
			await FotoPresa(vis3, Parado, "14-ssj3-sem-sobrancelha");

			// ---- V23, V24: o Lendario -- o corpo musculoso no lugar do de baixo ----
			await OLendario(srv, sai);

			// ---- V25: de volta a base ----
			bool deVolta = srv.PalcoVelhice_Forma(sai, Jandirus.Core.Forms.Catalogo.IdBase)
						   && await Ate(() => VisualDe(sai) is { CorpoDaFormaDeTeste: false } v
											  && v.CabeloDeTeste.EndsWith($"/Hair_{Penteado}.tres", StringComparison.Ordinal), 5);
			claro = await CeuClaro(srv);
			if (!Montagem("(base) o servidor o devolveu a base, o boneco dele tirou o corpo da forma e vestiu o penteado, e o ceu esta claro",
						  deVolta && claro, $"cabelo {Cabelo(sai)}; noite {Iluminacao.ForcaDaNoite():0.00}") || VisualDe(sai) is not { } visB)
				return;
			await Segundos(1.0);
			Armacao? armadaB = Armou(visB);
			Sobrancelha? paradoB = await MedirSobrancelha(visB, Parado, noPalco: false);
			Regua("V25", NaArte(paradoB, armadaB, Traco, FolgaDoMundo) && paradoB!.Forma == "-", $"armada {armadaB}; " + Detalhe(paradoB, Traco));
			await FotoPresa(visB, Parado, "17-de-volta-a-base-sobrancelha-da-arte");
		}
		finally
		{
			srv.PalcoVelhice_Limpar();
			await Segundos(0.5);
		}
	}

	/// <summary>
	/// O LENDARIO (o `primal_legendary`: o corpo MUSCULOSO, o `Goku_SSj` em matiz verde, as coladas da linha). As duas camadas de corpo armam a
	/// mesma cor -- a do cabelo, pela conta do shader refeita aqui (<see cref="NaMatiz"/>) --, e a sobrancelha que se ve e a da folha musculosa.
	/// (2026-12-23, o pedido 481) O MUSCULOSO NOVO E UM CORPO INTEIRO: o de baixo se apaga, e ele tem a parada e o andar dele, com o traco nos
	/// mesmos pontos. Medido parado (V23) e no passo (V24), e o `Forma` da medida e cobrado nos dois: o musculoso segue a pose do corpo.
	/// </summary>
	private async Tarefa OLendario(GameServer srv, int sai)
	{
		bool lendario = srv.PalcoVelhice_Forma(sai, "primal_legendary")
						&& await Ate(() => VisualDe(sai) is { } v && FolhasDoMusculoso.Contains(IdDaFolha(Camada(v, "corpodaforma")))
										   && v.CabeloDeTeste.EndsWith(CabeloSsj, StringComparison.Ordinal), 5);
		bool claro = await CeuClaro(srv);
		if (!Montagem("(lendario) o servidor o pos no Legendary, o boneco dele vestiu o corpo musculoso e o `Goku_SSj`, e o ceu esta claro",
					  lendario && claro, $"corpo da forma '{VisualDe(sai)?.FolhaDoCorpoDaFormaDeTeste}'; cabelo {Cabelo(sai)}; "
					  + $"noite {Iluminacao.ForcaDaNoite():0.00}") || VisualDe(sai) is not { } vis)
			return;
		await Segundos(1.0);
		Armacao? doCorpo = Armou(vis), daForma = Armou(vis, "corpodaforma");
		Vector3? esperada = vis.TintaDoCabeloDeTeste is { Modo: 1 } t ? NaMatiz(t.Tinta) : null;
		bool verde = esperada is { } e && doCorpo is { Modo: 1, MascaraDaFolha: true } c && Perto(c.Cor, e)
					 && daForma is { Modo: 1, MascaraDaFolha: true } f && Perto(f.Cor, e);
		string armada = $"cabelo {Cabelo(vis)}; o corpo {doCorpo}; o musculoso {daForma}";
		Sobrancelha? parado = await MedirSobrancelha(vis, Parado, noPalco: false);
		Regua("V23", verde && parado != null && parado.Mudaram.SetEquals(TracoEmSsj) && CaraNoLugar(parado, TracoEmSsj)
					 && parado.Forma == Parado.ToString() && FolhasDoMusculoso.Contains(parado.Folha),
			  $"{armada}; " + Detalhe(parado, TracoEmSsj));
		await FotoPresa(vis, Parado, "15-lendario-sobrancelha-parado");
		Sobrancelha? passo = await MedirSobrancelha(vis, NoPasso, noPalco: false);
		Regua("V24", verde && passo != null && passo.Mudaram.SetEquals(TracoNoPassoEmSsj) && CaraNoLugar(passo, TracoNoPassoEmSsj)
					 && passo.Forma == NoPasso.ToString() && FolhasDoMusculoso.Contains(passo.Folha),
			  $"{armada}; " + Detalhe(passo, TracoNoPassoEmSsj));
		await FotoPresa(vis, NoPasso, "16-lendario-sobrancelha-no-passo");
	}

	/// <summary>A cor que a tinta em MATIZ da ao dourado da arte de Super Saiyajin: a conta do shader -- a tinta x (luminancia x 2), presa em 1.</summary>
	private static Vector3 NaMatiz(Vector3 tinta) =>
		(tinta * (DouradoDaArte.Dot(new Vector3(0.299f, 0.587f, 0.114f)) * 2f)).Clamp(Vector3.Zero, Vector3.One);

	/// <summary>
	/// A SOBRANCELHA NA MATIZ E NA SOMA (V22), no palco e sem servidor: um Saiyajin vestido a mao, posto pela porta do cliente
	/// (`VestirCabeloDaForma`) no Blue, que tinge a arte dourada em MATIZ (a conta do shader refeita aqui: <see cref="NaMatiz"/>), e depois no
	/// SSG, que SOMA a tinta dele no penteado preto (a arte do `Goku` e 1, 1, 1: <see cref="ArteDoGoku"/>). A cor e cobrada no uniform E NA FOTO
	/// (<see cref="Certa"/>): no palco nao ha luz, e o traco sai na cor esperada -- o do Blue sem as pontas, que a franja do `Goku_SSj` cobre; o
	/// do SSG inteiro (o `Goku` nao desce ate ele).
	/// </summary>
	private async Tarefas.Task<(bool Certa, string Detalhe)> ASobrancelhaNaMatizENaSoma()
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return (false, "(montagem) sem o palco isolado ou o catalogo");
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, new Appearance { Cabelo = Penteado }, "Saiyan", "Male");
			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("blue"));
			if (vis.TintaDoCabeloDeTeste is not { Modo: 1 } t || !vis.CabeloDeTeste.EndsWith(CabeloSsj, StringComparison.Ordinal))
				return (false, $"(montagem) o Blue nao vestiu o `Goku_SSj` em matiz: {Cabelo(vis)}");
			Vector3 naMatiz = NaMatiz(t.Tinta);
			Sobrancelha? doBlue = await MedirSobrancelha(vis, Parado, noPalco: true);
			bool matiz = Armou(vis) is { Modo: 1, MascaraDaFolha: true } s && Perto(s.Cor, naMatiz) && Certa(doBlue, TracoEmSsj, naMatiz);
			string blue = $"Blue: cabelo {Cabelo(vis)}; armada {Armada(vis)}; esperada {De255(naMatiz)}; " + Detalhe(doBlue, TracoEmSsj);

			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("ssg"));
			if (vis.TintaDoCabeloDeTeste is not { Modo: 0 } t2 || !vis.CabeloDeTeste.EndsWith($"/Hair_{Penteado}.tres", StringComparison.Ordinal))
				return (false, $"{blue} | (montagem) o SSG nao tingiu o `Hair_{Penteado}` em soma: {Cabelo(vis)}");
			Vector3 naSoma = (ArteDoGoku + t2.Tinta).Clamp(Vector3.Zero, Vector3.One);
			Sobrancelha? doSsg = await MedirSobrancelha(vis, Parado, noPalco: true);
			bool soma = Armou(vis) is { Modo: 1, MascaraDaFolha: true } s2 && Perto(s2.Cor, naSoma) && Certa(doSsg, Traco, naSoma);
			return (matiz && soma, $"{blue} | SSG: cabelo {Cabelo(vis)}; armada {Armada(vis)}; esperada {De255(naSoma)}; " + Detalhe(doSsg, Traco));
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	/// <summary>
	/// A FICHA TROCADA DENTRO DA FORMA E A PELAGEM SEM MASCARA (V26), no palco: o Saiyajin JOVEM de pele clara, vestido a mao e posto no
	/// Lendario pela porta do cliente (`CorpoDaForma` e `VestirCabeloDaForma`, a ordem do `World.VestirAFormaSemCena`), recebe a ficha do adulto
	/// moreno (o `Vestir` de novo, sem forma nova): as duas folhas trocam -- e as duas mascaras armadas tem de ser as das folhas NOVAS.
	/// (2026-12-23, o pedido 481) O JOVEM ENTRA porque as tres peles agora dividem o desenho e a mascara: trocando so a pele, a mascara velha
	/// serviria na folha nova, e a regua nao veria a ficha que nao repinta. O desenho do jovem e outro (o traco na linha 16).
	/// Depois o SSJ4: a pelagem (`SSj4_Body`) nao tem mascara, e o material dela fica no modo 0.
	/// </summary>
	private async Tarefas.Task<(bool Certa, string Detalhe)> APeleTrocadaNaForma()
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return (false, "(montagem) sem o palco isolado ou o catalogo");
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			Jandirus.Core.Forms.FormaDef? lendario = Jandirus.Core.Forms.Catalogo.Def("primal_legendary"), ssj4 = Jandirus.Core.Forms.Catalogo.Def("ssj4");
			string Folhas() => $"{IdDaFolha(Camada(vis, "corpo"))} e {IdDaFolha(Camada(vis, "corpodaforma"))}";
			bool AsDuas() => Armou(vis) is { Modo: 1, MascaraDaFolha: true } && Armou(vis, "corpodaforma") is { Modo: 1, MascaraDaFolha: true };
			vis.Vestir(cat, new Appearance { Cabelo = Penteado, Corpo = 0, Jovem480 = true }, "Saiyan", "Male");
			vis.CorpoDaForma(lendario);
			vis.VestirCabeloDaForma(lendario);
			string antes = Folhas();
			bool noJovem = AsDuas();
			vis.Vestir(cat, new Appearance { Cabelo = Penteado, Corpo = 1 }, "Saiyan", "Male");
			string depois = Folhas();
			bool trocou = antes == "J41 e JMusculo" && noJovem && depois == "A43 e AMusculo43" && AsDuas();
			string pele = $"as folhas '{antes}' (as mascaras delas: {noJovem}) -> '{depois}'; o corpo {Armou(vis)}; o musculoso {Armou(vis, "corpodaforma")}";

			vis.CorpoDaForma(ssj4);
			vis.VestirCabeloDaForma(ssj4);
			string pelagem = vis.FolhaDoCorpoDaFormaDeTeste;
			Armacao? daPelagem = Armou(vis, "corpodaforma");
			bool semMascara = pelagem.EndsWith("/SSj4_Body.tres", StringComparison.Ordinal) && daPelagem is { Modo: 0, MascaraDaFolha: false };
			return (trocou && semMascara, $"{pele} | a pelagem '{pelagem.Split('/')[^1]}' {daPelagem}");
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	/// <summary>
	/// O CARECA NA FORMA (V27), no palco: um Saiyajin vestido a mao SEM CABELO e posto pela porta do cliente (`VestirCabeloDaForma`) no SSJ3
	/// -- o modo 2 armado sem camada de cabelo nenhuma, e na foto os quatro pixels do traco mudam e saem, cada um, como o pixel de cima (a pele
	/// da testa, sem franja nenhuma na frente) -- e depois no SSJ: sem cabelo de onde tirar a cor, a arte (<see cref="NaArte"/>).
	/// (2026-12-23, o pedido 481) No SSJ3 tambem MEDITANDO, o olho fechado que o desenho novo tem: a sobrancelha sai, e a palpebra, logo abaixo
	/// dela, fica -- o que a V20 cobrava do quadro fechado do piscar.
	/// </summary>
	private async Tarefas.Task<(bool Certa, string Detalhe)> OCarecaNaForma()
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return (false, "(montagem) sem o palco isolado ou o catalogo");
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, new Appearance { Cabelo = "Bald" }, "Saiyan", "Male");
			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("ssj3"));
			if (vis.TemCabeloDeTeste) return (false, $"(montagem) o careca vestiu cabelo: {Cabelo(vis)}");
			Armacao? noSsj3 = Armou(vis);
			Sobrancelha? parado = await MedirSobrancelha(vis, Parado, noPalco: true), sentado = await MedirSobrancelha(vis, Meditando, noPalco: true);
			static bool SemSobrancelha(Sobrancelha? m) => m != null && m.Mudaram.SetEquals(Traco) && CaraNoLugar(m, Traco)
														  && Traco.All(p => !Longe(m.Com[p], m.Com[Acima(p)], FolgaDoPalco));
			static string PeleDeCima(Sobrancelha? m) => m == null ? "-" : string.Join(" ", Traco.Select(p => $"{p}={Rgb8(m.Com[Acima(p)])}"));
			bool pele = noSsj3 is { Modo: 2, MascaraDaFolha: true } && SemSobrancelha(parado) && SemSobrancelha(sentado);
			string ssj3 = $"SSJ3: armada {noSsj3}; parado: {Detalhe(parado, Traco)}; a pele de cima {PeleDeCima(parado)}; "
						  + $"meditando: {Detalhe(sentado, Traco)}; a pele de cima {PeleDeCima(sentado)}";

			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("ssj1"));
			Armacao? noSsj = Armou(vis);
			Sobrancelha? arte = await MedirSobrancelha(vis, Parado, noPalco: true);
			return (pele && NaArte(arte, noSsj, Traco, FolgaDoPalco), $"{ssj3} | SSJ: armada {noSsj}; {Detalhe(arte, Traco)}");
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	/// <summary>
	/// A FOTO DO CORPO LEVA A SOBRANCELHA (V29), no palco: o `Fotografar` (a miragem simples do Zanzoken) copia cada camada num material
	/// novo, e a copia do corpo desenha a MESMA folha -- a sobrancelha armada no original (o modo, a cor e a mascara) tem de ir junto, ou a
	/// miragem de um Super Saiyajin sai com a sobrancelha escura da arte. Um Saiyajin em SSJ, vestido a mao.
	/// </summary>
	private async Tarefas.Task<(bool Certa, string Detalhe)> ASobrancelhaNaFoto()
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return (false, "(montagem) sem o palco isolado ou o catalogo");
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		Node2D? foto = null;
		try
		{
			vis.Vestir(cat, new Appearance { Cabelo = Penteado }, "Saiyan", "Male");
			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("ssj1"));
			if (vis.CamadasDeTeste().FirstOrDefault(c => c.Nome == "corpo").Sprite is not { Material: ShaderMaterial original } doCorpo)
				return (false, "(montagem) o boneco nao tem a camada do corpo com material");
			foto = vis.Fotografar();
			int ordem = doCorpo.GetMeta("ordem", -1).AsInt32();
			ShaderMaterial? copia = foto.GetChildren().OfType<Sprite2D>()
				.FirstOrDefault(q => q.GetMeta("ordem", -2).AsInt32() == ordem)?.Material as ShaderMaterial;
			string Uniformes(ShaderMaterial? m) => m == null ? "sem material" : $"modo {m.GetShaderParameter("sobrancelha_modo").AsInt32()} "
				+ $"{De255(m.GetShaderParameter("sobrancelha_cor").AsVector3())} mascara {(Mascara(m) is { } t ? $"#{t.GetInstanceId()}" : "nenhuma")}";
			bool igual = copia != null && copia.GetShaderParameter("sobrancelha_modo").AsInt32() == original.GetShaderParameter("sobrancelha_modo").AsInt32()
						 && copia.GetShaderParameter("sobrancelha_cor").AsVector3() == original.GetShaderParameter("sobrancelha_cor").AsVector3()
						 && Mascara(copia) is { } a && Mascara(original) is { } b && a.GetInstanceId() == b.GetInstanceId();
			return (Armou(vis) is { Modo: 1, MascaraDaFolha: true } && igual,
					$"armada {Armada(vis)}; o original {Uniformes(original)}; a copia {Uniformes(copia)}");
		}
		finally
		{
			foto?.Free();
			corpo.QueueFree();
			await DesenhadosNoPalco(1);
		}
	}

	/// <summary>
	/// (2026-12-20, o pedido 477) V30: a paleta nova do SSJ vale mesmo no velho. O pleno conserva a regra
	/// anterior de soma e a base recebe o grisalho de antes, sem herdar a paleta da forma.
	/// </summary>
	private async Tarefas.Task<(bool Certa, string Detalhe)> OVelhoNaFormaQueTrocaOCabelo()
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return (false, "(montagem) sem o palco isolado ou o catalogo");
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, new Appearance { Cabelo = Penteado, CabeloDeVelho = true }, "Saiyan", "Male");
			bool naBase = vis.TintaDoCabeloDeTeste is { Modo: 0 } b && Perto(b.Tinta, GrisalhoDoGoku);
			string antes = Cabelo(vis);
			vis.VestirCabeloDaForma(Jandirus.Core.Forms.Catalogo.Def("ssj1"));
			bool naForma = vis.CabeloDeTeste.EndsWith(CabeloSsj, StringComparison.Ordinal)
						   && vis.TintaDoCabeloDeTeste is { Modo: 0 } f && Perto(f.Tinta, Vector3.Zero)
						   && Armou(vis) is { Modo: 1, MascaraDaFolha: true } ssj && Perto(ssj.Cor, DouradoDaArte);
			string comum = Cabelo(vis);
			vis.VestirCabeloComDominio(Jandirus.Core.Forms.Catalogo.Def("ssj1"), true);
			bool pleno = vis.TintaDoCabeloDeTeste is { Modo: 0 } g && Perto(g.Tinta, Cinza);
			string fp = Cabelo(vis);
			vis.VestirCabeloDaForma(null);
			bool voltou = vis.TintaDoCabeloDeTeste is { Modo: 0 } h && Perto(h.Tinta, GrisalhoDoGoku);
			return (naBase && naForma && pleno && voltou, $"base {antes}, SSJ {comum}, pleno {fp}, volta {Cabelo(vis)}");
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	private static Texture2D? Mascara(ShaderMaterial m) => m.GetShaderParameter("sobrancelha_mascara").AsGodotObject() as Texture2D;

	/// <summary>
	/// O GRISALHO NA ARTE CLARA (V28): a tinta do velho e o que FALTA a arte ao cinza (165), e nao o cinza somado. No palco, o Humano velho
	/// de `Hair_Roxas` (o tom dominante da arte e 95, 95, 95) arma (70, 70, 70) e o de `Hair_Raphtalia` (169, 170, 169: ja passa do cinza)
	/// nao arma nada; na foto, o tom dominante do Roxas -- os pixels que no jovem sao 95 -- vira 165 (com a soma inteira seria 255, branco)
	/// e a Raphtalia velha e, pixel a pixel, a jovem. No mundo, um Humano de 60 forjado de `Hair_Roxas` chega na mesma tinta pelo fio.
	/// </summary>
	private async Tarefa OGrisalhoNaArteClara(GameServer srv)
	{
		Appearance Velho(string cabelo) => new() { Cabelo = cabelo, CabeloDeVelho = true };
		(Vector3 Tinta, int Modo)? roxas = await TintaDoBoneco(Velho("Roxas"), "Human"), raph = await TintaDoBoneco(Velho("Raphtalia"), "Human");
		bool tintas = roxas is { Modo: 0 } a && Perto(a.Tinta, GrisalhoDoRoxas) && raph is { Modo: 0 } b && Perto(b.Tinta, Vector3.Zero);
		Foto? roxasVelho = await FotografarNoPalco(Velho("Roxas"), "Human", "Male");
		Foto? roxasJovem = await FotografarNoPalco(new Appearance { Cabelo = "Roxas" }, "Human", "Male");
		Foto? raphVelha = await FotografarNoPalco(Velho("Raphtalia"), "Human", "Male");
		Foto? raphJovem = await FotografarNoPalco(new Appearance { Cabelo = "Raphtalia" }, "Human", "Male");
		string fotos;
		bool naFoto = false;
		if (roxasVelho != null && roxasJovem != null && raphVelha != null && raphJovem != null)
		{
			int cinza = Contar(roxasVelho, Cinza), branco = Contar(roxasVelho, Vector3.One), arteJovem = Contar(roxasJovem, ArteDoRoxas);
			Comparacao raphIgual = Comparar(raphVelha, raphJovem);
			naFoto = cinza >= MinimoDoCabelo && cinza * 10 >= arteJovem * 9 && branco < cinza
					 && raphIgual.Desenho >= MinimoDesenhado && raphIgual.Diferentes == 0;
			fotos = $"Roxas: px (95) no jovem {arteJovem}, px (165) no velho {cinza}, px (255) no velho {branco}; Raphtalia velha contra a jovem: {raphIgual}";
		}
		else fotos = "faltou foto do palco isolado";

		const float T = ZoneCollision.TileSize;
		int id = srv.PalcoVelhice_Forjar(_eu, new Vec2(3 * T, 0), "Roxas", "Human", AlheioVelho, "Roxas", null);
		bool noMundo = id != 0 && await Ate(() => MarcaNoFio(id) == true && TintaE(VisualDe(id), GrisalhoDoRoxas), PrazoDoCabelo);
		try
		{
			Regua("V28", tintas && naFoto && noMundo,
				  $"palco: Roxas {Texto(roxas)}, Raphtalia {Texto(raph)}; {fotos}; no mundo (id {id}): marca {MarcaNoFio(id)}, cabelo {Cabelo(id)}");
			if (noMundo)
			{
				await Segundos(0.8);
				await FotoDoDono("18-roxas-grisalho");
			}
		}
		finally
		{
			srv.PalcoVelhice_Limpar();
			await Segundos(0.5);
		}
	}

	/// <summary>
	/// A SOBRANCELHA DO MEU BONECO NO PALCO ISOLADO: vestido com a ultima aparencia que o fio trouxe do meu corpo, VIVO (o relogio anda, pra o
	/// quadro preso valer), parado e, se pedido, no passo, e o que o material do corpo dele arma. Sem luz: a cor da tela e a do shader.
	/// A guarda cobra tambem a parada de um quadro so (2026-12-23, o pedido 481): se o piscar voltar, o olho fechado precisa de regua de novo.
	/// </summary>
	private async Tarefas.Task<(Sobrancelha? DePe, Sobrancelha? Andando, Armacao? Armada)> SobrancelhaNoPalco(string fase, bool noPassoTambem)
	{
		if (!_looks.TryGetValue(_eu, out var l) || _raizDoPalco == null || VistosDeGente.Catalogo is not { } cat)
		{
			Montagem($"{fase} o pacote de aparencia do meu corpo chegou e o palco isolado esta de pe", false, "sem pacote, palco ou catalogo");
			return (null, null, null);
		}
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, l.Ap, l.Raca, l.Genero);
			AnimatedSprite2D? doCorpo = Camada(vis, "corpo");
			string folha = IdDaFolha(doCorpo);
			int quadros = doCorpo?.SpriteFrames?.GetFrameCount(Parado.Animacao) ?? 0;
			if (!Montagem($"{fase} o boneco do palco veste uma folha nova do molde (os pixels da sobrancelha escritos aqui sao dela), que nao pisca",
						  FolhasDoMolde.Contains(folha) && quadros == 1, $"folha '{folha}', {quadros} quadro(s) na parada"))
				return (null, null, null);
			Sobrancelha? dePe = await MedirSobrancelha(vis, Parado, noPalco: true);
			Sobrancelha? andando = noPassoTambem ? await MedirSobrancelha(vis, NoPasso, noPalco: true) : null;
			return (dePe, andando, Armou(vis));
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	/// <summary>
	/// A SOBRANCELHA DE UM BONECO NUM QUADRO DO SUL, por diferenca: o corpo preso no instante pedido (<see cref="Prender"/>) e tres pares de fotos
	/// com o efeito e sem ele (`ApagarSobrancelhaDeTeste`). Um pixel da cara MUDOU se mudou (mais de 12 num canal) em ao menos dois dos tres
	/// pares: os raios do SSJ3 piscam por cima do corpo, e um par sozinho os contaria. No palco isolado ou no mundo.
	/// AS COLADAS DA FORMA SAEM DA FOTO enquanto se mede (a fagulha e a ameaca do Lendario: efeitos por cima do corpo, no relogio proprio,
	/// que trocariam de quadro entre a foto com o efeito e a sem ele) e voltam no fim; as fotos pro dono as tem.
	/// Nula se o corpo a vista nao ficou no quadro pedido, ou se a cara nao coube na foto.
	/// </summary>
	private async Tarefas.Task<Sobrancelha?> MedirSobrancelha(CharacterVisual vis, Instante quando, bool noPalco)
	{
		List<AnimatedSprite2D> coladas = [];
		try
		{
			Prender(vis, quando);
			await Desenhar(noPalco, 3);
			foreach ((string nome, AnimatedSprite2D s) in vis.CamadasDeTeste())
				if (nome.StartsWith("colada", StringComparison.Ordinal) && s.Visible)
				{
					s.Visible = false;
					coladas.Add(s);
				}
			// (2026-12-23, o pedido 481) O CORPO A VISTA: com o musculoso novo por cima, o de baixo se apaga e nao troca mais de quadro
			AnimatedSprite2D? daForma = Camada(vis, "corpodaforma");
			if ((daForma is { Visible: true } ? daForma : Camada(vis, "corpo")) is not { Visible: true } corpo
				|| corpo.Animation.ToString() != quando.Animacao || corpo.Frame != quando.Quadro)
				return null;
			string forma = daForma is { } f ? $"{f.Animation}:{f.Frame}" : "-";
			var vezes = new Dictionary<Px, int>();
			Dictionary<Px, Color> com = [], sem = [];
			for (int par = 0; par < 3; par++)
			{
				com = await LerACara(corpo, noPalco);
				vis.ApagarSobrancelhaDeTeste(true);
				sem = await LerACara(corpo, noPalco);
				vis.ApagarSobrancelhaDeTeste(false);
				foreach (Px p in Cara)
					if (com.TryGetValue(p, out Color a) && sem.TryGetValue(p, out Color b) && Longe(a, b, 12)) vezes[p] = vezes.GetValueOrDefault(p) + 1;
			}
			if (com.Count != Cara.Length || sem.Count != Cara.Length) return null;
			return new Sobrancelha([.. vezes.Where(kv => kv.Value >= 2).Select(kv => kv.Key)], com, sem, PoseDoBoneco(vis), forma, IdDaFolha(corpo));
		}
		finally
		{
			vis.ApagarSobrancelhaDeTeste(false);
			Soltar(vis, quando);
			foreach (AnimatedSprite2D s in coladas)
				if (IsInstanceValid(s)) s.Visible = true;
		}
	}

	/// <summary>A cor de cada pixel da cara na foto: o centro do pixel do quadro levado a tela pela transformacao da camada (toda camada e `Centered`).</summary>
	private async Tarefas.Task<Dictionary<Px, Color>> LerACara(AnimatedSprite2D corpo, bool noPalco)
	{
		await Desenhar(noPalco, 3);
		var cara = new Dictionary<Px, Color>();
		Image? img = (noPalco ? _palco?.GetTexture() : GetViewport()?.GetTexture())?.GetImage();
		if (img == null || img.IsEmpty() || corpo.SpriteFrames?.GetFrameTexture(corpo.Animation, corpo.Frame) is not { } quadro) return cara;
		Vector2 tam = quadro.GetSize();
		Transform2D xf = corpo.GetGlobalTransformWithCanvas();
		foreach (Px p in Cara)
		{
			Vector2 tela = xf * (corpo.Offset + new Vector2(p.X + 0.5f - tam.X / 2, p.Y + 0.5f - tam.Y / 2));
			int x = (int)tela.X, y = (int)tela.Y;
			if (x >= 0 && y >= 0 && x < img.GetWidth() && y < img.GetHeight()) cara[p] = img.GetPixel(x, y);
		}
		return cara;
	}

	private Tarefa Desenhar(bool noPalco, int n) => noPalco ? DesenhadosNoPalco(n) : Desenhados(n);

	/// <summary>
	/// PRENDE O CORPO NUM INSTANTE, virado pro sul: a pose, o andar e o quadro (`QuadroDoCorpoPresoDeTeste`). O corpo alheio so volta a ouvir o
	/// servidor quando ele muda de rumo ou de passo, e o forjado nao anda; o <see cref="Soltar"/> o devolve a parada.
	/// </summary>
	private static void Prender(CharacterVisual vis, Instante quando)
	{
		if (quando == Meditando) vis.SetPose(Jandirus.Net.Protocol.Pose.Meditando);
		vis.SetMotion(Facing.South, quando == NoPasso);
		vis.QuadroDoCorpoPresoDeTeste = quando.Quadro;
	}

	private static void Soltar(CharacterVisual vis, Instante quando)
	{
		vis.QuadroDoCorpoPresoDeTeste = null;
		vis.SetMotion(Facing.South, false);
		if (quando == Meditando) vis.SetPose(Jandirus.Net.Protocol.Pose.Normal);
	}

	/// <summary>A FOTO PRO DONO com um corpo do mundo preso num instante.</summary>
	private async Tarefa FotoPresa(CharacterVisual? vis, Instante quando, string nome)
	{
		if (vis == null) { Nota($"sem a foto `dvelhice-{nome}`: o boneco nao existe"); return; }
		Prender(vis, quando);
		try { await FotoDoDono(nome); }
		finally { Soltar(vis, quando); }
	}

	/// <summary>
	/// A MEDIDA DIZ O QUE SE PEDIU: so os pixels do traco mudaram, e cada um saiu na cor dada (folga de 2 em 255: no palco nao ha luz). E a
	/// contraprova de que a cara esta onde a conta a pos (<see cref="CaraNoLugar"/>).
	/// </summary>
	private static bool Certa(Sobrancelha? m, Px[] traco, Vector3 cor) =>
		m != null && m.Mudaram.SetEquals(traco) && CaraNoLugar(m, traco)
		&& traco.All(p => !Longe(m.Com[p], new Color(cor.X, cor.Y, cor.Z), FolgaDoPalco));

	/// <summary>
	/// A CONTRAPROVA DE MONTAGEM: sem o efeito, o traco e o desenho escuro da folha e a pele entre os olhos e clara -- o corpo esta na foto,
	/// no quadro pedido, e o pixel lido e o do quadro. Corpo fora da tela, ou num quadro em que o traco esta noutra linha, reprova.
	/// </summary>
	private static bool CaraNoLugar(Sobrancelha m, Px[] traco) => traco.All(p => Luz(m.Sem[p]) < Luz(m.Sem[Pele]) - 0.2f);

	private static float Luz(Color c) => c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;

	private static bool Longe(Color a, Color b, int folga) =>
		Math.Abs(a.R8 - b.R8) > folga || Math.Abs(a.G8 - b.G8) > folga || Math.Abs(a.B8 - b.B8) > folga;

	private static string Rgb8(Color c) => $"({c.R8}, {c.G8}, {c.B8})";

	private static string Detalhe(Sobrancelha? m, Px[] traco) => m == null
		? "o corpo a vista nao ficou no quadro pedido, ou a cara nao coube na foto"
		: $"mudaram {m.Lista()} (esperado {string.Join(" ", traco)}); com o efeito {string.Join(" ", traco.Select(p => Rgb8(m.Com[p])))}; "
		  + $"sem {string.Join(" ", traco.Select(p => Rgb8(m.Sem[p])))}; pele {Rgb8(m.Sem[Pele])}; folha {m.Folha}; pose {m.Pose}";

	private static string Armada(CharacterVisual v) => Armou(v)?.ToString() ?? "sem corpo";

	/// <summary>Quantos pixels da foto tem esta cor (folga de 1 em 255).</summary>
	private static int Contar(Foto f, Vector3 cor)
	{
		int r = (int)Math.Round(cor.X * 255), g = (int)Math.Round(cor.Y * 255), b = (int)Math.Round(cor.Z * 255), n = 0;
		for (int i = 0; i + 3 < f.D.Length; i += 4)
			if (Math.Abs(f.D[i] - r) <= 1 && Math.Abs(f.D[i + 1] - g) <= 1 && Math.Abs(f.D[i + 2] - b) <= 1) n++;
		return n;
	}

	// =====================================================================
	// O MENU
	// =====================================================================
	/// <summary>Abre o menu na aba pedida e forca o redesenho (a aba so remonta com ficha nova). Nula se a pagina nao montou.</summary>
	private async Tarefas.Task<Control?> AbrirAba(string aba)
	{
		if (MenuJogo.Instancia is not { } menu) return null;
		if (!menu.Visible) menu.Abrir();
		menu.IrPara(aba);
		await Quadros(3);
		menu.ForcarRedesenho();
		await Quadros(3);
		return menu.PaginaDeTeste(aba) is { Visible: true } pg ? pg : null;
	}

	private static IEnumerable<Node> Todos(Node raiz)
	{
		yield return raiz;
		foreach (Node f in raiz.GetChildren())
			foreach (Node n in Todos(f)) yield return n;
	}

	private static T? Ancestral<T>(Node n) where T : Node
	{
		for (Node? p = n.GetParent(); p != null; p = p.GetParent())
			if (p is T t) return t;
		return null;
	}

	/// <summary>Os rotulos das linhas rotulo/valor visiveis da pagina (o metadado `linha` que o `MenuJogo.LinhaSolta` poe).</summary>
	private static List<string> LinhasDaPagina(Node pg) =>
		[.. Todos(pg).OfType<BoxContainer>().Where(b => b.IsVisibleInTree() && b.HasMeta("linha")).Select(b => b.GetMeta("linha").AsString())];

	private static BoxContainer? LinhaDaPagina(Node pg, string rotulo) =>
		Todos(pg).OfType<BoxContainer>().FirstOrDefault(b => b.IsVisibleInTree() && b.HasMeta("linha") && b.GetMeta("linha").AsString() == rotulo);

	private static List<string> PilulasDaPagina(Node pg) =>
		[.. Todos(pg).OfType<PanelContainer>().Where(p => p.IsVisibleInTree() && p.HasMeta("pilula")).Select(p => p.GetMeta("pilula").AsString())];

	private static IEnumerable<Label> Rotulos(Node raiz) => Todos(raiz).OfType<Label>().Where(l => l.IsVisibleInTree());

	// =====================================================================
	// O CABELO NO MUNDO
	// =====================================================================
	private static CharacterVisual? VisualDe(int id) => World.Instancia?.CorpoDeTeste(id)?.GetNodeOrNull<CharacterVisual>("Visual");

	private static Vector3 DeRgb(Rgb c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

	private static bool Perto(Vector3 a, Vector3 b) =>
		Math.Abs(a.X - b.X) <= FolgaDeTinta && Math.Abs(a.Y - b.Y) <= FolgaDeTinta && Math.Abs(a.Z - b.Z) <= FolgaDeTinta;

	/// <summary>O cabelo deste boneco tem esta tinta, no modo de SOMA (0) -- o da cor da ficha?</summary>
	private static bool TintaE(CharacterVisual? v, Vector3 cor) => v?.TintaDoCabeloDeTeste is { Modo: 0 } t && Perto(t.Tinta, cor);

	private static string Texto((Vector3 Tinta, int Modo)? t) =>
		t is { } x ? $"({x.Tinta.X * 255:0.#}, {x.Tinta.Y * 255:0.#}, {x.Tinta.Z * 255:0.#}) modo {x.Modo}" : "sem cabelo";

	private static string Cabelo(int id) => VisualDe(id) is { } v ? Cabelo(v) : "(sem boneco)";

	private static string Cabelo(CharacterVisual v) => $"{v.CabeloDeTeste.Split('/')[^1]} {Texto(v.TintaDoCabeloDeTeste)}";

	/// <summary>O RESTO DO BONECO: a tinta do corpo, dos olhos, de cada roupa e do rabo, e as camadas acesas -- o que o grisalho nao toca.</summary>
	private static string OResto(CharacterVisual v) =>
		$"corpo {(v.TintaDoCorpoDeTeste is { } c ? $"{c.Cor} modo {c.Modo}" : "-")}; olho {v.TintaDoOlhoDeTeste?.ToString() ?? "-"}; "
		+ $"roupa {string.Join(" ", v.TintaDaRoupaDeTeste().Select(r => $"{r.Cor}/{r.Modo}"))}; rabo {v.TintaDoRaboDeTeste?.ToString() ?? "-"}; "
		+ $"camadas {string.Join(",", v.CamadasAcesasDeTeste())}";

	// =====================================================================
	// O PALCO ISOLADO (a regua de pixel)
	// =====================================================================
	/// <summary>Uma foto do palco isolado em RGBA8, e a pose do boneco nela (a animacao e o quadro de cada camada).</summary>
	private sealed record Foto(int W, int H, byte[] D, string Pose);

	/// <summary>O que a comparacao de duas fotos leu: os pixels desenhados (fora do fundo em uma das duas) e os que diferem em algum canal.</summary>
	private readonly record struct Comparacao(int Desenho, int Diferentes)
	{
		public override string ToString() => $"{Diferentes} de {Desenho} px desenhados diferem";
	}

	/// <summary>
	/// UM PALCO PROPRIO (o molde da `--diagcorrastro`): uma `SubViewport` com mundo 2D proprio -- sem chao, sem a luz do dia -- o filtro
	/// do jogo (nearest), um fundo cinza opaco e a camera no centro, em 4x. Ali o unico que mexe no pixel e o shader das camadas.
	/// </summary>
	private void MontarOPalcoIsolado()
	{
		_palco = new SubViewport { Name = "PalcoDaVelhice", World2D = new World2D() };
		AddChild(_palco);
		// AS PROPRIEDADES DEPOIS DE ENTRAR NA ARVORE: fora de um `SubViewportContainer` o modo padrao quer dizer NUNCA
		_palco.Size = new Vector2I(192, 192);
		_palco.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		_palco.TransparentBg = false;
		_palco.Disable3D = true;
		_palco.RenderTargetClearMode = SubViewport.ClearMode.Always;
		_palco.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		_raizDoPalco = new Node2D { Name = "Palco" };
		_palco.AddChild(_raizDoPalco);
		_raizDoPalco.AddChild(new ColorRect
		{
			Name = "Fundo", Color = FundoDoPalco, Position = CentroDoPalco - new Vector2(200, 200), Size = new Vector2(400, 400), ZIndex = -100,
		});
		_palco.AddChild(new Camera2D { Name = "Camera", Position = CentroDoPalco, Zoom = new Vector2(4, 4) });
	}

	/// <summary>O boneco vestido com a ULTIMA aparencia que o fio trouxe deste corpo (a raca e o genero tambem do pacote), fotografado.</summary>
	private async Tarefas.Task<Foto?> FotoDoBoneco(int id, string fase)
	{
		if (!_looks.TryGetValue(id, out var l))
		{
			Montagem($"{fase} o pacote de aparencia do corpo {id} chegou (o boneco do palco isolado se veste com ele)", false, "nenhum pacote");
			return null;
		}
		Foto? f = await FotografarNoPalco(l.Ap, l.Raca, l.Genero);
		Montagem($"{fase} a foto do boneco no palco isolado saiu", f != null, "headless nao renderiza, ou o palco nao montou");
		return f;
	}

	/// <summary>
	/// UM BONECO NO PALCO ISOLADO: vestido, virado pro sul, PARADO (`ProcessMode.Disabled` no mesmo quadro em que nasce: o ciclo do parado
	/// e a piscada nao andam, e dois bonecos iguais dao o mesmo pixel), fotografado depois de tres quadros desenhados, e solto.
	/// </summary>
	private async Tarefas.Task<Foto?> FotografarNoPalco(Appearance ap, string raca, string genero, bool grisalhoAMao = false)
	{
		if (_palco == null || _raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return null;
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, ap, raca, genero);
			if (grisalhoAMao)
			{
				if (vis.CamadasDeTeste().FirstOrDefault(c => c.Nome == "cabelo").Sprite is not { Material: ShaderMaterial cabelo }) return null;
				cabelo.SetShaderParameter("tinta_modo", 0);
				cabelo.SetShaderParameter("tinta", GrisalhoDoGoku);
			}
			vis.SetMotion(Facing.South, false);
			corpo.ProcessMode = ProcessModeEnum.Disabled;
			await DesenhadosNoPalco(3);
			Image? img = _palco.GetTexture()?.GetImage();
			if (img == null || img.IsEmpty()) return null;
			img.Convert(Image.Format.Rgba8);
			return new Foto(img.GetWidth(), img.GetHeight(), img.GetData(), PoseDoBoneco(vis));
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	/// <summary>A tinta que o cabelo de um boneco vestido a mao recebeu (o uniform do material), sem foto.</summary>
	private async Tarefas.Task<(Vector3 Tinta, int Modo)?> TintaDoBoneco(Appearance ap, string raca)
	{
		if (_raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return null;
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, ap, raca, "Male");
			corpo.ProcessMode = ProcessModeEnum.Disabled;
			return vis.TintaDoCabeloDeTeste;
		}
		finally { corpo.QueueFree(); await DesenhadosNoPalco(1); }
	}

	private static string PoseDoBoneco(CharacterVisual vis) =>
		string.Join(" ", vis.CamadasDeTeste().Select(c => $"{c.Nome}:{(c.Sprite.IsVisibleInTree() ? "+" : "-")}{c.Sprite.Animation}#{c.Sprite.Frame}"));

	/// <summary>Duas fotos do palco, pixel a pixel e sem folga: desenhado = fora do fundo cinza em uma das duas.</summary>
	private static Comparacao Comparar(Foto a, Foto b)
	{
		if (a.D.Length != b.D.Length) return new Comparacao(0, int.MaxValue);
		byte fr = (byte)Math.Round(FundoDoPalco.R * 255), fg = (byte)Math.Round(FundoDoPalco.G * 255), fb = (byte)Math.Round(FundoDoPalco.B * 255);
		int desenho = 0, diferentes = 0;
		for (int i = 0; i + 3 < a.D.Length; i += 4)
		{
			bool fundoA = Math.Abs(a.D[i] - fr) <= 1 && Math.Abs(a.D[i + 1] - fg) <= 1 && Math.Abs(a.D[i + 2] - fb) <= 1;
			bool fundoB = Math.Abs(b.D[i] - fr) <= 1 && Math.Abs(b.D[i + 1] - fg) <= 1 && Math.Abs(b.D[i + 2] - fb) <= 1;
			if (fundoA && fundoB) continue;
			desenho++;
			if (a.D[i] != b.D[i] || a.D[i + 1] != b.D[i + 1] || a.D[i + 2] != b.D[i + 2]) diferentes++;
		}
		return new Comparacao(desenho, diferentes);
	}

	private async Tarefa DesenhadosNoPalco(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
	}

	// =====================================================================
	// AS FOTOS DO DONO E AS ESPERAS
	// =====================================================================
	/// <summary>A FOTO PRO DONO: a tela inteira, com tudo aparecendo.</summary>
	private async Tarefa FotoDoDono(string nome)
	{
		await Desenhados(3);
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { Nota($"sem a foto `dvelhice-{nome}` (headless nao renderiza)"); return; }
		img.Convert(Image.Format.Rgba8);
		string caminho = ProjectSettings.GlobalizePath($"user://dvelhice-{nome}.png");
		if (img.SavePng(caminho) != Error.Ok) { Nota($"a foto `{caminho}` nao gravou"); return; }
		_fotosGravadas.Add(nome);
		Nota($"foto pro dono: {caminho}");
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	/// <summary>Espera N quadros DESENHADOS, ate o prazo (com a janela minimizada o motor nao desenha, e a espera sem prazo nao acabaria).</summary>
	private async Tarefa Desenhados(int n, double prazo = 5)
	{
		long alvo = Engine.GetFramesDrawn() + n;
		double fim = Agora + prazo;
		while (Engine.GetFramesDrawn() < alvo && Agora < fim) await Quadros(1);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Agora + s;
		while (Agora < fim) await Quadros(1);
	}

	/// <summary>
	/// O MEIO-DIA DA ZONA E O CEU LIMPO (a espera da `RoboDaPupilaDoGrade3`): dois segundos seguidos sem clima e sem noite na tela. De novo
	/// antes de medir o Saiyajin transformado (2026-12-06, o pedido 304): o anuncio da forma pode trazer clima, e a medida da sobrancelha no
	/// mundo compara fotos da mesma luz.
	/// </summary>
	private async Tarefas.Task<bool> CeuClaro(GameServer srv)
	{
		srv.CravarMeioDiaDaVariedade(_eu);
		Iluminacao? ceu = World.Instancia!.GetNodeOrNull<Iluminacao>("Iluminacao");
		double desde = -1;
		return await Ate(() =>
		{
			if (ceu is not { TempoQueFaz.Ativo: false } || Iluminacao.ForcaDaNoite() > 0.05f) desde = -1;
			else if (desde < 0) desde = Agora;
			return desde >= 0 && Agora - desde >= 2;
		}, 30);
	}

	private async Tarefas.Task<bool> Ate(Func<bool> cond, double segundos)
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
