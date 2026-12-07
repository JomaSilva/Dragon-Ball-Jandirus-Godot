using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.World;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;
using Tarefas = System.Threading.Tasks;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA TRILHA DO BICHO (`--diagtrilhabicho`, 2026-12-05, o pedido 287). O dono: *"ao dar knock back em animais, a trilha de
/// destruicao e gerada na frente do animal voando, como se o sprite dele estivesse atrasado em relacao ao server."*
///
/// NO MUNDO, COM O SERVIDOR DESTE PROCESSO (`--host`). O bicho e o boneco nascem no campo e sao ARREMESSADOS pela porta de producao
/// (`GameServer.Arremessar`, pelo palco `GameServer.TrilhaPalco.cs`); o sulco, as pontas, a cratera e a fumaca saem do servidor como
/// em jogo, e o robo so OLHA: cada marca que chega (`GameClient.DecalqueCaiu`) e casada com o node que nasce no chao
/// (`Decalques.Instancia`), e a regua e onde ela nasce em relacao ao corpo DESENHADO (`RemotePlayer.PosicaoExataDeTeste`), no quadro
/// em que nasce, ao longo do rumo do voo. A varredura roda no `process_frame`, antes de todo `_process`: o que ela ve e o fim do
/// quadro anterior -- o quadro que esta na tela.
///   A, B, C.  O BICHO PRO LESTE, O BICHO PRO SUL, O BONECO PRO OESTE: o sulco nao nasce a frente dos pes desenhados; a cratera, a
///             fumaca e as pontas do pouso nascem quando o corpo desenhado chega; o sulco sai em ordem e sem buraco; e (C) a marca que
///             cai dois tiles ao lado do caminho nasce na hora.
///   D.        O MEU CORPO ARREMESSADO: e desenhado no presente, e as marcas dele nascem na hora.
///   E.        AS GUARDAS SEM ARREMESSO: marca perto de um bicho de pe, marca a frente de um corpo de pe que anda, e marca entre um corpo
///             que andou depois do pouso e o lugar do pouso -- todas na hora.
///   F.        O CORPO QUE SAI DO MUNDO NO MEIO DO VOO solta as marcas que esperavam por ele.
///   G.        O PRAZO DE 0,5 s: com o desenho do corpo parado (o node sem processar), a marca nasce no prazo e nao se perde.
///   X.        O CONTRA-EXEMPLO (`World.CorpoSemEsperaDaMarcaDeTeste`): o rastro nasce na chegada do pacote, e a mesma regua REPROVA.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito. O veredito e a ULTIMA linha.
///
/// AS FOTOS PRO DONO (`Trailer/bruto/pedido286/trilha/`, a tela inteira, de dia): `01_bicho_voando_sulco_atras.png` (o bicho no meio
/// do voo, o sulco atras dele) e `02_bicho_voando_sulco_a_frente_com_defeito.png` (a mesma cena com o defeito: o sulco a frente).
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13231 --campoteste 10 --horateste 0.5 --semfauna --diagtrilhabicho
///         --raca Human --conta bancada_dtrilha_cn --nome Arremessador
/// </summary>
public partial class RoboDaTrilhaDoBicho : Node
{
	private const string P = "[dtrilha] ";
	private const float T = ZoneCollision.TileSize;

	// ---- A CONTA ESPERADA, A MAO (2026-12-05, o pedido 287) ----
	/// <summary>
	/// O TETO DO AVANCO: 8 px. A marca e solta no quadro em que o desenho a alcanca, entao ela nasce ATRAS do corpo desenhado (o quanto
	/// ele anda num quadro, ~11 px a 640 px/s e 60 quadros por segundo) ou em cima dele; 8 px e a folga de quadro irregular. O defeito
	/// poe o sulco 32 a 64 px a frente (~100 ms de atraso do desenho), e o pouso solto um tique antes do corpo chegar fica ~11-21 px.
	/// </summary>
	private const float TetoDoAvanco = 8f;

	/// <summary>O minimo que o defeito tem de mostrar pro contra-exemplo valer: 48 px, um tile e meio a frente dos pes desenhados.</summary>
	private const float LimiarDoDefeito = 48f;

	/// <summary>"Na hora": a marca esta no chao no primeiro quadro depois do quadro em que o pacote chegou.</summary>
	private const int QuadrosNaHora = 1;

	/// <summary>O prazo da fila das marcas no cliente (0,5 s, `World.EsperaMaximaDoSulco`), e a folga de quadro e de varredura.</summary>
	private const double PrazoDaFila = 0.5, FolgaDoPrazo = 0.1;

	/// <summary>A primeira marca do voo de desenho parado so pode ter sido solta pelo prazo: esperou pelo menos isto.</summary>
	private const double EsperaMinimaNoPrazo = 0.45;

	/// <summary>O corpo que sai do mundo no meio do voo solta o que esperava por ele em ate isto (as marcas esperam ~0,1 s em jogo).</summary>
	private const double EsperaMaximaNaSaida = 0.4;

