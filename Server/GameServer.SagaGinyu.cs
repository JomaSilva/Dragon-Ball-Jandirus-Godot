using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// (2026-11-05, o pedido 230) O CUI E AS FORCAS ESPECIAIS GINYU -- o que a cadeia nao tinha. O dono: *"vamos fazer a saga freeza começar quando
/// apos o arco do freeza do planeta vegeta acabar, e alguem estiver na terra com 20k de bp a saga vai começar. na saga freeza antes do freeza
/// vamos colocar os personagens como cui, forças ginyu ... apos derrotalo o jogo ira avisar q as forças especiais ginyu estao chegando em namek,
/// assim as 5 space pods vao pousar uma do lado da outra"*, e, perguntado, *"Um de cada vez"*. E a correcao dele: *"dps dos 7 dias, cui vai
/// aparecer la junto com o exercito do freeza ... apos a derrota de cui alguns minutos dps ginyu force chega, dps deles passam alguns minutos e
/// freeza aparece (e em todas as etapas os soldados ja estao no planeta)"*. O resto e DADO (as tres etapas no elo `freeza_namek` e os seis
/// moldes no `npcs.json`); aqui moram as pecas novas:
///
///   * O MARCO CONTADO NOUTRO PLANETA (`EloDaSaga.PlanetaDoGatilho`): a saga e em Namek, e o marco e de quem esta na Terra -- a pergunta e do
///     `QuemBateOMarco` (`GameServer.Sagas.cs`);
///   * A CHEGADA PELA QUEDA DE OUTRO (`ChefeDaSaga.ChegaQuandoCair`): as Forcas Ginyu nao chegam pelos dias -- caido o Cui, a chegada se arma
///     `SegundosAposAQueda` a frente e eles nascem pela porta de sempre (a pod, a cena). O aviso e a fala da queda do Cui;
///   * A FILA DAS PODS (`ChefeDaSaga.PodAoLadoDe`): a pod do Guldo cai num lugar sorteado, e as outras quatro ao lado dela, uma do lado da
///     outra; quem pousou na fila espera a vez AO LADO DA PROPRIA POD, olhando quem luta (o "um de cada vez" e o `ObservaAteCair` de sempre).
///
/// E A TROPA ENTRE AS ETAPAS (<see cref="ProximaEtapaVem"/>): caido o Cui, ou o Ginyu, os soldados ficam no planeta ate a etapa seguinte; e A
/// VELOCIDADE DO MOLDE (`MoldeDeNpc.Velocidade`): o Burter *"veloz"* anda mais depressa no passo da IA.
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// A CHEGADA PELA QUEDA DE OUTRO
	// =====================================================================
	/// <summary>Este chefe chega pela queda de outro (e nao pelos dias)? A virada do dia nao o conta.</summary>
	private static bool ChegaPelaQueda(EloDaSaga elo, EstadoDoChefe ec) =>
		Array.Find(elo.Chefes, c => c.Molde == ec.Molde) is { ChegaQuandoCair.Length: > 0 };

	/// <summary>
	/// O TIQUE DAS CHEGADAS PELA QUEDA (1 Hz, no `TickDasSagas`): caido o chefe que ele espera (derrotado, ou fora do mundo sem morrer), a
	/// chegada se arma `SegundosAposAQueda` a frente; vencido o prazo, ele nasce pela porta de sempre (`NascerChefeDaSaga`: a pod e a cena).
	/// Todos os que esperam o mesmo chegam no mesmo tique, na ordem da lista -- e a fila das pods sai dela. Depois de um reinicio a chegada
	/// (que nao vai pro disco) se arma de novo a partir do boot: quem ela espera continua caido no estado salvo.
	/// </summary>
	private void TickDasChegadasPelaQueda()
	{
		bool chegou = false;
		foreach (EloDaSaga elo in _cadeia)
		{
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est is not { Fase: FaseDaSaga.EmCurso or FaseDaSaga.Contando }) continue;
			foreach (ChefeDaSaga ficha in elo.Chefes)
			{
				if (ficha.ChegaQuandoCair.Length == 0) continue;
				EstadoDoChefe? ec = est.Chefes.Find(c => string.Equals(c.Molde, ficha.Molde, StringComparison.OrdinalIgnoreCase));
				if (ec is not { Fase: FaseDoChefe.ACaminho }) continue;
				if (est.Chefes.Find(c => string.Equals(c.Molde, ficha.ChegaQuandoCair, StringComparison.OrdinalIgnoreCase))
					is not { Fase: FaseDoChefe.Derrotado or FaseDoChefe.Consumido }) continue;
				if (!ec.ChegadaArmada)
				{
					ec.ChegadaArmada = true;
					ec.ChegaEm = _relogioDoMundo + Math.Max(0, ficha.SegundosAposAQueda);
					continue;
				}
				if (_relogioDoMundo < ec.ChegaEm || SagaEsperaOPlaneta(elo, ec)) continue;
				NascerChefeDaSaga(elo, est, ec);
				chegou = true;
			}
		}
		if (chegou) SalvarSagas();
	}

	/// <summary>
	/// A PROXIMA ETAPA DA SAGA ESTA VINDO: um chefe do elo a caminho pela queda de outro que ja caiu (as Forcas Ginyu depois do Cui, o Freeza
	/// depois do Ginyu). E o que segura a tropa no planeta entre uma etapa e outra (`TickDaTropa`).
	/// </summary>
	private static bool ProximaEtapaVem(EloDaSaga elo, EstadoDoElo est) =>
		est.Fase == FaseDaSaga.EmCurso && elo.Chefes.Any(f => f.ChegaQuandoCair.Length > 0
			&& est.Chefes.Find(c => string.Equals(c.Molde, f.Molde, StringComparison.OrdinalIgnoreCase)) is { Fase: FaseDoChefe.ACaminho }
			&& est.Chefes.Find(c => string.Equals(c.Molde, f.ChegaQuandoCair, StringComparison.OrdinalIgnoreCase))
				is { Fase: FaseDoChefe.Derrotado or FaseDoChefe.Consumido });

	/// <summary>
	/// (bancada e palco) A CHEGADA ARMADA VENCE AGORA: o relogio do mundo nao anda dentro de uma bancada, e o minuto da espera seria um minuto
	/// parado. So adianta quem ja tem a chegada armada -- quem ainda espera a queda continua esperando.
	/// </summary>
	internal void ApressarAsChegadasPelaQuedaDeTeste()
	{
		foreach (EstadoDoElo est in _sagas.Elos)
			foreach (EstadoDoChefe ec in est.Chefes)
				if (ec.Fase == FaseDoChefe.ACaminho && ec.ChegadaArmada) ec.ChegaEm = _relogioDoMundo;
	}

	// =====================================================================
	// A FILA DAS PODS
	// =====================================================================
	/// <summary>Onde caiu a pod de cada chefe que chegou de pod nesta sessao, por (elo, molde) -- a fila das Forcas Ginyu sai da do primeiro.</summary>
	private readonly Dictionary<(string Elo, string Molde), (ZoneKey Zona, Vec2 Onde)> _podDoChefe = [];

	/// <summary>Onde quem pousou na fila espera a vez (o ponto ao lado da propria pod), pelo id do corpo. So memoria.</summary>
	private readonly Dictionary<int, Vec2> _esperaNaFila = [];

	/// <summary>
	/// Os TILES ENTRE UMA POD E A SEGUINTE da fila: as cinco cabem numa tela (doze tiles do Guldo ao Ginyu -- com quatro, dezesseis, e a foto da
	/// r3 nao as pegava juntas).
	/// </summary>
	internal const int TilesEntrePodsDaFila = 3;

	/// <summary>Pra que lado a fila de cada primeiro sai (+1 leste, -1 oeste), por (elo, molde do primeiro). So memoria.</summary>
	private readonly Dictionary<(string Elo, string Molde), int> _ladoDaFila = [];

	/// <summary>
	/// A POD DE QUEM ABRE UMA FILA (o Guldo): sorteada como a de todo chefe, longe das pods que ja cairam, e SO ONDE A FILA INTEIRA CABE em
	/// terra firme -- a leste ou, nao cabendo, a oeste (Namek e mais agua que chao, e uma pod no lago ou no meio das arvores quebraria a fila).
	/// Sem fila atras dele, sem mapa, ou sem lugar em que ela caiba, a pod de sempre.
	/// </summary>
	private Vec2? PousoDoPrimeiroDaFila(EloDaSaga elo, ChefeDaSaga ficha, ZoneKey zona)
	{
		const int T = ZoneCollision.TileSize;
		int vagas = elo.Chefes.Count(c => string.Equals(c.PodAoLadoDe, ficha.Molde, StringComparison.OrdinalIgnoreCase));
		if (vagas == 0 || MapaDaZonaOuCatalogo(zona) is not { } mapa) return PousoDaPodDoChefe(zona);
		for (int i = 0; i < 40; i++)
		{
			if (PousoSorteadoEm(zona, naveGrande: false) is not { } p) break;
			if (!_podsDosChefes.TrueForAll(q => !q.Zona.Equals(zona) || Vec2.Distance(q.Onde, p) >= PatrulhaGalactica.TilesEntrePods * T)) continue;
			int lado = AFilaCabe(mapa, p, vagas, +1) ? 1 : AFilaCabe(mapa, p, vagas, -1) ? -1 : 0;
			if (lado == 0) continue;
			_ladoDaFila[(elo.Id, ficha.Molde)] = lado;
			_podsDosChefes.Add((zona, p));
			return p;
		}
		return PousoDaPodDoChefe(zona);
	}

	/// <summary>As `vagas` pods depois desta, para este lado, caem todas em terra firme (a folga do pod, a mesma do pouso sorteado)?</summary>
	private static bool AFilaCabe(ZoneCollision mapa, Vec2 p, int vagas, int lado)
	{
		const int T = ZoneCollision.TileSize;
		int cx = (int)MathF.Floor(p.X / T), cy = (int)MathF.Floor(p.Y / T);
		for (int k = 1; k <= vagas; k++)
			if (!PousoSorteado.TerraFirme(mapa, cx + lado * k * TilesEntrePodsDaFila, cy, PousoSorteado.FolgaDoPod)) return false;
		return true;
	}

	/// <summary>
	/// O LUGAR DA POD NA FILA: a `TilesEntrePodsDaFila` tiles da anterior, pro lado que o primeiro escolheu (a vaga e a ordem da lista), no
	/// ponto livre mais perto. Sem a pod do primeiro nesta zona (ele nao chegou de pod, ou chegou noutro lugar), a pod cai num lugar sorteado,
	/// como a de todo chefe.
	/// </summary>
	private Vec2? PousoNaFilaDasPods(EloDaSaga elo, ChefeDaSaga ficha, ZoneKey zona)
	{
		if (!_podDoChefe.TryGetValue((elo.Id, ficha.PodAoLadoDe), out (ZoneKey Zona, Vec2 Onde) primeira) || !primeira.Zona.Equals(zona))
			return PousoDaPodDoChefe(zona);
		int lado = _ladoDaFila.GetValueOrDefault((elo.Id, ficha.PodAoLadoDe), 1);
		int vaga = VagaNaFilaDasPods(elo, ficha);
		Vec2 alvo = primeira.Onde + new Vec2(lado * vaga * TilesEntrePodsDaFila * ZoneCollision.TileSize, 0);
		Vec2 onde = MapaDaZonaOuCatalogo(zona)?.PontoLivrePerto(alvo) ?? alvo;
		_podsDosChefes.Add((zona, onde));
		return onde;
	}

	/// <summary>A vaga desta pod na fila (1 = logo ao lado da primeira), pela ordem da lista do elo.</summary>
	private static int VagaNaFilaDasPods(EloDaSaga elo, ChefeDaSaga ficha) =>
		1 + Math.Max(0, Array.IndexOf(elo.Chefes.Where(c => string.Equals(c.PodAoLadoDe, ficha.PodAoLadoDe, StringComparison.OrdinalIgnoreCase)).ToArray(), ficha));

	/// <summary>A pod caiu: o lugar dela fica anotado (a fila sai dela), e quem pousou na fila espera a vez ao lado dela.</summary>
	private void AnotarAPodDoChefe(EloDaSaga elo, ChefeDaSaga ficha, ZoneKey zona, Vec2 pod, ServerPlayer npc)
	{
		_podDoChefe[(elo.Id, ficha.Molde)] = (zona, pod);
		if (ficha.PodAoLadoDe.Length > 0) _esperaNaFila[npc.Id] = npc.Pos;
	}

	/// <summary>
	/// O TIQUE DE QUEM ESPERA NA FILA DAS PODS -- o ramo dele no `ObservandoOParceiro`. Devolve verdade quando ele e da fila: fica no ponto ao
	/// lado da propria pod, olhando quem esta lutando no elo (sem ninguem lutando, olha pra onde ja olhava).
	/// </summary>
	private bool EsperaNaFilaDasPods(ObservadorDaSaga o, ServerPlayer npc, double dt)
	{
		// (2026-11-13, o pedido 232) ...e quem saiu da nave do elo (o Dabura, ao lado da do Babidi) espera do mesmo jeito, na vaga dele
		if ((o.Ficha.PodAoLadoDe.Length == 0 && !o.Ficha.AoLadoDaNave) || !_esperaNaFila.TryGetValue(npc.Id, out Vec2 ponto)) return false;
		AndarAteAEspera(npc, ponto, QuemLutaNoElo(o.Est, npc) ?? npc, dt, folgaEmTiles: 0.6f);
		return true;
	}

	/// <summary>O chefe do elo que esta lutando agora nesta zona (no mundo e sem observar), fora este corpo. Nulo = ninguem.</summary>
	private ServerPlayer? QuemLutaNoElo(EstadoDoElo est, ServerPlayer eu)
	{
		foreach (EstadoDoChefe ec in est.Chefes)
			if (ec.Fase == FaseDoChefe.NoMundo && _players.TryGetValue(ec.Corpo, out ServerPlayer? c) && !ReferenceEquals(c, eu)
				&& c.Zone.Equals(eu.Zone) && !_observadoresDaSaga.ContainsKey(c.Id))
				return c;
		return null;
	}

	// =====================================================================
	// A VELOCIDADE DO MOLDE
	// =====================================================================
	/// <summary>
	/// O MULTIPLICADOR DO PASSO DESTE CORPO pelo molde dele (`MoldeDeNpc.Velocidade`): o Burter, *"veloz"* (o dono), anda mais depressa que
	/// o corpo dele andaria. Jogador e NPC sem molde andam no 1.
	/// </summary>
	private static float VelocidadeDoMolde(ServerPlayer npc) =>
		npc.Papel?.Molde is { Velocidade: > 0 } m ? (float)m.Velocidade : 1f;
}
