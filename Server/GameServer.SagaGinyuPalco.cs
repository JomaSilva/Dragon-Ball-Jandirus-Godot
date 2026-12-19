using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagginyu` (2026-11-05, o pedido 230): a cadeia do zero com a saga Saiyajin vencida, o jogador levado a
/// Namek, a chegada armada que vence agora, as pods da fila e os seis lado a lado pra foto. O resto (o BP, o chefe, a derrota, os dias) e o
/// palco da saga Saiyajin (`GameServer.SagaSaiyajinPalco.cs`). Os gestos sob teste passam pelas portas de producao (o tique das sagas, a
/// virada do dia, a morte do chefe, a IA); o palco so arma o lugar e encurta a espera.
/// </summary>
public partial class GameServer
{
	/// <summary>G1: a cadeia do zero com o Freeza no Vegeta e a saga Saiyajin VENCIDOS (Namek e a vez), e o jogador com este BP.</summary>
	internal void PalcoGN_Preparar(int id, double bp)
	{
		foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
		_sagas = new EstadoDasSagas { UltimoDiaVisto = DiaDoMundo };
		foreach (EloDaSaga e in _cadeia) _sagas.Elos.Add(new EstadoDoElo { Id = e.Id });
		foreach (string antes in new[] { "freeza_vegeta", "raditz", "saiyajins" })
			if (_sagas.Do(antes) is { } v) { v.Disparou = true; v.Fase = FaseDaSaga.Vencida; }
		_podDoChefe.Clear();
		_esperaNaFila.Clear();
		_ladoDaFila.Clear();
		_sagasPorRetomar = false;
		SalvarSagas();
		PalcoSY_Bp(id, bp);
	}

	/// <summary>O jogador vai pra Namek, no ponto de nascimento de la.</summary>
	internal bool PalcoGN_IrPraNamek(int id)
	{
		if (!_players.ContainsKey(id)) return false;
		ZoneKey namek = ZoneKey.Premade("Namek");
		MoveToZone(id, namek, PontoDeNascimento(namek));
		return true;
	}

	/// <summary>Ainda ha cena de chegada de pod esperando a vez (as cinco das Forcas Ginyu vao em fila, uma a cada 7 s)?</summary>
	internal bool PalcoGN_CenasNaFila() => _cenasDePodNaFila.Count > 0;

	/// <summary>A chegada pela queda que ja esta armada vence agora (o minuto da espera, encurtado).</summary>
	internal void PalcoGN_ApressarAChegada() => ApressarAsChegadasPelaQuedaDeTeste();

	/// <summary>
	/// A GUERRA LONGE DA FILA, so pra foto das cinco pods: a tropa TODA sai, e o proximo soldado so desembarca daqui a um minuto e meio. Na r5
	/// eles brigavam com os Namekuseijins em volta, e uma explosao derrubou quatro das cinco pods logo depois do pouso (a pod de chefe e obra e
	/// cai com o estrago -- no jogo e o de sempre, como as da saga Saiyajin); e no c2 do agente `tempo`, com so os de perto do fotografo fora,
	/// a guerra foi onde a fila caiu (uma disputa de ki de um soldado com o Cui) e derrubou quatro de novo. Devolve quantos sairam.
	/// </summary>
	internal int PalcoGN_TropaLongeDaFila(int id)
	{
		if (!_players.ContainsKey(id)) return 0;
		int sairam = 0;
		foreach (int s in _tropa.Keys.ToList())
			if (_players.TryGetValue(s, out ServerPlayer? soldado))
			{
				_tropa.Remove(s);
				RemoverNpc(soldado);
				sairam++;
			}
		foreach (string elo in _relogioDaTropa.Keys.ToList())
			_relogioDaTropa[elo] = (_relogioDoMundo + 90, true);
		return sairam;
	}

	/// <summary>Tirada a foto da fila, a tropa volta a desembarcar no passo dela (o proximo soldado no tique seguinte).</summary>
	internal void PalcoGN_TropaDesembarcaDeNovo()
	{
		foreach (string elo in _relogioDaTropa.Keys.ToList())
			_relogioDaTropa[elo] = (_relogioDoMundo, true);
	}

	/// <summary>Onde caiu a pod de cada um das Forcas Ginyu (a fila), na ordem da lista do elo. So quem ja pousou.</summary>
	internal List<Vec2> PalcoGN_PodsDaFila()
	{
		var l = new List<Vec2>();
		foreach (string m in new[] { "guldo", "recoome", "burter", "jeice", "ginyu" })
			if (_podDoChefe.TryGetValue(("freeza_namek", m), out (ZoneKey Zona, Vec2 Onde) p)) l.Add(p.Onde);
		return l;
	}

	/// <summary>
	/// A FOTO DOS SEIS, lado a lado e de frente pra camera: um corpo de cada molde pelo `NascerNpc` de producao (a folha, a pele, o cabelo, a
	/// armadura e o porte que o molde da), SEM CEREBRO -- estatua -- e olhando pro sul, dois tiles um do outro, na ALTURA do jogador (a faixa
	/// livre da tela, entre os paineis do alto e o chat; tres acima, a r3 os escondeu). Devolve os ids, na ordem Cui, Guldo, Recoome, Burter,
	/// Jeice, Ginyu.
	/// </summary>
	internal List<int> PalcoGN_OsSeisLadoALado(int id)
	{
		var ids = new List<int>();
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return ids;
		const float T = ZoneCollision.TileSize;
		string[] moldes = ["cui", "guldo", "recoome", "burter", "jeice", "ginyu"];
		for (int i = 0; i < moldes.Length; i++)
		{
			if (NascerNpc(moldes[i], pl.Zone, pl.Pos + new Vec2((i - 2.5f) * 2 * T, 0), (ulong)(9_230 + i)) is not { } c) continue;
			c.Cerebro = null;
			c.Facing = Facing.South;
			c.Moving = false;
			ids.Add(c.Id);
		}
		return ids;
	}

	/// <summary>Tira do mundo os corpos da foto dos seis.</summary>
	internal void PalcoGN_TirarOsSeis(List<int> ids)
	{
		foreach (int i in ids)
			if (_players.TryGetValue(i, out ServerPlayer? c)) RemoverNpc(c);
	}

	/// <summary>
	/// G12 (2026-11-05, o pedido 231): A FOTO DOS SOLDADOS CARECAS -- um soldado do Freeza de cada uma das seis folhas da tropa, pela porta dos
	/// NPCs (o lugar anda ate sair no sorteio a folha que falta), SEM CEREBRO e olhando pro sul, na fila da foto dos seis. Devolve os ids na
	/// ordem das folhas (`FolhasDaTropa.Folhas`); sai do mundo pelo <see cref="PalcoGN_TirarOsSeis"/>.
	/// </summary>
	internal List<int> PalcoGN_SoldadosLadoALado(int id)
	{
		var porFolha = new int[FolhasDaTropa.Folhas.Length];
		Array.Fill(porFolha, -1);
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return [];
		const float T = ZoneCollision.TileSize;
		for (ulong lugar = 9_300; lugar < 9_700 && porFolha.Contains(-1); lugar++)
		{
			if (NascerNpc("soldado_do_freeza", pl.Zone, pl.Pos, lugar) is not { } s) continue;
			int i = s.Visual.Corpo - FolhasDaTropa.PrimeiroCorpo;
			if (i < 0 || i >= porFolha.Length || porFolha[i] >= 0) { RemoverNpc(s); continue; }
			porFolha[i] = s.Id;
			s.Pos = pl.Pos + new Vec2((i - 2.5f) * 2 * T, 0);
			s.Cerebro = null;
			s.Facing = Facing.South;
			s.Moving = false;
		}
		return [.. porFolha.Where(i => i >= 0)];
	}

	// (2026-12-18, o pedido 429) Foto no desembarque em Namek ou na quinta virada depois da vitoria. A dupla nasce pelo evento real.
	internal (Vec2 Nave, int Mecha, int Cold)? PalcoGN_Foto429(int jogador, bool terra)
	{
		if (!_players.ContainsKey(jogador) || Array.Find(_cadeia, e => e.Id == Namek429) is not { } elo || _moldes?.Get(Namek429) is not { } molde) return null;
		CancelarRevanche429();
		TirarANaveDoElo(elo);
		PalcoGN_Preparar(jogador, 500_000);
		EstadoDoElo namek = Elo(Namek429);
		ServerPlayer? mecha = null, cold = null;
		if (!terra)
		{
			DispararElo(elo, namek, "palco", 500_000);
			if (NaveDoEloNoMundo(elo) != null) return null;
			PalcoSY_PularDias(7);
			if (namek.Chefes.Find(c => c.Molde == "cui") is not { } ec || Corpo(ec) is not { } cui) return null;
			PalcoGN_TropaLongeDaFila(jogador);
			cui.Cerebro = null;
			cui.Facing = Facing.South;
			cui.Moving = false;
		}
		else
		{
			namek.Disparou = true;
			namek.Fase = FaseDaSaga.Vencida;
			namek.Chefes.Add(new EstadoDoChefe { Molde = Namek429, Fase = FaseDoChefe.Derrotado, Bps = Sagas.Pinar(molde, MediaDoServidor()) });
			MarcarRevanche429(namek);
			PalcoSY_PularDias(5);
			if (_sagas.Revanche429 is not { } visita) return null;
			mecha = Corpo(visita.Chefes[0]);
			cold = Corpo(visita.Chefes[1]);
			if (mecha == null || cold == null) return null;
			foreach (ServerPlayer c in new[] { mecha, cold })
			{
				c.Cerebro = null;
				c.Facing = Facing.South;
				c.Moving = false;
			}
		}
		if (NaveDoEloNoMundo(terra ? _visita429 : elo) is not { } nave) return null;
		var pouso = new Vec2(nave.X, nave.Y);
		var frente = pouso + new Vec2(0, ZoneCollision.TileSize);
		MoveToZone(jogador, nave.Zona, MapaDaZonaOuCatalogo(nave.Zona)?.PontoLivrePerto(frente) ?? frente);
		return (pouso, mecha?.Id ?? 0, cold?.Id ?? 0);
	}
}
