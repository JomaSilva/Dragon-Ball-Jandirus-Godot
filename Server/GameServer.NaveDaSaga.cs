using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// (2026-11-13, o pedido 232) A NAVE DE UM ELO -- a do Babidi, na saga do Boo. O dono: *"quando a saga boo começar esses inimigos vao aparecer
/// primeiro perto da nave do babidi, e ao derrota-los o majin boo desperta como fat boo e começa a saga de vdd"*; perguntado, a arte e a
/// `Puran Ship` e ela aparece *"No aviso dos 7 dias"*. O DADO e o bloco `"nave"` do elo (`Npc.NaveDaSaga`) e o `"aoLadoDaNave"` de cada chefe
/// que sai dela; aqui mora o que o servidor faz com isso:
///
///   * O LUGAR E SORTEADO NO DISPARO DO MARCO (<see cref="ErguerANaveDoElo"/>, chamado pelo `DispararElo`): terra firme com a folga da nave
///     grande (sete por sete tiles de chao, longe de todo corpo -- o `PousoSorteadoEm`), e vai pro disco no estado do elo
///     (`EstadoDoElo.TemNave`). Sem chao que sirva, o elo segue sem nave e os chefes nascem como sempre;
///   * A NAVE E OBRA DE CENARIO, como o Enma: sem dono, aparafusada, do mapa (fora do `mundo.json` -- ninguem a leva, a limpeza nao a tira),
///     solida na celula dela e de armadura infinita (nao se quebra). O tipo de catalogo e um por elo (`NaveDaSaga.TipoDaObra`), fora da aba
///     de construcao e sem menu de uso;
///   * ELA E DERIVADA DO ESTADO, a 1 Hz (<see cref="TickDasNavesDasSagas"/>, no `TickDasSagas`): com o elo contando os dias ou em curso e o
///     lugar sorteado, ela esta no mundo -- volta sozinha depois de um reinicio, no mesmo lugar --; acabou o elo (vencido, consumado,
///     cancelado, pulado ou zerado pelo admin) ou o planeta morreu, ela sai. Nao ha gancho em cada porta de fim: e a mesma ideia da tropa;
///   * QUEM SAI DELA NASCE AO LADO (<see cref="PontoAoLadoDaNave"/>, lido pelo `NascerChefeDaSaga`): cada um na vaga dele
///     (`NaveDaSaga.Vaga`), na chegada e na volta de um reinicio. Quem observa espera a vez nessa vaga (o `_esperaNaFila` das pods), e a
///     cena de chegada entra na fila das cenas (dois chegam na mesma virada do dia).
///
/// E O ELO QUE JA TINHA DISPARADO QUANDO O DADO MUDOU (<see cref="AlinharOsElosAoDadoNovo"/>, no boot): ganha os chefes novos de quem os de
/// agora dependem, e a nave -- senao o Boo que vinha pelos dias ficaria esperando pra sempre a queda de um Dabura que o save nao tem.
/// </summary>
public partial class GameServer
{
	/// <summary>A obra de cada nave de elo que esta no mundo agora, pelo id do elo. So memoria: ela e mobilia do mapa, e o tique a repoe.</summary>
	private readonly Dictionary<string, int> _navesDasSagas = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>A obra da nave deste elo, se ela esta no mundo.</summary>
	private Obra? NaveDoEloNoMundo(EloDaSaga elo) =>
		_navesDasSagas.TryGetValue(elo.Id, out int id) ? _noChao.Find(o => o.Id == id) : null;

	/// <summary>(bancada e palco) A nave deste elo no mundo: onde esta, o tipo de catalogo e a armadura. Nulo = nao esta.</summary>
	internal (Vec2 Onde, string Tipo, double Armadura)? NaveDaSagaDeTeste(string elo) =>
		Array.Find(_cadeia, e => string.Equals(e.Id, elo, StringComparison.OrdinalIgnoreCase)) is { } e && NaveDoEloNoMundo(e) is { } o
			? (new Vec2(o.X, o.Y), o.Tipo, o.Armadura) : null;