	/// <summary>
	/// Um sulco por tile andado (`GameServer.CarimbarSulco`): o maior vao entre dois vizinhos, com um pixel de folga (o primeiro e medido
	/// do ponto de partida desenhado, que o robo le com ate meio pixel de erro). Um sulco perdido abre um vao de dois tiles.
	/// </summary>
	private const float MaiorVaoDoSulco = 33f;

	/// <summary>A marca que chega e o node que nasce estao no MESMO ponto (o `Decalques.Plantar` usa o ponto do pacote).</summary>
	private const float MesmoPonto = 0.5f;

	/// <summary>A foto sai quando o corpo desenhado passou desta fracao do caminho -- no meio do voo, com sulco atras e chao a frente.</summary>
	private const float FracaoDaFoto = 0.55f;

	/// <summary>Quanto o corpo fica parado na tela antes do arremesso: a linha do tempo dele cheia de amostras.</summary>
	private const double HistoricoAntes = 0.6;

	/// <summary>Os pes: o sulco e as pontas saem 8 px abaixo do centro do corpo (`MoveRules.FeetOffsetY`, escrito a mao).</summary>
	private static readonly Vector2 Pes = new(0, 8);

	private const string PastaDasFotos = "res://Trailer/bruto/pedido286/trilha";
	private const string FotoDoConserto = "01_bicho_voando_sulco_atras", FotoDoDefeito = "02_bicho_voando_sulco_a_frente_com_defeito";

