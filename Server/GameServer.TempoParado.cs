using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-11-05, o pedido 230) O TEMPO PARADO DO GULDO -- o dono: *"guldo (ele para o tempo no planeta e todos ficam com as cores do jogo
/// (menos a UI do jogo) puxado pro marrom, ao parar o tempo so ele pode se mover, mais nada se move (beam, ki nem nada) porem ele tem um
/// cooldown de 10 segundos pq fica sem folego"*, e *"3 segundos"* de parada.
///
/// O TEMPO PARA POR PLANETA -- a zona do ceu (`ZonaDoCeuDe`): as casas e as cavernas de Namek vao junto -- por `SegundosDoTempoParado`, e
/// quem o parou e o UNICO corpo que anda. Os outros: o jogador nao anda (`PodeMexerOCorpo`) nem age (`TempoParadoRecusa`, no `case` dos
/// comandos de corpo -- so o gesto de desligar passa), o NPC nao pensa (`TicarUmCorpo`), o tiro e o raio nao andam (`TickDosProjeteis`,
/// `TickDosCanaisDeKi`), o arremessado para no ar (`TickDoEmpurrao`) e o embate de ki espera (`TickDosEmbatesDeKi`). Cada jogador do planeta
/// recebe o efeito `Protocol.EfeitoDoTempoParado` enquanto dura: o cliente para de prever o passo e pinta o mundo de marrom por baixo da UI
/// (`Client/FiltroDoTempoParado.cs`). Solto o tempo, quem parou fica SEM FOLEGO por `SegundosSemFolego`.
///
/// QUEM PARA: o NPC de molde `paraOTempo` (o Guldo), no tique da IA dele (`TicarQuemParaOTempo`): com o folego de volta e um jogador a
/// `TilesDoAlvoDoTempoParado` tiles, ele para o tempo e, parado o tempo, ANDA ate as costas de quem estava mais perto -- sem golpe nem tiro
/// (nada sai da mao dele com o tempo parado: "so ele pode se mover"). Quando o tempo volta, a IA de sempre luta de onde ele esta.
/// </summary>
public partial class GameServer
{
	/// <summary>Os segundos do tempo parado (o dono: *"3 segundos"*).</summary>
	internal const double SegundosDoTempoParado = 3;

	/// <summary>Os segundos SEM FOLEGO depois (o dono: *"cooldown de 10 segundos pq fica sem folego"*), contados de quando o tempo volta.</summary>
	internal const double SegundosSemFolego = 10;

	/// <summary>A distancia (tiles) em que um jogador faz quem para o tempo para-lo.</summary>
	internal const float TilesDoAlvoDoTempoParado = 8;

	/// <summary>Um tempo parado: quem parou, o ceu do planeta, ate quando (o relogio do mundo), pra onde ele anda, e quem ja recebeu o efeito.</summary>
	private sealed class TempoParado
	{
		public required int Quem;
		public required ZoneKey Ceu;
		public required double Ate;
		public required Vec2 Destino;
		public required int Alvo;
		public readonly HashSet<int> Avisados = [];
	}

	/// <summary>Os tempos parados agora, pelo hash do ceu do planeta. So memoria: um reinicio solta o tempo.</summary>
	private readonly Dictionary<ulong, TempoParado> _temposParados = [];

	/// <summary>Quando o folego volta a quem parou o tempo (o relogio do mundo), pelo id do corpo. So memoria.</summary>
	private readonly Dictionary<int, double> _folegoVoltaEm = [];

	/// <summary>
	/// ESTE CORPO ESTA PARADO NO TEMPO? -- o planeta dele (o ceu, com as casas e as cavernas) tem o tempo parado, e nao foi ele quem parou. Sem
	/// tempo parado nenhum, uma comparacao so (as portas de todo tique perguntam).
	/// </summary>
	private bool TempoParadoPara(ServerPlayer p) =>
		_temposParados.Count > 0 && _temposParados.TryGetValue(ZonaDoCeuDe(p).Hash, out TempoParado? t) && t.Quem != p.Id;

	/// <summary>Esta zona (pelo hash) e de um planeta com o tempo parado? -- os tiros dela nao andam.</summary>
	private bool TempoParadoNaZonaDoHash(ulong zona)
	{
		if (_temposParados.Count == 0) return false;
		if (_temposParados.ContainsKey(zona)) return true;
		MapaDaZonaDoHash(zona, out ZoneKey chave);
		return _temposParados.ContainsKey(SubZonas.ZonaDoCeu(chave).Hash);
	}

	/// <summary>
	/// O COMANDO DE CORPO DE QUEM ESTA PARADO NO TEMPO e recusado (calado: o cliente avisado nem o manda) -- menos o gesto de DESLIGAR (soltar a
	/// guarda ou a carga, parar a atividade), que passa como passa ao leme (`SoDesliga`).
	/// </summary>
	private bool TempoParadoRecusa(ServerPlayer pl, Protocol.C2S id, NetDataReader r) =>
		ComandoDeCorpo(id) && TempoParadoPara(pl) && !SoDesliga(id, r);