	// =====================================================================
	// O LUGAR, POR E TIRAR
	// =====================================================================
	// (2026-12-18, o pedido 429) O aviso de Namek e a partida, nao o pouso. Ate o Cui desembarcar,
	// nem uma coordenada gravada pela versao anterior da direito a obra ou colisao no mapa.
	private static bool AguardarOCui429(EloDaSaga elo, EstadoDoElo est) =>
		elo.Id == Namek429 && est.Fase == FaseDaSaga.Contando;

	/// <summary>
	/// O MARCO DISPAROU: a nave do Babidi aparece agora. A de um disparo anterior (o elo re-disparado pelo admin) sai antes, e o lugar e sorteado
	/// de novo.
	/// </summary>
	private void ErguerANaveDoElo(EloDaSaga elo, EstadoDoElo est)
	{
		TirarANaveDoElo(elo);
		est.TemNave = false;
		if (elo.Nave == null || AguardarOCui429(elo, est) || !SortearOLugarDaNave(elo, est)) return;
		PorANaveDoElo(elo, est);
	}

	/// <summary>Sorteia o lugar da nave e o escreve no estado do elo. Falso (com aviso no console) quando nao ha chao que sirva.</summary>
	private bool SortearOLugarDaNave(EloDaSaga elo, EstadoDoElo est)
	{
		// A NAVE FICA O ELO INTEIRO ONDE POUSOU, e as lutas da saga acontecem ao pe dela: o sorteio se repete enquanto o lugar cair num palco
		// de torneio ou junto de um nascimento (`LugarRuimPraNave`). Esgotados os sorteios vale o ultimo -- melhor a nave num lugar ruim que
		// a saga sem ela.
		var zona = ZoneKey.Premade(elo.Planeta);
		Vec2? sorteado = null;
		for (int i = 0; i < NaveDaSaga.SorteiosDoLugar; i++)
		{
			if (PousoSorteadoEm(zona, naveGrande: true) is not { } p) break;
			sorteado = p;
			if (!LugarRuimPraNave(zona, p)) break;
		}
		if (sorteado is not { } lugar)
		{
			GD.PushWarning($"[server] saga '{elo.Id}': nao achei chao pra nave em {elo.Planeta} -- o elo segue sem ela, e os chefes nascem como sempre");
			return false;
		}
		est.TemNave = true;
		est.NaveX = lugar.X;
		est.NaveY = lugar.Y;
		return true;
	}

	/// <summary>
	/// ESTE LUGAR NAO SERVE PRA NAVE DE UM ELO? Dois lugares de terra firme em que ela atrapalharia o elo inteiro: o PALCO DE UM TORNEIO (com
	/// torneio no ar o juiz tira do palco quem nao e da luta -- quem enfrentasse os chefes ao pe da nave seria levado pra fora a cada luta,
	/// e a nave ficaria no meio da arena) e o entorno de um NASCIMENTO (na zona segura ninguem luta, e os chefes sairiam da nave dentro
	/// dela). Os dois com a folga de <see cref="NaveDaSaga.FolgaDoLugarEmTiles"/> em volta: as lutas se espalham ao redor da nave. A conta
	/// do nascimento e a do raio da zona segura, sem a chave de bancada dela -- o lugar da nave nao muda com quem esta medindo.
	/// </summary>
	private bool LugarRuimPraNave(ZoneKey zona, Vec2 lugar)
	{
		int folga = NaveDaSaga.FolgaDoLugarEmTiles;
		foreach (var palco in new[] { _torneioCfg.Terra, _torneioCfg.Alem })
		{
			if (!string.Equals(palco.Zona, zona.Name, StringComparison.OrdinalIgnoreCase)) continue;
			Arena a = palco.Arena;
			if (new Arena(a.X1 - folga, a.Y1 - folga, a.X2 + folga, a.Y2 + folga).ContemEm(lugar)) return true;
		}
		return PlanetasComZonaSegura.Contains(zona.Name)
			&& Vec2.Distance(lugar, PontoDeNascimento(zona)) <= (TilesDaZonaSegura + folga) * ZoneCollision.TileSize;
	}

