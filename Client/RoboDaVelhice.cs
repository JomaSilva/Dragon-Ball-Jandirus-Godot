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
///   V3.      O CORPO ALHEIO: o Humano de 60 aparece de cabelo branco e o de 30 nao.
///   V4.      O SAIYAJIN (cabelo natural, sem tinta): no auge (80) nada; aos 81, branco.
///   V5.      O HUMANO NO AUGE EXATO (50): nada (o `>` estrito, ponta a ponta), e a ficha diz "no auge".
///   V6-V9.   PASSOU DO AUGE (51): a tinta do cabelo vira o branco e o resto do boneco nao muda; a regua de PIXEL num palco isolado; o
///            `Copiar()` da aparencia; a posse do Neo Tuffle manda sobre a velhice.
///   V10-V12. A FICHA: depois do auge, no fim da vida (75), e o morto velho.
///   V13.     A JUVENTUDE das Esferas devolve a cor ruiva, o fio sem a marca e a foto do boneco de antes.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// A CONTA ESPERADA E ESCRITA AQUI, A MAO, e nao lida da producao: o branco (236, 236, 240), o cinza do Tuffle (196, 196, 204), 6 h por ano
/// e 36 min por mes, o ganho e o Ki 0,75, o poder de 0,90 no lifespan do Humano (desde 2026-12-03, o pedido 282) e os 10% do sorteio. Os
/// decimais da ficha sao formatados pela MESMA interpolacao da tela (`{0.75:0.##}`): o separador depende da cultura do processo.
///
/// O DADO DA VELHICE FICA FORCADO (0,999: ninguem morre) desde o primeiro quadro em que o servidor existe -- a conta da bancada volta de
/// cada rodada com a idade que o relogio de verdade lhe deu, e pode ja estar no fim da vida -- e o `Desmontar` devolve tudo: o dado, o
/// adianto do relogio da idade, os corpos forjados, o morto revivido e a idade de 18 com o carimbo em "agora".
///
/// AS FOTOS PRO DONO (`user://dvelhice-<n>-<nome>.png`, a tela inteira, de dia, o meu corpo no meio):
///   1-humano-antes ............. eu (Humano de 18) de cabelo RUIVO forte;
///   2-humano-cabelo-branco ..... eu aos 51, o MESMO penteado em branco, e o resto do corpo igual a foto 1;
///   3-saiyajin-antes ........... o Saiyajin de 80 a direita, cabelo PRETO (o natural);
///   4-saiyajin-cabelo-branco ... o mesmo Saiyajin aos 81, cabelo branco;
///   5-ficha-velhice ............ a aba Stats aos 51: a linha "Idade" com a fase do declinio, a linha "Velhice" e a pilula "0.75x idade";
///   6-ficha-fim-da-vida ........ a aba Stats aos 75: a linha "Fim da vida" em vermelho, com o poder 0.9x e os 10% de chance por hora;
///   7-mundo-sua-idade .......... a aba World, cartao Calendario: "18 anos e 3 meses", faz 19 em 4 h 12 min, e a nota das 6 horas;
///   8-o-outro-de-cabelo-branco . o Humano de 60 a direita de cabelo branco, o de 30 a esquerda ruivo, e eu (18) ruivo no meio.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13137 --campoteste 8 --horateste 0.5 --semfauna --diagvelhice --raca Human
///         --conta bancada_dvelhice_cn --nome Anciao
/// </summary>
public partial class RoboDaVelhice : Node
{
	private const string P = "[dvelhice] ";

