using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DA SAGA MAJIN MELHORADA (`--babiditeste`, 2026-11-13, o pedido 232). O dono: *"agora vamos fazer a saga majin melhorada, antes de
/// enfrentar o majin boo tera a luta contra pui pui, dabura etc [...] dabura tem o mesmo poder do cell super perfeito, o pui pui tem a força do
/// cell semi perfeito, quando a saga boo começar esses inimigos vao aparecer primeiro perto da nave do babidi, e ao derrota-los o majin boo
/// desperta como fat boo e começa a saga de vdd"*. Perguntado: a nave usa a arte *"Puran Ship"* e aparece *"No aviso dos 7 dias"*; o Pui Pui e
/// o Dabura lutam *"Um de cada vez"*; e *"babidi enquanto o boo esta no fat boo, vai seguir o majin boo, mas ele n é atacavel (vibe meio whis
/// com o bills) , ao quando fat boo virar evil boo etc o jogo fala q o majin boo matou o babidi"*.
///
/// O jogador entra pela porta (e jogador de verdade pro marco) e a bancada anda a saga pelas portas de producao -- o `TickDasSagas`, a virada
/// do dia pelo relogio do ceu, a morte do chefe, o `TickDoBoo`, o tique da IA de um corpo (`TicarUmCorpo`), o tique dos relogios do corpo, o
/// primeiro tique depois do boot (`RetomarSagas`) e os verbos do admin. O palco so arma o estado e encurta as esperas.
///
///   A. O DADO: o elo do Boo com os tres chefes na ordem, a nave, os poderes do dono (lidos do molde do Cell), as tres folhas, a validacao;
///   B. O MARCO E A NAVE: abaixo do marco nada; com ele, o aviso dos 7 dias e a nave na Terra -- obra de cenario, em terra firme, gravada
///      (e o lugar sorteado nunca e o palco do torneio nem o entorno do nascimento: a B5);
///   C. A NAVE NAO QUEBRA NEM SE LEVA;
///   D. O SETIMO DIA: o Pui Pui e o Dabura saem da nave, cada um na vaga dele, as cenas em fila, o Dabura so observa -- e o Boo nao veio;
///   E. O DABURA ESPERA A VEZ AO LADO DA NAVE;
///   F. UM DE CADA VEZ: caido o Pui Pui, o Dabura entra na luta;
///   G. O DABURA CAI E O BOO DESPERTA: a chegada se arma, e no prazo o Fat Boo nasce ao lado da nave, neutro;
///   H. O BABIDI: nasce atras do Fat Boo (o mundo ouve uma vez), nada o atinge (o escudo e, por baixo, o corpo que nao se fere -- nem pelo
///      baque de um corpo arremessado), nao ataca, nao vira lembranca nem presa de fera, segue o Boo a pe e no ar, pousa pelo pouso de
///      todo corpo (na margem, nao fica a pe sobre a agua), reaparece ao lado quando fica pra tras e nasce no ar com o Boo no ar (sobre
///      o mar tambem), o Ki dele nao acaba -- e sem o Fat Boo sai calado;
///   I. A DIVISAO: o Boo mata o Babidi (o mundo ouve antes da frase da divisao), e ele nao volta;
///   L. O FIM: acabado o elo a nave sai e a celula dela abre; resetar a saga nao deixa duas naves;
///   J. O REINICIO: a nave volta no mesmo lugar; o Pui Pui e o Dabura voltam ao lado dela; o Babidi volta calado;
///   N. O PLANETA RESTAURADO: a Terra destruida na contagem e restaurada depois do setimo dia -- a nave volta ANTES de quem sai dela; os
///      dois caidos no mesmo tique (o morto nao "entra na luta"); e o Boo que espera a Terra voltar (uma frase e uma linha de log por
///      espera) desperta ao lado da nave quando ela volta;
///   K. O SAVE DE ANTES DO PEDIDO: o elo que ja tinha disparado so com o Boo ganha os dois e a nave (ou os ganha consumidos) -- e o de
///      Namek de antes do pedido 230 ganha o Cui e as Forcas Ginyu;
///   M. O INGLES de tudo o que a saga passou a dizer.
///
/// A CAMINHADA (B a I, e a L1) e uma so, como a da `--ginyuteste`; o que nao depende dela (A, J, K, M, a L2) arma o proprio estado. Se a
/// caminhada nao chega ao Fat Boo (uma regra de antes quebrada), as familias do Babidi rodam com um Boo armado pela bancada.
/// </summary>
public partial class GameServer
{
	private const string ContaDaBancadaBabidi = "bancada_babidi_ag";

	/// <summary>O elo da saga do Boo -- o que ganhou a nave, o Pui Pui e o Dabura no pedido 232.</summary>
	private const string EloDaBancadaBabidi = "boo";

	private bool _babRodando, _babJaRodou;
	private int _bbOk, _bbFalhou;