	/// <summary>Poe a nave do elo no mundo, no lugar gravado: a obra de cenario, a colisao da celula dela e o aviso a quem esta no planeta.</summary>
	private void PorANaveDoElo(EloDaSaga elo, EstadoDoElo est)
	{
		if (elo.Nave is not { } nave || !est.TemNave || _obras == null) return;
		var zona = ZoneKey.Premade(elo.Planeta);
		string tipo = NaveDaSaga.TipoDaObra(elo.Id);
		if (_obras.Get(tipo) == null)
			_obras.Acrescentar(new Construcao
			{
				Id = tipo,
				Nome = nave.Nome,
				Desc = "Uma nave pousada. Não é de ninguém daqui.",
				Custo = -1,
				Arte = nave.Arte,
				Estado = "default",
				Densa = true,
				PixelX = nave.PixelX,
				PixelY = nave.PixelY,
			});
		var obra = new Obra
		{
			Id = _proximaObraId++,
			Tipo = tipo,
			X = est.NaveX,
			Y = est.NaveY,
			DonoNome = "",
			Aparafusada = true,
			DoMapa = true,
			ErguidaEm = 0,
			// NAO SE QUEBRA, como o Enma: sem a nave, quem ainda vai sair dela nasceria num lugar qualquer do planeta
			Armadura = double.PositiveInfinity,
			ArmaduraMax = double.PositiveInfinity,
		};
		obra.PorZona(zona);
		_noChao.Add(obra);
		_navesDasSagas[elo.Id] = obra.Id;
		AplicarColisaoDasObras(zona);
		MandarObras(zona);
		GD.Print($"[server] SAGA '{elo.Id}': a {nave.Nome} esta em {elo.Planeta} ({est.NaveX:0},{est.NaveY:0})");
	}

	/// <summary>Tira a nave do elo do mundo (se ela esta la) e avisa quem esta no planeta.</summary>
	private void TirarANaveDoElo(EloDaSaga elo)
	{
		if (!_navesDasSagas.Remove(elo.Id, out int id)) return;
		if (_noChao.RemoveAll(o => o.Id == id) == 0) return;
		var zona = ZoneKey.Premade(elo.Planeta);
		AplicarColisaoDasObras(zona);
		MandarObras(zona);
		GD.Print($"[server] SAGA '{elo.Id}': a nave saiu de {elo.Planeta}");
	}

	// =====================================================================
	// O TIQUE (1 Hz)
	// =====================================================================
	/// <summary>
	/// A NAVE DE CADA ELO, PELO ESTADO DELE: com o lugar sorteado e o elo contando os dias ou em curso, ela esta no mundo (e volta depois de um
	/// reinicio, ou de o planeta ser restaurado); senao, sai. O planeta morto nao a tem.
	/// </summary>
	private void TickDasNavesDasSagas()
	{
		foreach (EloDaSaga elo in _cadeia)
		{
			if (elo.Nave == null) continue;
			EstadoDoElo? est = _sagas.Do(elo.Id);
			bool deveEstar = est is { TemNave: true, Fase: FaseDaSaga.Contando or FaseDaSaga.EmCurso }
				&& !AguardarOCui429(elo, est) && !ZonaMorta(ZoneKey.Premade(elo.Planeta));
			bool esta = NaveDoEloNoMundo(elo) != null;
			if (deveEstar && !esta) PorANaveDoElo(elo, est!);
			else if (!deveEstar && esta) TirarANaveDoElo(elo);
		}
	}

	// =====================================================================
	// QUEM SAI DELA
	// =====================================================================
	/// <summary>A vaga deste chefe ao lado da nave (0 = o primeiro) -- a ordem da lista do elo, entre os que saem dela.</summary>
	private static int VagaNaNave(EloDaSaga elo, ChefeDaSaga ficha) =>
		Math.Max(0, Array.IndexOf(elo.Chefes.Where(c => c.AoLadoDaNave).ToArray(), ficha));

