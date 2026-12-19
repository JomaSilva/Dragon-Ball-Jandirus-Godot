using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagbabidi` (2026-11-13, o pedido 232; `Client/RoboDaSagaDoBabidi.cs`): a cadeia do zero com tudo que vem
/// antes do Boo vencido, o Boo da cadeia entregue ao palco do Boo, o jogador posto de frente pro Babidi, o que o robo le do golpe (se ele
/// saiu, se encostou), o Boo levado pra longe por um corredor de chao e os tres lado a lado pra foto. O resto e de quem ja existia: o BP, o
/// chefe, a derrota, os dias e a posicao sao do palco da saga Saiyajin (`PalcoSY_*`); a fila das cenas, a chegada apressada e a saida dos
/// corpos da foto, do das Forcas Ginyu (`PalcoGN_*`); o estado do Boo, o relogio da divisao, o Boo sem cerebro e a saida dele, do palco do Boo
/// (`PalcoBoo_*`); a vida de um corpo e a carencia, do da tropa (`PalcoT_*`); o corpo sem cerebro, do da gosma (`PalcoGosma_SemCerebro`).
/// (2026-11-13, o pedido 232j) E o Fat Boo em pedacos com o jogador a um tile dele, a absorcao de cauda no livro -- a cena da recusa (T7b).
/// (o pedido 232k) E a mesma cena com qualquer chefe da cadeia (`PalcoBB_AbsorverOChefeCaido`), pros robos das Forcas Ginyu e do torneio do Cell.
///
/// Os gestos sob teste passam pelas portas de producao -- o tique das sagas e a virada do dia, a nave que o marco ergue e o fim do elo tira
/// (`GameServer.NaveDaSaga.cs`), a morte do chefe, o `TickDoBoo` com o `TickDoBabidi` dentro, o passo do Babidi no tique da IA, o soco do
/// jogador pelo pacote do cliente --; o palco so arma o lugar e encurta a espera.
/// </summary>
public partial class GameServer
{
	/// <summary>O elo da cadeia que tem a nave do Babidi (o `"boo"` do `npcs.json`).</summary>
	private const string EloDoPalcoBB = "boo";

	/// <summary>
	/// A quantos pixels do Babidi o jogador fica pro soco da T6: dentro do alcance do soco (`CombatKnobs.Alcance`, 40) com folga, e nao em
	/// cima dele.
	/// </summary>
	private const float DistanciaDoSocoBB = 36f;

	/// <summary>
	/// T1: a cadeia do zero com TUDO QUE VEM ANTES DO BOO VENCIDO (o elo dele e a vez), sem nave, sem Babidi e sem cena esperando, e o jogador
	/// com este BP ganho. A ordem e a da lista do `npcs.json`: um elo novo antes do Boo entra vencido sem ninguem escrever o nome dele aqui.
	/// </summary>
	internal void PalcoBB_Preparar(int id, double ganho)
	{
		foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
		TirarOBabidi();
		foreach (EloDaSaga e in _cadeia) TirarANaveDoElo(e);
		_sagas = new EstadoDasSagas { UltimoDiaVisto = DiaDoMundo };
		bool antesDoBoo = true;
		foreach (EloDaSaga e in _cadeia)
		{
			var est = new EstadoDoElo { Id = e.Id };
			if (string.Equals(e.Id, EloDoPalcoBB, StringComparison.OrdinalIgnoreCase)) antesDoBoo = false;
			else if (antesDoBoo) { est.Disparou = true; est.Fase = FaseDaSaga.Vencida; }
			_sagas.Elos.Add(est);
		}
		_podDoChefe.Clear();
		_esperaNaFila.Clear();
		_ladoDaFila.Clear();
		_cenasDePodNaFila.Clear();
		_sagasPorRetomar = false;
		SalvarSagas();
		PalcoBB_Ganho(id, ganho);
	}

	// (2026-12-17, o pedido 421) A saga conta o ganho desde o nascimento. Preservar a origem inclusive na conta antiga da bancada.
	internal void PalcoBB_Ganho(int id, double ganho)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return;
		double origem = pl.Ficha.bpDeNascimento >= 0 ? pl.Ficha.bpDeNascimento : TetoDoNascimento(pl.Race, pl.Ficha.Class);
		PalcoSY_Bp(id, origem + ganho);
	}

	/// <summary>
	/// T5: O BOO DA CADEIA (o que a queda do Dabura despertou ao lado da nave) PASSA A SER O DO PALCO DO BOO -- o estado, o relogio da divisao,
	/// o corpo sem cerebro e a saida dele sao as portas `PalcoBoo_*`, que la olham o Boo que o proprio palco fez nascer. Devolve o id dele, ou 0
	/// se o Boo ainda nao esta no mundo.
	/// </summary>
	internal int PalcoBB_AdotarOBoo()
	{
		EstadoDoChefe? ec = _sagas.Do(EloDoPalcoBB)?.Chefes.Find(c =>
			c.Fase == FaseDoChefe.NoMundo && string.Equals(c.Molde, SagaDoBuu.Molde, StringComparison.OrdinalIgnoreCase));
		if (ec == null || !_players.ContainsKey(ec.Corpo)) return 0;
		_ecDoPalcoBoo = ec;
		return ec.Corpo;
	}

	/// <summary>
	/// T6: O JOGADOR DE FRENTE PRO BABIDI, a um passo dele e do lado DE LA do Boo (o Babidi entre os dois), com o olhar cravado nele pelas
	/// portas de producao do salto e do olhar (`CravarPosicao`, `CravarOlhar` -- a tela do jogador vira junto). O soco que vem depois e o
	/// do cliente. Devolve se o Babidi ficou dentro do alcance do soco.
	/// </summary>
	internal bool PalcoBB_DeFrenteProBabidi(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || BabidiNoMundo() is not { } b || OFatBooDaCadeia() is not { } gordo
			|| !b.Zone.Equals(pl.Zone)) return false;
		Vec2 doBoo = b.Pos - gordo.Boo.Pos;
		Vec2 lado = doBoo.LengthSquared > 1 ? doBoo.Normalized() : new Vec2(-1, 0);
		Vec2 ponto = b.Pos + lado * DistanciaDoSocoBB;
		CravarPosicao(pl, MapaDaZonaOuCatalogo(pl.Zone)?.PontoLivrePerto(ponto) ?? ponto);
		CravarOlhar(pl, MoveRules.FacingFrom(b.Pos - pl.Pos, pl.Facing));
		return Vec2.Distance(pl.Pos, b.Pos) <= CombatKnobs.Alcance;
	}

	/// <summary>
	/// T6: QUANTOS GOLPES JA ENCOSTARAM NESTE CORPO (o contador do funil unico do dano, `CombatState.GolpesQueFeriram`: anda tambem no corpo
	/// que nao se fere, e nao anda no que o golpe nem toca), e se ele esta de pe. (-1, falso) = o corpo nao esta no mundo.
	/// </summary>
	internal (long Tocaram, bool DePe) PalcoBB_GolpesNoCorpo(int id) =>
		_players.TryGetValue(id, out ServerPlayer? c) ? (c.Combate.GolpesQueFeriram, !c.Ficha.KO && !c.Ficha.dead) : (-1L, false);

	/// <summary>
	/// T6: O PRAZO DA POSE DE ATAQUE DESTE CORPO (`ServerPlayer.AtaqueAte`, ms): o `Atacar` de producao o escreve em todo golpe que passa
	/// das recusas, acerte ou nao. O robo compara antes e depois -- e a prova de que o soco SAIU, que a vida intacta do Babidi sozinha nao da.
	/// </summary>
	internal long PalcoBB_UltimoGolpeDe(int id) => _players.TryGetValue(id, out ServerPlayer? c) ? c.AtaqueAte : 0L;

	/// <summary>
	/// T7: O BABIDI DE VOLTA AO LADO DO BOO, pelo mesmo salto que o tique dele da quando fica pra tras de vez (`AoLadoDoBoo`) -- so pra armar o
	/// comeco da regua do "segue": um soco da T6 que encoste nele (o corpo que nao se fere apanha como qualquer um) pode te-lo arremessado pra
	/// tras de uma pedra, de onde ele nao volta andando em linha reta. Devolve se ele foi posto.
	/// </summary>
	internal bool PalcoBB_BabidiAoLadoDoBoo()
	{
		if (OFatBooDaCadeia() is not { } gordo || BabidiNoMundo() is not { } b || !b.Zone.Equals(gordo.Boo.Zone)) return false;
		Transportar(b, b.Zone, AoLadoDoBoo(gordo.Boo));
		return true;
	}

	/// <summary>
	/// T7: O FAT BOO E LEVADO PRA LONGE DO BABIDI -- oito tiles (ou seis, cinco, quatro), no primeiro dos oito rumos em que o destino e chao e
	/// o caminho RETO do Babidi ate la esta livre a pe: ele anda em linha reta, sem dar a volta em parede nem em agua, e so reaparece ao lado do
	/// Boo alem dos <see cref="SagaDoBuu.TilesPraOBabidiSaltar"/> -- um destino atras de uma pedra o deixaria preso sem culpa da regra. O Babidi
	/// tem de ficar a pelo menos quatro tiles do destino (o Boo que passa por cima dele nao o deixa pra tras). Devolve quantos tiles o Boo
	/// andou, ou 0 se nenhum rumo serviu.
	/// </summary>
	internal int PalcoBB_LevarOBoo()
	{
		if (OFatBooDaCadeia() is not { } gordo || BabidiNoMundo() is not { } b || !b.Zone.Equals(gordo.Boo.Zone)
			|| MapaDaZonaOuCatalogo(gordo.Boo.Zone) is not { } mapa) return 0;
		const float T = ZoneCollision.TileSize;
		ServerPlayer boo = gordo.Boo;
		(float X, float Y)[] rumos = [(1, 0), (-1, 0), (0, 1), (0, -1), (0.7f, 0.7f), (-0.7f, 0.7f), (0.7f, -0.7f), (-0.7f, -0.7f)];
		foreach (int tiles in new[] { 8, 6, 5, 4 })
			foreach ((float dx, float dy) in rumos)
			{
				Vec2 destino = boo.Pos + new Vec2(dx * tiles * T, dy * tiles * T);
				if (!mapa.ServeDeChao((int)MathF.Floor(destino.X / T), (int)MathF.Floor(destino.Y / T))) continue;
				if (Vec2.Distance(destino, b.Pos) < 4 * T) continue;
				if (MoveRules.PathOccupied(mapa, b.Pos, destino)) continue;
				Transportar(boo, boo.Zone, destino);
				return tiles;
			}
		return 0;
	}

	/// <summary>A skill da absorcao de cauda ("Tail Absorb"): a do bio-androide, que o meio-sangue de pai bio-androide tem na arvore.</summary>
	private const string AbsorcaoDeCaudaBB = "/datum/skill/general/bioabsorb";

	/// <summary>
	/// T7b (o pedido 232j): O FAT BOO DA CADEIA EM PEDACOS, E O JOGADOR A UM TILE DELE COM A ABSORCAO DE CAUDA NO LIVRO. O Boo se desfaz pela
	/// porta que o golpe letal fora do ki abre no Majin (`CombatState.Desfazer`); o jogador ganha a skill pela porta do ensino (`Livro.Dar`) e e
	/// posto ao lado dele -- do lado DE LA do Babidi -- pelo salto e pelo olhar de producao. O "Absorver" que vem depois e o do cliente. Devolve
	/// se o Boo ficou caido, vivo e ao alcance da absorcao de um corpo que tem os orgaos dela.
	/// </summary>
	internal bool PalcoBB_BooEmPedacosAoMeuLado(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || OFatBooDaCadeia() is not { } gordo || !gordo.Boo.Zone.Equals(pl.Zone)) return false;
		ServerPlayer boo = gordo.Boo;
		boo.Combate.Desfazer();
		pl.Livro.Dar(AbsorcaoDeCaudaBB);
		Vec2 doBabidi = BabidiNoMundo() is { } b ? boo.Pos - b.Pos : new Vec2(1, 0);
		Vec2 lado = doBabidi.LengthSquared > 1 ? doBabidi.Normalized() : new Vec2(1, 0);
		Vec2 ponto = boo.Pos + lado * ZoneCollision.TileSize;
		CravarPosicao(pl, MapaDaZonaOuCatalogo(pl.Zone)?.PontoLivrePerto(ponto) ?? ponto);
		CravarOlhar(pl, MoveRules.FacingFrom(boo.Pos - pl.Pos, pl.Facing));
		return boo.Ficha.KO && boo.Combate.Desfeito && !boo.Ficha.dead && Vec2.Distance(pl.Pos, boo.Pos) <= RaioDaAbsorcao
			   && TemOrgaosDeAbsorcao(pl);
	}

	/// <summary>T7b: este corpo tem uma execucao de absorcao ABERTA agora (os cinco segundos do bio-androide correndo)?</summary>
	internal bool PalcoBB_ExecucaoAberta(int id) => _execucoesDoBio.ContainsKey(id);

	/// <summary>
	/// T7b: O PALCO DE VOLTA -- o Boo inteiro e de pe (a cura que a morte negada da, `Curar`: a divisao da T8 nao acontece com ele caido) e o
	/// jogador sem a skill emprestada. Devolve se havia uma execucao de absorcao aberta por este jogador -- a que a recusa nao deixa abrir --,
	/// e a fecha.
	/// </summary>
	internal bool PalcoBB_BooDePeDeNovo(int id)
	{
		bool aberta = _execucoesDoBio.Remove(id);
		if (_players.TryGetValue(id, out ServerPlayer? pl)) pl.Livro.Esquecer(AbsorcaoDeCaudaBB);
		if (OFatBooDaCadeia() is { } gordo && gordo.Boo.Ficha.KO) gordo.Boo.Combate.Curar();
		return aberta;
	}

	/// <summary>
	/// (2026-11-13, o pedido 232k) A CENA DA RECUSA COM QUALQUER CHEFE DA CADEIA -- pros robos das outras sagas (`--diagginyu`,
	/// `--diagtorneiocell`): o chefe deste molde que a cadeia tem no mundo VEM PRO LADO DO JOGADOR (um tile a leste, num ponto de chao, pelo
	/// salto de producao), no chao, e cai pelo nocaute de producao; o jogador, tambem no chao, ganha a absorcao de cauda no livro e aperta o
	/// "Absorver" pela porta de producao do verbo (`UsarHabilidade`, a mesma que o pacote do cliente chama). O chefe e quem vem -- e nao o
	/// jogador que vai -- porque ele caca o planeta voando, e sobre a agua nao ha onde por o jogador ao lado dele; e os dois ficam no chao
	/// porque o verbo so alcanca quem esta no mesmo andar (`AlcancaPelaAltura`). Devolve se a cena armou (o chefe caido, vivo, ao alcance e no
	/// andar de quem tem os orgaos da absorcao, e nenhum OUTRO caido ao alcance, que o verbo absorveria no lugar dele), o que o jogador ouviu,
	/// se uma execucao ficou aberta, e a conta da cena, pra frase da regua. A frase vai pro chat dele pelo `Avisar` de sempre -- e a foto e dela.
	/// </summary>
	internal (bool Armou, string Ouviu, bool ExecucaoAberta, string Como) PalcoBB_AbsorverOChefeCaido(int id, string molde)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl) || PalcoSY_Chefe(molde) is not { } c || !c.Corpo.Zone.Equals(pl.Zone))
			return (false, "", false, "sem o chefe na zona do jogador");
		ServerPlayer chefe = c.Corpo;
		_ondeOChefeEstavaBB = (chefe.Id, chefe.Pos, chefe.Voando, chefe.Altitude);
		chefe.CenaSegundos = 0;
		chefe.Voando = false;
		chefe.Altitude = 0f;
		Vec2 ponto = pl.Pos + new Vec2(ZoneCollision.TileSize, 0);
		Transportar(chefe, pl.Zone, MapaDaZonaOuCatalogo(pl.Zone)?.PontoLivrePerto(ponto) ?? ponto);
		chefe.Combate.Nocautear(600);
		pl.Voando = false;
		pl.Altitude = 0f;
		pl.Livro.Dar(AbsorcaoDeCaudaBB);
		CravarOlhar(pl, MoveRules.FacingFrom(chefe.Pos - pl.Pos, pl.Facing));
		int outrosCaidos = ZoneList(pl.Zone.Hash).Count(o => o != pl && o != chefe && o.Ficha.KO && !o.Ficha.dead
															&& Vec2.Distance(o.Pos, pl.Pos) <= RaioDaAbsorcao);
		float tiles = Vec2.Distance(pl.Pos, chefe.Pos) / ZoneCollision.TileSize;
		bool armou = chefe.Ficha.KO && !chefe.Ficha.dead && Vec2.Distance(pl.Pos, chefe.Pos) <= RaioDaAbsorcao && AlcancaPelaAltura(pl, chefe)
					 && TemOrgaosDeAbsorcao(pl) && outrosCaidos == 0;
		string como = $"o chefe caido {chefe.Ficha.KO}, a {tiles:0.#} tile(s), no mesmo andar {AlcancaPelaAltura(pl, chefe)}; outros caidos ao alcance {outrosCaidos}";
		_prontoAbsorver.Remove(id);
		List<string> ouviu = Ouvir(() => UsarHabilidade(pl, "absorver"));
		return (armou, string.Join(" | ", ouviu), _execucoesDoBio.ContainsKey(id), como);
	}

	/// <summary>Onde o chefe da cena da recusa estava antes de vir pro lado do jogador (o corpo, o lugar, o voo e a altura): ele volta pra la.</summary>
	private (int Chefe, Vec2 Onde, bool Voando, float Altitude)? _ondeOChefeEstavaBB;

	/// <summary>
	/// (o pedido 232k) O PALCO DE VOLTA: a execucao (se abriu) fechada, o jogador sem a skill emprestada, e o chefe deste molde de pe, inteiro
	/// (`Curar`) e de volta onde estava, pro resto do roteiro do robo.
	/// </summary>
	internal void PalcoBB_ChefeDePeDeNovo(int id, string molde)
	{
		_execucoesDoBio.Remove(id);
		if (_players.TryGetValue(id, out ServerPlayer? pl)) pl.Livro.Esquecer(AbsorcaoDeCaudaBB);
		if (PalcoSY_Chefe(molde) is not { } c) return;
		ServerPlayer chefe = c.Corpo;
		if (chefe.Ficha.KO) chefe.Combate.Curar();
		if (_ondeOChefeEstavaBB is { } antes && antes.Chefe == chefe.Id)
		{
			Transportar(chefe, chefe.Zone, antes.Onde);
			chefe.Voando = antes.Voando;
			chefe.Altitude = antes.Altitude;
		}
		_ondeOChefeEstavaBB = null;
	}

	/// <summary>
	/// T9: A FOTO DOS TRES, lado a lado e de frente pra camera -- o Pui Pui, o Dabura e o Babidi pelo `NascerNpc` de producao (a folha, o
	/// cabelo e a falta de roupa que o molde da), SEM CEREBRO -- estatuas -- e olhando pro sul, dois tiles um do outro, na altura do jogador (a
	/// faixa livre da tela). E, de contra-exemplo, UM DEMON COMUM com a folha antiga (`Demon - Form 1`) tirada da lista da raca no
	/// catalogo, e nao do indice reservado: e nele que a tela poe os olhos de gente que o Dabura nao tem. Ele nasce pelo molde do Dabura (a
	/// raca Demon, o genero) e troca so o indice do corpo, pela porta que reapresenta a aparencia (`TrocarAparencias`). Devolve os ids, na
	/// ordem Pui Pui, Dabura, Babidi, Demon comum; sai do mundo pelo `PalcoGN_TirarOsSeis`.
	/// </summary>
	internal List<int> PalcoBB_OsTresLadoALado(int id)
	{
		var ids = new List<int>();
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return ids;
		const float T = ZoneCollision.TileSize;
		string[] moldes = ["pui_pui", "dabura", SagaDoBuu.MoldeDoBabidi, "dabura"];
		for (int i = 0; i < moldes.Length; i++)
		{
			if (NascerNpc(moldes[i], pl.Zone, pl.Pos + new Vec2((i - 1.5f) * 2 * T, 0), (ulong)(9_232_000 + i)) is not { } c) continue;
			c.Cerebro = null;
			c.Facing = Facing.South;
			c.Moving = false;
			if (i == 3)
			{
				int naLista = _visual?.CorposDe(c.Race).Para(c.Genero)
					.FindIndex(f => System.IO.Path.GetFileNameWithoutExtension(f) == "Demon - Form 1") ?? -1;
				if (naLista < 0) { RemoverNpc(c); continue; }
				c.Visual.Corpo = naLista;
				TrocarAparencias(c);
			}
			ids.Add(c.Id);
		}
		return ids;
	}

	// (2026-12-17, o pedido 421) Passa pela mesma porta do C depois do inicio do dreno.
	// (2026-12-17, o pedido 422) O figurante guarda a vaga enquanto o cliente volta pela porta para assistir.
	internal int PalcoBB_Ceder422(int eu)
	{
		if (!_players.TryGetValue(eu, out var pl) || !DaVez422(pl) || !Arenas422.Escura(pl.Zone)) return 0;
		var outro = GcForjar("Guerreiro", pl.Zone, LugarDaLuta422(true, 1), []);
		outro.VoltaDaNave422 = pl.VoltaDaNave422;
		outro.Observador422 = true;
		_fila422.Add(outro);
		SairDoDuelo422(pl);
		return outro.Id;
	}

	internal void PalcoBB_Devolver422(int id)
	{
		if (!_players.TryGetValue(id, out var outro) || outro.Peer != null || outro.Name != "Guerreiro") return;
		SairDoDuelo422(outro);
		GcRecolher(outro);
	}

	internal void PalcoBB_Fechar422(int id, int eu)
	{
		if (_players.TryGetValue(id, out var y) && _players.TryGetValue(eu, out var pl)) DerrubarYakon422(y, pl);
	}

	// (2026-12-17, o pedido 423) So no palco, vestir o controle de Ki de quem sabe acender a aura e devolver as pericias no fim.
	private readonly Dictionary<int, (double Reunir, double Controle)> _antes423 = [];
	internal void PalcoBB_Controle423(int id, bool valor)
	{
		if (!_players.TryGetValue(id, out var pl)) return;
		var f = pl.Ficha;
		if (valor)
		{
			_antes423.TryAdd(id, (f.MeditateGivesKiRegen, f.canPower));
			f.MeditateGivesKiRegen = f.canPower = 1;
			f.stamina = f.maxstamina;
		}
		else if (_antes423.Remove(id, out var antes))
		{
			PararCarga(pl);
			(f.MeditateGivesKiRegen, f.canPower) = antes;
		}
	}

	internal void PalcoBB_Carregar421(int id, bool valor)
	{
		if (!_players.TryGetValue(id, out var pl)) return;
		double anterior = pl.Ficha.MeditateGivesKiRegen;
		try
		{
			pl.Ficha.MeditateGivesKiRegen = 1;
			Carregar(pl, valor);
		}
		finally { pl.Ficha.MeditateGivesKiRegen = anterior; }
	}

	internal void PalcoBB_Costas421(int id)
	{
		if (_players.TryGetValue(id, out var chefe)) chefe.Facing = Facing.North;
	}

	// (2026-12-17, o pedido 421) T9d. As duas folhas novas vistas de frente e de perfil, nas poses que os NPCs usam em jogo.
	// (2026-12-17, o pedido 421) A pose de ataque dos NPCs viaja no mesmo snapshot que o cliente recebe em combate.
	internal void PalcoBB_Golpe421(int id)
	{
		if (_players.TryGetValue(id, out var chefe)) chefe.AtaqueAte = NowMs() + Jandirus.Net.Protocol.AttackPoseMs;
	}

	// (2026-12-17, o pedido 421) A dupla posa numa clareira, sem confundir o retrato com os corpos que cairam na luta da nave.
	internal Vec2 PalcoBB_Clareira421(int id, Vec2 origem)
	{
		if (_players.TryGetValue(id, out var pl) && MapaDaZonaOuCatalogo(pl.Zone) is { } mapa
			&& ClareiraLongeBab(mapa, origem, 22) is { } livre)
		{
			TirarOPovoDePertoBab(pl.Zone, livre, 8);
			return livre;
		}
		return origem;
	}

	internal List<int> PalcoBB_Dupla421(int id, bool perfil)
	{
		var ids = new List<int>();
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return ids;
		string[] moldes = ["yakon", "dabura"];
		for (int i = 0; i < moldes.Length; i++)
		{
			// (2026-12-17, o pedido 425) Os dois ao lado do humano, todos com os pes na mesma linha.
			Vec2 pos = pl.Pos + new Vec2(i == 0 ? -60 : 60, 0);
			if (NascerNpc(moldes[i], pl.Zone, pos, (ulong)(9_421_000 + i)) is not { } c) continue;
			c.Cerebro = null;
			c.Facing = !perfil ? Facing.South : i == 0 ? Facing.East : Facing.West;
			c.Moving = false;
			ids.Add(c.Id);
		}
		return ids;
	}
}