	private void AfirmarBab(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _bbOk++; GD.Print($"[babidi]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _bbFalhou++; GD.PrintErr($"[babidi]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDaSagaDoBabidi(int porta)
	{
		if (_babRodando || _babJaRodou) return;
		_babRodando = _babJaRodou = true;
		_bbOk = _bbFalhou = 0;
		GD.Print("[babidi] ================ A SAGA MAJIN MELHORADA: A NAVE DO BABIDI, O PUI PUI, O DABURA E O BABIDI (dono, 2026-11-13, o pedido 232) ================");

		EstadoDasSagas guardado = _sagas;
		long cenaGuardada = UltimaCenaDePodMs;
		double ceuGuardado = _adiantoDoCeu;
		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		ServerPlayer? pl = null;
		double bpGuardado = 0;
		double? nascimentoGuardado = null;   // (2026-12-08, o pedido 325) o nascimento do heroi, devolvido no fim
		ZoneKey zonaGuardada = default;
		Vec2 posGuardada = default;
		try
		{
			pl = mesa.EntraNoMundo(cli, ContaDaBancadaBabidi, "Kakarotto");
			EloDaSaga? elo = Array.Find(_cadeia, e => e.Id == EloDaBancadaBabidi);
			bool temMapa = elo != null && MapaDaZonaOuCatalogo(ZoneKey.Premade(elo.Planeta)) != null;
			AfirmarBab("(montagem) o cliente entra pela porta e e jogador; ha cadeia de sagas com o elo do Boo, moldes, catalogo de aparencia e de obras, "
					   + "e o mapa do planeta da saga",
					   pl != null && EhJogador(pl) && elo != null && _moldes != null && _visual != null && _obras != null && temMapa);
			if (pl == null || elo == null || _moldes == null || _visual == null || _obras == null || !temMapa) return;
			bpGuardado = pl.Ficha.BP;
			// (2026-12-08, o pedido 325) O HEROI CONTA O BP INTEIRO COMO GANHO (o nascimento 0), como antes do pedido: esta bancada poe o BP
			// no marco exato. O marco pelo BP ganho (o nascimento descontado) e medido na M3 da `--chefesteste`. Devolvido no fim.
			nascimentoGuardado = pl.Ficha.bpDeNascimento;
			pl.Ficha.bpDeNascimento = 0;
			zonaGuardada = pl.Zone;
			posGuardada = pl.Pos;
			// A CARENCIA DO LOGIN deixaria o jogador intocavel a bancada inteira (ninguem a gasta aqui): "o Babidi nao o fere" passaria pelo
			// motivo errado
			pl.Combate.Carencia = 0;

			ServerPlayer eu = pl;
			EloDaSaga doBoo = elo;
			FamiliaBab("A (o dado)", () => ODadoDaSagaDoBabidi(eu, doBoo));
			FamiliaBab("B5 (o lugar da nave)", () => OLugarDaNaveDoBabidi(doBoo));
			FamiliaBab("B a I e L1 (a caminhada)", () => ACaminhadaDoBabidi(eu, doBoo));
			FamiliaBab("J e L2 (os reinicios)", () => OsReiniciosDoBabidi(eu, doBoo));
			FamiliaBab("N (o planeta restaurado)", () => OPlanetaRestauradoDoBabidi(eu, doBoo));
			FamiliaBab("K (o save de antes)", () => OSaveDeAntesDoBabidi(eu, doBoo));
			FamiliaBab("M (o ingles)", () => OsTextosDoBabidiEmIngles(doBoo));
		}
		catch (Exception e)
		{
			AfirmarBab("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			EscutaDasSagas = null;
			EscutaDeChegadas = null;
			TirarOBabidi();
			foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
			_observadoresDaSaga.Clear();
			_cenasDePodNaFila.Clear();
			_esperaNaFila.Clear();
			UltimaCenaDePodMs = cenaGuardada;
			// A NAVE QUE A BANCADA POS SAI DO CHAO (mobilia do mapa: nao iria pro disco, mas ficaria na Terra ate o tique das naves a tirar)
			TirarAsNavesBab();
			if (pl != null)
			{
				pl.Ficha.BP = bpGuardado;
				if (nascimentoGuardado is { } nascimentoDoHeroi) pl.Ficha.bpDeNascimento = nascimentoDoHeroi;
				if (pl.Ficha.KO) pl.Combate.Curar();
				if (!pl.Zone.Equals(zonaGuardada)) MoveToZone(pl.Id, zonaGuardada, posGuardada);
				else pl.Pos = posGuardada;
			}
			_adiantoDoCeu = ceuGuardado;
			_sagas = guardado;
			_sagasPorRetomar = false;
			SalvarSagas();
			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, ContaDaBancadaBabidi + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch { }
			_babRodando = false;
			GD.Print($"[babidi] ================ {_bbOk} OK, {_bbFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// FERRAMENTAS DA BANCADA
	// =====================================================================
	/// <summary>Uma familia por vez: a excecao de uma nao leva as outras junto -- ela vira uma FALHA com o nome da familia.</summary>
	private void FamiliaBab(string nome, Action corpo)
	{
		try { corpo(); }
		catch (Exception e) { AfirmarBab($"a familia {nome} rodou ate o fim", false, e.ToString()); }
	}

	/// <summary>(palco) Tira do mundo toda nave de elo: a obra, o registro em memoria e a colisao da celula dela.</summary>
	private void TirarAsNavesBab()
	{
		_navesDasSagas.Clear();
		string prefixo = NaveDaSaga.TipoDaObra("");
		List<ZoneKey> zonas = [.. _noChao.Where(o => o.Tipo.StartsWith(prefixo, StringComparison.Ordinal)).Select(o => o.Zona).Distinct()];
		if (zonas.Count == 0) return;
		_noChao.RemoveAll(o => o.Tipo.StartsWith(prefixo, StringComparison.Ordinal));
		foreach (ZoneKey z in zonas) { AplicarColisaoDasObras(z); MandarObras(z); }
	}

	/// <summary>
	/// A cadeia do zero, com tudo o que vem antes de um elo VENCIDO (ele e a vez), e o mundo sem chefe, sem Babidi, sem nave e sem o que e so
	/// memoria (quem observa, os pontos de espera, as cenas na fila).
	/// </summary>
	private void ZerarBab(string eloDaVez = EloDaBancadaBabidi)
	{
		TirarOBabidi();
		Zerar();
		_observadoresDaSaga.Clear();
		_esperaNaFila.Clear();
		_cenasDePodNaFila.Clear();
		TirarAsNavesBab();
		foreach (EloDaSaga e in _cadeia)
		{
			if (e.Id == eloDaVez) break;
			EstadoDoElo antes = Elo(e.Id);
			antes.Disparou = true;
			antes.Fase = FaseDaSaga.Vencida;
		}
	}

	/// <summary>
	/// (palco) O REINICIO DO SERVIDOR: o estado das sagas vai pro disco; os corpos, a nave (mobilia do mapa, fora do `mundo.json`) e o que e
	/// so memoria nao atravessam; e a cadeia e lida do disco pela porta do boot (`CarregarSagas`) -- o proximo `TickDasSagas` e o primeiro
	/// tique, que retoma as sagas. Devolve se o mundo ficou mesmo sem nave, sem chefe e sem Babidi.
	/// </summary>
	private bool ReiniciarBab()
	{
		SalvarSagas();
		TirarOBabidi();
		foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
		_observadoresDaSaga.Clear();
		_esperaNaFila.Clear();
		_cenasDePodNaFila.Clear();
		TirarAsNavesBab();
		_sagas = new EstadoDasSagas();
		CarregarSagas();
		return NaveDaSagaDeTeste(EloDaBancadaBabidi) == null && NavesNoChaoBab().Count == 0 && ChefesNoMundo().Count == 0 && BabidiDeTeste == 0;
	}

	/// <summary>As obras da nave do elo do Boo que estao no chao agora.</summary>
	private List<Obra> NavesNoChaoBab() => [.. _noChao.Where(o => o.Tipo == NaveDaSaga.TipoDaObra(EloDaBancadaBabidi))];

	/// <summary>O estado deste chefe no elo do Boo (nulo = o estado nao o tem).</summary>
	private EstadoDoChefe? ChefeBab(string molde) => Elo(EloDaBancadaBabidi).Chefes.Find(c => c.Molde == molde);

	/// <summary>(palco) O jogador neste ponto da Terra, parado.</summary>
	private void PorOJogadorBab(ServerPlayer pl, Vec2 onde)
	{
		ZoneKey terra = ZoneKey.Premade("Earth");
		if (!pl.Zone.Equals(terra)) MoveToZone(pl.Id, terra, onde);
		pl.Pos = onde;
		pl.Moving = false;
	}

	/// <summary>
	/// (palco) Tira do mundo os habitantes -- corpos sem dono que nao sao chefes -- a ate `tiles` deste ponto: um cidadao parado na fileira do
	/// tiro ou do passo do Babidi mudaria a cena por um acaso que ninguem escreveu. Devolve quantos sairam.
	/// </summary>
	private int TirarOPovoDePertoBab(ZoneKey zona, Vec2 centro, float tiles)
	{
		float raio = tiles * ZoneCollision.TileSize;
		int sairam = 0;
		foreach (ServerPlayer o in ZoneList(zona.Hash).ToList())
		{
			if (o.Peer != null || o.Papel is not { EhChefe: false } || (o.Pos - centro).Length > raio) continue;
			RemoverNpc(o);
			sairam++;
		}
		return sairam;
	}

	/// <summary>As celulas em volta desta -- o quadrado de `folga` tiles pra cada lado, menos ela -- sao todas chao a ceu aberto?</summary>
	private static bool ChaoEmVoltaBab(ZoneCollision mapa, int cx, int cy, int folga)
	{
		for (int dy = -folga; dy <= folga; dy++)
			for (int dx = -folga; dx <= folga; dx++)
				if ((dx != 0 || dy != 0) && !PousoSorteado.ChaoAberto(mapa, cx + dx, cy + dy)) return false;
		return true;
	}

	/// <summary>Um corpo a pe cabe neste ponto? (a celula dos pes serve de chao)</summary>
	private static bool ChaoNoPontoBab(ZoneCollision mapa, Vec2 p) =>
		mapa.ServeDeChao((int)MathF.Floor(p.X / ZoneCollision.TileSize), (int)MathF.Floor((p.Y + MoveRules.FeetOffsetY) / ZoneCollision.TileSize));

	/// <summary>
	/// (palco) PRA ONDE LEVAR O PARCEIRO DE QUEM ESPERA: um dos quatro rumos em que os dois tiles seguintes a este ponto sao chao (quem e tirado
	/// do lugar cabe e anda ali) e ha chao de 12 a 9 tiles adiante -- e esse ponto. A Terra e quase metade agua: o ponto livre mais perto de
	/// um alvo no mar pode cair de volta ao lado de quem espera. Sem rumo que sirva, o sul e o ponto livre mais perto dos 12 tiles.
	/// </summary>
	private static (Vec2 Rumo, Vec2 Longe) RumoComLongeBab(ZoneCollision mapa, Vec2 de)
	{
		const int T = ZoneCollision.TileSize;
		Vec2[] rumos = [new Vec2(0, 1), new Vec2(-1, 0), new Vec2(1, 0), new Vec2(0, -1)];
		foreach (Vec2 r in rumos)
		{
			if (!ChaoNoPontoBab(mapa, de + r * T) || !ChaoNoPontoBab(mapa, de + r * (2 * T))) continue;
			for (int tiles = 12; tiles >= 9; tiles--)
				if (ChaoNoPontoBab(mapa, de + r * (tiles * T))) return (r, de + r * (tiles * T));
		}
		return (rumos[0], mapa.PontoLivrePerto(de + rumos[0] * (12 * T)));
	}

	/// <summary>
	/// (palco) O centro de uma celula de chao com chao em volta (3 por 3), a pelo menos `tilesMin` tiles deste ponto -- varrendo pro leste e,
	/// sem achar, pro oeste. Nulo = nao ha. E onde o palco leva o Boo "pra longe": o Babidi reaparece no ponto livre a oeste dele.
	/// </summary>
	private static Vec2? ClareiraLongeBab(ZoneCollision mapa, Vec2 de, int tilesMin)
	{
		int cx = (int)MathF.Floor(de.X / ZoneCollision.TileSize), cy = (int)MathF.Floor(de.Y / ZoneCollision.TileSize);
		foreach (int lado in new[] { 1, -1 })
			for (int dx = tilesMin; dx <= tilesMin + 60; dx++)
				for (int dy = -20; dy <= 20; dy++)
				{
					int x = cx + lado * dx, y = cy + dy;
					bool serve = true;
					for (int i = -1; i <= 1 && serve; i++)
						for (int j = -1; j <= 1 && serve; j++)
							serve = mapa.ServeDeChao(x + i, y + j);
					if (serve) return mapa.CentroDaCelula(x, y);
				}
		return null;
	}

	/// <summary>
	/// Tica a IA do Babidi pelo tique de producao de um corpo sem dono (`TicarUmCorpo`, na cadencia do servidor) ate ele parar perto do Boo, ou
	/// ate o teto. A zona conta como "com gente" a cada tique (a mente so pensa com plateia, e a bancada nao roda o tique que a anota).
	/// Devolve quantos tiques foram.
	/// </summary>
	private int TicarOBabidiAteChegarBab(ServerPlayer pl, ServerPlayer babidi, ServerPlayer boo)
	{
		const int T = ZoneCollision.TileSize;
		int tiques = 0;
		for (; tiques < 1500; tiques++)
		{
			_zonasComGente.Add(pl.Zone.Hash);
			TicarUmCorpo(babidi, Protocol.TickSeconds, Protocol.TickSeconds);
			if (!babidi.Moving && (babidi.Pos - boo.Pos).Length <= 2.2f * T) break;
		}
		return tiques;
	}

	/// <summary>
	/// (palco) O FAT BOO DA CADEIA PELA MAO DA BANCADA, pra quando a caminhada nao chega nele: a cadeia do zero, o elo do Boo disparado com a
	/// nave erguida pela porta de producao, so o Boo no estado, e ele nascido pela porta da cadeia (`NascerChefeDaSaga`: ao lado da nave).
	/// </summary>
	private ServerPlayer? OBooDeMaoBab(EloDaSaga elo)
	{
		if (_moldes?.Get(SagaDoBuu.Molde) is not { } molde) return null;
		ZerarBab();
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		est.Disparou = true;
		est.Fase = FaseDaSaga.Contando;
		ErguerANaveDoElo(elo, est);
		var ec = new EstadoDoChefe { Molde = SagaDoBuu.Molde, Fase = FaseDoChefe.ACaminho, Bps = Sagas.Pinar(molde, MediaDoServidor()) };
		est.Chefes.Add(ec);
		NascerChefeDaSaga(elo, est, ec);
		GD.Print("[babidi]   (nota) a caminhada nao chegou ao Fat Boo: as familias H, I e L1 rodam com um Boo armado pela bancada (a cadeia so com ele, a nave erguida)");
		return Corpo(ec);
	}

	// =====================================================================
	// A. O DADO
	// =====================================================================
	private void ODadoDaSagaDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		CatalogoDeMoldes moldes = _moldes!;

		string ordem = string.Join(" -> ", _cadeia.Select(e => e.Id));
		List<string> problemas = Sagas.Problemas(_cadeia, moldes);
		AfirmarBab("A1. **A SAGA DO BOO CONTINUA A ULTIMA DA CADEIA, NA TERRA, COM O MARCO DE SEMPRE**: a ordem dos elos nao mudou, o marco e 1,5 bilhao de BP "
				   + "base de qualquer lugar, e a cadeia nao tem contradicao",
				   ordem == "freeza_vegeta -> raditz -> saiyajins -> freeza_namek -> cell -> boo" && problemas.Count == 0
				   && elo is { Planeta: "Earth", GatilhoBp: 1.5e9, GatilhoNoPlaneta: false, GatilhoRaca.Length: 0 },
				   $"{ordem}; {elo.Planeta}, marco {elo.GatilhoBp:N0}; problemas: {string.Join(" | ", problemas)}");

		string chefes = string.Join(", ", elo.Chefes.Select(c => c.Molde));
		ChefeDaSaga? fp = Array.Find(elo.Chefes, c => c.Molde == "pui_pui"), fd = Array.Find(elo.Chefes, c => c.Molde == "dabura"),
					 fb = Array.Find(elo.Chefes, c => c.Molde == SagaDoBuu.Molde);
		bool pelosDias = fp is { DiasMin: 7, DiasMax: 7, ChegaQuandoCair.Length: 0, ChegaDePod: false }
						 && fd is { DiasMin: 7, DiasMax: 7, ChegaQuandoCair.Length: 0, ChegaDePod: false };
		AfirmarBab("A2. **ANTES DO BOO, O PUI PUI E O DABURA** (*\"antes de enfrentar o majin boo tera a luta contra pui pui, dabura etc\"*): os tres chefes do "
				   + "elo nesta ordem, e os dois primeiros chegam pelos 7 dias do aviso, sem pod",
				   chefes == "pui_pui, dabura, majin_boo" && pelosDias, $"{chefes}; os dois pelos 7 dias {pelosDias}");

		bool umDeCadaVez = fp is { ObservaAteCair.Length: 0 } && fd is { ObservaAteCair: "pui_pui", AnuncioAoEntrarNaLuta.Length: > 0 };
		bool pelaQueda = fb is { ChegaQuandoCair: "dabura", SegundosAposAQueda: > 0, ObservaAteCair.Length: 0, ChegaDePod: false };
		AfirmarBab("A3. **UM DE CADA VEZ, E O BOO SO DEPOIS DOS DOIS** (*\"Um de cada vez\"*; *\"ao derrota-los o majin boo desperta como fat boo\"*): o Pui Pui "
				   + "luta desde a chegada, o Dabura observa ate ele cair (e tem a fala de entrada), e o Boo nao vem pelos dias -- chega pela queda do "
				   + "Dabura, alguns segundos depois",
				   umDeCadaVez && pelaQueda,
				   $"um de cada vez {umDeCadaVez}; o Boo pela queda do Dabura {pelaQueda} ({fb?.SegundosAposAQueda:0.#} s depois); quem observa quem: "
				   + string.Join(", ", elo.Chefes.Select(c => $"{c.Molde}<-'{c.ObservaAteCair}'")));

		NaveDaSaga? nave = elo.Nave;
		bool todosDaNave = elo.Chefes.Length > 0 && Array.TrueForAll(elo.Chefes, c => c.AoLadoDaNave);
		bool arteExiste = nave != null && ResourceLoader.Exists(nave.Arte);
		AfirmarBab("A4. **A NAVE DO BABIDI E DO DADO, E OS TRES SAEM DELA** (*\"esses inimigos vao aparecer primeiro perto da nave do babidi\"*; perguntado, a "
				   + "arte e a *\"Puran Ship\"*): o elo tem a nave com o nome dela e a folha da Puran Ship (que existe no jogo), e os tres chefes sao de "
				   + "`aoLadoDaNave`",
				   nave is { Nome: "Nave do Babidi" } && nave.Arte.EndsWith("Puran Ship.tres", StringComparison.Ordinal) && arteExiste && todosDaNave,
				   nave == null ? "o elo nao tem nave" : $"'{nave.Nome}', {nave.Arte} (existe {arteExiste}), pixelX {nave.PixelX}; os tres da nave {todosDaNave}");

		MoldeDeNpc? cell = moldes.Get("cell"), mp = moldes.Get("pui_pui"), md = moldes.Get("dabura");
		double semi = cell?.Estagios.FirstOrDefault(e => e.Nome == "Semi-Perfeito")?.Bp ?? -1;
		double superPerfeito = cell?.Estagios.FirstOrDefault(e => e.Nome == "Super Perfeito")?.Bp ?? -2;
		double doPuiPui = mp?.Estagios.FirstOrDefault()?.Bp ?? -3, doDabura = md?.Estagios.FirstOrDefault()?.Bp ?? -4;
		bool fichas = mp is { Tipo: TipoDeNpc.Chefe, Estagios.Length: 1 } && md is { Tipo: TipoDeNpc.Chefe, Estagios.Length: 1 }
					  && mp.Problemas().Count == 0 && md.Problemas().Count == 0;
		AfirmarBab("A5. **OS PODERES DO DONO** (*\"dabura tem o mesmo poder do cell super perfeito, o pui pui tem a força do cell semi perfeito\"*): o BP do "
				   + "Pui Pui e o do degrau Semi-Perfeito do molde do Cell, e o do Dabura o do Super Perfeito (lidos do molde dele, e nao cravados aqui) -- "
				   + "os dois chefes de uma ficha so, sem queixa na validacao",
				   semi > 0 && superPerfeito > semi && Math.Abs(doPuiPui - semi) < 1 && Math.Abs(doDabura - superPerfeito) < 1 && fichas,
				   $"Pui Pui {doPuiPui:N0} (Cell Semi-Perfeito {semi:N0}); Dabura {doDabura:N0} (Cell Super Perfeito {superPerfeito:N0}); fichas {fichas}");

		// OS TRES NASCEM COM A FOLHA DELES pela porta dos NPCs, em varios lugares (o penteado e a roupa de uma raca sairiam do sorteio da semente)
		const int Nascimentos = 8;
		Vec2 onde = pl.Pos + new Vec2(6 * T, 0);
		(string Rotulo, string Molde, string Quem, string Raca, string Arquivo, string Texto)[] corpos =
		[
			("A6", "pui_pui", "Pui Pui", "Alien", "/Aliens/Alien 6.tres",
			 "**O PUI PUI DE FOLHA PROPRIA** (*\"o sprite do pui pui fica no [Character Icons/Aliens/Alien 6.png]\"*): em todo nascimento pela porta dos NPCs, a "
			 + "folha `Aliens/Alien 6` num indice reservado, raca Alien, careca, sem roupa por cima e sem os olhos de gente (a folha ja traz os dela)"),
			("A7", "dabura", "Dabura", "Demon", "/Demons/Demon - Form 1.tres",
			 "**O DABURA DE FOLHA PROPRIA** (*\"e do dabura [Character Icons/Demons/Demon - Form 1.png]\"*): em todo nascimento pela porta dos NPCs, a folha "
			 + "`Demons/Demon - Form 1` num indice reservado, raca Demon, careca, sem roupa por cima e sem os olhos de gente"),
			("A8", SagaDoBuu.MoldeDoBabidi, "Babidi", "Alien", "/Misc/Babidi.tres",
			 "**O BABIDI DE FOLHA PROPRIA, E FORA DA CADEIA**: a folha `Misc/Babidi` num indice reservado, careca, sem roupa e sem os olhos de gente -- e o "
			 + "molde dele e do tipo chefe (a ficha pronta) sem ser chefe de elo nenhum: quem o poe no mundo e o Fat Boo"),
		];
		for (int i = 0; i < corpos.Length; i++)
		{
			(string rotulo, string molde, string quem, string raca, string arquivo, string texto) = corpos[i];
			int? reservado = CapangasDoBabidi.IndiceReservado(quem);
			string folha = i < CapangasDoBabidi.Folhas.Length ? CapangasDoBabidi.Folhas[i] : "";
			bool doDono = reservado == CapangasDoBabidi.PrimeiroCorpo + i && folha.EndsWith(arquivo, StringComparison.Ordinal) && ResourceLoader.Exists(folha);
			bool todos = true;
			var vistos = new List<string>();
			for (int n = 0; n < Nascimentos; n++)
			{
				ServerPlayer? corpo = NascerNpc(molde, pl.Zone, onde, (ulong)(23_200 + 100 * i + 37 * n));
				if (corpo == null) { todos = false; vistos.Add("(nao nasceu)"); continue; }
				try
				{
					bool rosto = Jandirus.Core.Appearance.VisualCatalog.CorpoTemRosto(corpo.Visual, corpo.Race);
					bool certo = corpo.Race == raca && corpo.Visual.Corpo == reservado && FolhaDoServidor(corpo) == folha && corpo.Visual.Cabelo == "Bald"
								 && corpo.Visual.Roupa.Count == 0 && !rosto;
					todos &= certo;
					if (!certo || n == 0)
						vistos.Add($"{corpo.Race}, corpo {corpo.Visual.Corpo} ({System.IO.Path.GetFileNameWithoutExtension(FolhaDoServidor(corpo))}), cabelo "
								   + $"{corpo.Visual.Cabelo}, {corpo.Visual.Roupa.Count} roupa(s), olhos de gente {rosto}");
				}
				finally { RemoverNpc(corpo); }
			}
			bool foraDaCadeia = molde != SagaDoBuu.MoldeDoBabidi
								|| (moldes.Get(molde) is { Tipo: TipoDeNpc.Chefe } doBabidi && doBabidi.Problemas().Count == 0
									&& !_cadeia.Any(e => e.Chefes.Any(f => string.Equals(f.Molde, molde, StringComparison.OrdinalIgnoreCase))));
			AfirmarBab($"{rotulo}. {texto}", doDono && todos && foraDaCadeia,
					   $"indice {reservado} (o esperado {CapangasDoBabidi.PrimeiroCorpo + i}), folha {System.IO.Path.GetFileName(folha)} (do dono e no jogo {doDono}); "
					   + $"{Nascimentos} nascimentos: {string.Join(" || ", vistos)}");
		}

		// O CONTRA-EXEMPLO: a MESMA folha do Dabura, pela lista de corpos da raca Demon (a que um jogador escolhe na criacao), continua com os
		// olhos de gente -- quem tira os olhos e o indice reservado, e nao a folha; e o povo Alien continua sorteando o penteado dele
		List<string> daRaca = _visual!.CorposDe("Demon").Para("Male");
		int naLista = daRaca.FindIndex(f => f == CapangasDoBabidi.Folhas[1]);
		var demonComum = new Jandirus.Core.Appearance.Appearance { Corpo = Math.Max(naLista, 0) };
		bool comRosto = naLista >= 0 && _visual.CorpoSprite(demonComum, "Demon", "Male") == CapangasDoBabidi.Folhas[1]
						&& Jandirus.Core.Appearance.VisualCatalog.CorpoTemRosto(demonComum, "Demon");
		var doPovo = new List<string>();
		if (moldes.Get(MoldeDoHabitanteComum) is { } comum)
			for (int n = 0; n < 24; n++) doPovo.Add(AparenciaDeNpc(comum, "Alien", "Male", (ulong)(23_900 + 41 * n)).Cabelo);
		int penteados = doPovo.Distinct().Count(c => c != "Bald");
		AfirmarBab("A9. CONTRA-EXEMPLO: um Demon comum com a MESMA folha `Demon - Form 1` (a da lista de corpos da raca) continua com os olhos de gente -- quem "
				   + "os tira e o indice reservado do Dabura, e nao a folha --, e o povo Alien continua sorteando o penteado dele (o careca e do molde)",
				   comRosto && penteados >= 8,
				   $"a folha na lista da raca Demon: posicao {naLista}; com rosto {comRosto}; povo Alien: {penteados} penteados diferentes em {doPovo.Count}");

		// A VALIDACAO DO DADO: a nave mal escrita e acusada no boot (um elo de bancada pra cada erro), e o elo de verdade nao
		ChefeDaSaga DaNave(bool dePod = false) => new() { Molde = "pui_pui", AoLadoDaNave = true, ChegaDePod = dePod };
		var semNave = new EloDaSaga { Id = "bancada_sem_nave", Planeta = "Earth", GatilhoBp = 1, Chefes = [DaNave()] };
		var semArte = new EloDaSaga { Id = "bancada_sem_arte", Planeta = "Earth", GatilhoBp = 1, Chefes = [DaNave()], Nave = new NaveDaSaga { Nome = "Nave" } };
		var comPod = new EloDaSaga
		{
			Id = "bancada_com_pod", Planeta = "Earth", GatilhoBp = 1, Chefes = [DaNave(dePod: true)], Nave = new NaveDaSaga { Nome = "Nave", Arte = "res://x.tres" },
		};
		List<string> p1 = Sagas.Problemas([semNave], moldes), p2 = Sagas.Problemas([semArte], moldes), p3 = Sagas.Problemas([comPod], moldes);
		List<string> doReal = Sagas.Problemas([elo], moldes);
		AfirmarBab("A10. **O DADO MAL ESCRITO E ACUSADO NO BOOT**: quem sai da nave num elo sem nave, a nave sem a folha da arte, e quem sai da nave e tambem "
				   + "chega de pod -- cada um vira uma queixa da validacao da cadeia; o elo de verdade nao tem nenhuma",
				   p1.Exists(t => t.Contains("o elo nao tem", StringComparison.Ordinal)) && p2.Exists(t => t.Contains("a nave precisa", StringComparison.Ordinal))
				   && p3.Exists(t => t.Contains("junto com pod", StringComparison.Ordinal)) && doReal.Count == 0,
				   $"sem nave: {string.Join(" | ", p1)} || sem arte: {string.Join(" | ", p2)} || com pod: {string.Join(" | ", p3)} || o de verdade: {doReal.Count} queixa(s)");
	}

	// =====================================================================
	// A CAMINHADA (B a I, e a L1)
	// =====================================================================
	private void ACaminhadaDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		ServerPlayer? boo = null;
		if (OMarcoEANaveDoBabidi(pl, elo))
		{
			FamiliaBab("C (a nave nao quebra nem se leva)", () => ANaveNaoQuebraNemSeLeva(pl));
			if (OSetimoDiaDoBabidi(pl, elo) is { } dupla)
			{
				FamiliaBab("E (o Dabura espera ao lado da nave)", () => ODaburaEsperaNaNave(pl, dupla.PuiPui, dupla.Dabura));
				if (OPuiPuiCaiEODaburaEntra(pl, elo, dupla.PuiPui, dupla.Dabura)) boo = ODaburaCaiEOBooDesperta(pl, elo, dupla.Dabura);
			}
		}

		// O BABIDI, A DIVISAO E O FIM: com o Boo da caminhada; sem ele, com um Boo armado pela bancada
		boo ??= OBooDeMaoBab(elo);
		if (boo == null) { AfirmarBab("(montagem) H: ha um Fat Boo da cadeia no mundo", false); return; }
		ServerPlayer oBoo = boo;
		FamiliaBab("H (o Babidi)", () => OBabidiAtrasDoFatBoo(pl, oBoo));
		FamiliaBab("I (a divisao)", () => ADivisaoMataOBabidi(oBoo));
		FamiliaBab("L1 (o fim do elo)", () => OFimDoEloDoBabidi(oBoo));
	}

	// =====================================================================
	// B. O MARCO E A NAVE
	// =====================================================================
	private bool OMarcoEANaveDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade(elo.Planeta);
		string tipo = NaveDaSaga.TipoDaObra(EloDaBancadaBabidi);

		ZerarBab();
		if (!pl.Zone.Equals(terra)) MoveToZone(pl.Id, terra, PontoDeNascimento(terra));
		pl.Ficha.BP = elo.GatilhoBp - 1;
		TickDasSagas();
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		bool dormindo = !est.Disparou && est.MarcoBatidoPor.Length == 0;
		bool semNave = NaveDaSagaDeTeste(EloDaBancadaBabidi) == null && NavesNoChaoBab().Count == 0 && !est.TemNave;
		AfirmarBab("B1. **ABAIXO DO MARCO NADA COMECA, E NAO HA NAVE**: com 1 de BP base a menos que o marco o elo do Boo nao dispara, ninguem fica anotado, e a "
				   + "nave do Babidi nao esta na Terra",
				   dormindo && semNave,
				   $"BP {pl.Ficha.BP:N0}; elo {est.Fase} (disparou {est.Disparou}, anotado '{est.MarcoBatidoPor}'); naves no chao {NavesNoChaoBab().Count}");

		pl.Ficha.BP = elo.GatilhoBp;
		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		TickDasSagas();
		string aviso = elo.AnuncioDoMarco.Replace("{dias}", "7");
		bool disparou = est is { Disparou: true, Fase: FaseDaSaga.Contando };
		AfirmarBab("B2. **COM O MARCO BATIDO A SAGA DO BOO COMECA, E O MUNDO OUVE OS 7 DIAS** (*\"No aviso dos 7 dias\"*): o elo dispara e fica contando, e o "
				   + "aviso do dado sai com o numero de dias",
				   disparou && aviso.Contains("7 dias", StringComparison.Ordinal) && ouvido.Contains(aviso),
				   $"BP {pl.Ficha.BP:N0}; elo {est.Fase}; ouvido: {string.Join(" | ", ouvido)}");

		List<Obra> naves = NavesNoChaoBab();
		Obra? nave = naves.Count == 1 ? naves[0] : null;
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(terra);
		var noCatalogo = _obras?.Get(tipo);
		(int cx, int cy) = nave == null ? (0, 0) : Jandirus.Core.Tech.CatalogoDeObras.Celula(nave.X, nave.Y);
		bool cenario = nave is { DoMapa: true, Aparafusada: true, DonoConta.Length: 0 } && nave.Zona.Equals(terra)
					   && double.IsPositiveInfinity(nave.Armadura) && double.IsPositiveInfinity(nave.ArmaduraMax);
		bool gravada = nave != null && est.TemNave && Math.Abs(est.NaveX - nave.X) < 0.01f && Math.Abs(est.NaveY - nave.Y) < 0.01f
					   && NaveDaSagaDeTeste(EloDaBancadaBabidi) is { } vista && (vista.Onde - new Vec2(nave.X, nave.Y)).Length < 0.5f && vista.Tipo == tipo;
		bool solida = nave != null && mapa != null && mapa.BlockedCell(cx, cy);
		bool terraFirme = nave != null && mapa != null && ChaoEmVoltaBab(mapa, cx, cy, PousoSorteado.FolgaDaNaveGrande);
		bool doDado = noCatalogo is { Densa: true, Custo: < 0 } && noCatalogo.Nome == elo.Nave?.Nome && noCatalogo.Arte == elo.Nave?.Arte;
		AfirmarBab("B3. **A NAVE DO BABIDI APARECE NA TERRA NO AVISO DO MARCO** (*\"No aviso dos 7 dias\"*): uma obra so, de cenario (do mapa, aparafusada, sem "
				   + "dono, de armadura infinita), solida na celula dela, em terra firme a ceu aberto (sete por sete tiles), com o nome e a arte do dado -- e "
				   + "o lugar dela gravado no estado do elo",
				   cenario && gravada && solida && terraFirme && doDado,
				   nave == null ? $"{naves.Count} obra(s) do tipo {tipo}"
				   : $"celula ({cx},{cy}); cenario {cenario} (do mapa {nave.DoMapa}, aparafusada {nave.Aparafusada}, armadura {nave.Armadura}/{nave.ArmaduraMax}); "
					 + $"gravada {gravada} (estado {est.NaveX:0},{est.NaveY:0}; obra {nave.X:0},{nave.Y:0}); solida {solida}; terra firme {terraFirme}; do dado {doDado}");

		bool aCaminho = est.Chefes.Count == 3 && est.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho)
						&& string.Join(",", est.Chefes.Select(c => c.Molde)) == "pui_pui,dabura,majin_boo"
						&& est.Chefes[0].DiasRestantes == 7 && est.Chefes[1].DiasRestantes == 7;
		AfirmarBab("B4. **NO AVISO NINGUEM SAIU DA NAVE AINDA**: os tres a caminho no estado (o Pui Pui e o Dabura com 7 dias), nenhum chefe no mundo e nenhum "
				   + "Babidi",
				   aCaminho && ChefesNoMundo().Count == 0 && BabidiDeTeste == 0,
				   $"{string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}; chefes no mundo {ChefesNoMundo().Count}");

		// (palco) a clareira da nave sem povo: daqui pra frente as cenas sao em volta dela
		if (nave != null)
		{
			var centro = new Vec2(nave.X, nave.Y);
			int sairam = TirarOPovoDePertoBab(terra, centro, 8);
			GD.Print($"[babidi]   (nota) a nave caiu na celula ({cx},{cy}), a {(centro - PontoDeNascimento(terra)).Length / T:0} tiles do berco; "
					 + $"{sairam} habitante(s) a ate 8 tiles dela sairam do palco");
		}
		return disparou;
	}

	// =====================================================================
	// C. A NAVE NAO QUEBRA NEM SE LEVA
	// =====================================================================
	/// <summary>
	/// B5. O LUGAR DA NAVE. Ela fica o elo inteiro onde pousou, e as lutas da saga acontecem ao pe dela: o sorteio de terra firme (o de toda
	/// nave que pousa) cai no palco do torneio da Terra ou junto do nascimento uma vez em cada vinte -- e o da nave do elo, nunca
	/// (`SortearOLugarDaNave` repete o sorteio enquanto o `LugarRuimPraNave` responde que sim). A conta do "ruim" e refeita aqui, pelos
	/// numeros do dado do torneio e do berco.
	/// </summary>
	private void OLugarDaNaveDoBabidi(EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		const int Sorteios = 300;
		ZoneKey terra = ZoneKey.Premade(elo.Planeta);
		Arena palco = _torneioCfg.Terra.Arena;
		int folga = NaveDaSaga.FolgaDoLugarEmTiles;
		var palcoComFolga = new Arena(palco.X1 - folga, palco.Y1 - folga, palco.X2 + folga, palco.Y2 + folga);
		Vec2 berco = PontoDeNascimento(terra);
		float longeDoBerco = (TilesDaZonaSegura + folga) * T;
		bool Ruim(Vec2 p) => palcoComFolga.ContemEm(p) || Vec2.Distance(p, berco) <= longeDoBerco;

		// A GUARDA DO "ACONTECEU": o sorteio cru cai num lugar ruim (uns 5% dos lugares de terra firme da Terra)
		int crus = 0, crusRuins = 0;
		for (int i = 0; i < Sorteios; i++)
			if (PousoSorteadoEm(terra, naveGrande: true) is { } cru)
			{
				crus++;
				if (Ruim(cru)) crusRuins++;
			}

		var rascunho = new EstadoDoElo();
		int sorteados = 0, ruins = 0;
		for (int i = 0; i < Sorteios; i++)
		{
			if (!SortearOLugarDaNave(elo, rascunho)) continue;
			sorteados++;
			if (Ruim(new Vec2(rascunho.NaveX, rascunho.NaveY))) ruins++;
		}
		AfirmarBab("B5. **A NAVE NAO POUSA NO PALCO DO TORNEIO NEM JUNTO DO NASCIMENTO**: em trezentos sorteios de terra firme na Terra, o sorteio cru cai "
				   + "no palco do torneio ou perto do berco (com a folga) -- e o lugar da nave do elo, nenhuma vez",
				   string.Equals(_torneioCfg.Terra.Zona, elo.Planeta, StringComparison.OrdinalIgnoreCase) && crus == Sorteios && crusRuins > 0
				   && sorteados == Sorteios && ruins == 0,
				   $"o palco {palco} em {_torneioCfg.Terra.Zona}, a folga {folga} tiles; o sorteio cru: {crusRuins} ruins em {crus}; o da nave: {ruins} ruins em "
				   + $"{sorteados}");
	}

	private void ANaveNaoQuebraNemSeLeva(ServerPlayer pl)
	{
		const int T = ZoneCollision.TileSize;
		const double Pancada = 1e30;
		Obra? nave = NavesNoChaoBab().FirstOrDefault();
		if (nave == null) { AfirmarBab("(montagem) C1: a nave esta no chao", false); return; }

		// A GUARDA DO "ACONTECEU": pela regra do Core que o `Estragar` usa, a mesma pancada derruba uma obra de armadura comum -- e uma de um
		// bilhao de bilhoes
		bool pancadaDerruba =
			Jandirus.Core.Combat.Armadura.Cedeu(Jandirus.Core.Combat.Armadura.Bater(Jandirus.Core.Combat.Armadura.Padrao, Jandirus.Core.Combat.Armadura.Padrao, Pancada))
			&& Jandirus.Core.Combat.Armadura.Cedeu(Jandirus.Core.Combat.Armadura.Bater(1e18, 1e18, Pancada));
		List<string> ouviu = Ouvir(() => Estragar(nave, Pancada, pl));
		bool ficou = _noChao.Contains(nave) && NaveDaSagaDeTeste(EloDaBancadaBabidi) != null && double.IsPositiveInfinity(nave.Armadura);
		AfirmarBab("C1. **A NAVE NAO SE QUEBRA**: uma pancada que derrubaria uma obra de armadura de um bilhao de bilhoes, pela porta do dano em obra, e ela "
				   + "continua no chao, inteira",
				   pancadaDerruba && ficou, $"a pancada derruba obra comum {pancadaDerruba}; a nave ficou {ficou} (armadura {nave.Armadura}); {Ultimos(ouviu)}");

		// (palco) a nave no lugar, pelo tique dela: se a pancada a derrubou (um defeito), o tique a repoe e a C2 mede so o "levar"
		TickDasNavesDasSagas();
		nave = NavesNoChaoBab().FirstOrDefault();
		if (nave == null) { AfirmarBab("(montagem) C2: a nave esta no chao", false); return; }
		PorOJogadorBab(pl, new Vec2(nave.X, nave.Y + T));   // um tile ao sul dela: o chao da frente
		bool aoAlcance = ReferenceEquals(ObraPerto(pl), nave);
		List<string> recusa = Ouvir(() => ComandoDeTech(pl, "pegar", ""));
		AfirmarBab("C2. **...NEM SE LEVA**: o jogador colado nela manda pegar (o comando da aba Tech), e ela fica onde esta -- e mobilia do lugar",
				   aoAlcance && _noChao.Contains(nave) && NavesNoChaoBab().Count == 1 && Disse(recusa, "faz parte do lugar"),
				   $"ao alcance {aoAlcance}; no chao {_noChao.Contains(nave)}; {Ultimos(recusa)}");
	}

	// =====================================================================
	// D. O SETIMO DIA
	// =====================================================================
	private (ServerPlayer PuiPui, ServerPlayer Dabura)? OSetimoDiaDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade(elo.Planeta);
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		Vec2? ondeANave = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		if (ondeANave is { } n0) PorOJogadorBab(pl, new Vec2(n0.X, n0.Y - 3 * T));   // ao norte da nave, fora das vagas de quem sai dela

		for (int d = 0; d < 6; d++) AvancarUmDia();
		bool noSexto = est.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho) && ChefesNoMundo().Count == 0;

		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		var chegadas = new List<(string Nome, string Planeta, string Frase, int Para)>();
		EscutaDeChegadas = chegadas;
		UltimaCenaDePodMs = long.MinValue / 2;
		AvancarUmDia();
		EstadoDoChefe? ep = ChefeBab("pui_pui"), ed = ChefeBab("dabura"), eb = ChefeBab(SagaDoBuu.Molde);
		ServerPlayer? puiPui = ep == null ? null : Corpo(ep), dabura = ed == null ? null : Corpo(ed);
		AfirmarBab("D1. **PASSADOS OS 7 DIAS, O PUI PUI E O DABURA APARECEM NA TERRA -- E O BOO NAO**: no sexto dia ninguem; no setimo os dois estao no mundo, e o "
				   + "Majin Boo continua a caminho (ele nao vem pelos dias)",
				   noSexto && puiPui != null && dabura != null && puiPui.Zone.Equals(terra) && dabura.Zone.Equals(terra)
				   && eb is { Fase: FaseDoChefe.ACaminho } && Corpo(eb) == null && est.Fase == FaseDaSaga.EmCurso,
				   $"sexto dia: {noSexto}; {string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase}"))}; saga {est.Fase}");
		if (puiPui == null || dabura == null) return null;

		Vec2 n = ondeANave ?? default;
		float doPuiPui = (puiPui.Pos - n).Length / T, doDabura = (dabura.Pos - n).Length / T, entre = (puiPui.Pos - dabura.Pos).Length / T;
		AfirmarBab("D2. **OS DOIS SAEM DA NAVE, CADA UM NA VAGA DELE** (*\"esses inimigos vao aparecer primeiro perto da nave do babidi\"*): o Pui Pui e o Dabura "
				   + "nascem a ate 3,5 tiles dela, o primeiro a esquerda e o segundo a direita, a pelo menos 2 tiles um do outro",
				   ondeANave != null && doPuiPui <= 3.5f && doDabura <= 3.5f && entre >= 2f && puiPui.Pos.X < n.X && dabura.Pos.X > n.X,
				   ondeANave == null ? "a nave nao esta no mundo"
				   : $"Pui Pui a {doPuiPui:0.##} tiles da nave, Dabura a {doDabura:0.##}; {entre:0.##} tiles entre os dois; nave em ({n.X:0},{n.Y:0}), "
					 + $"Pui Pui em ({puiPui.Pos.X:0},{puiPui.Pos.Y:0}), Dabura em ({dabura.Pos.X:0},{dabura.Pos.Y:0})");

		string chegada = Array.Find(elo.Chefes, c => c.Molde == "pui_pui")?.AnuncioDaChegada ?? "";
		AfirmarBab("D3. **O MUNDO OUVE A CHEGADA**: a fala da chegada do Pui Pui (a do dado, que conta os dois saindo da nave) vai pra todos",
				   chegada.Length > 0 && ouvido.Contains(chegada), $"ouvido: {string.Join(" | ", ouvido)}");

		bool soADoPuiPui = chegadas.Count == 1 && chegadas[0].Nome == puiPui.Name;
		UltimaCenaDePodMs -= (long)(SegundosEntreCenasDePod * 1000);   // a cena do Pui Pui acabou
		TickDasSagas();
		AfirmarBab("D4. **AS CENAS DE CHEGADA SAEM UMA DE CADA VEZ**: os dois chegam na mesma virada do dia; na hora so sai a cena do Pui Pui, e a do Dabura "
				   + "espera ela acabar (uma cena nova tiraria a anterior da tela)",
				   soADoPuiPui && chegadas.Count == 2 && chegadas[1].Nome == dabura.Name,
				   $"na chegada: {(soADoPuiPui ? "so a do Pui Pui" : "nao foi so a do Pui Pui")}; depois: {string.Join(" | ", chegadas.Select(c => c.Nome))}");

		bool daburaObserva = ObservandoDeTeste(dabura.Id) && dabura.Combate.NaoSeFere;
		bool puiPuiLuta = !ObservandoDeTeste(puiPui.Id) && !puiPui.Combate.NaoSeFere;
		AfirmarBab("D5. **UM DE CADA VEZ: O PUI PUI LUTA E O DABURA SO OBSERVA** (*\"Um de cada vez\"*) -- e o Dabura nao se fere enquanto espera a vez",
				   daburaObserva && puiPuiLuta,
				   $"Dabura observa {ObservandoDeTeste(dabura.Id)}, nao se fere {dabura.Combate.NaoSeFere}; Pui Pui observa {ObservandoDeTeste(puiPui.Id)}, "
				   + $"nao se fere {puiPui.Combate.NaoSeFere}");

		double bpDoPuiPui = _moldes!.Get("pui_pui")?.Estagios.FirstOrDefault()?.Bp ?? -1, bpDoDabura = _moldes.Get("dabura")?.Estagios.FirstOrDefault()?.Bp ?? -1;
		AfirmarBab("D6. **OS DOIS DA CADEIA SAO OS DO DADO**: a folha de cada um, o poder da ficha (pinado no disparo do marco), golpe letal e de saga",
				   puiPui.Visual.Corpo == CapangasDoBabidi.IndiceReservado("Pui Pui") && dabura.Visual.Corpo == CapangasDoBabidi.IndiceReservado("Dabura")
				   && Math.Abs(puiPui.Ficha.BP - bpDoPuiPui) < 1 && Math.Abs(dabura.Ficha.BP - bpDoDabura) < 1
				   && puiPui.Combate.Letal && dabura.Combate.Letal && puiPui.Papel is { DaSaga: true } && dabura.Papel is { DaSaga: true },
				   $"Pui Pui: corpo {puiPui.Visual.Corpo}, BP {puiPui.Ficha.BP:N0}, letal {puiPui.Combate.Letal}; Dabura: corpo {dabura.Visual.Corpo}, "
				   + $"BP {dabura.Ficha.BP:N0}, letal {dabura.Combate.Letal}");
		return (puiPui, dabura);
	}

	// =====================================================================
	// E. O DABURA ESPERA AO LADO DA NAVE
	// =====================================================================
	private void ODaburaEsperaNaNave(ServerPlayer pl, ServerPlayer puiPui, ServerPlayer dabura)
	{
		const int T = ZoneCollision.TileSize;
		if (MapaDaZonaOuCatalogo(dabura.Zone) is not { } mapa) { AfirmarBab("(montagem) E1: a zona do Dabura tem mapa", false); return; }
		Vec2 ponto = dabura.Pos, ondeEstavaOPuiPui = puiPui.Pos;
		(Vec2 rumo, Vec2 longe) = RumoComLongeBab(mapa, ponto);
		// O PUI PUI, DE QUEM O DABURA ESPERA A VEZ, LEVADO UNS DOZE TILES PRA LA, e o jogador mais quatro alem dele (a licao da `--ginyuteste`, r4):
		// quem so observasse o parceiro -- o passo do Vegeta, `FicarOlhando`: cinco tiles do parceiro, do lado oposto ao jogador -- iria pra
		// sete tiles do ponto da espera, no MESMO rumo pra onde o palco tira o Dabura do lugar. Com o passo de quem saiu da nave, ele volta
		// pro ponto dele.
		puiPui.Pos = longe;
		puiPui.Moving = false;
		float puiPuiLonge = (puiPui.Pos - ponto).Length;
		PorOJogadorBab(pl, mapa.PontoLivrePerto(puiPui.Pos + rumo * (4 * T)));
		dabura.CenaSegundos = 0;
		dabura.Pos = ponto + rumo * (1.5f * T);   // tirado do lugar, pro lado do Pui Pui
		float maisLonge = 0;
		for (int i = 0; i < 180; i++)
		{
			_zonasComGente.Add(pl.Zone.Hash);
			TicarUmCorpo(dabura, Protocol.TickSeconds, Protocol.TickSeconds);
			if (i >= 90) maisLonge = MathF.Max(maisLonge, (dabura.Pos - ponto).Length);
		}
		float noFim = (dabura.Pos - ponto).Length;
		bool observa = ObservandoDeTeste(dabura.Id);
		puiPui.Pos = ondeEstavaOPuiPui;   // os dois de volta as vagas (a F1 derruba o Pui Pui de la)
		dabura.Pos = ponto;
		dabura.Moving = false;
		AfirmarBab("E1. **QUEM ESPERA A VEZ FICA AO LADO DA NAVE**: o Dabura, tirado um tile e meio do lugar, volta pro ponto dele ao lado da nave e fica la "
				   + "(olhando a luta) -- mesmo com o Pui Pui, de quem ele espera a vez, levado pra longe: nao vai atras do parceiro nem do jogador",
				   puiPuiLonge >= 8f * T && maisLonge <= 1.2f * T && observa,
				   $"o mais longe do ponto, nos ultimos 3 s: {maisLonge / T:0.##} tiles; no fim {noFim / T:0.##}; o Pui Pui levado a {puiPuiLonge / T:0.#} tiles; "
				   + $"observa {observa}");
	}

	// =====================================================================
	// F. UM DE CADA VEZ
	// =====================================================================
	private bool OPuiPuiCaiEODaburaEntra(ServerPlayer pl, EloDaSaga elo, ServerPlayer puiPui, ServerPlayer dabura)
	{
		ChefeDaSaga? fp = Array.Find(elo.Chefes, c => c.Molde == "pui_pui"), fd = Array.Find(elo.Chefes, c => c.Molde == "dabura");
		bool observava = ObservandoDeTeste(dabura.Id) && dabura.Combate.NaoSeFere;   // a guarda do "aconteceu"
		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		DerrubarSy(puiPui, pl);
		EstadoDoChefe? ep = ChefeBab("pui_pui"), eb = ChefeBab(SagaDoBuu.Molde);
		bool caiu = ep is { Fase: FaseDoChefe.Derrotado };
		bool entrou = !ObservandoDeTeste(dabura.Id) && !dabura.Combate.NaoSeFere;
		bool falas = fp is { AnuncioDaQueda.Length: > 0 } && ouvido.Contains(fp.AnuncioDaQueda)
					 && fd is { AnuncioAoEntrarNaLuta.Length: > 0 } && ouvido.Contains(fd.AnuncioAoEntrarNaLuta);
		bool booEspera = eb is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: false } && Corpo(eb) == null;
		AfirmarBab("F1. **O PUI PUI CAI E O DABURA ENTRA NA LUTA** (*\"Um de cada vez\"*): o mundo ouve a queda do Pui Pui e a fala de entrada do Dabura, que "
				   + "deixa de observar e volta a se ferir -- e o Boo continua a caminho, sem chegada armada (ele espera a queda do Dabura)",
				   observava && caiu && entrou && falas && booEspera,
				   $"observava antes {observava}; Pui Pui {ep?.Fase}; Dabura entrou {entrou}; falas {falas}; Boo {eb?.Fase} (armada {eb?.ChegadaArmada}); "
				   + $"ouvido: {string.Join(" | ", ouvido)}");
		return caiu;
	}

	// =====================================================================
	// G. A QUEDA DO DABURA E O DESPERTAR
	// =====================================================================
	private ServerPlayer? ODaburaCaiEOBooDesperta(ServerPlayer pl, EloDaSaga elo, ServerPlayer dabura)
	{
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade(elo.Planeta);
		ChefeDaSaga? fd = Array.Find(elo.Chefes, c => c.Molde == "dabura"), fb = Array.Find(elo.Chefes, c => c.Molde == SagaDoBuu.Molde);
		Vec2? ondeANave = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		if (ondeANave is { } n0) PorOJogadorBab(pl, new Vec2(n0.X, n0.Y - 3 * T));   // ao norte da nave, fora da vaga do Boo

		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		var chegadas = new List<(string Nome, string Planeta, string Frase, int Para)>();
		EscutaDeChegadas = chegadas;
		DerrubarSy(dabura, pl);
		EstadoDoChefe? ed = ChefeBab("dabura"), eb = ChefeBab(SagaDoBuu.Molde);
		double falta = eb == null ? -1 : eb.ChegaEm - _relogioDoMundo;
		TickDasSagas();   // mais um segundo da cadeia: ainda nao e a hora
		bool armou = eb is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: true } && Corpo(eb) == null;
		AfirmarBab("G1. **O DABURA CAI E O SELO COMECA A QUEBRAR**: o mundo ouve a queda dele, e a chegada do Boo se arma pro prazo do dado -- antes dele o Boo "
				   + "nao nasce, a saga segue em curso e a nave continua la",
				   ed is { Fase: FaseDoChefe.Derrotado } && fd is { AnuncioDaQueda.Length: > 0 } && ouvido.Contains(fd.AnuncioDaQueda)
				   && armou && falta > 0 && fb != null && Math.Abs(falta - fb.SegundosAposAQueda) < 0.01
				   && Elo(EloDaBancadaBabidi).Fase == FaseDaSaga.EmCurso && NaveDaSagaDeTeste(EloDaBancadaBabidi) != null,
				   $"Dabura {ed?.Fase}; Boo {eb?.Fase} (armada {eb?.ChegadaArmada}, em {falta:0.##} s; o dado diz {fb?.SegundosAposAQueda:0.##} s); saga "
				   + $"{Elo(EloDaBancadaBabidi).Fase}; ouvido: {string.Join(" | ", ouvido)}");
		if (eb == null) return null;

		ApressarAsChegadasPelaQuedaDeTeste();
		UltimaCenaDePodMs = long.MinValue / 2;   // a fila das cenas livre: a do Boo sai na hora
		TickDasSagas();
		ServerPlayer? boo = Corpo(eb);
		double bpGordo = _moldes!.Get(SagaDoBuu.Molde)?.Estagios.FirstOrDefault()?.Bp ?? -1;
		bool aoLado = boo != null && ondeANave is { } n && boo.Zone.Equals(terra) && (boo.Pos - n).Length <= 3.5f * T;
		bool gordo = boo?.Papel is { Estagio: SagaDoBuu.DegrauGordo, DaSaga: true } && Math.Abs(boo.Ficha.BP - bpGordo) < 1
					 && boo.Visual.Corpo == SagaDoBuu.CorpoDoFatBoo;
		bool neutro = boo != null && BooNeutro(boo) && PresaDoNpc(boo) == null;
		bool anunciou = fb is { AnuncioDaChegada.Length: > 0 } && ouvido.Contains(fb.AnuncioDaChegada);
		AfirmarBab("G2. **VENCIDO O PRAZO, O MAJIN BOO DESPERTA COMO FAT BOO AO LADO DA NAVE** (*\"ao derrota-los o majin boo desperta como fat boo e começa a "
				   + "saga de vdd\"*): o corpo do degrau gordo com o poder do primeiro degrau, neutro (sem presa, com o jogador por perto), a ate 3,5 tiles "
				   + "da nave, com a fala do despertar pro mundo -- a saga em curso e a nave no lugar",
				   aoLado && gordo && neutro && anunciou && Elo(EloDaBancadaBabidi).Fase == FaseDaSaga.EmCurso && NaveDaSagaDeTeste(EloDaBancadaBabidi) != null,
				   boo == null ? $"o Boo nao nasceu ({eb.Fase}); ouvido: {string.Join(" | ", ouvido)}"
				   : $"ao lado {aoLado} ({(ondeANave is { } n2 ? (boo.Pos - n2).Length / T : -1):0.##} tiles da nave); gordo {gordo} (degrau {boo.Papel?.Estagio}, "
					 + $"BP {boo.Ficha.BP:N0}, corpo {boo.Visual.Corpo}); neutro {neutro}; anunciou {anunciou}; saga {Elo(EloDaBancadaBabidi).Fase}");
		if (boo == null) return null;

		AfirmarBab("G3. **...E A CENA DA CHEGADA DELE SAI PRA TODOS**, pela fila das cenas de quem sai da nave", chegadas.Exists(c => c.Nome == boo.Name),
				   $"cenas: {string.Join(" | ", chegadas.Select(c => c.Nome))}");
		return boo;
	}

	// =====================================================================
	// H. O BABIDI
	// =====================================================================
	private void OBabidiAtrasDoFatBoo(ServerPlayer pl, ServerPlayer boo)
	{
		const int T = ZoneCollision.TileSize;
		const double Golpe = 1e12;
		ZoneKey terra = boo.Zone;
		if (NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde is not { } n || ChefeDaCadeia(boo) is not { } ec || MapaDaZonaOuCatalogo(terra) is not { } mapa)
		{
			AfirmarBab("(montagem) H: a nave esta no mundo (a clareira dela e o palco), o Boo e o da cadeia e a zona dele tem mapa", false);
			return;
		}

		// (palco) o Boo na vaga em que desperta (dois tiles ao sul da nave), o jogador ao norte dela, e a clareira sem povo
		boo.Pos = new Vec2(n.X, n.Y + 2 * T);
		boo.Moving = false;
		boo.CenaSegundos = 0;
		boo.Voando = false;
		boo.Altitude = 0;
		PorOJogadorBab(pl, new Vec2(n.X, n.Y - 3 * T));
		int sairam = TirarOPovoDePertoBab(terra, n, 8);

		// ---- H1/H2. um segundo do Boo, e o Babidi esta atras dele -- e o mundo ouve uma vez ----
		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		int Estreias() => ouvido.Count(t => t == SagaDoBuu.FraseDoBabidi);
		bool semEleAntes = BabidiDeTeste == 0;
		TickDoBoo();
		ServerPlayer? nasceu = _players.GetValueOrDefault(BabidiDeTeste);
		AfirmarBab("H1. **COM O FAT BOO NO MUNDO, O BABIDI APARECE ATRAS DELE** (*\"babidi enquanto o boo esta no fat boo, vai seguir o majin boo\"*): antes do "
				   + "segundo do Boo nao ha Babidi; depois dele o Babidi esta na zona do Boo, a ate 3 tiles, com a folha dele, de saga e de golpe nao-letal -- "
				   + "e o mundo ouve a frase dele",
				   semEleAntes && nasceu != null && nasceu.Zone.Equals(boo.Zone) && (nasceu.Pos - boo.Pos).Length <= 3f * T
				   && nasceu.Visual.Corpo == CapangasDoBabidi.IndiceReservado("Babidi") && FolhaDoServidor(nasceu) == CapangasDoBabidi.Folhas[2]
				   && nasceu.Papel is { DaSaga: true } && !nasceu.Combate.Letal && Estreias() == 1,
				   nasceu == null ? $"nao nasceu (sem ele antes {semEleAntes}; o Boo no degrau {boo.Papel?.Estagio}, {ec.SegundosNoDegrau:0} s nele)"
				   : $"a {(nasceu.Pos - boo.Pos).Length / T:0.##} tiles do Boo, corpo {nasceu.Visual.Corpo}, de saga {nasceu.Papel?.DaSaga}, letal {nasceu.Combate.Letal}; "
					 + $"a frase {Estreias()}x; {sairam} habitante(s) tirados do palco");
		if (nasceu == null) return;
		ServerPlayer babidi = nasceu;

		for (int i = 0; i < 3; i++) TickDoBoo();
		AfirmarBab("H2. **...UMA VEZ SO**: mais tres segundos do Boo e o Babidi e o mesmo corpo, sem a frase de novo",
				   BabidiDeTeste == babidi.Id && Estreias() == 1, $"o mesmo corpo {BabidiDeTeste == babidi.Id}; a frase {Estreias()}x em quatro segundos do Boo");

		// ---- H3/H4. o escudo: o golpe nem encosta -- ao nascer, e depois do tique do mundo ----
		BodyPart? tronco = babidi.Combate.Corpo.Achar(Body.NomeDoTronco);
		double Vida() => babidi.Combate.Corpo.Partes.Sum(p => p.Decepado ? 0 : p.Vida);
		double inteiro = Vida();
		bool escudo = babidi.Combate.Intocavel && babidi.Combate.IntocavelPara(pl.Combate);
		bool encostou = tronco != null && babidi.Combate.Ferir(tronco, Golpe, letal: true);
		AfirmarBab("H3. **NADA O ATINGE** (*\"mas ele n é atacavel (vibe meio whis com o bills)\"*): o Babidi nasce intocavel -- pra todos e pro jogador --, e um "
				   + "golpe direto nem encosta: a vida nao desce e ele nao cai",
				   tronco != null && escudo && !encostou && Vida() == inteiro && !babidi.Ficha.KO && !babidi.Ficha.dead,
				   $"intocavel {babidi.Combate.Intocavel} (pro jogador {babidi.Combate.IntocavelPara(pl.Combate)}); o golpe encostou {encostou}; vida {Vida():0.#} de "
				   + $"{inteiro:0.#}; KO {babidi.Ficha.KO}");

		for (int i = 0; i < 3; i++) TickDosRelogiosDoCorpo(Protocol.TickSeconds);
		bool aindaEscudo = babidi.Combate.Intocavel && babidi.Combate.IntocavelPara(pl.Combate);
		bool encostouDepois = tronco != null && babidi.Combate.Ferir(tronco, Golpe, letal: true);
		AfirmarBab("H4. **...E O ESCUDO AGUENTA O TIQUE DO MUNDO**: tres tiques dos relogios do corpo (o que todo corpo paga 30 vezes por segundo, as passivas "
				   + "raciais inclusas) e o Babidi continua intocavel -- o golpe continua sem encostar",
				   aindaEscudo && !encostouDepois && Vida() == inteiro,
				   $"intocavel {babidi.Combate.Intocavel} (o `Invulneravel` do corpo: {babidi.Combate.Invulneravel}); o golpe encostou {encostouDepois}; vida "
				   + $"{Vida():0.#} de {inteiro:0.#}");

		// ---- H5. por baixo do escudo: o corpo que nao se fere nem cai (o palco baixa o escudo, dos dois jeitos de ergue-lo) ----
		bool erguido = babidi.Combate.Invulneravel;
		Func<bool>? gancho = babidi.Combate.EmCinematica;
		babidi.Combate.Invulneravel = false;
		babidi.Combate.EmCinematica = null;
		bool baixou, tocou, semFerida, dePe;
		try
		{
			baixou = !babidi.Combate.Intocavel;
			tocou = tronco != null && babidi.Combate.Ferir(tronco, Golpe, letal: true);
			babidi.Combate.Nocautear(60);
			semFerida = Vida() == inteiro && !babidi.Combate.Corpo.Partes.Exists(p => p.Decepado);
			dePe = !babidi.Ficha.KO && !babidi.Ficha.dead;
		}
		finally
		{
			babidi.Combate.Invulneravel = erguido;
			babidi.Combate.EmCinematica = gancho;
		}
		AfirmarBab("H5. **...E POR BAIXO DO ESCUDO O CORPO NAO SE FERE NEM CAI**: com o escudo baixado pelo palco, o golpe que encosta nao tira vida nem membro, "
				   + "e o nocaute nao o derruba",
				   baixou && semFerida && dePe, $"o escudo baixou {baixou}; o golpe encostou {tocou}; sem ferida {semFerida} (vida {Vida():0.#} de {inteiro:0.#}); de pe {dePe}");
		if (!semFerida || !dePe) babidi.Combate.Curar();   // (palco) o corpo de prova volta inteiro: as familias seguintes medem as regras delas

		// ---- H6. ele nao ataca: a mente dele nunca decide nada ----
		babidi.Pos = new Vec2(boo.Pos.X - SagaDoBuu.TilesDoBabidiAoBoo * T, boo.Pos.Y);
		PorOJogadorBab(pl, new Vec2(babidi.Pos.X, babidi.Pos.Y + T));   // colado nele, um tile ao sul
		pl.Combate.Carencia = 0;
		double vidaDoJogador = pl.Ficha.HP;
		int TirosDele() => ProjeteisDaZona(terra.Hash).Count(p => p.Vivo && p.Dono == babidi.Id);
		int tirosAntes = TirosDele();
		long decidiuDe = _decisoesDaMente;
		for (int i = 0; i < 90; i++)
		{
			_zonasComGente.Add(pl.Zone.Hash);
			TicarUmCorpo(babidi, Protocol.TickSeconds, Protocol.TickSeconds);
		}
		bool semGolpe = pl.Ficha.HP >= vidaDoJogador && !pl.Ficha.KO, semTiro = TirosDele() == tirosAntes;
		bool semMente = _decisoesDaMente == decidiuDe && babidi.PresaEngajada == 0;
		AfirmarBab("H6. **ELE NAO ATACA NINGUEM**: tres segundos da IA dele com o jogador colado (e tocavel) -- o jogador nao perde vida, nenhum tiro sai dele, "
				   + "e a mente dele nao toma decisao nenhuma nem escolhe presa (ele so segue o Boo)",
				   !pl.Combate.Intocavel && semGolpe && semTiro && semMente,
				   $"jogador tocavel {!pl.Combate.Intocavel}; vida do jogador {vidaDoJogador:0.#} -> {pl.Ficha.HP:0.#}; tiros dele {TirosDele() - tirosAntes}; decisoes da "
				   + $"mente {_decisoesDaMente - decidiuDe}; presa {babidi.PresaEngajada}");

		// ---- H7. ele nao vira lembranca de ninguem ----
		pl.ChefesVistos.Clear();
		TickDoRoteiro();
		List<string> aVista = [.. ChefesNoMundo().Where(c => !ReferenceEquals(c, babidi) && c.Zone.Equals(pl.Zone) && (c.Pos - pl.Pos).Length <= RaioDaVista)
											   .Select(c => c.Papel!.Molde.Id).Distinct()];
		AfirmarBab("H7. **O BABIDI NAO VIRA LEMBRANCA NA MENTE DE NINGUEM**: um segundo do roteiro com o jogador ao lado dele e do Boo -- o Boo (e todo chefe a "
				   + "vista, de pe ou caido) fica anotado nos chefes vistos do jogador, e o Babidi nao",
				   aVista.Contains(SagaDoBuu.Molde) && aVista.TrueForAll(m => pl.ChefesVistos.Contains(m)) && !pl.ChefesVistos.Contains(SagaDoBuu.MoldeDoBabidi)
				   && (babidi.Pos - pl.Pos).Length <= RaioDaVista,
				   $"a vista: {string.Join(", ", aVista)}; anotados: {string.Join(", ", pl.ChefesVistos)}");

		// ---- H8/H9. ele segue o Boo: a pe, e no ar quando o Boo voa ----
		// (palco) a fileira dois tiles ao sul da nave, por DENTRO da clareira (a caixa do corpo encosta na fileira de cima e na de baixo, e as
		// tres sao chao garantido) -- e sem os chefes caidos, que em jogo o tique de combate ja teria tirado do mundo: um corpo no caminho pararia
		// o passo do Babidi
		foreach (ServerPlayer caido in ChefesNoMundo().Where(c => c.Ficha.dead).ToList()) RemoverNpc(caido);
		PorOJogadorBab(pl, new Vec2(n.X, n.Y - 3 * T));
		Vec2 pontaOeste = new(n.X - 2 * T, n.Y + 2 * T), pontaLeste = new(n.X + 3 * T, n.Y + 2 * T);
		babidi.Pos = pontaOeste;
		boo.Pos = pontaLeste;
		float deLonge = (babidi.Pos - boo.Pos).Length;
		int passos = TicarOBabidiAteChegarBab(pl, babidi, boo);
		float aPe = (babidi.Pos - boo.Pos).Length;
		AfirmarBab("H8. **ELE SEGUE O BOO** (*\"vai seguir o majin boo\"*): o Boo levado cinco tiles pra longe, e o tique da IA do Babidi o traz andando ate ficar a "
				   + "no maximo 2,5 tiles dele (o ponto e a um tile e meio, do lado em que ele ja estava)",
				   deLonge >= 4.5f * T && aPe <= 2.5f * T && !babidi.Voando,
				   $"de {deLonge / T:0.##} tiles pra {aPe / T:0.##} em {passos} tiques; voando {babidi.Voando}");

		babidi.Pos = pontaOeste;
		boo.Voando = true;
		boo.Altitude = Voo.AlturaMaxima;
		int passosNoAr = TicarOBabidiAteChegarBab(pl, babidi, boo);
		float noAr = (babidi.Pos - boo.Pos).Length;
		bool voou = babidi.Voando && Math.Abs(babidi.Altitude - boo.Altitude) < 0.01f;
		boo.Voando = false;
		boo.Altitude = 0;
		_zonasComGente.Add(pl.Zone.Hash);
		TicarUmCorpo(babidi, Protocol.TickSeconds, Protocol.TickSeconds);
		// o Boo no chao desliga o voo dele no tique da IA, e a altura cai pelo tique de voo de todo corpo (a queda: 16 tiles por segundo)
		bool largouOVoo = !babidi.Voando;
		int tiquesDeQueda = 0;
		while (babidi.Altitude > 0 && tiquesDeQueda++ < 90) TickDoVoo(babidi, Protocol.TickSeconds);
		bool pousou = largouOVoo && !babidi.Voando && babidi.Altitude == 0;
		AfirmarBab("H9. **...E VOA QUANDO O BOO VOA**: com o Boo no ar, o Babidi sobe a altura dele e o alcanca voando; o Boo pousa, e ele larga o voo e "
				   + "desce ate o chao",
				   voou && noAr <= 2.5f * T && pousou,
				   $"voou {voou}; a {noAr / T:0.##} tiles do Boo em {passosNoAr} tiques; largou o voo {largouOVoo}; no chao {pousou}, em {tiquesDeQueda} tiques de queda");

		// ---- H10. ficou pra tras de vez: reaparece ao lado ----
		if (ClareiraLongeBab(mapa, n, 20) is { } longe)
		{
			boo.Pos = longe;
			float antesDoSalto = (babidi.Pos - boo.Pos).Length;
			TickDoBoo();
			float depoisDoSalto = (babidi.Pos - boo.Pos).Length;
			AfirmarBab("H10. **FICOU PRA TRAS DE VEZ, REAPARECE AO LADO**: o Boo levado pra mais longe que o limite, e o segundo seguinte do Boo poe o Babidi -- o "
					   + "mesmo corpo, calado -- a ate 3 tiles dele",
					   antesDoSalto > SagaDoBuu.TilesPraOBabidiSaltar * T && BabidiDeTeste == babidi.Id && depoisDoSalto <= 3f * T && Estreias() == 1,
					   $"de {antesDoSalto / T:0.#} tiles (o limite e {SagaDoBuu.TilesPraOBabidiSaltar:0}) pra {depoisDoSalto / T:0.##}; o mesmo corpo "
					   + $"{BabidiDeTeste == babidi.Id}; a frase {Estreias()}x");
		}
		else AfirmarBab("(montagem) H10: ha um chao longe da nave pra levar o Boo", false);

		// ---- H11. a porta de producao do tiro: com o escudo baixado, o tiro do jogador encosta e nao o fere ----
		// (palco) a fileira dois tiles ao norte da nave, por dentro da clareira: o jogador na ponta oeste atira pro leste, o Babidi no meio da
		// linha (a tres tiles), e o alcance acaba antes do fim do chao garantido -- longe do Boo, que ficou la na clareira distante
		babidi.Pos = new Vec2(n.X, n.Y - 2 * T);
		PorOJogadorBab(pl, new Vec2(n.X - 3 * T, n.Y - 2 * T));
		pl.Ficha.Tick(agoraMs: NowMs());   // o poder expresso so muda no tique de ficha: sem ele o tiro sairia com o poder de quem acabou de logar
		long golpesAntes = babidi.Combate.GolpesQueFeriram;
		double antesDoTiro = Vida();
		float andou = 0;
		erguido = babidi.Combate.Invulneravel;
		gancho = babidi.Combate.EmCinematica;
		babidi.Combate.Invulneravel = false;
		babidi.Combate.EmCinematica = null;
		try
		{
			Projetil tiro = Disparar(pl, new ReceitaDeProjetil { Tipo = TipoDeProjetil.Blast, BaseDano = 1, Velocidade = 2, AlcanceTiles = 5 }, rumoDado: new Vec2(1, 0));
			Vec2 boca = tiro.Pos;
			for (int i = 0; i < 200 && tiro.Vivo; i++)
			{
				TickDosProjeteis(Protocol.TickSeconds);
				andou = MathF.Max(andou, (tiro.Pos - boca).Length);
			}
		}
		finally
		{
			babidi.Combate.Invulneravel = erguido;
			babidi.Combate.EmCinematica = gancho;
		}
		bool tiroEncostou = babidi.Combate.GolpesQueFeriram > golpesAntes;
		bool ileso = Vida() == antesDoTiro && !babidi.Ficha.KO && !babidi.Ficha.dead && !babidi.Combate.Corpo.Partes.Exists(p => p.Decepado);
		AfirmarBab("H11. **O TIRO DO JOGADOR TAMBEM NAO O FERE**: com o escudo baixado pelo palco, uma bola de ki do jogador (1,5 bilhao de BP, a tres tiles) na "
				   + "linha dele, pela porta de producao dos projeteis -- a vida dele nao desce, nenhum membro cai e ele continua de pe",
				   ileso, $"o tiro andou {andou / T:0.#} tiles (o Babidi a 2 da boca); encostou {tiroEncostou}; vida {Vida():0.#} de {antesDoTiro:0.#}; KO {babidi.Ficha.KO}");
		if (!ileso) babidi.Combate.Curar();

		// ---- H13. o Ki dele nao acaba: o voo ao lado do Boo nao cai por exaustao ----
		// (palco) o Boo no ar a dois tiles dele, e um tique da IA o poe no ar; o tanque quase vazio -- um de Ki acima do que derruba o voo
		Vec2 ondeOBooEstava = boo.Pos;
		boo.Pos = new Vec2(babidi.Pos.X + 2 * T, babidi.Pos.Y);
		boo.Voando = true;
		boo.Altitude = Voo.AlturaMaxima;
		_zonasComGente.Add(pl.Zone.Hash);
		TicarUmCorpo(babidi, Protocol.TickSeconds, Protocol.TickSeconds);
		bool subiu = babidi.Voando;
		babidi.Ficha.Ki = Voo.KiQueDerruba + 1;
		TickDosRelogiosDoCorpo(Protocol.TickSeconds);   // o voo cobra, e o cadeado do corpo (o ultimo do tique) devolve o tanque do chefe cheio
		double kiDepois = babidi.Ficha.Ki;
		for (int i = 0; i < 30; i++) TickDoVoo(babidi, Protocol.TickSeconds);
		AfirmarBab("H13. **O KI DELE NAO ACABA, E O VOO AO LADO DO BOO NAO CAI**: com o Boo no ar e o tanque do Babidi quase vazio (um de Ki acima do que "
				   + "derruba o voo), um tique dos relogios do corpo o devolve cheio -- o cadeado de todo chefe de saga -- e um segundo de voo depois ele "
				   + "continua no ar",
				   subiu && babidi.Ficha.KiDeChefe && babidi.Ficha.MaxKi > Voo.KiQueDerruba + 1 && kiDepois >= babidi.Ficha.MaxKi && babidi.Voando,
				   $"subiu com o Boo {subiu}; ki de chefe {babidi.Ficha.KiDeChefe}; Ki depois do tique {kiDepois:0.#} de {babidi.Ficha.MaxKi:0.#}; no ar depois de um "
				   + $"segundo de voo {babidi.Voando}");

		// ---- H14. o Boo no ar sobre o mar aberto: o Babidi reaparece AO LADO dele, no ar -- e nao na margem ----
		if (MarAbertoBab(mapa, 20) is { } mar)
		{
			boo.Pos = mar;
			boo.Voando = true;
			boo.Altitude = Voo.AlturaMaxima;
			babidi.Voando = false;   // (palco) ele ficou pra tras, no chao
			babidi.Altitude = 0;
			float margem = (mapa.PontoLivrePerto(mar) - mar).Length, antesDoMar = (babidi.Pos - boo.Pos).Length;
			TickDoBoo();
			float depoisDoMar = (babidi.Pos - boo.Pos).Length;
			bool noArComEle = babidi.Voando && Math.Abs(babidi.Altitude - boo.Altitude) < 0.01f;
			AfirmarBab("H14. **...E SOBRE O MAR ELE REAPARECE AO LADO DO BOO, NO AR**: o Boo voando sobre o mar aberto (a terra firme mais perto fica alem do "
					   + "limite do salto) com o Babidi pra tras, no chao -- o segundo seguinte do Boo poe o mesmo corpo a ate 2,5 tiles dele, voando na "
					   + "altura dele, e nao na margem",
					   margem > SagaDoBuu.TilesPraOBabidiSaltar * T && antesDoMar > SagaDoBuu.TilesPraOBabidiSaltar * T && BabidiDeTeste == babidi.Id
					   && depoisDoMar <= 2.5f * T && noArComEle && Estreias() == 1,
					   $"a terra mais perto a {margem / T:0.#} tiles do Boo (o limite e {SagaDoBuu.TilesPraOBabidiSaltar:0}); de {antesDoMar / T:0.#} tiles pra "
					   + $"{depoisDoMar / T:0.##}; no ar na altura dele {noArComEle}; o mesmo corpo {BabidiDeTeste == babidi.Id}; a frase {Estreias()}x");
		}
		else AfirmarBab("(montagem) H14: ha mar aberto na Terra, a mais de 20 tiles de qualquer chao", false);

		// ---- H15. o Boo pousa na margem com o Babidi sobre a agua: ele pousa pelo pouso de todo corpo, e nao fica a pe no lago ----
		// (palco) o Boo ja no chao, no seco; o Babidi dois tiles a oeste, sobre a agua, ainda no ar na altura de pairar -- o quadro em que o Boo
		// (cujo cerebro nao desce sobre a agua) acabou de tocar o chao da margem
		if (MargemBab(mapa) is { } beira)
		{
			boo.Pos = beira.Seco;
			boo.Voando = false;
			boo.Altitude = 0;
			babidi.Pos = beira.Agua;
			babidi.Voando = true;
			babidi.Altitude = Voo.AlturaDePairar;
			bool aPeNaoCabe = MoveRules.Occupied(mapa, beira.Agua) && !MoveRules.Occupied(mapa, beira.Seco);   // a guarda do "aconteceu"
			_zonasComGente.Add(pl.Zone.Hash);
			TicarUmCorpo(babidi, Protocol.TickSeconds, Protocol.TickSeconds);
			int quedasNaBeira = 0;
			while (babidi.Altitude > 0 && quedasNaBeira++ < 90) TickDoVoo(babidi, Protocol.TickSeconds);
			bool noChaoDaBeira = !babidi.Voando && babidi.Altitude == 0;
			bool cabeAPe = !MoveRules.Occupied(mapa, babidi.Pos) && !mapa.EhAguaEm(babidi.Pos);
			float daBeiraAoBoo = (babidi.Pos - boo.Pos).Length;
			AfirmarBab("H15. **O BOO POUSA NA MARGEM, E O BABIDI NAO FICA A PE EM CIMA DA AGUA**: o Boo no chao, no seco, e o Babidi dois tiles atras dele, "
					   + "ainda no ar sobre o lago -- o tique da IA desliga o voo dele, a altura cai pelo tique de voo de todo corpo, e o pouso o desvia "
					   + "pro chao livre mais perto: ele termina no chao, num lugar onde cabe a pe, a ate 4 tiles do Boo",
					   aPeNaoCabe && noChaoDaBeira && cabeAPe && daBeiraAoBoo <= 4f * T,
					   $"a pe nao cabe na agua do palco {aPeNaoCabe}; no chao {noChaoDaBeira} ({quedasNaBeira} tiques de queda); cabe a pe onde parou {cabeAPe} "
					   + $"(agua {mapa.EhAguaEm(babidi.Pos)}); a {daBeiraAoBoo / T:0.##} tiles do Boo");
		}
		else AfirmarBab("(montagem) H15: ha uma margem na Terra -- chao seco com agua aberta dois e tres tiles a oeste", false);

		// ---- H16. o Babidi que NASCE com o Boo no ar sobre o mar: ao lado dele, no ar ----
		if (MarAbertoBab(mapa, 20) is { } marDoNascimento)
		{
			boo.Pos = marDoNascimento;
			boo.Voando = true;
			boo.Altitude = Voo.AlturaMaxima;
			TirarOBabidi();
			bool semEleNoMar = BabidiDeTeste == 0;
			TickDoBoo();
			ServerPlayer? nascidoNoAr = _players.GetValueOrDefault(BabidiDeTeste);
			float doBooAoNascer = nascidoNoAr == null ? -1 : (nascidoNoAr.Pos - boo.Pos).Length;
			bool nasceuNoAr = nascidoNoAr != null && nascidoNoAr.Voando && Math.Abs(nascidoNoAr.Altitude - boo.Altitude) < 0.01f;
			AfirmarBab("H16. **...E O BABIDI QUE NASCE COM O BOO NO AR NASCE NO AR**: o Boo voando sobre o mar aberto e o Babidi fora do mundo -- o segundo "
					   + "seguinte do Boo o poe a ate 2,5 tiles dele, voando na altura dele, com o escudo e o Ki de chefe",
					   semEleNoMar && nascidoNoAr != null && doBooAoNascer <= 2.5f * T && nasceuNoAr && nascidoNoAr.Combate.Intocavel
					   && nascidoNoAr.Ficha.KiDeChefe,
					   nascidoNoAr == null ? $"nao nasceu (sem ele antes {semEleNoMar})"
					   : $"a {doBooAoNascer / T:0.##} tiles do Boo; no ar na altura dele {nasceuNoAr} (voando {nascidoNoAr.Voando}, altura "
						 + $"{nascidoNoAr.Altitude:0.#} de {boo.Altitude:0.#}); intocavel {nascidoNoAr.Combate.Intocavel}");
			if (nascidoNoAr != null) babidi = nascidoNoAr;   // o corpo de antes saiu do mundo: as reguas seguintes medem o novo
		}
		else AfirmarBab("(montagem) H16: ha mar aberto na Terra, a mais de 20 tiles de qualquer chao", false);

		if (BabidiDeTeste == babidi.Id)
		{
			// (palco) de volta a clareira da nave, todos no chao, na fileira dois tiles ao norte dela: o jogador, o Babidi a dois tiles e o Boo a quatro
			boo.Pos = new Vec2(n.X + T, n.Y - 2 * T);
			boo.Voando = false;
			boo.Altitude = 0;
			babidi.Pos = new Vec2(n.X - T, n.Y - 2 * T);
			babidi.Voando = false;
			babidi.Altitude = 0;
			PorOJogadorBab(pl, new Vec2(n.X - 3 * T, n.Y - 2 * T));

			// ---- H18. a fera nao o adota: o macaco sem controle, com o Babidi mais perto que todo mundo, escolhe outro ----
			Jandirus.Core.Forms.FormaOozaru formaDoJogador = pl.Oozaru;
			int presaDoJogador = pl.PresaEngajada;
			ServerPlayer? presaDoMacaco;
			pl.Oozaru = Jandirus.Core.Forms.FormaOozaru.Regular;
			pl.PresaEngajada = 0;
			try { presaDoMacaco = PresaDaFera(pl, soJogadores: false); }
			finally
			{
				pl.Oozaru = formaDoJogador;
				pl.PresaEngajada = presaDoJogador;
			}
			bool oBabidiMaisPerto = presaDoMacaco != null && (babidi.Pos - pl.Pos).LengthSquared < (presaDoMacaco.Pos - pl.Pos).LengthSquared;
			AfirmarBab("H18. **A FERA NAO O ADOTA COMO PRESA**: um macaco sem controle (o laco dele nao pergunta se da pra atacar) com o Babidi a dois tiles "
					   + "e o Boo a quatro, os dois a vista -- a presa e outro corpo, mais longe que o Babidi",
					   presaDoMacaco != null && !ReferenceEquals(presaDoMacaco, babidi) && oBabidiMaisPerto,
					   $"presa: {presaDoMacaco?.Name ?? "ninguem"}; o Babidi mais perto que ela {oBabidiMaisPerto}");

			// ---- H17. o corpo arremessado que bate nele: o baque fere quem voava, e nao quem nao se fere ----
			double VidaDoJogador() => pl.Combate.Corpo.Partes.Sum(p => p.Decepado ? 0 : p.Vida);
			double antesDoBaque = Vida(), jogadorAntesDoBaque = VidaDoJogador();
			Arremessar(pl, new Vec2(1, 0), Empurrao.ResistenciaPadrao, 8);
			bool armouOVoo = pl.TiquesDeVoo > 0;
			int girosDoBaque = 0;
			while (pl.TiquesDeVoo > 0 && girosDoBaque++ < 120)
			{
				MontarAsGrades();
				TickDoEmpurrao();
			}
			bool bateuNele = armouOVoo && VidaDoJogador() < jogadorAntesDoBaque && pl.Pos.X < babidi.Pos.X && (babidi.Pos - pl.Pos).Length <= 1.5f * T;
			AfirmarBab("H17. **O CORPO ARREMESSADO QUE BATE NELE NAO TIRA VIDA DELE**: o jogador arremessado na direcao do Babidi, pela porta de producao do "
					   + "arremesso -- para nele (o baque fere quem voava), e a vida do Babidi, que nao se fere, fica onde estava",
					   bateuNele && Vida() == antesDoBaque && !babidi.Ficha.KO && !babidi.Ficha.dead,
					   $"armou o voo {armouOVoo}; parou nele {bateuNele} (a {(babidi.Pos - pl.Pos).Length / T:0.##} tiles, em {girosDoBaque} tiques; vida do "
					   + $"jogador {jogadorAntesDoBaque:0.#} -> {VidaDoJogador():0.#}); vida do Babidi {antesDoBaque:0.#} -> {Vida():0.#}");
			pl.TiquesDeVoo = 0;
			pl.Combate.Curar();   // (palco) o corpo de prova volta inteiro
			if (Vida() != antesDoBaque) babidi.Combate.Curar();
		}
		else AfirmarBab("(montagem) H17/H18: o Babidi esta no mundo", false);

		// (palco) os dois de volta ao chao, lado a lado, onde o Boo estava: as familias seguintes medem as regras delas
		boo.Pos = ondeOBooEstava;
		boo.Voando = false;
		boo.Altitude = 0;
		babidi.Pos = mapa.PontoLivrePerto(new Vec2(ondeOBooEstava.X - SagaDoBuu.TilesDoBabidiAoBoo * T, ondeOBooEstava.Y));
		babidi.Voando = false;
		babidi.Altitude = 0;
	}

	/// <summary>
	/// (palco) O centro de uma celula de MAR ABERTO: agua nela e no ponto a oeste em que o Babidi apareceria, e a terra firme mais perto desse
	/// ponto a mais de `tilesMin` tiles. Nulo = nao ha. A varredura e de dez em dez celulas, pelo `PontoLivrePerto` de producao.
	/// </summary>
	private static Vec2? MarAbertoBab(ZoneCollision mapa, int tilesMin)
	{
		const int T = ZoneCollision.TileSize;
		for (int cy = 10; cy < mapa.Height - 10; cy += 10)
			for (int cx = 10; cx < mapa.Width - 10; cx += 10)
			{
				Vec2 p = mapa.CentroDaCelula(cx, cy);
				Vec2 lado = p + new Vec2(-SagaDoBuu.TilesDoBabidiAoBoo * T, 0);
				if (!mapa.EhAguaEm(p) || !mapa.EhAguaEm(lado) || mapa.BlockedAt(p) || mapa.BlockedAt(lado)) continue;
				if ((mapa.PontoLivrePerto(lado) - lado).Length > tilesMin * T) return p;
			}
		return null;
	}

	/// <summary>
	/// (palco) UMA MARGEM: o centro de uma celula de chao onde um corpo cabe a pe, com agua aberta dois e tres tiles a oeste -- e o centro
	/// dessa agua a dois tiles, onde a pe nao se cabe. Nulo = nao ha. A varredura e celula a celula, pelas perguntas de producao.
	/// </summary>
	private static (Vec2 Seco, Vec2 Agua)? MargemBab(ZoneCollision mapa)
	{
		for (int cy = 10; cy < mapa.Height - 10; cy++)
			for (int cx = 10; cx < mapa.Width - 10; cx++)
			{
				Vec2 seco = mapa.CentroDaCelula(cx, cy), agua = mapa.CentroDaCelula(cx - 2, cy), fundo = mapa.CentroDaCelula(cx - 3, cy);
				if (!mapa.ServeDeChao(cx, cy) || MoveRules.Occupied(mapa, seco)) continue;
				if (!mapa.EhAguaEm(agua) || mapa.BlockedAt(agua) || !mapa.EhAguaEm(fundo) || mapa.BlockedAt(fundo)) continue;
				if (!MoveRules.Occupied(mapa, agua)) continue;
				return (seco, agua);
			}
		return null;
	}

	// =====================================================================
	// I. A DIVISAO
	// =====================================================================
	private void ADivisaoMataOBabidi(ServerPlayer boo)
	{
		if (ChefeDaCadeia(boo) is not { } ec) { AfirmarBab("(montagem) I1: o Boo e o da cadeia, no mundo", false); return; }
		boo.CenaSegundos = 0;
		boo.Voando = false;
		boo.Altitude = 0;
		if (BabidiDeTeste == 0) TickDoBoo();   // (palco) o Babidi no mundo, pela porta dele
		int babidi = BabidiDeTeste;
		bool gordoAntes = boo.Papel is { Estagio: SagaDoBuu.DegrauGordo };

		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		ec.SegundosNoDegrau = SagaDoBuu.SegundosAteADivisao;   // o relogio da divisao vence agora
		TickDoBoo();
		int morte = ouvido.IndexOf(SagaDoBuu.FraseDaMorteDoBabidi), divisao = ouvido.IndexOf(SagaDoBuu.FraseDaDivisao);
		AfirmarBab("I1. **NA DIVISAO O BOO MATA O BABIDI** (*\"ao quando fat boo virar evil boo etc o jogo fala q o majin boo matou o babidi\"*): o relogio da "
				   + "divisao vence, o mundo ouve que o Boo matou o Babidi ANTES da frase da divisao, o Babidi sai do mundo e o Boo e o Super Boo",
				   gordoAntes && babidi != 0 && morte >= 0 && divisao > morte && BabidiDeTeste == 0 && !_players.ContainsKey(babidi)
				   && boo.Papel is { Estagio: SagaDoBuu.DegrauSuper },
				   $"gordo antes {gordoAntes}; o Babidi antes #{babidi}, depois #{BabidiDeTeste} (no mundo {_players.ContainsKey(babidi)}); a morte na linha {morte}, a "
				   + $"divisao na {divisao}; degrau do Boo {boo.Papel?.Estagio}; ouvido: {string.Join(" | ", ouvido)}");

		boo.CenaSegundos = 0;   // a cena da divisao prende o corpo: a bancada a pula
		for (int i = 0; i < 3; i++) TickDoBoo();
		bool semCorpo = !ChefesNoMundo().Exists(c => c.Papel?.Molde.Id == SagaDoBuu.MoldeDoBabidi);
		AfirmarBab("I2. **...E ELE NAO VOLTA**: mais tres segundos do Boo (ja Super Boo) e nao ha Babidi no mundo, nem a frase dele de novo -- e a da morte foi "
				   + "dita uma vez so",
				   BabidiDeTeste == 0 && semCorpo && !ouvido.Contains(SagaDoBuu.FraseDoBabidi) && ouvido.Count(t => t == SagaDoBuu.FraseDaMorteDoBabidi) == 1,
				   $"Babidi #{BabidiDeTeste}; sem corpo dele {semCorpo}; a frase da morte {ouvido.Count(t => t == SagaDoBuu.FraseDaMorteDoBabidi)}x");
	}

	// =====================================================================
	// L1. O FIM DO ELO
	// =====================================================================
	private void OFimDoEloDoBabidi(ServerPlayer boo)
	{
		Obra? nave = NavesNoChaoBab().FirstOrDefault();
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(boo.Zone);
		if (nave == null || mapa == null) { AfirmarBab("(montagem) L1: a nave esta no chao e a zona tem mapa", false); return; }
		(int cx, int cy) = Jandirus.Core.Tech.CatalogoDeObras.Celula(nave.X, nave.Y);
		bool estavaLa = mapa.BlockedCell(cx, cy) && Elo(EloDaBancadaBabidi).Fase == FaseDaSaga.EmCurso;   // a guarda do "aconteceu"

		// O ULTIMO CHEFE SAI DO MUNDO (o corpo que some conta como derrota pro monitor da cadeia), e o tique das sagas fecha o elo
		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		RemoverNpc(boo);
		TickDasSagas();
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		AfirmarBab("L1. **ACABADA A SAGA, A NAVE DO BABIDI VAI EMBORA**: com o ultimo chefe fora do mundo o tique das sagas fecha o elo, a nave sai do chao e a "
				   + "celula dela deixa de barrar",
				   estavaLa && est.Fase == FaseDaSaga.Vencida && NaveDaSagaDeTeste(EloDaBancadaBabidi) == null && NavesNoChaoBab().Count == 0
				   && !mapa.BlockedCell(cx, cy),
				   $"estava la e barrava {estavaLa}; saga {est.Fase}; naves no chao {NavesNoChaoBab().Count}; a celula ({cx},{cy}) barra {mapa.BlockedCell(cx, cy)}; "
				   + $"ouvido: {string.Join(" | ", ouvido)}");
	}

	// =====================================================================
	// J. O REINICIO (e a L2: resetar a saga nao deixa duas naves)
	// =====================================================================
	/// <summary>
	/// (2026-12-09, o pedido 352) O VERBO DO ADMIN QUE RESETA A SAGA DO BOO, com o heroi NO MARCO so naquele instante. Desde o pedido o reset
	/// confere o marco -- sem ninguem acima dele a saga volta a dormir (medido na familia R da `--chefesteste`) --, e as familias daqui a querem
	/// contando os dias, com a nave. Logo depois o heroi volta aos 1.000: quem move a cadeia continua sendo o verbo.
	/// </summary>
	private void ResetarComOMarcoBab(ServerPlayer pl, EloDaSaga elo)
	{
		if (pl.Ficha.dead || !EhJogador(pl))
			AfirmarBab("(montagem) o heroi do reset da saga esta vivo e e jogador (o marco so conta quem esta vivo e joga)", false,
					   $"morto {pl.Ficha.dead}; jogador {EhJogador(pl)}");
		pl.Ficha.BP = elo.GatilhoBp;
		try { Ouvir(() => VerboDeAdmin(pl, "admin_saga_resetar", EloDaBancadaBabidi)); }
		finally { pl.Ficha.BP = 1_000; }
	}

	private void OsReiniciosDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		pl.Ficha.BP = 1_000;   // abaixo de todo marco: quem move a cadeia nesta familia e o verbo do admin

		// ---- J1. o elo contando os dias, com a nave no mundo ----
		ZerarBab();
		ResetarComOMarcoBab(pl, elo);   // (2026-12-09, o pedido 352) o reset confere o marco: o heroi no marco so no instante do verbo
		Vec2? antes = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		bool contando = Elo(EloDaBancadaBabidi) is { Fase: FaseDaSaga.Contando, TemNave: true };
		bool sumiu = ReiniciarBab();
		TickDasSagas();   // o primeiro tique depois do boot: `RetomarSagas`
		Vec2? depois = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		AfirmarBab("J1. **DEPOIS DE UM REINICIO A NAVE VOLTA NO MESMO LUGAR**: o elo contando os dias com a nave na Terra; o servidor reinicia (a nave e mobilia "
				   + "do mapa: nao vai pro `mundo.json`) e o primeiro tique a poe de volta onde estava -- o lugar foi pro disco com o estado do elo",
				   contando && sumiu && antes is { } a && depois is { } d && (d - a).Length < 0.5f && NavesNoChaoBab().Count == 1
				   && est is { Fase: FaseDaSaga.Contando, TemNave: true } && est.Chefes.Count == 3 && est.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho),
				   $"contando com a nave {contando}; o mundo ficou sem ela no reinicio {sumiu}; antes {antes}, depois {depois}; naves no chao {NavesNoChaoBab().Count}; "
				   + $"elo {est.Fase}, {string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}");

		// ---- J2. o Pui Pui e o Dabura no mundo ----
		Ouvir(() => VerboDeAdmin(pl, "admin_saga_agora", EloDaBancadaBabidi));
		ServerPlayer? deAntes = ChefeBab("pui_pui") is { Fase: FaseDoChefe.NoMundo } ep0 ? Corpo(ep0) : null;
		bool estavam = deAntes != null && ChefeBab("dabura") is { Fase: FaseDoChefe.NoMundo } ed0 && Corpo(ed0) != null;
		sumiu = ReiniciarBab();
		List<string> ouvido = [];
		EscutaDasSagas = ouvido;
		TickDasSagas();
		EstadoDoChefe? ep = ChefeBab("pui_pui"), ed = ChefeBab("dabura"), eb = ChefeBab(SagaDoBuu.Molde);
		ServerPlayer? puiPui = ep == null ? null : Corpo(ep), dabura = ed == null ? null : Corpo(ed);
		Vec2? ondeANave = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		bool aoLado = ondeANave is { } n && puiPui != null && dabura != null && (puiPui.Pos - n).Length <= 3.5f * T && (dabura.Pos - n).Length <= 3.5f * T
					  && (puiPui.Pos - dabura.Pos).Length >= 2f * T;
		bool observa = dabura != null && puiPui != null && ObservandoDeTeste(dabura.Id) && dabura.Combate.NaoSeFere && !ObservandoDeTeste(puiPui.Id);
		string chegada = Array.Find(elo.Chefes, c => c.Molde == "pui_pui")?.AnuncioDaChegada ?? "";
		bool continua = ouvido.Exists(t => t.Contains("CONTINUA", StringComparison.Ordinal)) && !ouvido.Contains(chegada);
		AfirmarBab("J2. **...E O PUI PUI E O DABURA VOLTAM AO LADO DELA**: os dois no mundo quando o servidor reinicia; o primeiro tique os traz de volta (corpos "
				   + "novos) ao lado da nave, cada um na vaga dele, o Dabura observando -- com a frase de quem continua, e nao a da chegada; o Boo segue a "
				   + "caminho",
				   estavam && sumiu && puiPui != null && dabura != null && !ReferenceEquals(puiPui, deAntes) && aoLado && observa && continua
				   && eb is { Fase: FaseDoChefe.ACaminho },
				   $"estavam no mundo {estavam}; sumiram no reinicio {sumiu}; voltaram {puiPui != null}/{dabura != null}; ao lado da nave {aoLado}; o Dabura observa "
				   + $"{observa}; a frase de quem continua {continua}; Boo {eb?.Fase}; ouvido: {string.Join(" | ", ouvido)}");

		// ---- L2. resetar a saga com a nave no mundo: uma nave so ----
		int idDeAntes = NavesNoChaoBab().FirstOrDefault()?.Id ?? 0;
		ResetarComOMarcoBab(pl, elo);
		List<Obra> naves = NavesNoChaoBab();
		AfirmarBab("L2. **RESETAR A SAGA NAO DEIXA DUAS NAVES**: o admin reseta a saga do Boo com a nave no mundo -- a de antes sai, uma nova e sorteada, e ha uma "
				   + "obra so da nave no chao (a que o estado do elo aponta); os chefes que estavam no mundo saem",
				   idDeAntes != 0 && naves.Count == 1 && naves[0].Id != idDeAntes && NaveDaSagaDeTeste(EloDaBancadaBabidi) is { } vista
				   && (vista.Onde - new Vec2(naves[0].X, naves[0].Y)).Length < 0.5f && Elo(EloDaBancadaBabidi) is { Fase: FaseDaSaga.Contando, TemNave: true }
				   && ChefesNoMundo().Count == 0,
				   $"a obra de antes #{idDeAntes}; agora {naves.Count} no chao ({string.Join(",", naves.Select(o => "#" + o.Id))}); elo {Elo(EloDaBancadaBabidi).Fase}; "
				   + $"chefes no mundo {ChefesNoMundo().Count}");

		// ---- L2b. (2026-12-09, o pedido 352) o CHEGAR AGORA numa saga recem-vencida, com a nave dela ainda no chao (o tique que a tira ainda nao
		// passou): o disparo do marco tira a de antes e ergue uma so. Desde o pedido o reset tira a nave sozinho, e era a L2 que guardava a linha do
		// `ErguerANaveDoElo` que tira a nave de um disparo anterior.
		int idDaVencida = NavesNoChaoBab().FirstOrDefault()?.Id ?? 0;
		Elo(EloDaBancadaBabidi).Fase = FaseDaSaga.Vencida;
		Ouvir(() => VerboDeAdmin(pl, "admin_saga_agora", EloDaBancadaBabidi));
		List<Obra> navesDoAgora = NavesNoChaoBab();
		AfirmarBab("L2b. **O CHEGAR AGORA NUMA SAGA RECEM-VENCIDA NAO DEIXA DUAS NAVES** (o pedido 352): a nave da saga vencida ainda no chao -- o "
				   + "disparo do marco tira a de antes e ergue uma so",
				   idDaVencida != 0 && navesDoAgora.Count == 1 && navesDoAgora[0].Id != idDaVencida,
				   $"a de antes #{idDaVencida}; agora {navesDoAgora.Count} no chao ({string.Join(",", navesDoAgora.Select(o => "#" + o.Id))})");

		// ---- J3. o Fat Boo no mundo, com o Babidi (o estado armado pela bancada: a cadeia so com o Boo, nascido pela porta dela) ----
		if (_moldes?.Get(SagaDoBuu.Molde) is not { } moldeDoBoo) { AfirmarBab("(montagem) J3: o molde do Boo existe", false); return; }
		ZerarBab();
		EstadoDoElo doBoo = Elo(EloDaBancadaBabidi);
		doBoo.Disparou = true;
		var ec = new EstadoDoChefe { Molde = SagaDoBuu.Molde, Fase = FaseDoChefe.ACaminho, Bps = Sagas.Pinar(moldeDoBoo, MediaDoServidor()) };
		doBoo.Chefes.Add(ec);
		NascerChefeDaSaga(elo, doBoo, ec);
		ServerPlayer? boo = Corpo(ec);
		if (boo == null) { AfirmarBab("(montagem) J3: o Boo nasceu pela cadeia", false); return; }
		List<string> ouvido3 = [];
		EscutaDasSagas = ouvido3;
		TickDoBoo();   // a estreia: o Babidi aparece, e o mundo ouve
		bool estreou = BabidiDeTeste != 0 && ouvido3.Count(t => t == SagaDoBuu.FraseDoBabidi) == 1;
		ec.SegundosNoDegrau = 600;   // o Boo ja anda ha dez minutos quando o servidor fecha
		bool sumiu3 = ReiniciarBab();
		ouvido3.Clear();
		TickDasSagas();   // o primeiro tique depois do boot: o Boo volta
		EstadoDoChefe? ec2 = ChefeBab(SagaDoBuu.Molde);
		ServerPlayer? boo2 = ec2 == null ? null : Corpo(ec2);
		bool semBabidi = BabidiDeTeste == 0;
		TickDoBoo();
		ServerPlayer? babidi2 = _players.GetValueOrDefault(BabidiDeTeste);
		AfirmarBab("J3. **DEPOIS DE UM REINICIO O BABIDI VOLTA CALADO PRO LADO DO BOO**: o Fat Boo no mundo com o Babidi (que estreou com a frase dele); o servidor "
				   + "reinicia, o Boo volta no primeiro tique, e o segundo seguinte do Boo poe um Babidi novo ao lado dele, intocavel -- sem a frase da estreia "
				   + "de novo (o Boo ja andava ha dez minutos)",
				   estreou && sumiu3 && boo2 != null && !ReferenceEquals(boo2, boo) && semBabidi && babidi2 != null && babidi2.Zone.Equals(boo2.Zone)
				   && (babidi2.Pos - boo2.Pos).Length <= 3f * T && babidi2.Combate.Intocavel && !ouvido3.Contains(SagaDoBuu.FraseDoBabidi)
				   && ec2 is { SegundosNoDegrau: >= 600 },
				   $"estreou {estreou}; sumiram no reinicio {sumiu3}; o Boo voltou {boo2 != null}; sem Babidi antes do segundo do Boo {semBabidi}; o Babidi voltou "
				   + $"{babidi2 != null} (intocavel {babidi2?.Combate.Intocavel}); {ec2?.SegundosNoDegrau:0} s no degrau; ouvido: {string.Join(" | ", ouvido3)}");

		// ---- H12. sem o Fat Boo no mundo, o Babidi sai calado ----
		ouvido3.Clear();
		bool estavaLa = BabidiDeTeste != 0;
		if (boo2 != null) RemoverNpc(boo2);   // (palco) o Boo sai do mundo sem se dividir -- o admin que pula ou reseta a saga
		TickDoBoo();
		bool semCorpo = !ChefesNoMundo().Exists(c => c.Papel?.Molde.Id == SagaDoBuu.MoldeDoBabidi);
		AfirmarBab("H12. **SEM O FAT BOO, O BABIDI SAI CALADO**: o Boo tirado do mundo sem se dividir, e o segundo seguinte do Boo tira o Babidi -- sem a frase da "
				   + "morte (quem a diz e a divisao)",
				   estavaLa && boo2 != null && BabidiDeTeste == 0 && semCorpo && !ouvido3.Contains(SagaDoBuu.FraseDaMorteDoBabidi),
				   $"estava la {estavaLa}; depois #{BabidiDeTeste}; sem corpo dele {semCorpo}; ouvido: {string.Join(" | ", ouvido3)}");
	}

	// =====================================================================
	// N. O PLANETA RESTAURADO
	// =====================================================================
	/// <summary>
	/// A TERRA DESTRUIDA DURANTE A CONTAGEM E RESTAURADA DEPOIS DO SETIMO DIA. A saga espera o planeta (o pedido 151), a nave sai com ele, e o
	/// `RessuscitarPlaneta` chama a chegada de quem esperava NA HORA -- antes do tique das naves. Quem pergunta pelo lugar ao lado da nave a
	/// poe de volta antes de responder (`PontoAoLadoDaNave`): sem isso o Pui Pui e o Dabura nasciam num lugar qualquer, com o mundo ouvindo
	/// que sairam da nave, e ela so reaparecia um segundo depois, longe deles.
	/// </summary>
	private void OPlanetaRestauradoDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		const int T = ZoneCollision.TileSize;
		ZoneKey terra = ZoneKey.Premade(elo.Planeta);
		if (ChaveDePlaneta.Da(terra) is not { } chave) { AfirmarBab("(montagem) N1: o planeta da saga tem chave de planeta", false); return; }
		pl.Ficha.BP = 1_000;   // abaixo de todo marco: quem move a cadeia nesta familia e o verbo do admin
		ZerarBab();
		ResetarComOMarcoBab(pl, elo);   // (2026-12-09, o pedido 352) o heroi no marco so no instante do verbo
		Vec2? lugar = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
		bool contando = Elo(EloDaBancadaBabidi) is { Fase: FaseDaSaga.Contando, TemNave: true } && lugar != null;
		bool jaCondenada = ZonaCondenada(terra);
		try
		{
			// (palco) a Terra destruida de vez -- o registro dos mortos, que e o que a saga e a nave perguntam
			if (!jaCondenada)
				_mortos.Por(new EstadoDaMorte { Chave = chave.Texto, Nome = elo.Planeta, Fase = FaseDaMorte.Destruido, Motivo = "bancada do Babidi" });
			TickDasSagas();
			bool naveSaiu = ZonaMorta(terra) && NaveDaSagaDeTeste(EloDaBancadaBabidi) == null && NavesNoChaoBab().Count == 0;
			for (int i = 0; i < 7; i++) AvancarUmDia();
			bool esperam = ChefeBab("pui_pui") is { Fase: FaseDoChefe.ACaminho, DiasRestantes: <= 0 }
						   && ChefeBab("dabura") is { Fase: FaseDoChefe.ACaminho, DiasRestantes: <= 0 } && ChefesNoMundo().Count == 0
						   && NavesNoChaoBab().Count == 0;

			bool voltou = RessuscitarPlaneta(terra);
			// NO MESMO INSTANTE, sem tique nenhum no meio:
			Vec2? naVolta = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
			ServerPlayer? puiPui = ChefeBab("pui_pui") is { Fase: FaseDoChefe.NoMundo } ep ? Corpo(ep) : null;
			ServerPlayer? dabura = ChefeBab("dabura") is { Fase: FaseDoChefe.NoMundo } ed ? Corpo(ed) : null;
			bool aoLado = naVolta is { } n && puiPui != null && dabura != null && (puiPui.Pos - n).Length <= 3.5f * T && (dabura.Pos - n).Length <= 3.5f * T
						  && (puiPui.Pos - dabura.Pos).Length >= 2f * T;
			bool naVaga = dabura != null && _esperaNaFila.ContainsKey(dabura.Id) && ObservandoDeTeste(dabura.Id);
			AfirmarBab("N1. **O PLANETA RESTAURADO: A NAVE VOLTA ANTES DE QUEM SAI DELA**: a Terra destruida durante a contagem (a nave sai com ela), os sete "
					   + "dias vencem e o Pui Pui e o Dabura esperam o planeta; restaurada a Terra, no mesmo instante a nave esta de volta no lugar dela e os "
					   + "dois nascem ao lado dela, cada um na vaga dele, o Dabura observando no ponto de espera",
					   !jaCondenada && contando && naveSaiu && esperam && voltou && lugar is { } a && naVolta is { } d && (d - a).Length < 0.5f
					   && NavesNoChaoBab().Count == 1 && aoLado && naVaga,
					   $"contando com a nave {contando}; a nave saiu com a Terra {naveSaiu}; os dois esperam {esperam}; restaurada {voltou}; a nave antes {lugar}, "
					   + $"na volta {naVolta} ({NavesNoChaoBab().Count} no chao); nasceram {puiPui != null}/{dabura != null}, ao lado dela {aoLado}; o Dabura na "
					   + $"vaga, observando {naVaga}; {string.Join(" | ", Elo(EloDaBancadaBabidi).Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}");

			// ---- N2. os dois caidos NO MESMO TIQUE (o planeta destruido com eles nele mata os dois de uma vez): o morto nao "entra na luta" ----
			if (puiPui == null || dabura == null) { AfirmarBab("(montagem) N2: o Pui Pui e o Dabura estao no mundo", false); return; }
			ChefeDaSaga? fichaP = Array.Find(elo.Chefes, c => c.Molde == "pui_pui"), fichaD = Array.Find(elo.Chefes, c => c.Molde == "dabura");
			List<string> ouvidoN = [];
			EscutaDasSagas = ouvidoN;
			_ = puiPui.Combate.Morrer();
			_ = dabura.Combate.Morrer();
			TickDasSagas();
			EstadoDoChefe? ePui = ChefeBab("pui_pui"), eDab = ChefeBab("dabura"), eBoo = ChefeBab(SagaDoBuu.Molde);
			bool cairam = puiPui.Ficha.dead && dabura.Ficha.dead && ePui is { Fase: FaseDoChefe.Derrotado } && eDab is { Fase: FaseDoChefe.Derrotado };
			bool asQuedas = fichaP is { AnuncioDaQueda.Length: > 0 } && ouvidoN.Contains(fichaP.AnuncioDaQueda)
							&& fichaD is { AnuncioDaQueda.Length: > 0 } && ouvidoN.Contains(fichaD.AnuncioDaQueda);
			bool semAEntrada = fichaD is { AnuncioAoEntrarNaLuta.Length: > 0 } && !ouvidoN.Contains(fichaD.AnuncioAoEntrarNaLuta);
			AfirmarBab("N2. **OS DOIS CAIDOS NO MESMO TIQUE: O MORTO NAO \"ENTRA NA LUTA\"**: o Pui Pui e o Dabura (que observava) mortos de uma vez -- o segundo "
					   + "seguinte da cadeia anuncia as duas quedas, e o mundo NAO le a fala de entrada do Dabura; ele sai da lista de quem observa, e o Boo "
					   + "continua a caminho",
					   naVaga && cairam && asQuedas && semAEntrada && !ObservandoDeTeste(dabura.Id) && eBoo is { Fase: FaseDoChefe.ACaminho },
					   $"observava antes {naVaga}; cairam {cairam} (Pui Pui {ePui?.Fase}, Dabura {eDab?.Fase}); as duas quedas {asQuedas}; sem a fala de entrada "
					   + $"{semAEntrada}; Boo {eBoo?.Fase}; ouvido: {string.Join(" | ", ouvidoN)}");
			if (eBoo == null) return;

			// ---- N3. o Boo espera a Terra voltar: uma frase e UMA linha de log por espera (a chegada pela queda pergunta a 1 Hz) ----
			_mortos.Por(new EstadoDaMorte { Chave = chave.Texto, Nome = elo.Planeta, Fase = FaseDaMorte.Destruido, Motivo = "bancada do Babidi" });
			TickDasSagas();   // a chegada do Boo se arma (se a queda do Dabura ainda nao a armou) e a nave sai com a Terra
			ApressarAsChegadasPelaQuedaDeTeste();
			int linhasAntes = LinhasDaEsperaDoPlanetaDeTeste;
			ouvidoN.Clear();
			const int SegundosDeEspera = 12;
			for (int i = 0; i < SegundosDeEspera; i++) TickDasSagas();
			int linhas = LinhasDaEsperaDoPlanetaDeTeste - linhasAntes;
			int frases = ouvidoN.Count(t => t.Contains("mas o planeta não existe mais", StringComparison.Ordinal));
			bool oBooEspera = eBoo is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: true } && Corpo(eBoo) == null && NavesNoChaoBab().Count == 0;
			AfirmarBab("N3. **O BOO ESPERA A TERRA VOLTAR -- UMA FRASE E UMA LINHA DE LOG POR ESPERA**: caido o Dabura e vencido o prazo com a Terra destruida, "
					   + "doze segundos da cadeia -- o Boo continua a caminho, sem corpo e sem nave; o mundo ouve a espera uma vez, e o log do servidor ganha "
					   + "uma linha so (e nao uma por segundo)",
					   ZonaMorta(terra) && oBooEspera && frases == 1 && linhas == 1,
					   $"a Terra morta {ZonaMorta(terra)}; o Boo espera {oBooEspera} ({eBoo.Fase}, armada {eBoo.ChegadaArmada}); a frase {frases}x; linhas de log "
					   + $"{linhas} em {SegundosDeEspera} s");

			// ---- N4. restaurada a Terra, o Boo desperta ao lado da nave, de volta no lugar dela ----
			UltimaCenaDePodMs = long.MinValue / 2;   // a fila das cenas livre
			bool voltouDeNovo = RessuscitarPlaneta(terra);
			TickDasSagas();
			ServerPlayer? booDaVolta = eBoo is { Fase: FaseDoChefe.NoMundo } ? Corpo(eBoo) : null;
			Vec2? naveDeNovo = NaveDaSagaDeTeste(EloDaBancadaBabidi)?.Onde;
			bool aoLadoDela = booDaVolta != null && naveDeNovo is { } nn && (booDaVolta.Pos - nn).Length <= 3.5f * T;
			AfirmarBab("N4. **...E RESTAURADA A TERRA, O BOO DESPERTA AO LADO DA NAVE**: o segundo seguinte da cadeia poe o Fat Boo no mundo, a ate 3,5 tiles "
					   + "da nave -- de volta no lugar em que pousou, uma so",
					   voltouDeNovo && aoLadoDela && lugar is { } l0 && naveDeNovo is { } l1 && (l1 - l0).Length < 0.5f && NavesNoChaoBab().Count == 1
					   && booDaVolta?.Papel is { Estagio: SagaDoBuu.DegrauGordo },
					   $"restaurada {voltouDeNovo}; o Boo {eBoo.Fase}, ao lado dela {aoLadoDela}; a nave antes {lugar}, agora {naveDeNovo} "
					   + $"({NavesNoChaoBab().Count} no chao)");
		}
		finally
		{
			if (!jaCondenada && ZonaCondenada(terra)) RessuscitarPlaneta(terra);   // (palco) a Terra nao fica morta pras familias seguintes
		}
	}

	// =====================================================================
	// K. O SAVE DE ANTES DO PEDIDO
	// =====================================================================
	/// <summary>
	/// O ELO QUE JA TINHA DISPARADO QUANDO O DADO MUDOU (`AlinharOsElosAoDadoNovo`, no primeiro tique depois do boot). O save de antes do pedido
	/// 232 tem o elo do Boo so com o `majin_boo` -- que vinha pelos dias e passou a vir pela queda do Dabura. A caminho: o estado ganha o Pui Pui
	/// e o Dabura com os dias que faltavam, e a nave; ja no mundo: os dois entram consumidos (nao vem, nem voltam no Inferno), sem nave. O
	/// contra-exemplo: o elo cujo estado nao espera ninguem que falte (o do Cell, so com o `cell`) fica como esta.
	/// </summary>
	private void OSaveDeAntesDoBabidi(ServerPlayer pl, EloDaSaga elo)
	{
		if (_moldes?.Get(SagaDoBuu.Molde) is not { } moldeDoBoo) { AfirmarBab("(montagem) K: o molde do Boo existe", false); return; }
		pl.Ficha.BP = 1_000;   // abaixo de todo marco: nada dispara por conta propria nesta familia

		// ---- K1/K2. o Boo ainda a caminho, com 3 dias ----
		ZerarBab();
		EstadoDoElo est = Elo(EloDaBancadaBabidi);
		est.Disparou = true;
		est.Fase = FaseDaSaga.Contando;
		est.Chefes.Add(new EstadoDoChefe { Molde = SagaDoBuu.Molde, Fase = FaseDoChefe.ACaminho, DiasRestantes = 3, Bps = Sagas.Pinar(moldeDoBoo, MediaDoServidor()) });
		_sagasPorRetomar = true;
		TickDasSagas();   // o primeiro tique depois do boot: `RetomarSagas`
		bool alinhou = est.Chefes.Count == 3 && est.Chefes[0] is { Molde: "pui_pui", Fase: FaseDoChefe.ACaminho, DiasRestantes: 3 }
					   && est.Chefes[1] is { Molde: "dabura", Fase: FaseDoChefe.ACaminho, DiasRestantes: 3 }
					   && est.Chefes[2] is { Molde: SagaDoBuu.Molde, Fase: FaseDoChefe.ACaminho };
		List<Obra> naves = NavesNoChaoBab();
		bool comNave = est.TemNave && naves.Count == 1 && Math.Abs(naves[0].X - est.NaveX) < 0.01f && Math.Abs(naves[0].Y - est.NaveY) < 0.01f;
		AfirmarBab("K1. **O SAVE DE ANTES, COM O BOO A CAMINHO, GANHA O PUI PUI, O DABURA E A NAVE**: o elo contando so com o `majin_boo` (3 dias); no primeiro "
				   + "tique depois do boot o estado tem os tres na ordem do dado -- o Pui Pui e o Dabura a caminho com os 3 dias que faltavam --, e a nave "
				   + "ganhou lugar e esta no mundo",
				   alinhou && comNave,
				   $"{string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}; nave: lugar sorteado {est.TemNave}, {naves.Count} no chao");

		AvancarUmDia();
		AvancarUmDia();
		bool noSegundo = est.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho);
		AvancarUmDia();
		bool vieram = ChefeBab("pui_pui") is { Fase: FaseDoChefe.NoMundo } ep && Corpo(ep) != null
					  && ChefeBab("dabura") is { Fase: FaseDoChefe.NoMundo } ed && Corpo(ed) != null;
		bool booEspera = ChefeBab(SagaDoBuu.Molde) is { Fase: FaseDoChefe.ACaminho } eb && Corpo(eb) == null;
		AfirmarBab("K2. **...E OS DIAS OS TRAZEM, E O BOO ESPERA A QUEDA**: no segundo dia ninguem; no terceiro o Pui Pui e o Dabura estao no mundo -- e o Boo, que "
				   + "no save vinha pelos dias, continua a caminho (agora ele vem pela queda do Dabura, que o estado passou a ter)",
				   noSegundo && vieram && booEspera && est.Fase == FaseDaSaga.EmCurso,
				   $"segundo dia: {noSegundo}; {string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}; saga {est.Fase}");

		// ---- K3/K4. o Boo ja no mundo ----
		ZerarBab();
		est = Elo(EloDaBancadaBabidi);
		est.Disparou = true;
		est.Fase = FaseDaSaga.EmCurso;
		var doBoo = new EstadoDoChefe { Molde = SagaDoBuu.Molde, Fase = FaseDoChefe.NoMundo, Bps = Sagas.Pinar(moldeDoBoo, MediaDoServidor()) };
		est.Chefes.Add(doBoo);
		_sagasPorRetomar = true;
		TickDasSagas();
		bool consumidos = est.Chefes.Count == 3 && est.Chefes[0] is { Molde: "pui_pui", Fase: FaseDoChefe.Consumido }
						  && est.Chefes[1] is { Molde: "dabura", Fase: FaseDoChefe.Consumido } && est.Chefes[2] is { Molde: SagaDoBuu.Molde, Fase: FaseDoChefe.NoMundo };
		bool foraDoInferno = !ViloesDoInferno.Candidatos(_cadeia, _sagas).Exists(x => x.Ficha.Molde is "pui_pui" or "dabura");
		bool semNave = !est.TemNave && NaveDaSagaDeTeste(EloDaBancadaBabidi) == null && NavesNoChaoBab().Count == 0;
		ServerPlayer? booDeVolta = Corpo(doBoo);
		AfirmarBab("K3. **O SAVE DE ANTES, COM O BOO JA NO MUNDO, GANHA OS DOIS CONSUMIDOS**: o elo em curso so com o `majin_boo` no mundo; depois do boot o Boo "
				   + "volta, e o Pui Pui e o Dabura entram no estado como consumidos -- nao vem, nao sao candidatos a vilao do Inferno --, sem nave nova",
				   consumidos && foraDoInferno && semNave && booDeVolta != null,
				   $"{string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase}"))}; fora do Inferno {foraDoInferno}; sem nave {semNave}; o Boo voltou "
				   + $"{booDeVolta != null}");

		if (booDeVolta != null) RemoverNpc(booDeVolta);
		TickDasSagas();
		AfirmarBab("K4. **...E CAIDO O BOO O ELO FECHA**: ninguem do save antigo fica a caminho pra sempre -- o Boo fora do mundo, o tique das sagas da o elo por "
				   + "vencido",
				   booDeVolta != null && est.Fase == FaseDaSaga.Vencida, $"saga {est.Fase}; {string.Join(" | ", est.Chefes.Select(c => $"{c.Molde} {c.Fase}"))}");

		// ---- K5. o contra-exemplo: o elo do Cell so com o `cell` ----
		if (_moldes?.Get("cell") is not { } moldeDoCell) { AfirmarBab("(montagem) K5: o molde do Cell existe", false); return; }
		ZerarBab("cell");
		EstadoDoElo doCell = Elo("cell");
		doCell.Disparou = true;
		doCell.Fase = FaseDaSaga.Contando;
		doCell.Chefes.Add(new EstadoDoChefe { Molde = "cell", Fase = FaseDoChefe.ACaminho, DiasRestantes = 2, Bps = Sagas.Pinar(moldeDoCell, MediaDoServidor()) });
		_sagasPorRetomar = true;
		TickDasSagas();
		int doDado = Array.Find(_cadeia, e => e.Id == "cell")?.Chefes.Length ?? 0;
		AfirmarBab("K5. CONTRA-EXEMPLO: o elo cujo estado nao espera ninguem que falte fica como esta -- o do Cell, contando so com o `cell` (o dado tem tambem os "
				   + "dois androides, que ninguem do estado espera), passa pelo boot sem ganhar chefe nem nave",
				   doDado > 1 && doCell.Chefes.Count == 1 && doCell.Chefes[0] is { Molde: "cell", Fase: FaseDoChefe.ACaminho, DiasRestantes: 2 }
				   && doCell.Fase == FaseDaSaga.Contando && !doCell.TemNave && NavesNoChaoBab().Count == 0 && ChefesNoMundo().Count == 0,
				   $"o dado tem {doDado} chefes; o estado: {string.Join(" | ", doCell.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}; saga {doCell.Fase}");

		// ---- K6. o mesmo conserto vale pro save de Namek de antes do pedido 230: so com o Freeza, que passou a vir pela queda do Ginyu ----
		if (_moldes?.Get("freeza_namek") is not { } moldeDoFreeza || Array.Find(_cadeia, e => e.Id == "freeza_namek") is not { } deNamek)
		{
			AfirmarBab("(montagem) K6: a saga de Namek e o molde do Freeza dela existem", false);
			return;
		}
		ZerarBab("freeza_namek");
		EstadoDoElo namek = Elo("freeza_namek");
		namek.Disparou = true;
		namek.Fase = FaseDaSaga.Contando;
		namek.Chefes.Add(new EstadoDoChefe { Molde = "freeza_namek", Fase = FaseDoChefe.ACaminho, DiasRestantes = 2, Bps = Sagas.Pinar(moldeDoFreeza, MediaDoServidor()) });
		_sagasPorRetomar = true;
		TickDasSagas();
		string ordemDoDado = string.Join(",", deNamek.Chefes.Select(c => c.Molde)), ordemDoEstado = string.Join(",", namek.Chefes.Select(c => c.Molde));
		AfirmarBab("K6. **...E O SAVE DE NAMEK DE ANTES DO PEDIDO 230 TAMBEM**: o elo contando so com o Freeza (2 dias), que passou a vir pela queda do Ginyu -- "
				   + "no primeiro tique depois do boot o estado tem os chefes do dado, na ordem dele, todos a caminho, o Cui com os 2 dias que faltavam; "
				   + "sem nave (a saga de Namek nao tem)",
				   deNamek.Chefes.Length > 1 && ordemDoEstado == ordemDoDado && namek.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho)
				   && namek.Chefes.Find(c => c.Molde == "cui") is { DiasRestantes: 2 } && namek.Fase == FaseDaSaga.Contando && !namek.TemNave
				   && NavesNoChaoBab().Count == 0 && ChefesNoMundo().Count == 0,
				   $"o dado: {ordemDoDado}; o estado: {string.Join(" | ", namek.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.DiasRestantes}d"))}; saga {namek.Fase}");
	}

	// =====================================================================
	// M. OS TEXTOS EM INGLES
	// =====================================================================
	private void OsTextosDoBabidiEmIngles(EloDaSaga elo)
	{
		string json = Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json");
		var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(json);
		ChefeDaSaga? fp = Array.Find(elo.Chefes, c => c.Molde == "pui_pui"), fd = Array.Find(elo.Chefes, c => c.Molde == "dabura");

		// o que o jogador le (o texto como sai) e a linha dele no dicionario (o molde: o numero de dias vira `{0}`)
		var novas = new List<(string Nome, string Dito, string Linha)>
		{
			("o aviso do marco", elo.AnuncioDoMarco.Replace("{dias}", "7"), elo.AnuncioDoMarco.Replace("{dias}", "{0}")),
			("a chegada do Pui Pui", fp?.AnuncioDaChegada ?? "", fp?.AnuncioDaChegada ?? ""),
			("a queda do Pui Pui", fp?.AnuncioDaQueda ?? "", fp?.AnuncioDaQueda ?? ""),
			("a entrada do Dabura", fd?.AnuncioAoEntrarNaLuta ?? "", fd?.AnuncioAoEntrarNaLuta ?? ""),
			("a queda do Dabura", fd?.AnuncioDaQueda ?? "", fd?.AnuncioDaQueda ?? ""),
			("o Babidi que aparece", SagaDoBuu.FraseDoBabidi, SagaDoBuu.FraseDoBabidi),
			("a morte do Babidi", SagaDoBuu.FraseDaMorteDoBabidi, SagaDoBuu.FraseDaMorteDoBabidi),
			("a recusa da absorcao do Boo", SagaDoBuu.RecusaDaAbsorcao, SagaDoBuu.RecusaDaAbsorcao),   // (o pedido 232j)
			// (o pedido 232k) a de todo chefe com forma por vir: o jogador le a frase com o nome do chefe, e a linha do dicionario e o molde com `{0}`
			("a recusa da absorcao de um chefe com forma por vir", string.Format(Sagas.RecusaDaAbsorcaoDoChefe, "Freeza"), Sagas.RecusaDaAbsorcaoDoChefe),
			("o nome da nave", elo.Nave?.Nome ?? "", elo.Nave?.Nome ?? ""),
		};
		// a descricao da obra da nave so existe no catalogo depois de a nave ter ido ao chao neste processo (o tipo e acrescentado em tempo de execucao)
		if (_obras?.Get(NaveDaSaga.TipoDaObra(EloDaBancadaBabidi))?.Desc is { Length: > 0 } descricao) novas.Add(("a descricao da nave", descricao, descricao));

		HashSet<string> linhas = [];
		using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(json))
			if (doc.RootElement.TryGetProperty("textos", out System.Text.Json.JsonElement textos) && textos.ValueKind == System.Text.Json.JsonValueKind.Object)
				foreach (System.Text.Json.JsonProperty linha in textos.EnumerateObject()) linhas.Add(linha.Name);

		List<string> semIngles = [.. novas.Where(t => t.Dito.Length == 0 || ingles.Traduzir(t.Dito) == t.Dito).Select(t => t.Nome)];
		AfirmarBab("M1. **TUDO O QUE A SAGA PASSOU A DIZER TEM INGLES**: pelo tradutor do jogo, com o dicionario do disco -- o aviso do marco (com o numero de dias), a "
				   + "chegada e a queda do Pui Pui, a entrada e a queda do Dabura, as duas frases do Babidi, a recusa da absorcao do Boo (o pedido "
				   + "232j), a de todo chefe com forma por vir (o 232k, com o nome dele no lugar do `{0}`) e o nome (e a descricao) da nave",
				   novas.Count >= 10 && semIngles.Count == 0, semIngles.Count == 0 ? $"{novas.Count} textos" : "sem ingles: " + string.Join(" | ", semIngles));

		List<string> semLinha = [.. novas.Where(t => t.Linha.Length == 0 || !linhas.Contains(t.Linha)).Select(t => t.Nome)];
		AfirmarBab("M2. **...CADA UM COM A LINHA DELE NO DICIONARIO**: a frase inteira e chave do `lingua-en.json` (o aviso do marco, com `{0}` no lugar dos dias) -- "
				   + "e nao um ingles montado aos pedacos",
				   linhas.Count > 0 && semLinha.Count == 0, semLinha.Count == 0 ? $"{novas.Count} linhas em {linhas.Count}" : "sem linha: " + string.Join(" | ", semLinha));
	}
}