	/// <summary>
	/// ONDE NASCE QUEM SAI DA NAVE DO ELO: na vaga dele ao lado dela, no ponto livre mais perto. Nulo sem nave neste elo, ou noutra zona -- e
	/// ele nasce como todo chefe. A nave que devia estar no mundo e nao esta (o planeta acabou de ser restaurado) e posta ANTES de responder.
	/// </summary>
	private Vec2? PontoAoLadoDaNave(EloDaSaga elo, EstadoDoElo est, ChefeDaSaga ficha, ZoneKey zona)
	{
		if (!zona.Equals(ZoneKey.Premade(elo.Planeta))) return null;
		// (2026-12-18, o pedido 429) Escolher o lugar com o planeta disponivel. Colocar a obra so
		// quando o primeiro chefe existir, sem publicar uma nave vazia se o nascimento falhar.
		bool chegada = AguardarOCui429(elo, est) || elo.Id == Extra429 && est.Fase == FaseDaSaga.Contando;
		if (!est.TemNave && (!chegada || elo.Nave == null || !SortearOLugarDaNave(elo, est))) return null;
		// O PLANETA ACABOU DE VOLTAR: o `RessuscitarPlaneta` chama a chegada de quem esperava NA HORA, antes do tique das naves (1 Hz) -- a nave
		// volta antes de quem sai dela, ou eles nasceriam num lugar qualquer com o mundo ouvindo que sairam da nave
		if (!chegada && NaveDoEloNoMundo(elo) == null)
		{
			if (!ZonaMorta(zona)) PorANaveDoElo(elo, est);
			if (NaveDoEloNoMundo(elo) == null) return null;
		}
		const float T = ZoneCollision.TileSize;
		int ordem = VagaNaNave(elo, ficha);
		(float dx, float dy) = elo.Id == "boo" ? SagaDoBuu.VagaDoBabidi421(ficha.Molde, ordem) : NaveDaSaga.Vaga(ordem);
		var alvo = new Vec2(est.NaveX + dx * T, est.NaveY + dy * T);
		return MapaDaZonaOuCatalogo(zona)?.PontoLivrePerto(alvo) ?? alvo;
	}