	// ---- A CONTA ESPERADA, A MAO (2026-12-02, o pedido 281) ----
	/// <summary>O branco do cabelo de quem passou do auge, e o cinza do Neo Tuffle -- os do pedido, e nao as constantes da producao.</summary>
	private static readonly Vector3 Branco = new(236 / 255f, 236 / 255f, 240 / 255f), CinzaDoTuffle = new(196 / 255f, 196 / 255f, 204 / 255f);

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
		"1-humano-antes", "2-humano-cabelo-branco", "3-saiyajin-antes", "4-saiyajin-cabelo-branco", "5-ficha-velhice",
		"6-ficha-fim-da-vida", "7-mundo-sua-idade", "8-o-outro-de-cabelo-branco",
	];

	/// <summary>AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.</summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("V1", "A FICHA DO JOVEM: 'Idade' = '18 anos  ·  ainda crescendo', sem 'Velhice', sem 'Fim da vida' e sem a pilula da idade"),
		("V2", "O CARTAO DA IDADE: 'Sua idade' aos 18 e 0 meses (6 h 00 min) e 3 meses depois (4 h 12 min), e a nota das 6 horas de relogio"),
		("V3", "O CORPO ALHEIO: o Humano de 60 perto de mim aparece de cabelo branco, e o de 30 de cabelo ruivo"),
		("V4", "O SAIYAJIN (cabelo natural, sem tinta) EMBRANQUECE: aos 80 tinta nenhuma e sem a marca; aos 81, o branco e a marca"),
		("V5", "O HUMANO NO AUGE EXATO (50) NAO EMBRANQUECE: a tinta ruiva, o fio sem a marca, e a ficha diz '50 anos  ·  no auge'"),
		("V6", "O MEU CABELO EMBRANQUECE: 50 -> 51 pelo relogio, em ate 3 s a tinta (236, 236, 240) em soma e o resto do boneco igual"),
		("V7", "A FOTO DO BRANCO: o boneco da ficha que chegou e, pixel a pixel, o vestido a mao de cabelo (236, 236, 240) sem a marca"),
		("V8", "O `Copiar()` DA APARENCIA LEVA A MARCA DE VELHO (ligada e desligada), e o branco da producao e (236, 236, 240)"),
		("V9", "A POSSE MANDA: com a marca do Tuffle e a de velho o cabelo e o cinza (196, 196, 204); so com a de velho, o branco"),
		("V10", "A FICHA DEPOIS DO AUGE: '51 anos  ·  em declínio', 'Velhice' 0.75x e 0.75x, a pilula '0.75x idade' e a dica 'e idade'"),
		("V11", "A FICHA NO FIM DA VIDA (75): 'Fim da vida' = 'poder 0.9x  ·  10% de chance de morrer por hora'"),
		("V12", "A FICHA DO MORTO VELHO: 'Velhice' com 'ganho de BP 1x' e o Ki 0.75x, e sem 'Fim da vida'"),
		("V13", "A JUVENTUDE DEVOLVE A COR: de 75 a 18 pelas Esferas, a tinta ruiva, o fio sem a marca e a foto do boneco de antes"),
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
		// O MEIO-DIA DA ZONA E O CEU LIMPO (a espera da `RoboDaPupilaDoGrade3`): dois segundos seguidos sem clima e sem noite na tela
		srv.CravarMeioDiaDaVariedade(_eu);
		Iluminacao? ceu = World.Instancia!.GetNodeOrNull<Iluminacao>("Iluminacao");
		double desde = -1;
		bool claro = await Ate(() =>
		{
			if (ceu is not { TempoQueFaz.Ativo: false } || Iluminacao.ForcaDaNoite() > 0.05f) desde = -1;
			else if (desde < 0) desde = Agora;
			return desde >= 0 && Agora - desde >= 2;
		}, 30);
		if (!Montagem("o ceu esta limpo e de dia na tela ha 2 s", claro, $"noite {Iluminacao.ForcaDaNoite():0.00}")) return;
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

		var faltam = FotosDoDono.Where(f => !_fotosGravadas.Contains(f)).ToList();
		Montagem("as oito fotos pro dono foram gravadas nesta rodada", faltam.Count == 0,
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
		bool branco = escreveu && await Ate(() => VezDe(sai) > vez0 && MarcaNoFio(sai) == true && TintaE(VisualDe(sai), Branco), PrazoDoCabelo);
		double t = Agora - t0;
		Regua("V4", semTinta && marcaAntes == false && branco,
			  $"aos {AugeSaiyajin}: marca {marcaAntes}, cabelo {cabeloAntes}; aos {AugeSaiyajin + 1}: "
			  + (branco ? $"branco em {t:0.00} s" : $"NAO em {PrazoDoCabelo:0} s: marca {MarcaNoFio(sai)}, cabelo {Cabelo(sai)}"));
		await Segundos(0.8);
		await FotoDoDono("4-saiyajin-cabelo-branco");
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
		bool certo = await Ate(() => TintaE(VisualDe(velho), Branco) && TintaE(VisualDe(moco), DeRgb(Ruivo)), PrazoDoCabelo);
		Regua("V3", certo && MarcaNoFio(velho) == true && MarcaNoFio(moco) == false && TintaE(VisualDe(_eu), DeRgb(Ruivo)),
			  $"o de {AlheioVelho}: marca {MarcaNoFio(velho)}, cabelo {Cabelo(velho)}; o de {AlheioMoco}: marca {MarcaNoFio(moco)}, "
			  + $"cabelo {Cabelo(moco)}; o meu (18) {Cabelo(_eu)}");
		await Segundos(1.5);
		await FotoDoDono("8-o-outro-de-cabelo-branco");
		srv.PalcoVelhice_Limpar();
		await Segundos(0.5);
	}

	// =====================================================================
	// V8, V9 -- os bonecos vestidos a mao
	// =====================================================================
	/// <summary>
	/// A APARENCIA E O BONECO SEM O SERVIDOR. Prende o `CabeloDeVelho = CabeloDeVelho` do `Appearance.Copiar()` e o valor do
	/// `Appearance.BrancoDaVelhice` (V8), e a ORDEM dos ramos do cabelo no `CharacterVisual.BaseDaFicha`: o do Tuffle antes do de velho (V9).
	/// O controle da V9 e o mesmo boneco so com a marca de velho: o branco -- a regua sabe ver a diferenca.
	/// </summary>
	private async Tarefa OsBonecosAMao()
	{
		var marcada = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo, CabeloDeVelho = true };
		var limpa = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo };
		Rgb b = Appearance.BrancoDaVelhice;
		Regua("V8", marcada.Copiar().CabeloDeVelho && !limpa.Copiar().CabeloDeVelho && b.R == 236 && b.G == 236 && b.B == 240,
			  $"copia da marcada {marcada.Copiar().CabeloDeVelho}, da limpa {limpa.Copiar().CabeloDeVelho}; branco da producao ({b.R}, {b.G}, {b.B})");

		var posse = new Appearance { Cabelo = Penteado, CorCabelo = Ruivo, CabeloDeVelho = true, CabeloDoTuffle = true };
		(Vector3 Tinta, int Modo)? comPosse = await TintaDoBoneco(posse, "Human");
		(Vector3 Tinta, int Modo)? soVelho = await TintaDoBoneco(marcada, "Human");
		Regua("V9", comPosse is { Modo: 0 } p && Perto(p.Tinta, CinzaDoTuffle) && soVelho is { Modo: 0 } v && Perto(v.Tinta, Branco),
			  $"com as duas marcas {Texto(comPosse)}; so com a de velho {Texto(soVelho)}");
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
		bool branco = await Ate(() => VezDe(_eu) > vez1 && MarcaNoFio(_eu) == true && TintaE(VisualDe(_eu), Branco), PrazoDoCabelo);
		double t = Agora - t0;
		string restoDepois = VisualDe(_eu) is { } v2 ? OResto(v2) : "(sem boneco)";
		Regua("V6", branco && restoDepois == resto && srv.PalcoVelhice_Ficha(_eu) is { Idade: AugeHumano + 1 },
			  (branco ? $"branco em {t:0.00} s" : $"NAO em {PrazoDoCabelo:0} s: marca {MarcaNoFio(_eu)}, cabelo {Cabelo(_eu)}")
			  + $"; servidor {srv.PalcoVelhice_Ficha(_eu)}; o resto antes [{resto}]" + (restoDepois == resto ? " igual depois" : $", depois [{restoDepois}]"));

		// ---- V7: a foto do branco, no palco isolado ----
		Foto? velho = await FotoDoBoneco(_eu, "(velho)");
		Foto? aMao = null;
		if (_looks.TryGetValue(_eu, out var l))
		{
			Appearance vestida = l.Ap.Copiar();
			vestida.CabeloDeVelho = false;
			vestida.CorCabelo = new Rgb(236, 236, 240);
			aMao = await FotografarNoPalco(vestida, l.Raca, l.Genero);
		}
		if (velho != null && aMao != null && antes != null)
		{
			Comparacao igual = Comparar(velho, aMao), mudou = Comparar(velho, antes);
			Regua("V7", velho.Pose == aMao.Pose && igual.Desenho >= MinimoDesenhado && igual.Diferentes == 0 && mudou.Diferentes >= MinimoDoCabelo,
				  $"o da ficha contra o vestido a mao: {igual}; contra o de antes (ruivo): {mudou}; poses {(velho.Pose == aMao.Pose ? "iguais" : "DIFERENTES")}");
		}
		else Regua("V7", false, $"faltou foto do palco isolado: a do velho {velho != null}, a vestida a mao {aMao != null}, a de antes {antes != null}");

		// ---- V10: a ficha depois do auge ----
		await FotoDoDono("2-humano-cabelo-branco");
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

	private static string Cabelo(int id) =>
		VisualDe(id) is { } v ? $"{v.CabeloDeTeste.Split('/')[^1]} {Texto(v.TintaDoCabeloDeTeste)}" : "(sem boneco)";

	/// <summary>O RESTO DO BONECO: a tinta do corpo, dos olhos, de cada roupa e do rabo, e as camadas acesas -- o que o branco nao toca.</summary>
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
	private async Tarefas.Task<Foto?> FotografarNoPalco(Appearance ap, string raca, string genero)
	{
		if (_palco == null || _raizDoPalco == null || VistosDeGente.Catalogo is not { } cat) return null;
		var corpo = new Node2D { Name = "Corpo", Position = CentroDoPalco };
		var vis = new CharacterVisual { Name = "Visual" };
		corpo.AddChild(vis);
		_raizDoPalco.AddChild(corpo);
		try
		{
			vis.Vestir(cat, ap, raca, genero);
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