	/// <summary>AS REGUAS, todas declaradas aqui: a que nao rodar sai FALHA no veredito.</summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("A1", "A (bicho, leste): nenhum sulco nasce a frente dos pes desenhados"),
		("A2", "A (bicho, leste): a cratera, a fumaca e as pontas nascem quando o corpo desenhado chega"),
		("A3", "A (bicho, leste): o sulco sai em ordem, sem buraco e sem marca perdida"),
		("E1", "E: marca sem corpo arremessado (as quatro, perto de um bicho de pe) nasce na hora"),
		("E3", "E: corpo de pe que anda nao segura a marca a frente dele"),
		("E2", "E: corpo que andou depois do pouso nao segura a marca entre ele e o lugar do pouso"),
		("B1", "B (bicho, sul): nenhum sulco nasce a frente dos pes desenhados"),
		("B2", "B (bicho, sul): a cratera, a fumaca e as pontas nascem quando o corpo desenhado chega"),
		("B3", "B (bicho, sul): o sulco sai em ordem, sem buraco e sem marca perdida"),
		("C1", "C (NPC, oeste): nenhum sulco nasce a frente dos pes desenhados"),
		("C2", "C (NPC, oeste): a cratera, a fumaca e as pontas nascem quando o corpo desenhado chega"),
		("C3", "C (NPC, oeste): o sulco sai em ordem, sem buraco e sem marca perdida"),
		("C4", "C: a marca que cai dois tiles ao lado do caminho do corpo nasce na hora"),
		("D1", "D: as marcas do MEU corpo arremessado nascem na hora"),
		("F1", "F: o corpo que sai do mundo no meio do voo solta as marcas que esperavam por ele"),
		("G1", "G: com o desenho parado, o prazo de 0,5 s solta a marca e nenhuma se perde"),
		("FT1", "a foto do conserto: o bicho no meio do voo e nenhum sulco a frente dos pes"),
		("X1", "(defeito injetado: o rastro do corpo arremessado nasce na chegada do pacote) a mesma regua REPROVA (a da A1: o sulco)"),
		("X2", "(defeito injetado: o rastro do corpo arremessado nasce na chegada do pacote) a mesma regua REPROVA (a da A2: o pouso)"),
		("FT2", "a foto do defeito: o bicho no meio do voo e o sulco a frente dos pes"),
	];

	private int _ok, _falhou, _eu;
	private bool _ouvindo, _varrendo;
	private readonly HashSet<string> _medidas = [];
	private Vector2 _centro;

	// ---- A MEDIDA ----
	/// <summary>Uma marca que chegou do servidor: o tipo, o ponto, o quadro e a hora.</summary>
	private readonly record struct Chegada(Protocol.Decal Tipo, Vector2 Onde, ulong Quadro, double Hora);

	/// <summary>Uma marca que nasceu: quantos quadros e segundos esperou, quando chegou e o avanco sobre o corpo desenhado (nulo: sem corpo).</summary>
	private sealed record Marca(Protocol.Decal Tipo, Vector2 Onde, int Quadros, double Espera, double Chegou, float? Avanco);

	private bool _medindo;
	private readonly List<Chegada> _chegadas = [];
	private readonly HashSet<int> _chegadasCasadas = [];
	private readonly List<Marca> _marcas = [];
	private readonly HashSet<ulong> _nosVistos = [];
	private int _nosSemChegada;

	/// <summary>O corpo da familia (nulo: nenhum remoto), o rumo do voo, o centro desenhado antes do voo e o comprimento do caminho.</summary>
	private RemotePlayer? _alvo;
	private Vector2 _rumo, _inicio;
	private float _percurso;

	/// <summary>A foto pedida pra familia, e o que ela leu: gravada, e quantos sulcos estavam a frente dos pes no quadro dela.</summary>
	private string? _fotoPedida;
	private (bool Gravada, int AFrente, string Caminho)? _foto;

	/// <summary>O corpo que a familia G deixou sem processar -- a limpeza o devolve.</summary>
	private RemotePlayer? _congelado;

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;
	private static double Agora => Time.GetTicksUsec() / 1_000_000.0;
	private static Vec2 V(Vector2 v) => new(v.X, v.Y);
	private static Vector2 G(Vec2 v) => new(v.X, v.Y);

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"{P}  OK   {nome}" + (detalhe.Length > 0 ? $": {detalhe}" : "")); }
		else { _falhou++; GD.Print($"{P}  FALHA   {nome}: {detalhe}"); }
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

	/// <summary>O defeito nunca fica ligado alem do robo, nem se a arvore fechar no meio.</summary>
	public override void _ExitTree() => Desmontar();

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

	/// <summary>DEVOLVE TUDO: o defeito desligado, o corpo congelado de volta ao processo, as escutas fora, os corpos do palco fora.</summary>
	private void Desmontar()
	{
		World.CorpoSemEsperaDaMarcaDeTeste = false;
		if (_congelado != null && IsInstanceValid(_congelado)) _congelado.ProcessMode = ProcessModeEnum.Inherit;
		_congelado = null;
		if (_ouvindo && C is { } cli) cli.DecalqueCaiu -= AoChegarMarca;
		_ouvindo = false;
		if (_varrendo && IsInsideTree()) GetTree().ProcessFrame -= Varrer;
		_varrendo = false;
		_medindo = false;
		S?.PalcoTB_TirarTodos();
	}

	private void Fechar()
	{
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		// O VEREDITO NA ULTIMA LINHA: e com ele que a regex de fim do lancador casa
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		bool comServidor = await Ate(() => S != null, 60);
		if (!Montagem("o servidor deste processo existe", comServidor)) return;
		// AS FOTOS PRECISAM DE JANELA: headless nao desenha
		if (!Montagem("a janela desenha (nao e headless)", DisplayServer.GetName() != "headless", $"servidor de tela `{DisplayServer.GetName()}`")) return;
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null
									  && World.Instancia?.CorpoDeTeste(C!.LocalId) != null && Decalques.Instancia != null, 60);
		if (!Montagem("em 60 s o cliente conectou, o mundo nasceu, o meu corpo e o chao das marcas estao na tela", pronto)) return;
		if (!Montagem("o servidor deste mundo roda neste processo (o `--host` subiu)", S is { Running: true }, "porta tomada: nada foi forcado")) return;
		GameClient cli = C!;
		GameServer srv = S!;
		_eu = cli.LocalId;

		bool aquecido = await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		if (!Montagem("em 45 s o aquecimento terminou e ensaiou", aquecido, $"terminou {Aquecimento.Terminou}, ensaiou {Aquecimento.Ensaiou}")) return;
		// O MEIO-DIA DA ZONA E O CEU LIMPO (a espera da `RoboDaVelhice`): dois segundos seguidos sem clima e sem noite na tela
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
		// O PALCO SEM POVO: um habitante andando no caminho do arremesso pararia o voo (corpo barra corpo arremessado)
		Nota($"{srv.PalcoC_SemPovo(_eu)} corpo(s) sem cliente sairam da zona antes das familias");
		_centro = G(srv.PalcoV30_OndeEsta(_eu).Pos);

		cli.DecalqueCaiu += AoChegarMarca;
		_ouvindo = true;
		GetTree().ProcessFrame += Varrer;
		_varrendo = true;

		await FamiliaA(srv);
		await FamiliaB(srv);
		await FamiliaC(srv);
		await FamiliaD(srv);
		await FamiliaF(srv);
		await FamiliaG(srv);
		await FamiliaX(srv);
	}

	// =====================================================================
	// AS FAMILIAS
	// =====================================================================
	/// <summary>A: o bicho pro leste, com a foto do conserto -- e o bicho fica no chao pras guardas da E.</summary>
	private async Tarefa FamiliaA(GameServer srv)
	{
		Decalques.Instancia?.Limpar();
		(int bicho, string especie) = srv.PalcoTB_Bicho(_eu, V(_centro + new Vector2(-5.5f * T, -2 * T)));
		if (!Montagem("A: um bicho nasceu no campo", bicho != 0, "nenhuma especie de bicho com arte")) return;
		Nota($"A: o bicho e um `{especie}`");
		_foto = null;
		bool voou = await Voo("A", bicho, new Vector2(1, 0), 5, srv, foto: FotoDoConserto);
		_fotoPedida = null;   // a foto que nao saiu neste voo nao sai no da familia seguinte
		if (!voou) return;
		ReguasDoCaminho("A", minimoDeSulcos: 6);
		Regua("FT1", _foto is (true, 0, _), _foto is { } f
			? $"medido {f.AFrente} sulco(s) a frente dos pes no quadro da foto (teto 0); {f.Caminho}"
			: "medido: a foto nao saiu (o corpo desenhado nao passou do meio do caminho)");
		await FamiliaE(srv, bicho);
		srv.PalcoTB_Tirar(bicho);
	}

	/// <summary>
	/// E: AS GUARDAS SEM ARREMESSO, com o bicho da A no chao. (E1) as quatro marcas perto dele e uma longe; (E3) ele anda dois tiles
	/// de pe, e a marca a frente dele -- no caminho, antes de o desenho sair do lugar -- nasce na hora; (E2) parado no lugar novo, a
	/// marca entre ele e o lugar do pouso nasce na hora.
	/// </summary>
	private async Tarefa FamiliaE(GameServer srv, int bicho)
	{
		if (World.Instancia?.CorpoDeTeste(bicho) is not RemotePlayer rp) { Montagem("E: o bicho da A ainda esta na tela", false); return; }
		Vector2 pouso = G(srv.PalcoV30_OndeEsta(bicho).Pos);
		bool parado = await Ate(() => rp.PosicaoExataDeTeste.DistanceTo(pouso) < MesmoPonto, 3);
		if (!Montagem("E: o bicho da A esta desenhado no lugar do pouso", parado, $"a {rp.PosicaoExataDeTeste.DistanceTo(pouso):0.0} px")) return;
		await Segundos(HistoricoAntes);

		// E1
		Comecar(null, Vector2.Zero, 0);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.Cratera, V(pouso + new Vector2(T / 2, 0)), Facing.East);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.Fumaca, V(pouso + new Vector2(T / 2, 0)), Facing.East);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.Sulco, V(pouso + Pes + new Vector2(T, 0)), Facing.East);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.SulcoPonta, V(pouso + Pes + new Vector2(1.5f * T, 0)), Facing.East);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.Cratera, V(_centro + new Vector2(-3 * T, 4 * T)), Facing.South);
		await Ate(() => _marcas.Count >= 5, 2);
		Regua("E1", _marcas.Count == 5 && MaisQuadros() <= QuadrosNaHora,
			  $"medido {_marcas.Count} de 5 marcas, a que mais esperou nasceu {MaisQuadros()} quadro(s) depois de chegar (teto {QuadrosNaHora})");

		// E3: o bicho anda dois tiles pro norte, de pe, 4 px por quadro; no quinto quadro o servidor ja mandou a posicao nova e o desenho
		// (~100 ms atras) mal saiu do lugar -- a marca vai 1,5 tile a frente do pouso, no caminho e a frente do desenho.
		Comecar(null, Vector2.Zero, 0);
		Vector2 norte = new(0, -1);
		bool mandou = false;
		for (int q = 1; q <= 16; q++)
		{
			srv.PalcoV30_Deslocar(bicho, V(norte * 4));
			if (q == 5 && (rp.PosicaoExataDeTeste - pouso).Dot(norte) < T / 2)
			{
				srv.PalcoTB_Marca(_eu, Protocol.Decal.Cratera, V(pouso + norte * 1.5f * T), Facing.North);
				mandou = true;
			}
			await Quadros(1);
		}
		if (Montagem("E3: a marca saiu com o bicho andando e o desenho a menos de meio tile do pouso", mandou))
		{
			await Ate(() => _marcas.Count >= 1, 2);
			Regua("E3", _marcas.Count == 1 && MaisQuadros() <= QuadrosNaHora,
				  $"medido {_marcas.Count} de 1 marca, nasceu {MaisQuadros()} quadro(s) depois de chegar (teto {QuadrosNaHora})");
		}

		// E2: parado no lugar novo, a marca entre ele e o pouso
		Vector2 novo = G(srv.PalcoV30_OndeEsta(bicho).Pos);
		bool chegou = await Ate(() => rp.PosicaoExataDeTeste.DistanceTo(novo) < MesmoPonto, 3);
		if (!Montagem("E2: o bicho esta desenhado no lugar novo, dois tiles ao norte do pouso", chegou,
					  $"a {rp.PosicaoExataDeTeste.DistanceTo(novo):0.0} px")) return;
		await Segundos(0.3);
		Comecar(null, Vector2.Zero, 0);
		srv.PalcoTB_Marca(_eu, Protocol.Decal.Cratera, V((novo + pouso) / 2), Facing.South);
		await Ate(() => _marcas.Count >= 1, 2);
		Regua("E2", _marcas.Count == 1 && MaisQuadros() <= QuadrosNaHora,
			  $"medido {_marcas.Count} de 1 marca, nasceu {MaisQuadros()} quadro(s) depois de chegar (teto {QuadrosNaHora})");
	}

	/// <summary>B: o bicho pro sul -- o rumo vertical.</summary>
	private async Tarefa FamiliaB(GameServer srv)
	{
		(int bicho, _) = srv.PalcoTB_Bicho(_eu, V(_centro + new Vector2(3 * T, -4 * T)));
		if (!Montagem("B: um bicho nasceu no campo", bicho != 0)) return;
		if (await Voo("B", bicho, new Vector2(0, 1), 4, srv)) ReguasDoCaminho("B", minimoDeSulcos: 5);
		srv.PalcoTB_Tirar(bicho);
	}

	/// <summary>C: o boneco (NPC sem cerebro) pro oeste, e duas marcas dois tiles ao lado do caminho, a frente do desenho, no meio do voo.</summary>
	private async Tarefa FamiliaC(GameServer srv)
	{
		int boneco = srv.PalcoTB_Boneco(_eu, V(_centro + new Vector2(4.5f * T, 2 * T)));
		if (!Montagem("C: o boneco nasceu no campo", boneco != 0)) return;
		var guardas = new List<Vector2>();
		void AoLado(RemotePlayer? rp)
		{
			if (guardas.Count > 0 || rp == null || (rp.PosicaoExataDeTeste - _inicio).Dot(_rumo) < 0.3f * _percurso) return;
			Vector2 frente = rp.PosicaoExataDeTeste + _rumo * T, lado = new(0, 2 * T);
			guardas.Add(frente + lado);
			guardas.Add(frente + Pes + lado);
			srv.PalcoTB_Marca(_eu, Protocol.Decal.Cratera, V(guardas[0]), Facing.West);
			srv.PalcoTB_Marca(_eu, Protocol.Decal.Sulco, V(guardas[1]), Facing.West);
		}
		if (await Voo("C", boneco, new Vector2(-1, 0), 5, srv, AoLado))
		{
			ReguasDoCaminho("C", minimoDeSulcos: 6);
			List<Marca> ao = [.. _marcas.Where(m => guardas.Any(g => g.DistanceTo(m.Onde) < MesmoPonto))];
			int pior = ao.Count > 0 ? ao.Max(m => m.Quadros) : int.MaxValue;
			Regua("C4", guardas.Count == 2 && ao.Count == 2 && pior <= QuadrosNaHora,
				  $"medido {ao.Count} de {guardas.Count} marcas ao lado, a que mais esperou nasceu {pior} quadro(s) depois de chegar (teto {QuadrosNaHora})");
		}
		srv.PalcoTB_Tirar(boneco);
	}

	/// <summary>D: o MEU corpo arremessado pro oeste -- desenhado no presente, as marcas dele nascem na hora. Depois volta ao centro.</summary>
	private async Tarefa FamiliaD(GameServer srv)
	{
		await Segundos(HistoricoAntes);
		Comecar(null, new Vector2(-1, 0), 0);
		bool voou = srv.PalcoTB_Arremessar(_eu, new Vec2(-1, 0), 4);
		if (Montagem("D: o meu corpo saiu voando", voou))
		{
			await Ate(() => !srv.PalcoV30_OndeEsta(_eu).Voando, 3);
			await Segundos(0.3);
			await Ate(TodasNasceram, 1.5);
			Regua("D1", _marcas.Count >= 4 && TodasNasceram() && MaisQuadros() <= QuadrosNaHora,
				  $"medido {_marcas.Count} de {_chegadas.Count} marcas, a que mais esperou nasceu {MaisQuadros()} quadro(s) depois de chegar "
				  + $"(teto {QuadrosNaHora})");
		}
		_medindo = false;
		srv.PalcoTB_Por(_eu, V(_centro));
		bool voltou = await Ate(() => World.Instancia?.PosicaoLocal is { } p && p.DistanceTo(_centro) < 2f, 3);
		Montagem("D: o meu corpo voltou ao centro do campo", voltou);
	}

	/// <summary>F: o bicho pro leste sai do mundo com 40% do voo andado no servidor.</summary>
	private async Tarefa FamiliaF(GameServer srv)
	{
		(int bicho, _) = srv.PalcoTB_Bicho(_eu, V(_centro + new Vector2(-5.5f * T, -2 * T)));
		if (!Montagem("F: um bicho nasceu no campo", bicho != 0)) return;
		Vector2 de = _centro + new Vector2(-5.5f * T, -2 * T);
		int pendentes = -1;
		void Tirar(RemotePlayer? _)
		{
			if (pendentes >= 0 || (G(srv.PalcoV30_OndeEsta(bicho).Pos) - de).Dot(_rumo) < 0.4f * _percurso) return;
			pendentes = _chegadas.Count - _chegadasCasadas.Count;
			srv.PalcoTB_Tirar(bicho);
		}
		if (await Voo("F", bicho, new Vector2(1, 0), 5, srv, Tirar))
		{
			double pior = _marcas.Count > 0 ? _marcas.Max(m => m.Espera) : double.NaN;
			Regua("F1", pendentes >= 1 && TodasNasceram() && pior <= EsperaMaximaNaSaida,
				  $"medido {pendentes} marca(s) esperando na saida, {_marcas.Count} de {_chegadas.Count} nasceram, a que mais esperou "
				  + $"{pior:0.000} s (teto {EsperaMaximaNaSaida} s)");
		}
		srv.PalcoTB_Tirar(bicho);
	}

	/// <summary>G: o bicho pro leste com o desenho dele PARADO (o node sem processar) -- so o prazo da fila solta as primeiras marcas.</summary>
	private async Tarefa FamiliaG(GameServer srv)
	{
		(int bicho, _) = srv.PalcoTB_Bicho(_eu, V(_centro + new Vector2(-8 * T, 3 * T)));
		if (!Montagem("G: um bicho nasceu no campo", bicho != 0)) return;
		if (await Voo("G", bicho, new Vector2(1, 0), 8, srv, congelar: true))
		{
			double pior = _marcas.Count > 0 ? _marcas.Max(m => m.Espera) : double.NaN;
			Marca? primeira = _marcas.Where(m => m.Tipo == Protocol.Decal.Sulco).MinBy(m => m.Chegou);
			double daPrimeira = primeira?.Espera ?? double.NaN;
			Regua("G1", TodasNasceram() && pior <= PrazoDaFila + FolgaDoPrazo && daPrimeira >= EsperaMinimaNoPrazo,
				  $"medido {_marcas.Count} de {_chegadas.Count} marcas, a que mais esperou {pior:0.000} s (teto {PrazoDaFila + FolgaDoPrazo} s), "
				  + $"o primeiro sulco {daPrimeira:0.000} s (piso {EsperaMinimaNoPrazo} s)");
		}
		if (_congelado != null && IsInstanceValid(_congelado)) _congelado.ProcessMode = ProcessModeEnum.Inherit;
		_congelado = null;
		srv.PalcoTB_Tirar(bicho);
	}

	/// <summary>X: a familia A de novo com o defeito injetado -- as reguas da A1 e da A2 tem de reprovar, e a foto mostra o sulco a frente.</summary>
	private async Tarefa FamiliaX(GameServer srv)
	{
		Decalques.Instancia?.Limpar();
		(int bicho, _) = srv.PalcoTB_Bicho(_eu, V(_centro + new Vector2(-5.5f * T, -2 * T)));
		if (!Montagem("X: um bicho nasceu no campo", bicho != 0)) return;
		_foto = null;
		World.CorpoSemEsperaDaMarcaDeTeste = true;
		try
		{
			if (!await Voo("X", bicho, new Vector2(1, 0), 5, srv, foto: FotoDoDefeito)) return;
		}
		finally
		{
			World.CorpoSemEsperaDaMarcaDeTeste = false;
			_fotoPedida = null;
		}
		(float sulco, int n) = MaiorAvanco(SulcosDoCaminho());
		(float pouso, int crateras, int fumacas) = AvancoDoPouso();
		Regua("X1", n >= 6 && sulco > TetoDoAvanco && sulco >= LimiarDoDefeito,
			  $"medido {sulco:0.0} px em {n} sulcos (teto {TetoDoAvanco} px; o defeito tem de passar de {LimiarDoDefeito} px)");
		Regua("X2", crateras >= 1 && fumacas >= 1 && pouso > TetoDoAvanco,
			  $"medido {pouso:0.0} px, {crateras} cratera(s) e {fumacas} fumaca(s) (teto {TetoDoAvanco} px)");
		Regua("FT2", _foto is (true, >= 1, _), _foto is { } f
			? $"medido {f.AFrente} sulco(s) a frente dos pes no quadro da foto (piso 1); {f.Caminho}"
			: "medido: a foto nao saiu (o corpo desenhado nao passou do meio do caminho)");
		srv.PalcoTB_Tirar(bicho);
	}

	// =====================================================================
	// O VOO MEDIDO
	// =====================================================================
	/// <summary>
	/// UM ARREMESSO MEDIDO: espera o corpo na tela e parado no ponto do servidor, comeca a medida, arremessa, acompanha o voo (com o
	/// gesto da familia a cada quadro), e depois do pouso espera a fila esvaziar. `congelar`: o node do corpo para de processar no
	/// arremesso (o desenho fica no comeco). `foto`: a foto pro dono deste voo, pedida so depois do `Comecar`. Falso quando a montagem
	/// nao ficou de pe.
	/// </summary>
	private async Tarefas.Task<bool> Voo(string fam, int corpo, Vector2 rumo, int tiques, GameServer srv,
										 Action<RemotePlayer?>? aCadaQuadro = null, bool congelar = false, string? foto = null)
	{
		bool naTela = await Ate(() => World.Instancia?.CorpoDeTeste(corpo) is RemotePlayer, 5);
		if (!Montagem($"{fam}: o corpo apareceu na tela", naTela)) return false;
		var rp = (RemotePlayer)World.Instancia!.CorpoDeTeste(corpo)!;
		Vector2 la = G(srv.PalcoV30_OndeEsta(corpo).Pos);
		bool parado = await Ate(() => rp.PosicaoExataDeTeste.DistanceTo(la) < MesmoPonto, 3);
		if (!Montagem($"{fam}: o corpo esta desenhado no ponto do servidor", parado, $"a {rp.PosicaoExataDeTeste.DistanceTo(la):0.0} px")) return false;
		await Segundos(HistoricoAntes);

		Comecar(rp, rumo, tiques * 2 * T);
		// (2026-12-06) A FOTO E PEDIDA AQUI, e nao na entrada da familia: a varredura decide o quadro dela pelo corpo, o rumo e o
		// percurso da medida EM CURSO, e antes do `Comecar` esses ainda sao os do voo anterior. MEDIDO na calibragem: pedida antes,
		// a foto do defeito (familia X) saiu antes de o bicho dela aparecer -- o corpo da G, solto do congelamento, passava do meio
		// do caminho DELE -- e contou 0 sulcos a frente dos pes.
		_fotoPedida = foto;
		if (congelar)
		{
			_congelado = rp;
			rp.ProcessMode = ProcessModeEnum.Disabled;
		}
		if (!Montagem($"{fam}: o corpo saiu voando", srv.PalcoTB_Arremessar(corpo, V(rumo), tiques))) return false;
		bool pousou = await Ate(() =>
		{
			aCadaQuadro?.Invoke(IsInstanceValid(rp) ? rp : null);
			return !srv.PalcoV30_OndeEsta(corpo).Voando;
		}, tiques * 0.1 + 2);
		if (!Montagem($"{fam}: o corpo pousou no servidor", pousou)) return false;
		await Segundos(0.3);
		bool esvaziou = await Ate(TodasNasceram, 1.5);
		Nota($"{fam}: {_marcas.Count} de {_chegadas.Count} marcas nasceram (fila vazia: {esvaziou}); {_nosSemChegada} node(s) sem pacote casado");
		return true;
	}

	/// <summary>Comeca a medida de uma familia: o que ja esta no chao fica de fora, e as listas recomecam.</summary>
	private void Comecar(RemotePlayer? alvo, Vector2 rumo, float percurso)
	{
		_chegadas.Clear();
		_chegadasCasadas.Clear();
		_marcas.Clear();
		_nosSemChegada = 0;
		if (Decalques.Instancia is { } dec)
			for (int i = 0; i < dec.GetChildCount(); i++) _nosVistos.Add(dec.GetChild(i).GetInstanceId());
		_alvo = alvo;
		_rumo = rumo;
		_inicio = alvo?.PosicaoExataDeTeste ?? Vector2.Zero;
		_percurso = percurso;
		_medindo = true;
	}

	private bool TodasNasceram() => _chegadasCasadas.Count == _chegadas.Count;

	private int MaisQuadros() => _marcas.Count > 0 ? _marcas.Max(m => m.Quadros) : int.MaxValue;

	private void AoChegarMarca(Protocol.Decal tipo, Vec2 onde, Facing dir, PecaDeCorpo peca)
	{
		if (_medindo && tipo is Protocol.Decal.Sulco or Protocol.Decal.SulcoPonta or Protocol.Decal.Cratera or Protocol.Decal.Fumaca)
			_chegadas.Add(new Chegada(tipo, G(onde), Engine.GetProcessFrames(), Agora));
	}

	/// <summary>
	/// A VARREDURA DE TODO QUADRO, no `process_frame` (antes de todo `_process`): o node novo do chao e casado com a marca que chegou
	/// no mesmo ponto, e o avanco e medido contra o corpo desenhado AGORA -- o fim do quadro que esta na tela. A foto pedida sai aqui,
	/// no quadro em que o corpo desenhado passa da fracao do caminho.
	/// </summary>
	private void Varrer()
	{
		if (!_medindo || Decalques.Instancia is not { } dec) return;
		ulong quadro = Engine.GetProcessFrames();
		RemotePlayer? alvo = _alvo != null && IsInstanceValid(_alvo) ? _alvo : null;
		for (int i = 0; i < dec.GetChildCount(); i++)
		{
			if (dec.GetChild(i) is not Node2D no || !_nosVistos.Add(no.GetInstanceId())) continue;
			int k = Casar(no);
			if (k < 0) { _nosSemChegada++; continue; }
			_chegadasCasadas.Add(k);
			Chegada c = _chegadas[k];
			float? avanco = alvo != null ? (c.Onde - (alvo.PosicaoExataDeTeste + DescidaDe(c.Tipo))).Dot(_rumo) : null;
			_marcas.Add(new Marca(c.Tipo, c.Onde, (int)(quadro - c.Quadro), Agora - c.Hora, c.Hora, avanco));
		}
		if (_fotoPedida is { } nome && alvo != null && (alvo.PosicaoExataDeTeste - _inicio).Dot(_rumo) >= FracaoDaFoto * _percurso)
		{
			_fotoPedida = null;
			TirarAFoto(nome, alvo);
		}
	}

	/// <summary>A chegada ainda sem node no mesmo ponto, do mesmo jeito de node (a fumaca e imagem solta; as outras sao folha animada).</summary>
	private int Casar(Node2D no)
	{
		Protocol.Decal? doNo = TipoDoNo(no);
		int achada = -1;
		for (int k = 0; k < _chegadas.Count; k++)
		{
			Chegada c = _chegadas[k];
			if (_chegadasCasadas.Contains(k) || c.Onde.DistanceTo(no.Position) > MesmoPonto) continue;
			if ((c.Tipo == Protocol.Decal.Fumaca) != (no is Sprite2D)) continue;
			if (c.Tipo == doNo) return k;
			if (achada < 0) achada = k;
		}
		return achada;
	}

	/// <summary>O tipo pela arte do node: a fumaca e a imagem solta, a ponta e o "begin", a cratera a "small_crater", o resto e sulco.</summary>
	private static Protocol.Decal? TipoDoNo(Node2D no) => no switch
	{
		Sprite2D => Protocol.Decal.Fumaca,
		AnimatedSprite2D a when a.Animation.ToString().StartsWith("begin", StringComparison.Ordinal) => Protocol.Decal.SulcoPonta,
		AnimatedSprite2D a when a.Animation.ToString().StartsWith("small_crater", StringComparison.Ordinal) => Protocol.Decal.Cratera,
		AnimatedSprite2D => Protocol.Decal.Sulco,
		_ => null,
	};

	/// <summary>De que ponto do corpo cada marca sai: o sulco e as pontas dos pes, a cratera e a fumaca do centro.</summary>
	private static Vector2 DescidaDe(Protocol.Decal tipo) => tipo is Protocol.Decal.Sulco or Protocol.Decal.SulcoPonta ? Pes : Vector2.Zero;

	/// <summary>A marca esta no caminho do voo (meio tile pra cada lado da reta que sai do ponto de partida, na altura dela)?</summary>
	private bool NoCaminho(Protocol.Decal tipo, Vector2 onde) =>
		Mathf.Abs((onde - (_inicio + DescidaDe(tipo))).Cross(_rumo)) <= T / 2;

	private List<Marca> SulcosDoCaminho() => [.. _marcas.Where(m => m.Tipo == Protocol.Decal.Sulco && m.Avanco != null && NoCaminho(m.Tipo, m.Onde))];

	private static (float Maior, int N) MaiorAvanco(List<Marca> ms) => (ms.Count > 0 ? ms.Max(m => m.Avanco!.Value) : float.NaN, ms.Count);

	/// <summary>O pouso: o maior avanco da cratera, da fumaca e das pontas no caminho, e quantas crateras e fumacas nasceram.</summary>
	private (float Maior, int Crateras, int Fumacas) AvancoDoPouso()
	{
		List<Marca> ms = [.. _marcas.Where(m => (m.Tipo is Protocol.Decal.Cratera or Protocol.Decal.Fumaca or Protocol.Decal.SulcoPonta)
												&& m.Avanco != null && NoCaminho(m.Tipo, m.Onde))];
		return (ms.Count > 0 ? ms.Max(m => m.Avanco!.Value) : float.NaN,
				ms.Count(m => m.Tipo == Protocol.Decal.Cratera), ms.Count(m => m.Tipo == Protocol.Decal.Fumaca));
	}

	/// <summary>As tres reguas de um voo medido: o sulco, o pouso, e a ordem sem buraco nem marca perdida.</summary>
	private void ReguasDoCaminho(string fam, int minimoDeSulcos)
	{
		List<Marca> sulcos = SulcosDoCaminho();
		(float sulco, int n) = MaiorAvanco(sulcos);
		Regua($"{fam}1", n >= minimoDeSulcos && sulco <= TetoDoAvanco,
			  $"medido {sulco:0.0} px em {n} sulcos (teto {TetoDoAvanco} px; minimo {minimoDeSulcos} sulcos)");

		(float pouso, int crateras, int fumacas) = AvancoDoPouso();
		Regua($"{fam}2", crateras >= 1 && fumacas >= 1 && pouso <= TetoDoAvanco,
			  $"medido {pouso:0.0} px, {crateras} cratera(s) e {fumacas} fumaca(s) (teto {TetoDoAvanco} px)");

		// NA ORDEM EM QUE NASCERAM, ao longo do caminho; e o maior vao entre vizinhos (a partir da ponta de comeco, na partida)
		Vector2 partida = _inicio + Pes;
		List<float> ao = [.. sulcos.Select(m => (m.Onde - partida).Dot(_rumo))];
		bool emOrdem = ao.Zip(ao.Skip(1)).All(p => p.Second >= p.First - MesmoPonto);
		List<float> ordenados = [0f, .. ao.Order()];
		float maiorVao = ordenados.Zip(ordenados.Skip(1)).Select(p => p.Second - p.First).DefaultIfEmpty(float.NaN).Max();
		int chegaram = _chegadas.Count(c => c.Tipo == Protocol.Decal.Sulco && NoCaminho(c.Tipo, c.Onde));
		Regua($"{fam}3", n >= minimoDeSulcos && emOrdem && maiorVao <= MaiorVaoDoSulco && chegaram == n,
			  $"medido {n} de {chegaram} sulcos nascidos, em ordem {emOrdem}, maior vao {maiorVao:0.0} px (teto {MaiorVaoDoSulco} px)");
	}

	// =====================================================================
	// A FOTO E AS ESPERAS
	// =====================================================================
	/// <summary>
	/// A FOTO PRO DONO: a tela inteira do ULTIMO quadro desenhado -- o mesmo que a varredura acabou de ler --, e quantos sulcos do
	/// caminho estavam a frente dos pes desenhados nele.
	/// </summary>
	private void TirarAFoto(string nome, RemotePlayer alvo)
	{
		Vector2 pes = alvo.PosicaoExataDeTeste + Pes;
		int aFrente = SulcosDoCaminho().Count(m => (m.Onde - pes).Dot(_rumo) > TetoDoAvanco);
		string pasta = ProjectSettings.GlobalizePath(PastaDasFotos);
		string caminho = $"{pasta}/{nome}.png";
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		bool gravada = img != null && !img.IsEmpty()
					   && (DirAccess.DirExistsAbsolute(pasta) || DirAccess.MakeDirRecursiveAbsolute(pasta) == Error.Ok)
					   && img.SavePng(caminho) == Error.Ok;
		_foto = (gravada, aFrente, caminho);
		Nota(gravada ? $"foto pro dono: {caminho}" : $"a foto `{caminho}` nao gravou");
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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