	// =====================================================================
	// O ELO QUE JA TINHA DISPARADO QUANDO O DADO MUDOU
	// =====================================================================
	/// <summary>
	/// NO BOOT (o `RetomarSagas`, depois da auditoria): o elo contando ou em curso cujo dado ganhou chefes desde o disparo. O estado dele so
	/// tem os chefes de entao, e quem agora chega pela QUEDA de um chefe novo ficaria esperando pra sempre (a virada do dia nao o conta mais,
	/// e a queda nunca viria) -- o Boo de um save de antes do pedido 232, que vinha pelos dias e passou a vir pela queda do Dabura.
	///
	/// So entram os chefes que alguem do estado ESPERA (o alvo de um `chegaQuandoCair` ou de um `observaAteCair`, e os que esses esperam): os
	/// outros ficam de fora, como sempre ficaram. Quem ja foi passado -- alguem que dependia dele ja chegou -- entra CONSUMIDO (nao vem, nao
	/// volta no Inferno); senao entra a caminho, com os dias que ainda faltavam pro elo. E a nave do elo ganha lugar se ainda ha quem saia dela.
	/// </summary>
	private void AlinharOsElosAoDadoNovo()
	{
		bool mudou = false;
		foreach (EloDaSaga elo in _cadeia)
		{
			if (_sagas.Do(elo.Id) is not { Disparou: true, Fase: FaseDaSaga.Contando or FaseDaSaga.EmCurso } est) continue;

			// os dias que ainda faltavam pro elo (o menor de quem estava a caminho): os chefes novos que vem pelos dias chegam com eles
			int dias = est.Chefes.Where(c => c.Fase == FaseDoChefe.ACaminho).Select(c => Math.Max(c.DiasRestantes, 0)).DefaultIfEmpty(0).Min();
			List<EstadoDoChefe> deEntao = [.. est.Chefes];

			// QUEM FALTA E E ESPERADO: a partir dos chefes do estado, pelos alvos de cada ficha
			var faltam = new List<ChefeDaSaga>();
			var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var fila = new Queue<string>(est.Chefes.Select(c => c.Molde));
			while (fila.Count > 0)
			{
				string molde = fila.Dequeue();
				if (!vistos.Add(molde) || FichaDoChefeDoElo(elo, molde) is not { } ficha) continue;
				foreach (string alvo in new[] { ficha.ChegaQuandoCair, ficha.ObservaAteCair })
				{
					if (alvo.Length == 0 || FichaDoChefeDoElo(elo, alvo) is not { } doAlvo) continue;
					fila.Enqueue(alvo);
					if (!est.Chefes.Exists(c => string.Equals(c.Molde, alvo, StringComparison.OrdinalIgnoreCase)) && !faltam.Contains(doAlvo)) faltam.Add(doAlvo);
				}
			}

			foreach (ChefeDaSaga novo in faltam)
			{
				if (_moldes?.Get(novo.Molde) is not { } molde) continue;
				bool passado = deEntao.Exists(c => c.Fase != FaseDoChefe.ACaminho && EsperaPor(elo, c.Molde, novo.Molde));
				var fase = passado ? FaseDoChefe.Consumido : FaseDoChefe.ACaminho;
				int restantes = passado ? 0 : dias;
				// (2026-12-17, o pedido 421) A insercao entre dois chefes que ja saiam juntos preserva a luta em curso.
				if (elo.Id == "boo" && novo.Molde == SagaDoBuu.MoldeDoYakon)
					(fase, restantes) = SagaDoBuu.MigrarYakon421(deEntao, fase, restantes);
				est.Chefes.Add(new EstadoDoChefe
				{
					Molde = novo.Molde,
					Fase = fase,
					DiasRestantes = restantes,
					Bps = Sagas.Pinar(molde, MediaDoServidor()),
				});
				mudou = true;
				GD.Print($"[server] sagas: o elo '{elo.Id}' ja tinha disparado sem '{novo.Molde}' (o dado mudou) -- ele entra "
					   + $"na fase {fase}, com {restantes} dia(s)");
			}
			if (faltam.Count > 0)   // na ordem da lista do dado, como no disparo
				est.Chefes = [.. est.Chefes.OrderBy(c => { int i = Array.FindIndex(elo.Chefes, f => string.Equals(f.Molde, c.Molde, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; })];

			// A NAVE QUE O DADO GANHOU, se ainda ha quem saia dela
			if (elo.Nave != null && !est.TemNave && !AguardarOCui429(elo, est)
				&& (elo.Id == Namek429 || est.Chefes.Exists(c => c.Fase == FaseDoChefe.ACaminho && FichaDoChefeDoElo(elo, c.Molde) is { AoLadoDaNave: true }))
				&& SortearOLugarDaNave(elo, est))
				mudou = true;
		}
		if (mudou) SalvarSagas();
	}

	/// <summary>A ficha deste molde neste elo (nula = o molde nao e chefe dele).</summary>
	private static ChefeDaSaga? FichaDoChefeDoElo(EloDaSaga elo, string molde) =>
		Array.Find(elo.Chefes, c => string.Equals(c.Molde, molde, StringComparison.OrdinalIgnoreCase));

	/// <summary>Este chefe espera por aquele -- direto (chega pela queda dele, ou o observa) ou por uma corrente de esperas?</summary>
	private static bool EsperaPor(EloDaSaga elo, string quem, string porQuem, int fundo = 0)
	{
		if (fundo > elo.Chefes.Length || FichaDoChefeDoElo(elo, quem) is not { } ficha) return false;
		foreach (string alvo in new[] { ficha.ChegaQuandoCair, ficha.ObservaAteCair })
		{
			if (alvo.Length == 0) continue;
			if (string.Equals(alvo, porQuem, StringComparison.OrdinalIgnoreCase) || EsperaPor(elo, alvo, porQuem, fundo + 1)) return true;
		}
		return false;
	}
}