	/// <summary>
	/// O TIQUE DE QUEM PARA O TEMPO -- o ramo dele no `TicarUmCorpo`, logo depois da plateia. Devolve verdade quando o tique foi dele: com o
	/// tempo parado por ele, anda ate as costas do alvo (sem golpe); com o folego de volta e um jogador perto, para o tempo. Senao, a IA de
	/// sempre (falso).
	/// </summary>
	private bool TicarQuemParaOTempo(ServerPlayer npc, double dt)
	{
		if (npc.Papel?.Molde is not { ParaOTempo: true }) return false;
		if (_temposParados.TryGetValue(ZonaDoCeuDe(npc).Hash, out TempoParado? meu) && meu.Quem == npc.Id)
		{
			if (_players.TryGetValue(meu.Alvo, out ServerPlayer? alvo) && alvo.Zone.Equals(npc.Zone))
				AndarAteAEspera(npc, meu.Destino, alvo, dt, folgaEmTiles: 0.5f);
			else
				LargarOInput(npc);
			return true;
		}
		if (npc.Ficha.KO || npc.Ficha.dead || _observadoresDaSaga.ContainsKey(npc.Id)) return false;
		if (_folegoVoltaEm.TryGetValue(npc.Id, out double volta) && _relogioDoMundo < volta) return false;
		if (AlvoDoTempoParado(npc) is not { } quem) return false;
		PararOTempo(npc, quem);
		return true;
	}

	/// <summary>O jogador de pe mais perto, na zona dele, a ate `TilesDoAlvoDoTempoParado` tiles. Nulo = ninguem.</summary>
	private ServerPlayer? AlvoDoTempoParado(ServerPlayer npc)
	{
		const float T = ZoneCollision.TileSize;
		ServerPlayer? melhor = null;
		float perto = TilesDoAlvoDoTempoParado * T;
		foreach (ServerPlayer p in ZoneList(npc.Zone.Hash))
		{
			if (!EhJogador(p) || p.Ficha.dead || p.Ficha.KO) continue;
			float d = (p.Pos - npc.Pos).Length;
			if (d < perto) { perto = d; melhor = p; }
		}
		return melhor;
	}

	/// <summary>
	/// O TEMPO PARA no planeta de quem parou: um por planeta (outro tempo parado ali, nada). O destino e um tile ALEM do alvo, do lado oposto
	/// a quem parou -- as costas dele --, tirado uma vez: o alvo esta parado, e a cada tique o lado de la mudaria com o passo.
	/// </summary>
	private void PararOTempo(ServerPlayer quem, ServerPlayer alvo)
	{
		ZoneKey ceu = ZonaDoCeuDe(quem);
		if (_temposParados.ContainsKey(ceu.Hash)) return;
		Vec2 deMim = alvo.Pos - quem.Pos;
		Vec2 lado = deMim.LengthSquared > 1 ? deMim.Normalized() : new Vec2(1, 0);
		var t = new TempoParado
		{
			Quem = quem.Id, Ceu = ceu, Ate = _relogioDoMundo + SegundosDoTempoParado, Alvo = alvo.Id,
			Destino = alvo.Pos + lado * ZoneCollision.TileSize,
		};
		_temposParados[ceu.Hash] = t;
		LargarOInput(quem);
		AvisarOTempoParado(t);
		AnunciarNoPlaneta(ceu, $"{quem.Name} prende a respiração e PARA O TEMPO!");
		GD.Print($"[server] TEMPO PARADO em {ceu.Name} por {quem.Name} ({SegundosDoTempoParado:0.#} s) | alvo {alvo.Name}");
	}

	/// <summary>Todo jogador do planeta que ainda nao recebeu o efeito o recebe (quem chega durante a parada tambem fica parado na tela dele).</summary>
	private void AvisarOTempoParado(TempoParado t)
	{
		List<string>? avisados = null;
		foreach (ServerPlayer p in PlateiaDoCeu(t.Ceu))
			if (p.Id != t.Quem && p.Peer != null && t.Avisados.Add(p.Id))
			{
				MandarEfeito(p, Protocol.EfeitoDoTempoParado, -1);
				(avisados ??= []).Add(p.Name);
			}
		if (avisados != null) GD.Print($"[server] tempo parado: o efeito foi pra {string.Join(", ", avisados)}");
	}

	/// <summary>
	/// O TIQUE DO TEMPO PARADO, no comeco do `Tick`: o tempo volta no prazo, ou antes se quem parou caiu, morreu ou saiu do planeta; enquanto
	/// dura, quem chegou ao planeta recebe o efeito.
	/// </summary>
	private void TickDoTempoParado()
	{
		if (_temposParados.Count == 0) return;
		foreach (TempoParado t in _temposParados.Values.ToList())
		{
			if (_relogioDoMundo >= t.Ate || !_players.TryGetValue(t.Quem, out ServerPlayer? quem) || quem.Ficha.KO || quem.Ficha.dead
				|| !ZonaDoCeuDe(quem).Equals(t.Ceu))
			{
				SoltarOTempo(t);
				continue;
			}
			AvisarOTempoParado(t);
		}
	}

	/// <summary>O TEMPO VOLTA: o efeito sai de quem o recebeu, e quem parou fica sem folego por `SegundosSemFolego`.</summary>
	private void SoltarOTempo(TempoParado t)
	{
		_temposParados.Remove(t.Ceu.Hash);
		_folegoVoltaEm[t.Quem] = _relogioDoMundo + SegundosSemFolego;
		foreach (int id in t.Avisados)
			if (_players.TryGetValue(id, out ServerPlayer? p)) MandarEfeito(p, Protocol.EfeitoDoTempoParado, 0);
		string nome = _players.TryGetValue(t.Quem, out ServerPlayer? q) ? q.Name : "Guldo";
		AnunciarNoPlaneta(t.Ceu, $"{nome} solta o ar, sem fôlego -- o tempo volta a correr.");
		GD.Print($"[server] o tempo volta a correr em {t.Ceu.Name} | {nome} sem folego por {SegundosSemFolego:0.#} s | o efeito saiu de {t.Avisados.Count} jogador(es)");
	}
}
