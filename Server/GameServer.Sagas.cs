using System.Text.Json;
using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.Social;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// A CADEIA DE SAGAS EM JOGO -- o `datum/boss_events` do original (BossEvents.dm:300), sem os
/// quatro conjuntos de estado dele.
///
/// ============================ O QUE ESTE ARQUIVO E, E O QUE ELE NAO E ============================
/// Ele e o RELOGIO e a CONTABILIDADE de um evento: o marco de BP que acorda a saga, a contagem em
/// dias in-game ate a chegada, quem esta no mundo, quem caiu, quem paga a recompensa e o que vai
/// pro disco. As quatro sagas do DM sao DADO (`npcs.json`, secao `sagas`) -- nao ha uma linha de
/// codigo com o nome "Freeza" aqui dentro.
///
/// Ele **nao** e o comportamento do chefe. Quem move o corpo e o `Cerebro`, e quem sobe a ficha
/// dele degrau a degrau e o `TickDoRoteiro` -- os dois ja existiam, e e por isso que este arquivo e
/// contabilidade e nao IA.
/// ============================================================================================
///
/// ============================ AS DUAS REGRAS QUE A ESPECIFICACAO NOMEIA ============================
///   * **O BP DO CHEFE E FIXADO QUANDO A SAGA COMECA.** `Sagas.Pinar` roda uma vez, no disparo, e o
///     vetor vai pro save. Entre o anuncio e a chegada passam de 2 a 7 dias in-game -- tempo de todo
///     mundo treinar e de tres pessoas mais fortes entrarem. Sem o pino, quem chega depois empurra a
///     dificuldade e o numero anunciado vira mentira.
///   * **A SAGA SO COMECA QUANDO A ANTERIOR TERMINOU.** `Sagas.PodeComecar`, por indice. O marco de
///     BP nao se perde: ele espera a vez e dispara no instante em que o elo anterior fecha.
/// ==============================================================================================
///
/// **FICAM DE FORA, POR DECISAO DO DONO**: o *Hell Boss Rush* e as masmorras. Nao ha nada aqui que
/// se pareca com uma raide, e "mais chefes" se resolve acrescentando ELO ao `npcs.json`.
/// </summary>
public partial class GameServer
{
	private EloDaSaga[] _cadeia = [];
	private EstadoDasSagas _sagas = new();

	/// <summary>
	/// Os chefes que estavam no mundo quando o servidor caiu ainda precisam voltar. Feito no PRIMEIRO
	/// tique e nao no boot, pelo mesmo motivo do `while(worldloading) sleep(1)` do `Boss_Events_Init`
	/// (BossEvents.dm:966): no boot as zonas ainda estao assentando, e um corpo nascido no meio disso
	/// cai na colisao errada.
	/// </summary>
	private bool _sagasPorRetomar;

	/// <summary>(2026-10-18) O vilao do Inferno lido do disco na carga, esperando o `RetomarSagas` -- nulo depois dele.</summary>
	private VilaoGuardado? _vilaoPorRetomar;

	/// <summary>
	/// O CONTADOR DE LUGARES dos chefes -- o terceiro argumento da semente, como no povoamento. Comeca
	/// alto pra nao encostar na numeracao dos habitantes (que comeca em 1 por planeta) e **nao
	/// persiste**: dois Freezas do mesmo elo em reinicios diferentes serem fichas diferentes e o
	/// desejavel, e o que MANDA no poder dele -- o vetor pinado -- persiste.
	/// </summary>
	private ulong _lugarDasSagas = 5_000_000;

	/// <summary>O que a cadeia anunciou -- ligada so pela bancada. Mesmo desenho da `EscutaDoRoteiro`.</summary>
	internal static List<string>? EscutaDasSagas;

	private string CaminhoDasSagas => System.IO.Path.Combine(_store?.Pasta ?? ".", "sagas.json");

	// =====================================================================
	// O DIA IN-GAME
	// =====================================================================
	/// <summary>
	/// QUE DIA IN-GAME E HOJE. O `Days` do WorldClock do original -- mas um INDICE monotonico e nao
	/// uma data de calendario (o DM detecta a virada por `Days != last_day_seen`, o que faz o
	/// rollover 28->1 do mes contar como virada; um indice nao tem esse caso especial).
	///
	/// Sai do <see cref="TempoDoMundo"/>, que e o relogio de parede do universo -- entao ele **anda
	/// com o servidor desligado**, e a nave de Freeza que ia levar 5 dias leva 5 dias mesmo que o
	/// servidor passe a noite fora. E como a bancada do ceu ja tem o `_adiantoDoCeu`, a bancada das
	/// sagas adianta dias pela MESMA manivela, exercitando esta funcao de producao em vez de chamar
	/// uma virada de dia direto.
	/// </summary>
	public long DiaDoMundo => (long)Math.Floor(TempoDoMundo / Ceu.SegundosPorDia);

	// =====================================================================
	// CARGA
	// =====================================================================
	private void CarregarSagas()
	{
		_cadeia = _moldes?.Cadeia ?? [];
		if (_cadeia.Length == 0)
		{
			GD.Print("[server] sagas: nenhuma no npcs.json -- a cadeia de chefes esta vazia");
			AtualizarOCorteDaSaga();   // (2026-12-06, o pedido 300) sem cadeia nao ha Vegeta pra derrotar: sem corte
			return;
		}

		if (_moldes != null)
			foreach (string p in Sagas.Problemas(_cadeia, _moldes))
				GD.PushError($"[server] npcs.json (sagas): {p}");

		try
		{
			if (System.IO.File.Exists(CaminhoDasSagas))
				_sagas = JsonSerializer.Deserialize<EstadoDasSagas>(
					System.IO.File.ReadAllText(CaminhoDasSagas),
					new JsonSerializerOptions { IncludeFields = true }) ?? new EstadoDasSagas();
		}
		catch (Exception e) { GD.PushWarning($"[server] sagas.json ilegivel: {e.Message}"); }

		// ============================ O ESTADO SE ALINHA A CADEIA, E NAO O CONTRARIO ============================
		// O `npcs.json` e editado pelo dono: um elo pode ter sido acrescentado (a lacuna entre Cell e
		// Boo e o lugar apontado pela especificacao) ou renomeado desde o ultimo save. Um elo novo nasce
		// adormecido; um estado orfao (elo que sumiu do dado) e DESCARTADO com aviso, e nao mantido --
		// mante-lo faria a cadeia esperar para sempre por uma saga que ninguem mais consegue terminar.
		// ==================================================================================================
		var vivos = new List<EstadoDoElo>();
		foreach (EloDaSaga e in _cadeia)
			vivos.Add(_sagas.Do(e.Id) ?? new EstadoDoElo { Id = e.Id });

		foreach (EstadoDoElo orfao in _sagas.Elos)
			if (!Array.Exists(_cadeia, e => string.Equals(e.Id, orfao.Id, StringComparison.OrdinalIgnoreCase)))
				GD.PushWarning($"[server] sagas: o save tem o elo '{orfao.Id}', que nao existe mais no "
							 + "npcs.json -- estado descartado");

		_sagas.Elos = vivos;
		ErguerOsPinosAteAFicha();   // (2026-10-18) a ficha nova vale tambem pra saga que ja disparou -- ver o metodo
		_sagasPorRetomar = true;
		_vilaoPorRetomar = _sagas.VilaoDoInferno;   // (2026-10-18) o vilao do Inferno gravado, pro `RetomarSagas`

		GD.Print($"[server] sagas: {_cadeia.Length} elo(s) na cadeia | "
			   + string.Join(", ", _sagas.Elos.Select(e => $"{e.Id}={e.Fase}")));
		AtualizarOCorteDaSaga();   // (2026-12-06, o pedido 300) o corte dos ganhos segue o estado lido -- ver `GameServer.Ganhos.cs`
	}

	/// <summary>
	/// ============================ O PINO NAO FICA ABAIXO DA FICHA DE AGORA (dono, 2026-10-18) ============================
	/// *"dobre o bp da quarta e quinta forma do freeza namek"*. O vetor pinado (`EstadoDoChefe.Bps`) e resolvido no disparo do marco e vai
	/// pro `sagas.json`: sem isto, a saga que disparou ANTES de o dono mudar o `npcs.json` traria o Freeza de volta com os 3 e 4 milhoes
	/// velhos -- em todo reinicio, ate ela acabar --, e o que ainda esta a caminho chegaria com eles.
	///
	/// Na carga, todo degrau pinado ABAIXO do que o `Sagas.Pinar` daria hoje com o servidor vazio (o degrau escrito na ficha, o piso dele)
	/// sobe ate ele. SO PRA CIMA: o pino ACIMA da ficha e o de um `bpRelativo` (a media do servidor no disparo) -- o numero anunciado, que
	/// a regra do pino guarda --, e fica. Baixar a ficha, portanto, so vale pra saga que disparar depois. O vilao do Inferno gravado
	/// (`VilaoGuardado.Bps`) nao passa por aqui: o BP dele e a media do servidor, sem piso na ficha (`ViloesDoInferno.Bps`).
	/// ======================================================================================================================
	/// </summary>
	private void ErguerOsPinosAteAFicha()
	{
		foreach (EstadoDoElo est in _sagas.Elos)
			foreach (EstadoDoChefe ec in est.Chefes)
			{
				if (_moldes?.Get(ec.Molde) is not { } molde) continue;
				double[] piso = Sagas.Pinar(molde, 0);
				for (int i = 0; i < ec.Bps.Length && i < piso.Length; i++)
				{
					if (ec.Bps[i] >= piso[i] || PinoAbaixoDaFichaDeTeste) continue;
					GD.Print($"[server] sagas: '{ec.Molde}' ({est.Id}), degrau {i + 1}: o BP pinado {ec.Bps[i]:N0} ficou abaixo da ficha "
						   + $"de agora -- sobe pra {piso[i]:N0}");
					ec.Bps[i] = piso[i];
				}
			}
	}

	/// <summary>DEFEITO INJETADO (`--sagateste`, familia 10): a carga deixa o pino abaixo da ficha -- o jogo de antes. Lido pelo <see cref="ErguerOsPinosAteAFicha"/>. Falso em jogo, sempre.</summary>
	internal static bool PinoAbaixoDaFichaDeTeste;

	private void SalvarSagas()
	{
		// (2026-12-06, o pedido 300) TODA MUDANCA DE PRODUCAO NAS SAGAS PASSA POR AQUI (a queda do Vegeta, a vitoria do elo, os comandos de admin):
		// o corte dos ganhos se acerta na hora, antes da volta sem disco -- ver `GameServer.Ganhos.cs`
		AtualizarOCorteDaSaga();   // (2026-12-06, o pedido 300) na gravacao
		if (_store == null) return;

		// (2026-10-18) O QUE SO VIVE NA MEMORIA VAI JUNTO: o tempo que falta pra quem volta do alem (o relogio do mundo nao atravessa o
		// reinicio -- ver `EstadoDoChefe.RessurgeFaltamS`) e o vilao que esta no Inferno agora.
		foreach (EstadoDoElo e in _sagas.Elos)
			foreach (EstadoDoChefe c in e.Chefes)
				c.RessurgeFaltamS = c.RessurgeEm > 0 ? Math.Max(c.RessurgeEm - _relogioDoMundo, 1) : 0;
		// O vilao gravado e ainda nao retomado (o boot, antes do primeiro tique) continua no arquivo: gravar agora nao pode apaga-lo.
		_sagas.VilaoDoInferno = GuardarOVilaoDoInferno() ?? _vilaoPorRetomar;
		try
		{
			string tmp = CaminhoDasSagas + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(_sagas,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDasSagas, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar sagas.json: {e.Message}"); }
	}

	// =====================================================================
	// O TIQUE
	// =====================================================================
	/// <summary>
	/// O LOOP DA CADEIA, a 1 Hz (o `BEV_TICK 10` do original, que sao 10 decimos = 1 s -- literal).
	///
	/// UM ERRO AQUI NAO PODE MATAR A CADEIA CALADO. E a licao que o proprio original registra numa
	/// linha de comentario -- *"um erro de runtime NAO pode matar o loop silenciosamente (licao do
	/// freeze da IA)"* (BossEvents.dm:350) --, e o modo de falha e o pior possivel: o servidor segue
	/// rodando meses e as sagas simplesmente nunca acontecem.
	/// </summary>
	private void TickDasSagas()
	{
		AtualizarOCorteDaSaga();   // (2026-12-06, o pedido 300) a rede de quem troca o estado sem gravar (as bancadas, os palcos de robo)
		if (_cadeia.Length == 0) return;

		try
		{
			if (_sagasPorRetomar) { _sagasPorRetomar = false; RetomarSagas(); }
			ContarOsDias();
			ConferirMarcos();
			MonitorarElos();
			// (2026-11-13, o pedido 232) A NAVE DO ELO (a do Babidi): de volta depois de um reinicio, fora quando o elo acaba -- ver
			// `GameServer.NaveDaSaga.cs`
			TickDasNavesDasSagas();
			TicarRevanche429();
			// (2026-10-18) A TROPA DEPOIS DOS CHEFES: o `MonitorarElos` acabou de dizer quem caiu, e a tropa de um chefe que caiu vai embora
			// neste mesmo tique. Ver `GameServer.TropaDaSaga.cs`.
			TickDaTropa();
			// (2026-11-01, o pedido 210) a cena de quem chegou de pod e esperou a vez -- ver `GameServer.SagaSaiyajin.cs`
			TickDasCenasDePod();
			TickDasChegadasPelaQueda();   // (2026-11-05, o pedido 230) as Forcas Ginyu, caido o Cui -- ver `GameServer.SagaGinyu.cs`
		}
		catch (Exception e) { GD.PushError($"[server] cadeia de sagas quebrou neste tique: {e}"); }
	}

	private void ContarOsDias()
	{
		long hoje = DiaDoMundo;

		// PRIMEIRA VOLTA (save novo): ancora e nao dispara nada. Sem isto o `while` abaixo tentaria
		// aplicar todas as viradas desde 1970.
		if (_sagas.UltimoDiaVisto < 0) { _sagas.UltimoDiaVisto = hoje; SalvarSagas(); return; }

		// O RELOGIO PODE RECUAR -- a bancada do ceu adianta e desfaz o `_adiantoDoCeu`. Recuar nao e
		// "desvirar" o dia (nada do que ja aconteceu se desfaz); e so reancorar, senao a proxima
		// virada de verdade seria engolida.
		if (hoje < _sagas.UltimoDiaVisto) { _sagas.UltimoDiaVisto = hoje; return; }

		// TETO DE VOLTAS. Um servidor parado por meses voltaria com milhares de viradas pendentes, e
		// cada uma pode NASCER um chefe -- e a regra 0.4 diz que nada pesado entra no tique. Com teto,
		// o atraso e absorvido em varios tiques de 1 Hz em vez de um congelamento.
		for (int i = 0; i < 64 && _sagas.UltimoDiaVisto < hoje; i++)
		{
			_sagas.UltimoDiaVisto++;
			VirouODia();
		}
	}

	// =====================================================================
	// OS MARCOS
	// =====================================================================
	/// <summary>
	/// ============================ ESTE JOGADOR CONTA PRO MARCO DE RACA? ============================
	/// E o `bev_is_saiyan` (BossEvents.dm:164), que testa `Race` **ou** `Parent_Race` -- ou seja, o
	/// mestico conta como Saiyajin pro marco. Este port nao tem `Parent_Race`; o que ele tem e a raca
	/// `Halfbreed`, que e IRMA e nao subtipo de `Saiyan` (a mesma armadilha de tipo que ja custou o
	/// rabo do mestico -- ver `TemRabo`). Entao a equivalencia e escrita aqui, uma vez.
	/// ==========================================================================================
	/// </summary>
	private static bool ContaProMarco(ServerPlayer pl, string raca) => RacaContaProMarco(pl.Race, raca);

	/// <summary>(2026-10-18) A mesma pergunta pela RACA escrita: a auditoria do boot le personagens do disco, que nao sao corpos.</summary>
	private static bool RacaContaProMarco(string dele, string raca)
	{
		if (raca.Length == 0) return true;
		if (string.Equals(dele, raca, StringComparison.OrdinalIgnoreCase)) return true;
		return string.Equals(raca, "Saiyan", StringComparison.OrdinalIgnoreCase)
			&& string.Equals(dele, "Halfbreed", StringComparison.OrdinalIgnoreCase);
	}

	private void ConferirMarcos()
	{
		for (int i = 0; i < _cadeia.Length; i++)
		{
			EloDaSaga elo = _cadeia[i];
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est == null || est.Disparou) continue;

			// (2026-10-18) QUEM BATEU O MARCO FICA REGISTRADO, mesmo com a cadeia esperando a saga anterior -- ver `EstadoDoElo.MarcoBatidoPor`.
			ServerPlayer? quem = QuemBateOMarco(elo);
			if (quem != null && est.MarcoBatidoPor.Length == 0)
			{
				est.MarcoBatidoPor = quem.Name;
				est.MarcoBatidoComBp = BpGanhoProMarco(quem.Ficha, quem.Race);
				est.MarcoPeloGanho = true;   // (2026-12-08, o pedido 325)
				SalvarSagas();
			}

			// A CADEIA E SEQUENCIAL. O marco continua sendo conferido -- ele nao se perde, ele espera.
			if (!Sagas.PodeComecar(_cadeia, _sagas, i)) continue;

			// QUEM ESTA AQUI dispara; sem ninguem aqui, dispara o REGISTRO -- quem bateu o marco antes, mesmo fora do jogo agora (o dono, 2026-10-18:
			// *"caso ... tenham cumprido o requisito dela ela inicie"*). O DM so olhava os online (`player_list`), e o marco de quem saiu esperava
			// ele voltar: a saga seguinte de um servidor cujo heroi parou de jogar nunca vinha.
			if (quem != null) DispararElo(elo, est, quem);
			else if (est.MarcoBatidoPor.Length > 0 && !MarcoSoDeQuemEstaAquiDeTeste) DispararElo(elo, est, est.MarcoBatidoPor, est.MarcoBatidoComBp);
		}
	}

	/// <summary>O PRIMEIRO JOGADOR DE AGORA que passa do marco deste elo -- nulo = ninguem. Era o laco de dentro do <see cref="ConferirMarcos"/>.</summary>
	private ServerPlayer? QuemBateOMarco(EloDaSaga elo)
	{
		foreach (ServerPlayer pl in _players.Values)
		{
			// ============================ SO JOGADOR, VIVO -- E A PERGUNTA E UMA SO ============================
			// O `check_triggers` do DM tem DUAS defesas: a colecao ja e so de jogadores
			// (`for(var/mob/M in player_list)`) E o `!M.client` por cima (BossEvents.dm:373-374).
			// Aqui `_players` guarda tudo, entao a segunda defesa e a unica -- e por isso ela e o
			// funil do `Core` (<see cref="Gente.EhJogador"/>) e nao um `Peer != null` escrito a mao.
			//
			// A razao pratica aparece com o povoamento ligado: um chefe de saga (que e NPC de 530
			// mil) dispararia o marco SEGUINTE sozinho, que nasce um chefe maior, que dispara o
			// proximo -- a cadeia inteira num servidor vazio. E "nem por ninguem que ele traga
			// junto": o cidadao com Zenkai, o clone da mente (que carrega o `expressedBP` do dono)
			// e o boneco do corpo largado (que COMPARTILHA a ficha do dono) tambem saem daqui pela
			// mesma linha, e nao por tres guardas escritas em tres dias diferentes.
			// ==========================================================================================
			if (!EhJogador(pl) || pl.Ficha.dead) continue;

			// **BP BASE**, e nao `expressedBP`. Armadilha 6 da PARTE 3: o expresso e outra escala.
			// (2026-12-08, o pedido 325) ...E SO O QUE ELE GANHOU DEPOIS DE NASCER -- o dono:
			//   "e faca o bp q da o gatilho das sagas n ser baseado no bp inicial dos personagens e sim baseado no bp ganho por eles, entao
			//   freeza em vegeta vem quando algum saiyajin treinando ganha 10k de bp em treino, saga raditz quando alguem na terra treinando
			//   ganha 500 de bp, pq se nao se alguem spawna de lssj, o server automaticamente ja comeca a saga do freeza em vegeta, e vira tudo
			//   uma bagunca"
			// O Lendario nasce com ate ~21 mil (a semente da classe e 10 mil) e passava os 10 mil do Freeza de Vegeta no parto.
			if (BpGanhoProMarco(pl.Ficha, pl.Race) < elo.GatilhoBp) continue;
			if (!ContaProMarco(pl, elo.GatilhoRaca)) continue;
			// (2026-11-01, o pedido 210) ...e, quando o elo pede, SO QUEM ESTA NO PLANETA DELE -- o dono: *"quando um jogador na terra bater 500 de
			// bp"*. O registro (`MarcoBatidoPor`) sai daqui tambem, entao ele so anota quem bateu o marco la.
			// (2026-11-05, o pedido 230) ...que pode ser OUTRO planeta: o de Namek e contado na Terra (*"e alguem estiver na terra com 20k de bp"*)
			if (elo.GatilhoNoPlaneta && !pl.Zone.Equals(ZoneKey.Premade(elo.OndeContaOMarco))) continue;
			return pl;
		}
		return null;
	}

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`): o marco so dispara com quem o bateu ONLINE -- o registro e ignorado, o jogo de antes. Lido pelo
	/// <see cref="ConferirMarcos"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool MarcoSoDeQuemEstaAquiDeTeste;

	/// <summary>
	/// (2026-12-08, o pedido 325) O BP QUE CONTA PRO MARCO: o que o personagem GANHOU depois de nascer -- o BP base menos o
	/// `Fighter.bpDeNascimento` (gravado no <see cref="MarcarONascimento"/>). O personagem de antes do pedido (-1) desconta o TETO do
	/// nascimento da raca e da classe dele (<see cref="TetoDoNascimento"/>): o nascido grande nao bate o marco pelo parto, e quem
	/// treinou perde no maximo o que a semente dele podia dar. Nunca negativo.
	/// </summary>
	internal double BpGanhoProMarco(Jandirus.Core.Stats.Fighter f, string raca) =>
		Math.Max(0, f.BP - (f.bpDeNascimento >= 0 ? f.bpDeNascimento : TetoDoNascimento(raca, f.Class)));

	/// <summary>(2026-12-08, o pedido 325) O nascimento do personagem novo: tudo o que ele tem ao entrar no mundo. Chamado no
	/// `CreateChar`, depois do eco da reencarnacao.</summary>
	internal static void MarcarONascimento(Jandirus.Core.Stats.Fighter f) => f.bpDeNascimento = f.BP;

	private readonly Dictionary<(string, string), double> _tetosDoNascimento = [];

	/// <summary>(2026-12-08, o pedido 325) O teto do BP de nascimento de uma raca e classe, pelo mesmo genoma do
	/// `Birth.Nascer`. Sem o catalogo de racas (bancada sem dados), 0: conta o BP inteiro, o jogo de antes.</summary>
	private double TetoDoNascimento(string raca, string classe)
	{
		if (_racas == null) return 0;
		if (_tetosDoNascimento.TryGetValue((raca, classe), out double teto)) return teto;
		var genoma = Jandirus.Core.Races.Genome.Pure(Jandirus.Core.Races.RaceCatalog.ProtoDoCorpo(raca));
		genoma.Class = classe;
		return _tetosDoNascimento[(raca, classe)] = genoma.TetoDoStartingBp(genoma.Build(_racas.Protos));
	}

	private void DispararElo(EloDaSaga elo, EstadoDoElo est, ServerPlayer culpado) =>
		DispararElo(elo, est, culpado.Name, BpGanhoProMarco(culpado.Ficha, culpado.Race));

	/// <summary>(2026-10-18) O disparo pelo NOME: quem bateu o marco pode estar fora do jogo agora (`EstadoDoElo.MarcoBatidoPor`).</summary>
	private void DispararElo(EloDaSaga elo, EstadoDoElo est, string culpado, double bpDoCulpado)
	{
		if (elo.Id == Namek429) CancelarRevanche429();
		est.Disparou = true;

		// ============================ O PLANETA AINDA EXISTE? ============================
		// E o `bev_planet_ok` (BossEvents.dm:140): marco consumido SEM evento quando o alvo ja nao
		// esta la. Hoje a unica forma de um planeta "nao existir" e nao estar no manifesto de mapas --
		// nao ha destruicao de planeta neste port (ver `GanchoDeDestruicao`) --, mas a porta e a mesma
		// e no dia em que houver, ela ja e por onde a resposta passa.
		//
		// CANCELADA CONTA COMO TERMINADA: a saga seguinte destrava. Sem isso, destruir um planeta
		// travaria a cadeia inteira pra sempre.
		if (_catalogo?.Get(ZoneKey.Premade(elo.Planeta)) == null)
		{
			est.Fase = FaseDaSaga.Cancelada;
			GD.PushWarning($"[server] saga '{elo.Id}': o planeta '{elo.Planeta}' nao esta no manifesto "
						 + "de mapas -- marco consumido sem evento");
			SalvarSagas();
			return;
		}

		double media = MediaDoServidor();
		est.Fase = FaseDaSaga.Contando;
		est.Chefes.Clear();

		int primeiraChegada = int.MaxValue;
		foreach (ChefeDaSaga c in elo.Chefes)
		{
			MoldeDeNpc? m = _moldes?.Get(c.Molde);
			if (m == null) { GD.PushError($"[server] saga '{elo.Id}': molde '{c.Molde}' sumiu"); continue; }

			int dias = c.DiasMax > c.DiasMin ? _rng.Next(c.DiasMin, c.DiasMax + 1) : c.DiasMin;
			// (2026-11-05, o pedido 230) quem chega pela queda de outro nao entra no aviso: os dias dele nao correm
			if (c.ChegaQuandoCair.Length == 0) primeiraChegada = Math.Min(primeiraChegada, dias);

			// ============================ AQUI, E SO AQUI, O BP DO CHEFE E DECIDIDO ============================
			// Com a media de AGORA. Daqui pra frente o vetor e o que manda -- no nascimento (dias
			// in-game depois), em cada degrau da ficha, e em toda reancoragem do `TickDoRoteiro`.
			// ==============================================================================================
			est.Chefes.Add(new EstadoDoChefe
			{
				Molde = c.Molde,
				DiasRestantes = dias,
				Bps = Sagas.Pinar(m, media),
			});
		}

		if (est.Chefes.Count == 0) { est.Fase = FaseDaSaga.Cancelada; SalvarSagas(); return; }
		if (primeiraChegada == int.MaxValue) primeiraChegada = 0;

		// (2026-11-13, o pedido 232) A NAVE DO ELO APARECE NO AVISO DO MARCO (a do Babidi -- o dono, perguntado: *"No aviso dos 7 dias"*), antes
		// de qualquer chegada: quem chega hoje ja sai dela. Ver `GameServer.NaveDaSaga.cs`.
		ErguerANaveDoElo(elo, est);

		AnunciarNoMundo(elo.AnuncioDoMarco.Replace("{dias}", primeiraChegada.ToString()));
		GD.Print($"[server] SAGA '{elo.Id}' disparada por {culpado} (BP ganho {bpDoCulpado:N0}) | "
			   + $"media {media:N0} | BP pinado: "
			   + string.Join(" / ", est.Chefes.Select(c => $"{c.Molde} {c.Bps.FirstOrDefault():N0}")));

		// CHEGADA NO MESMO DIA (dias = 0) nao espera a proxima virada: sem isto os androides do elo do
		// Cell -- que no original nascem dentro do proprio `fire_m3` (BossEvents.dm:409) -- so
		// apareceriam na virada seguinte, ate 24 minutos reais depois do anuncio.
		VirouODia(soAsChegadasDeHoje: true);
		SalvarSagas();
	}

	// =====================================================================
	// A VIRADA DO DIA
	// =====================================================================
	private void VirouODia(bool soAsChegadasDeHoje = false)
	{
		foreach (EloDaSaga elo in _cadeia)
		{
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est == null) continue;
			if (est.Fase is not (FaseDaSaga.Contando or FaseDaSaga.EmCurso)) continue;

			int menor = int.MaxValue;
			foreach (EstadoDoChefe ec in est.Chefes.ToList())
			{
				if (ec.Fase != FaseDoChefe.ACaminho) continue;
				// (2026-11-05, o pedido 230) quem chega pela queda de outro (as Forcas Ginyu) nao chega pelos dias nem entra no lembrete -- ver
				// `GameServer.SagaGinyu.cs`
				if (ChegaPelaQueda(elo, ec)) continue;
				if (!soAsChegadasDeHoje) ec.DiasRestantes--;
				// (2026-12-17, o pedido 422) Os tres esperam a opcao Entrar, inclusive no salto do admin.
				if (PelaNave422(elo, ec))
				{
					ec.DiasRestantes = Math.Max(ec.DiasRestantes, 0);
					if (ec.DiasRestantes > 0) menor = Math.Min(menor, ec.DiasRestantes);
					continue;
				}

				// (2026-10-19) O CELL A CAMINHO DO TORNEIO DELE: o lembrete e o do torneio, e com a arena ocupada (o torneio de artes marciais
				// aberto) ele espera ela vagar -- quem o poe la depois e a `ChegadaAdiadaDoCell` (`GameServer.TorneioDoCell.cs`).
				if (ec.NoTorneio)
				{
					if (ec.DiasRestantes <= 0) { if (!TorneioAtivo && !SagaEsperaOPlaneta(elo, ec)) NascerChefeDaSaga(elo, est, ec); }
					else if (!soAsChegadasDeHoje) AnunciarNoMundo(TorneioDoCell.Lembrete(_moldes?.Get(ec.Molde)?.Nome ?? ec.Molde, ec.DiasRestantes));
					continue;
				}

				// (2026-10-29) ...e num planeta destruido (ou explodindo) ele espera o planeta voltar -- ver `SagaEsperaOPlaneta`
				if (ec.DiasRestantes <= 0) { if (!SagaEsperaOPlaneta(elo, ec)) NascerChefeDaSaga(elo, est, ec); }
				else menor = Math.Min(menor, ec.DiasRestantes);
			}

			AbrirANave422(elo, est);

			// O LEMBRETE DIARIO, e nao um aviso unico. E do original, com a razao escrita nele: *"os
			// dias in-game passam rapido e um aviso unico se perdia"* (BossEvents.dm:430). Um por elo e
			// nao um por chefe -- tres androides a caminho nao sao tres lembretes.
			if (!soAsChegadasDeHoje && menor != int.MaxValue && elo.AnuncioDiario.Length > 0)
				AnunciarNoMundo(elo.AnuncioDiario.Replace("{dias}", menor.ToString()));
		}
		if (!soAsChegadasDeHoje)
		{
			DiaDaRevanche429();
			SalvarSagas();
		}
	}

	/// <summary>Os chefes que ja disseram ao mundo que esperam o planeta deles voltar (o aviso sai uma vez por espera). So memoria.</summary>
	private readonly HashSet<EstadoDoChefe> _chefesEsperandoOPlaneta = [];

	/// <summary>Quantas linhas de "espera o planeta voltar" o servidor escreveu no log -- so pras bancadas.</summary>
	internal int LinhasDaEsperaDoPlanetaDeTeste;

	/// <summary>
	/// (2026-10-29) A SAGA NUM PLANETA DESTRUIDO ESPERA ELE VOLTAR -- o dono, pedido 151: *"sagas q acontecem em planetas destruidos n
	/// acontecem, elas esperam o planeta voltar"*. Com o planeta da saga destruido OU explodindo, o chefe continua a caminho: a chegada e
	/// tentada de novo a cada virada do dia e na hora em que o planeta e restaurado (`RessuscitarPlaneta`). O mundo ouve uma vez por espera.
	/// </summary>
	private bool SagaEsperaOPlaneta(EloDaSaga elo, EstadoDoChefe ec)
	{
		// (2026-11-01, o pedido 218) O KID BOO NO CEU nao espera a Terra que ele mesmo condenou -- ver `NasceNoCeu`.
		if (NasceNoCeu(elo, ec)) { _chefesEsperandoOPlaneta.Remove(ec); return false; }
		var zona = ZoneKey.Premade(elo.Planeta);
		if (!ZonaCondenada(zona))   // (condenada = qualquer morte em curso ou consumada: morrendo, explodindo ou destruida)
		{
			_chefesEsperandoOPlaneta.Remove(ec);
			return false;
		}
		if (_chefesEsperandoOPlaneta.Add(ec))
		{
			AnunciarNoMundo($"{_moldes?.Get(ec.Molde)?.Nome ?? ec.Molde} vinha para {NomeDoPlaneta(elo.Planeta)}, mas o planeta não existe mais "
						  + "-- a ameaça espera ele voltar.");
			// (2026-11-13, o pedido 232) UMA LINHA POR ESPERA, como o aviso: quem chega pela queda de outro pergunta isto a 1 Hz, e o log
			// do servidor ganhava uma linha por segundo ate alguem restaurar o planeta -- e a Terra e o planeta que mais se explode.
			LinhasDaEsperaDoPlanetaDeTeste++;
			GD.Print($"[server] SAGA '{elo.Id}': '{ec.Molde}' espera {elo.Planeta} voltar (destruido ou explodindo)");
		}
		return true;
	}

	// =====================================================================
	// O NASCIMENTO DE UM CHEFE
	// =====================================================================
	/// <summary>
	/// POE UM CHEFE NO MUNDO -- pela MESMA <see cref="NascerNpc"/> do povoamento, e nao por uma
	/// fabrica de chefe. O que ela ganha depois e o vetor pinado e o degrau salvo.
	///
	/// O `init_event_boss` do original tambem e a receita do `PlanetPopulation` com um passo a mais
	/// (`bev_pin_bp`), e pelo mesmo motivo: um chefe que nasce por outro caminho e um chefe a quem
	/// faltam as regras que forem acrescentadas ao nascimento amanha.
	/// </summary>
	/// <summary>
	/// ============================ TRES MOTIVOS PRA UM CHEFE APARECER, E TRES FRASES ============================
	/// O mesmo nascimento serve aos tres, e o que muda e o que o mundo ouve -- o que **nao** e
	/// cosmetico: quem estava online antes de um reinicio leria "Freeza CHEGOU a Namek" e iria ao
	/// planeta esperar uma nave que ja pousou.
	///
	/// O original tem o mesmo argumento (`resume`) e a mesma troca de frase (BossEvents.dm:488), e
	/// tem tambem a terceira -- o retorno da morte, que la e um `switch(form)` dentro do `spawn_cell`
	/// (:527-533). Aqui a frase do retorno e a do proprio DEGRAU da ficha, que ja existe pra quando
	/// ele e alcancado por dano: e a mesma forma, entao e a mesma linha.
	/// ======================================================================================================
	/// </summary>
	private enum ComoChegou { Agora, Retomando, Ressurgindo, PelaNave422 }

	/// <summary>DEFEITO INJETADO (`--chefesteste`, familia L): o chefe de saga nasce nao-letal -- o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool ChefeNaoLetalDeTeste;

	private void NascerChefeDaSaga(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec,
								   ComoChegou como = ComoChegou.Agora)
	{
		// (2026-11-01, o pedido 218) O KID BOO QUE JA FUGIU volta de um reinicio NO CEU, e nao na Terra -- ver `GameServer.SagaDoBuu.cs`.
		// (2026-12-17, o pedido 422) Somente Entrar cria os dois duelos e traz o Dabura, que depois pode voltar de um reinicio.
		bool entrada = como == ComoChegou.PelaNave422;
		if (PelaNave422(elo, ec) && !entrada && !(ec.Molde == "dabura" && como == ComoChegou.Retomando)) return;
		bool arena = entrada && ec.Molde != "dabura";
		bool yakon = ec.Molde == "yakon";
		bool noCeu = NasceNoCeu(elo, ec);
		var zona = arena ? Arenas422.Zona(yakon) : noCeu ? ZoneKey.Premade(SagaDoBuu.ZonaDoKid) : ZoneKey.Premade(elo.Planeta);
		if (arena && MapaDaZonaOuCatalogo(zona) == null) return;
		if (!arena && _catalogo?.Get(zona) == null)
		{
			GD.PushError($"[server] saga '{elo.Id}': zona '{elo.Planeta}' sumiu do manifesto");
			ec.Fase = FaseDoChefe.Consumido;
			return;
		}

		ulong lugar = ++_lugarDasSagas;
		// (2026-11-01, o pedido 210) QUEM CHEGA DE SPACE POD (o Raditz, o Nappa, o Vegeta) cai num lugar sorteado de terra firme do planeta -- a
		// escolha do dono -- e sai ao lado da pod. So na CHEGADA: quem volta de um reinicio ou do alem nasce como sempre. Ver
		// `GameServer.SagaSaiyajin.cs`.
		// (2026-11-05, o pedido 230) ...e quem pousa AO LADO de outro (as Forcas Ginyu) cai na fila da pod dele -- ver `GameServer.SagaGinyu.cs`.
		ChefeDaSaga? daFicha = Array.Find(elo.Chefes, c => c.Molde == ec.Molde);
		Vec2? pod = como == ComoChegou.Agora && daFicha is { ChegaDePod: true }
			? (daFicha.PodAoLadoDe.Length > 0 ? PousoNaFilaDasPods(elo, daFicha, zona) : PousoDoPrimeiroDaFila(elo, daFicha, zona)) : null;
		// (2026-11-01, o pedido 214) QUEM E PLANTADO (os Saibamen do Nappa) brota ao lado de quem o plantou, na fileira dele -- ver
		// `GameServer.SagaSaiyajin.cs`. Quem volta do alem nasce como sempre.
		ChefeDaSaga? plantado = Array.Find(elo.Chefes, c => c.Molde == ec.Molde) is { PlantadoPor.Length: > 0 } fp ? fp : null;
		Vec2? aoPeDeQuemPlantou = plantado != null && como != ComoChegou.Ressurgindo ? PontoDoPlantado(elo, est, plantado, zona) : null;
		// (2026-11-13, o pedido 232) QUEM SAI DA NAVE DO ELO (o Pui Pui, o Dabura e o Boo, da do Babidi) nasce ao lado dela, na vaga dele -- na
		// chegada e na volta de um reinicio. Quem volta do alem, e o Kid que ja esta no Ceu, nascem como sempre. Ver `GameServer.NaveDaSaga.cs`.
		Vec2? aoLadoDaNave = !arena && !noCeu && como != ComoChegou.Ressurgindo && daFicha is { AoLadoDaNave: true }
			? PontoAoLadoDaNave(elo, est, daFicha, zona) : null;
		ServerPlayer? npc = NascerNpc(ec.Molde, zona,
			arena ? Arenas422.Centro(yakon) : pod is { } p ? AoLadoDaPod(zona, p) : aoPeDeQuemPlantou ?? aoLadoDaNave ?? PontoDeHabitante(zona, lugar), lugar);
		if (npc?.Papel == null)
		{
			GD.PushError($"[server] saga '{elo.Id}': o chefe '{ec.Molde}' nao nasceu");
			if (!entrada) ec.Fase = FaseDoChefe.Consumido;
			return;
		}

		// O PINO E O DEGRAU, os dois antes de qualquer outra coisa tocar a ficha.
		npc.Papel.BpsPinados = ec.Bps;
		// (v0.3.0) O CHEFE DE SAGA CACA O PLANETA INTEIRO -- ver `GameServer.CacaOPlaneta`.
		npc.Papel.DaSaga = true;
		// (v0.3.0) E O KI DELE NAO ACABA (*"faça boss de saga de ki infinito pra deixar mais desafiador"*): quem segura e o
		// cadeado do corpo, no fim de todo tique (`Nutricao.KiSempreCheio`). Ver `GameServer.ChefeDeSaga.cs`.
		npc.Ficha.KiDeChefe = true;
		// (2026-10-18) E ELE LUTA PRA MATAR -- o dono: *"faça os chefes das sagas sempre estarem no modo letal, pq eles so estavam nocauteando e nao
		// matando"*. O golpe de todo corpo sem dono nasce nao-letal; o do chefe de saga, letal -- e quem mata nao larga o caido (`Cerebro.Finaliza`,
		// `PresaDoHostil`). Vale tambem pro que volta de um reinicio, que nasce por aqui.
		npc.Combate.Letal = !ChefeNaoLetalDeTeste;
		npc.Papel.Estagio = Math.Clamp(ec.Degrau, 0, Math.Max(npc.Papel.Molde.Estagios.Length - 1, 0));
		EntrarNoDegrau(npc, cura: 0, anunciar: false);

		ec.Corpo = npc.Id;
		if (noCeu) ec.NoCeu = true;
		ec.Fase = FaseDoChefe.NoMundo;
		ec.Engajou = false;
		ec.Carregando = false;
		est.Fase = FaseDaSaga.EmCurso;
		// (2026-12-18, o pedido 429) O Cui em Namek ou a dupla na Terra. O pouso acompanha o primeiro corpo.
		if (elo.Id is Namek429 or Extra429 && aoLadoDaNave != null && NaveDoEloNoMundo(elo) == null)
			PorANaveDoElo(elo, est);
		// (2026-12-18, o pedido 429) Sem aviso, noticia ou cena, mesmo ao voltar do save. Nenhum dos dois espera no banco.
		if (elo.Id == Extra429) return;

		// (2026-11-01, o pedido 210) A POD NO CHAO E A CRATERA, e o chefe que so observa enquanto o parceiro esta de pe (o Vegeta) -- ver
		// `GameServer.SagaSaiyajin.cs`.
		if (pod is { } ondeCaiu) PorAPodDoChefe(zona, ondeCaiu);
		if (pod is { } ondeAnotar && daFicha != null) AnotarAPodDoChefe(elo, daFicha, zona, ondeAnotar, npc);   // (2026-11-05, o pedido 230) a fila das pods
		ComecarAObservarSeFor(elo, est, ec, npc);
		// (2026-11-13, o pedido 232) ...e quem saiu da nave espera a vez (se observa) na vaga dele, ao lado dela -- o ponto de espera das pods.
		// Sem a nave, nada de ponto velho de outro corpo com o mesmo id.
		if (aoLadoDaNave != null) _esperaNaFila[npc.Id] = npc.Pos;
		else if (daFicha is { AoLadoDaNave: true }) _esperaNaFila.Remove(npc.Id);

		// O RELOGIO DO ULTIMATO comeca a correr na CHEGADA (o `s1_spawn_time`, BossEvents.dm:466).
		ec.UltimatoEm = elo.DestroiPlaneta ? _relogioDoMundo + elo.MinutosDeOcio * 60 : 0;

		// (2026-10-19) O CELL DO TORNEIO nasce NA ARENA da Terra (e, voltando Super Perfeito, encerra o torneio) -- ver
		// `GameServer.TorneioDoCell.cs`. As frases e a cena da chegada sao as do torneio.
		if (ec.NoTorneio && AbrirOTorneioDoCell(elo, ec, npc, como == ComoChegou.Ressurgindo, como == ComoChegou.Retomando)) return;

		// (2026-10-28) QUEM VOLTA DO ALEM chega pela Transmissao, ao lado de quem o matou (o pedido 147) -- ver `ChegarAoLadoDoMatador`.
		if (como == ComoChegou.Ressurgindo) ChegarAoLadoDoMatador(npc, ec, zona);

		ChefeDaSaga? ficha = Array.Find(elo.Chefes, c => c.Molde == ec.Molde);
		string local = arena ? zona.Name : elo.Planeta;
		string frase = como switch
		{
			ComoChegou.PelaNave422 when ficha is { AnuncioAoEntrarNaLuta.Length: > 0 } => ficha.AnuncioAoEntrarNaLuta,
			ComoChegou.Retomando =>
				noCeu ? $"{npc.Name} CONTINUA no Céu -- a ameaça não passou."
					  : $"{npc.Name} CONTINUA em {NomeDoPlaneta(elo.Planeta)} -- a ameaça não passou.",

			// A FRASE DO DEGRAU: pro Cell que volta Super Perfeito e a mesma linha que ele diria se
			// tivesse chegado ali por dano. Sem ela ele ressuscitaria anunciando a propria estreia.
			ComoChegou.Ressurgindo =>
				npc.Papel.Degrau?.Anuncio is { Length: > 0 } linha
					? linha : $"{npc.Name} voltou -- e não está mais como antes.",

			_ => ficha?.AnuncioDaChegada ?? "",
		};
		// (2026-11-01, o pedido 214) o plantado so fala na chegada (a fala do primeiro conta os seis), e nao tem jornal nem cena: e semente do Nappa
		if (plantado == null || como == ComoChegou.Agora) AnunciarNoMundo(frase);
		// (2026-10-31, o pedido 198) O JORNAL GALACTICO conta o vilao de saga que chegou causando problema, e onde -- ver `GameServer.JornalGalactico.cs`.
		if (como != ComoChegou.Retomando && plantado == null)
			Noticiar(TipoDeNoticia.VilaoAtacando, $"{npc.Name} apareceu em {NomeDoPlaneta(local)} e ameaça o planeta.");

		// (v0.3.0) A CENA DA CHEGADA, pra TODOS (*"uma cutscene q aparece pra todos quando um boss de saga aparece"*) -- a de quem
		// chega e a de quem volta da morte. Quem RETOMA nao chegou: ele ja estava no mundo antes do reinicio. Ver
		// `GameServer.ChefeDeSaga.cs`.
		// (2026-11-01, o pedido 210) ...e a de quem chegou de pod entra em FILA: o Nappa e o Vegeta caem na mesma virada do dia, e a segunda cena
		// tiraria a primeira da tela (`World.AoChegarOChefe`). Ver `AnunciarChegadaDePod`.
		if (como != ComoChegou.Retomando && plantado == null)
		{
			// (2026-11-13, o pedido 232) ...e a de quem saiu da nave tambem: o Pui Pui e o Dabura chegam na mesma virada do dia
			if (pod != null || aoLadoDaNave != null && elo.Id != Namek429) AnunciarChegadaDePod(npc, elo.Planeta, frase);
			else AnunciarChegadaDoChefe(npc, local, frase);
		}

		GD.Print($"[server] SAGA '{elo.Id}': '{npc.Name}' chegou em {local} | degrau "
			   + $"{npc.Papel.Estagio + 1}/{npc.Papel.Molde.Estagios.Length} | BP PINADO "
			   + $"{npc.Ficha.BP:N0} (a ficha do arquivo diz {npc.Papel.Molde.Estagios[npc.Papel.Estagio].Bp:N0})");
	}

	/// <summary>
	/// (2026-10-28) QUEM MATOU O CHEFE NO DEGRAU DE ONDE ELE VOLTA DO ALEM: anotado na morte (`MorreuOChefe`), gasto na volta
	/// (`ChegarAoLadoDoMatador`). Fica so na memoria, pela REFERENCIA do corpo (id se reusa): depois de um reinicio ele volta no lugar de sempre.
	/// </summary>
	private readonly Dictionary<EstadoDoChefe, ServerPlayer> _matadorDoDegrau = [];

	/// <summary>
	/// ============================ A VOLTA PELA TRANSMISSAO INSTANTANEA ============================
	/// (2026-10-28) O dono, pedido 147: *"quando cell voltar como super perfeito, faz ele spawnar com o mesmo efeito e mensagem no chat do
	/// instant transmission proximo ao player q matou ele na forma perfeita"*. E a chegada do `SaltarPelaTransmissaoG11`, peca por peca: o
	/// tile ao lado do alvo (`PontoAoLadoG11`), a frase pro alvo, e o clarao da chegada 0,1 s depois, com o corpo ja no retrato da zona de
	/// quem esta la (a viagem em curso na fase `Chegando` -- ver `GameServer.SaidaDaTransmissao.cs`). Hoje so o Cell volta do alem; a regra
	/// vale pra todo chefe que voltar.
	///
	/// SEM O MATADOR A ALCANCE, a volta de sempre (devolve falso): ele saiu do jogo, virou cadaver ou nao esta no planeta da saga -- e o
	/// chefe de saga nao sai do planeta dele (pedido 132).
	/// ==============================================================================================
	/// </summary>
	private bool ChegarAoLadoDoMatador(ServerPlayer chefe, EstadoDoChefe ec, ZoneKey zona)
	{
		if (!_matadorDoDegrau.Remove(ec, out ServerPlayer? matador)) return false;
		if (!_players.TryGetValue(matador.Id, out ServerPlayer? agora) || !ReferenceEquals(agora, matador)
			|| matador.ECadaver || EhCadaver(matador) || matador.Zone.Hash != zona.Hash) return false;

		Transportar(chefe, zona, PontoAoLadoG11(matador));
		_transmissoesEmCurso[chefe.Id] = new TransmissaoEmCurso
		{
			Quem = chefe, Pedido = new TransmissaoG11 { Alvo = matador.Id }, Fase = FaseDaTransmissao.Chegando, Desde = NowMs(),
		};
		Avisar(matador, $"{chefe.Name} aparece num instante ao seu lado!");
		GD.Print($"[server] {chefe.Name} voltou pela Transmissao, ao lado de {matador.Name}");
		return true;
	}

	/// <summary>
	/// OS CHEFES QUE ESTAVAM DE PE QUANDO O SERVIDOR CAIU VOLTAM -- o `respawn_active_bosses`
	/// (BossEvents.dm:916), inclusive na parte que o autor do original teve que consertar depois
	/// (*"Boo ativo no reboot NUNCA voltava (faltava esta linha)"*, :940).
	///
	/// Aqui nao ha linha pra faltar: e o mesmo laco sobre os mesmos estados. Um chefe salvo como
	/// `NoMundo` volta no degrau salvo, com o BP salvo -- e nao com o do arquivo.
	/// </summary>
	private void RetomarSagas()
	{
		RetomarArenaCell429();
		AuditarSagasNoBoot();
		// (2026-11-13, o pedido 232) O ELO QUE JA TINHA DISPARADO ganha os chefes e a nave que o dado ganhou depois, e a nave volta ao lugar
		// dela ANTES de os chefes voltarem (eles saem dela) -- ver `GameServer.NaveDaSaga.cs`
		AlinharOsElosAoDadoNovo();
		RetomarANave422();
		TickDasNavesDasSagas();

		int voltaram = 0;
		foreach (EloDaSaga elo in _cadeia)
		{
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est is not { Fase: FaseDaSaga.EmCurso }) continue;

			foreach (EstadoDoChefe ec in est.Chefes.ToList())
			{
				// (2026-10-18) QUEM ESTAVA VOLTANDO DO ALEM volta no tempo que lhe faltava: o relogio do mundo recomecou do zero, e o `RessurgeEm`
				// gravado e do relogio velho. Sem o tempo gravado (o save de antes), o prazo inteiro de novo -- "do comeco", nas palavras do dono.
				if (ec.Fase == FaseDoChefe.Derrotado && ec.RessurgeEm > 0 && !RessurgeNoRelogioVelhoDeTeste)
				{
					double faltam = ec.RessurgeFaltamS > 0 ? ec.RessurgeFaltamS
						: Array.Find(elo.Chefes, c => c.Molde == ec.Molde)?.RessurgeEmSegundos ?? 60;
					ec.RessurgeEm = _relogioDoMundo + faltam;
					continue;
				}
				if (ec.Fase != FaseDoChefe.NoMundo) continue;
				ec.Corpo = 0;                    // o corpo antigo nao atravessou o reinicio
				NascerChefeDaSaga(elo, est, ec, ComoChegou.Retomando);
				voltaram++;
			}
		}

		// (2026-10-18) E O VILAO DO INFERNO, que tambem e chefe -- ver `GameServer.ViloesDoInferno.cs`. Ele vem do campo da CARGA, e nao do
		// estado de agora: a auditoria acima pode ter gravado as sagas, e a gravacao le o vilao vivo (nenhum, no boot).
		if (_vilaoPorRetomar is { } vilao)
		{
			_vilaoPorRetomar = null;
			if (RetomarOVilaoDoInferno(vilao) != null) voltaram++;
		}
		if (voltaram > 0) GD.Print($"[server] sagas: {voltaram} chefe(s) voltaram ao mundo depois do reinicio");
	}

	/// <summary>
	/// ============================ A AUDITORIA DO BOOT (dono, 2026-10-18) ============================
	/// *"caso eu feche o server agora sem esse update, faça o server checar se o freeza ou outro boss teve sua saga concluida pra caso n tenha
	/// sido concluida mas tenha sido iniciada ou tenham cumprido o requisito dela ela inicie novamente de onde parou ou do começo caso o jogo
	/// atualmente n salve muitas informaçoes da saga"*. Roda no primeiro tique, antes de os chefes voltarem, e responde por elo:
	///   * CONCLUIDA (vencida, consumada, cancelada): fica como esta.
	///   * INICIADA (contando ou em curso): continua de onde parou -- a contagem dos dias segue, o chefe no mundo volta no degrau gravado
	///     (<see cref="RetomarSagas"/>). O que o jogo de antes NAO gravava -- a forma de quem se transformou desde o ultimo evento da cadeia --
	///     volta do ultimo gravado: no pior caso, do comeco da ficha.
	///   * MARCADA E NUNCA COMECADA (o `Disparou` sem fase, que so um save cortado deixa): volta a esperar o marco, e dispara do comeco.
	///   * ADORMECIDA COM O REQUISITO CUMPRIDO: o jogo de antes so conferia o marco nos ONLINE. A auditoria procura no DISCO quem ja passou
	///     dele (vivo) e registra (`EstadoDoElo.MarcoBatidoPor`); o <see cref="ConferirMarcos"/> a dispara na vez dela.
	/// =================================================================================================
	/// </summary>
	private void AuditarSagasNoBoot()
	{
		if (SemAuditoriaDeTeste) return;
		bool mudou = false;
		List<(string Nome, string Raca, double Bp)>? doDisco = null;
		foreach (EloDaSaga elo in _cadeia)
		{
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est == null) continue;

			if (est.Disparou && est.Fase == FaseDaSaga.Adormecida)
			{
				est.Disparou = false;
				est.Chefes.Clear();
				mudou = true;
				GD.PushWarning($"[server] sagas: '{elo.Id}' estava marcada como disparada sem ter comecado -- volta a esperar o marco, do comeco");
			}

			// (2026-10-26) O REGISTRO DE UM MARCO QUE SUBIU NAO VALE. O dono passou o Cell de 5M pra 20M (*"Faça com q a saga cell/androides
			// comece quando o bp seja 20m e nao 5m"*), e um save de antes pode ter anotado quem bateu os 5M enquanto a cadeia esperava a vez
			// dela: sem estas linhas a saga dispararia pelo REGISTRO, com um BP que ja nao e o marco. Apagado, quem estiver acima do marco de
			// agora e procurado de novo no disco, logo abaixo.
			// (2026-12-08, o pedido 325) O REGISTRO DE ANTES DO PEDIDO NAO VALE: ele contava o BP inteiro, e o nascido grande (o Lendario,
			// o Golden Apple) batia o marco no parto. Apagado UMA vez, quem ganhou o marco e procurado de novo no disco, logo abaixo.
			if (!est.Disparou && est.MarcoBatidoPor.Length > 0 && !est.MarcoPeloGanho)
			{
				GD.Print($"[server] sagas: o registro do marco de '{elo.Id}' ({est.MarcoBatidoPor}) e de antes do marco pelo BP ganho -- nao "
						 + "vale mais");
				est.MarcoBatidoPor = "";
				est.MarcoBatidoComBp = 0;
				mudou = true;
			}
			if (!est.Disparou && est.MarcoBatidoPor.Length > 0 && est.MarcoBatidoComBp < elo.GatilhoBp && !RegistroVelhoValeDeTeste)
			{
				GD.Print($"[server] sagas: o registro do marco de '{elo.Id}' ({est.MarcoBatidoPor}, BP {est.MarcoBatidoComBp:N0}) e de antes "
					   + $"de o marco subir pra {elo.GatilhoBp:N0} -- nao vale mais");
				est.MarcoBatidoPor = "";
				est.MarcoBatidoComBp = 0;
				mudou = true;
			}

			if (est.Disparou || est.MarcoBatidoPor.Length > 0) continue;
			// (2026-11-01, o pedido 210) O MARCO DE QUEM ESTA NO PLANETA nao se acha no disco: quem saiu do jogo nao esta la agora.
			if (elo.GatilhoNoPlaneta) continue;
			doDisco ??= QuemEstaNoDisco();
			foreach ((string nome, string raca, double bp) in doDisco)
			{
				if (bp < elo.GatilhoBp || !RacaContaProMarco(raca, elo.GatilhoRaca)) continue;
				est.MarcoBatidoPor = nome;
				est.MarcoBatidoComBp = bp;
				est.MarcoPeloGanho = true;   // (2026-12-08, o pedido 325) o `bp` do disco ja e o ganho
				mudou = true;
				GD.Print($"[server] sagas: o marco de '{elo.Id}' ja tinha sido batido por {nome} (BP ganho {bp:N0}, no disco) -- a saga comeca na vez dela");
				break;
			}
		}
		GD.Print("[server] sagas (auditoria do boot): " + string.Join(", ", _sagas.Elos.Select(e =>
			$"{e.Id}={e.Fase}" + (!e.Disparou && e.MarcoBatidoPor.Length > 0 ? $" (marco batido por {e.MarcoBatidoPor})" : ""))));
		if (mudou) SalvarSagas();
	}

	/// <summary>
	/// (2026-10-18) OS PERSONAGENS GRAVADOS -- nome, raca e BP BASE -- de toda conta do servidor. Os MORTOS ficam de fora (o marco e de quem
	/// esta vivo, como no <see cref="ConferirMarcos"/>), e as contas de bancada tambem: o save de um servidor de verdade pode ter sobra de
	/// bancada antiga, e um "bancada_x" de BP inventado nao pode disparar a saga de ninguem. Lido pela auditoria do boot e (2026-12-09, o
	/// pedido 352) pelo reset de saga do admin, uma vez por clique, que deixa de fora quem esta no jogo agora (`semQuemEstaNoJogo`): o corpo
	/// dele ja foi perguntado, e a copia do disco e a do ultimo salvamento -- pode ter o BP do bug que o admin acabou de tirar.
	/// </summary>
	private List<(string Nome, string Raca, double Bp)> QuemEstaNoDisco(bool semQuemEstaNoJogo = false)
	{
		var l = new List<(string, string, double)>();
		if (_store == null) return l;
		foreach (AccountSave a in _store.Todas())
		{
			if (!DiscoComAsBancadasDeTeste && a.Conta.StartsWith("bancada", StringComparison.OrdinalIgnoreCase)) continue;
			// (2026-12-09, o pedido 352) A CONTA BANIDA NAO CONTA: o admin bane quem abusou do bug, e a copia gravada dele, ainda acima do marco,
			// traria a saga de volta -- no reset e a cada subida do servidor.
			if (a.Banida) continue;
			for (int vaga = 0; vaga < a.Slots.Length; vaga++)
			{
				if (a.Slots[vaga] is not { Ficha.dead: false } s) continue;
				if (semQuemEstaNoJogo && !DiscoContaQuemEstaNoJogoDeTeste && EstaNoJogo(a.Conta, vaga)) continue;   // (o pedido 352)
				l.Add((s.Nome, s.Raca, BpGanhoProMarco(s.Ficha, s.Raca)));   // (o pedido 325) o ganho
			}
		}
		return l;
	}

	/// <summary>(2026-12-09, o pedido 352) Esta vaga desta conta tem corpo no mundo agora? Entao a ficha de verdade e a do corpo.</summary>
	private bool EstaNoJogo(string conta, int vaga) =>
		_players.Values.Any(p => p.Slot == vaga && string.Equals(p.Conta, conta, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// (2026-12-09, o pedido 352) O PRIMEIRO PERSONAGEM GRAVADO -- de quem esta fora do jogo agora -- que passa do marco deste elo, pelo BP
	/// GANHO e pela raca, como a auditoria do boot o procura. Nulo = ninguem. O elo contado num planeta (`GatilhoNoPlaneta`) nao se acha no
	/// disco: quem saiu do jogo nao esta la agora (a regra do boot). Quem pergunta e o reset de saga do admin; a lista do disco e lida no
	/// maximo uma vez por clique (`doDisco`).
	/// </summary>
	private (string Nome, double Bp)? QuemBateOMarcoNoDisco(EloDaSaga elo, ref List<(string Nome, string Raca, double Bp)>? doDisco)
	{
		if (elo.GatilhoNoPlaneta) return null;
		doDisco ??= QuemEstaNoDisco(semQuemEstaNoJogo: true);
		foreach ((string nome, string raca, double bp) in doDisco)
			if (bp >= elo.GatilhoBp && RacaContaProMarco(raca, elo.GatilhoRaca)) return (nome, bp);
		return null;
	}

	/// <summary>
	/// (2026-12-09, o pedido 352) O REGISTRO DE QUEM BATEU O MARCO DESTE ELO AINDA VALE? So se quem o tem continua acima do marco AGORA. No
	/// jogo, pelo corpo -- em qualquer lugar: o registro do elo contado num planeta foi escrito la (o Freeza de Namek que o heroi trouxe da
	/// Terra continua dele em Namek). Fora do jogo, pela copia gravada, como a auditoria do boot a le (`QuemEstaNoDisco`): o personagem
	/// apagado, o que morreu fora do jogo e o de conta banida nao se acham, e o registro deles cai. A raca nao se pergunta de novo: foi
	/// conferida quando o registro foi escrito.
	/// </summary>
	private bool RegistroAindaVale(EloDaSaga elo, EstadoDoElo est, ref List<(string Nome, string Raca, double Bp)>? doDisco)
	{
		string nome = est.MarcoBatidoPor;
		List<ServerPlayer> corpos = [.. _players.Values.Where(p => EhJogador(p) && p.Name == nome)];
		if (corpos.Count > 0) return corpos.Exists(p => BpGanhoProMarco(p.Ficha, p.Race) >= elo.GatilhoBp);
		doDisco ??= QuemEstaNoDisco(semQuemEstaNoJogo: true);
		return doDisco.Exists(d => d.Nome == nome && d.Bp >= elo.GatilhoBp);
	}

	/// <summary>DEFEITO INJETADO (`--chefesteste`): o boot nao audita as sagas -- o jogo de antes. Lido pela <see cref="AuditarSagasNoBoot"/>. Falso em jogo, sempre.</summary>
	internal static bool SemAuditoriaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`, 2026-10-26): o registro de um marco abaixo do marco de agora continua valendo -- o jogo de antes do
	/// Cell subir pra 20M. Lido pela <see cref="AuditarSagasNoBoot"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool RegistroVelhoValeDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`): quem volta do alem fica com o `RessurgeEm` do relogio de antes do reinicio -- o jogo de antes. Lido
	/// pelo <see cref="RetomarSagas"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool RessurgeNoRelogioVelhoDeTeste;

	/// <summary>
	/// (`--chefesteste`) A auditoria do boot ENXERGA as contas de bancada -- e a unica forma de a bancada plantar um personagem no disco sem
	/// tocar no save de ninguem. Falso em jogo, sempre.
	/// </summary>
	internal static bool DiscoComAsBancadasDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`, familia R, 2026-12-09, o pedido 352): o reset de saga do admin le no disco tambem quem esta no jogo --
	/// a copia do ultimo salvamento, que pode ter o BP que o admin acabou de tirar. Lido pelo <see cref="QuemEstaNoDisco"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool DiscoContaQuemEstaNoJogoDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`): a forma nova do chefe so vai pro disco no proximo evento da cadeia -- o jogo de antes. Lido pelo
	/// <see cref="MonitorarChefe"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool DegrauSoNoProximoEventoDeTeste;

	// =====================================================================
	// O MONITOR
	// =====================================================================
	private void MonitorarElos()
	{
		foreach (EloDaSaga elo in _cadeia)
		{
			EstadoDoElo? est = _sagas.Do(elo.Id);
			if (est is not { Fase: FaseDaSaga.EmCurso }) continue;

			foreach (EstadoDoChefe ec in est.Chefes.ToList())
			{
				switch (ec.Fase)
				{
					case FaseDoChefe.NoMundo: MonitorarChefe(elo, est, ec); break;

					// VOLTANDO DO ALEM (o Cell morto na forma perfeita). O relogio e o do MUNDO (`dt`
					// acumulado) e nao o de parede, pela mesma razao do passeio do habitante: o de
					// parede nao e controlavel por bancada nenhuma.
					case FaseDoChefe.Derrotado when ec.RessurgeEm > 0 && _relogioDoMundo >= ec.RessurgeEm:
						ec.RessurgeEm = 0;
						ec.Fase = FaseDoChefe.ACaminho;
						NascerChefeDaSaga(elo, est, ec, ComoChegou.Ressurgindo);
						SalvarSagas();
						break;
				}
			}

			// O ELO ACABA quando nao ha mais nada dele pra acontecer: ninguem no mundo, ninguem a
			// caminho e ninguem voltando. Um chefe `Derrotado` com `RessurgeEm` ainda armado NAO fecha
			// o elo -- e a diferenca entre "o Cell morreu" e "a Terra esta livre dele".
			bool pendente = est.Chefes.Exists(c =>
				c.Fase is FaseDoChefe.NoMundo or FaseDoChefe.ACaminho || c.RessurgeEm > 0);

			if (!pendente && est.Fase == FaseDaSaga.EmCurso)
			{
				est.Fase = FaseDaSaga.Vencida;
				if (elo.Id == Namek429) MarcarRevanche429(est);
				if (elo.AnuncioDaVitoria.Length > 0) AnunciarNoMundo(elo.AnuncioDaVitoria);
				GD.Print($"[server] SAGA '{elo.Id}' VENCIDA -- o elo seguinte esta destravado");
				SalvarSagas();
			}
		}
	}

	private void MonitorarChefe(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec)
	{
		// ============================ O CORPO SUMIU SEM AVISO DE MORTE ============================
		// Limpeza externa, admin, um `RemoverNpc` de outro caminho. O original trata isso como VITORIA
		// (`if(!boss1) s1_state = 3`, BossEvents.dm:554) e o comentario diz por que: o contrario e a
		// saga travada para sempre, e com ela a cadeia inteira.
		// ====================================================================================
		if (!_players.TryGetValue(ec.Corpo, out ServerPlayer? corpo) || corpo.Papel == null)
		{
			// (2026-12-17, o pedido 422) Perder o corpo de uma arena nao ganha a luta nem libera o proximo.
			if (elo.Id == "boo" && ec.Molde is "pui_pui" or "yakon")
			{
				EsperarNaNave422(ec);
				SalvarSagas();
				EncerrarDuelo422();
				return;
			}
			ec.Fase = FaseDoChefe.Derrotado;
			ec.Corpo = 0;
			SalvarSagas();
			return;
		}

		// O DEGRAU DA FICHA E DO PAPEL; aqui so se COPIA pro save. Escrever nos dois lados faria o
		// `TickDoRoteiro` e este monitor discordarem no primeiro degrau que um deles perdesse.
		//
		// (2026-10-18) E A COPIA VAI PRO DISCO NA HORA. Antes ela so era gravada no proximo evento da cadeia (a virada do dia, uma morte, uma
		// absorcao), e o fechamento do servidor nao gravava as sagas: o Freeza que se transformava e via o servidor fechar voltava na forma de
		// antes. O dono: *"ele deveria voltar na forma q ele estava (isso pra todos os chefes n so o freeza)"*.
		bool mudouDeForma = ec.Degrau != corpo.Papel.Estagio;
		ec.Degrau = corpo.Papel.Estagio;
		if (mudouDeForma && !DegrauSoNoProximoEventoDeTeste) SalvarSagas();

		if (elo.Id == "boo" && ec.Molde == "pui_pui" && Arenas422.Eh(corpo.Zone) && VenceuODuelo422(corpo))
		{
			VitoriaDoDuelo422(elo, est, ec, corpo);
			return;
		}
		if (corpo.Ficha.dead) { MorreuOChefe(elo, est, ec, corpo); return; }

		// (2026-10-19) O CELL QUE CHEGOU NA FORMA DO TORNEIO anuncia o torneio e sai do mundo -- ver `GameServer.TorneioDoCell.cs`.
		if (IrProTorneioDoCell(elo, ec, corpo)) return;

		// APANHOU = FOI ENFRENTADO. E o `if(!s1_engaged && boss1.target)` do original com o sinal que
		// este port ja tem: `UltimoAgressor` + `RancorAte` sao o funil unico de "alguem bateu em mim"
		// (ver `MarcarAgressao`). Usar "tem alvo" exigiria expor o alvo da IA, que hoje e uma variavel
		// local do tique -- e um campo novo so pra isto seria uma segunda verdade sobre a mesma coisa.
		//
		// ============================ ENFRENTADO **POR GENTE**, e o preco disto era o planeta ============================
		// `MarcarAgressao` aceita QUALQUER agressor -- cidadao, chefe, Oozaru, boneco. E `Engajou`
		// escolhe o prazo do ultimato: pra `freeza_vegeta` sao 6 minutos em vez de 18. A sequencia,
		// sem jogador nenhum: Freeza pousa em Vegeta (40 cidadaos), bate num deles, o cidadao revida,
		// `Engajou` sobe -- e o primeiro jogador que logar cai numa janela de 6 minutos que ele nao
		// abriu, contra um Freeza ja engajado com o povo. Se ele nao chegar a tempo, Vegeta explode:
		// e o "explodiu sozinho" com outro nome. No original o alvo do chefe so pode ser um `client`
		// (`NPCAI.dm:439`, *"AI nao ataca AI"*), entao la a pergunta nem existe.
		// ==========================================================================================================
		if (!ec.Engajou && _players.TryGetValue(corpo.UltimoAgressor, out ServerPlayer? quemBateu)
			&& EhJogador(quemBateu) && NowMs() < corpo.RancorAte)
		{
			ec.Engajou = true;
			if (elo.DestroiPlaneta)
			{
				ec.UltimatoEm = _relogioDoMundo + elo.MinutosDeLuta * 60;
				// (2026-10-29, o pedido 167) com o prazo esperando um degrau, os minutos ainda nao correm -- e a frase nao os promete
				MoldeDeNpc? moldeDaBriga = _moldes?.Get(ec.Molde);
				AnunciarNoMundo(PrazoAindaNaoCorre(elo, ec, moldeDaBriga)
					? $"A batalha contra {corpo.Name} começou em {NomeDoPlaneta(elo.Planeta)}! Derrotem-no antes que ele chegue à "
					  + $"{NomeDoDegrauDoPrazo(elo, moldeDaBriga)}."
					: $"A batalha contra {corpo.Name} começou em {NomeDoPlaneta(elo.Planeta)}! "
					  + $"Derrotem-no antes que ele perca a paciência (~{elo.MinutosDeLuta:0} min).");
			}
		}

		AbsorverCompanheiroCaido(elo, est, ec, corpo);
		if (elo.DestroiPlaneta) CorrerOUltimato(elo, est, ec, corpo);
	}

	// =====================================================================
	// A ABSORCAO (o Cell)
	// =====================================================================
	/// <summary>
	/// ============================ ENCOSTAR NUM COMPANHEIRO CAIDO SOBE UM DEGRAU ============================
	/// E o `cell_absorb_contact` (BossEvents.dm:680): o Cell alcanca um androide NOCAUTEADO -- por ele
	/// ou por um jogador -- e evolui NO LOCAL, na frente de todo mundo.
	///
	/// **NAO E UMA SEGUNDA MECANICA DE TRANSFORMACAO.** Ela chama o MESMO `AvancarEstagio` que o dano
	/// dispara: a ficha pronta do Cell e a mesma lista de degraus do Freeza, so que movida por um
	/// evento em vez de por um limiar de membro. Fosse um caminho proprio, a cura, o reancoramento do
	/// gatilho e o pino do BP precisariam ser escritos de novo -- e um deles ficaria de fora.
	///
	/// O CAMINHO ATE A VITIMA E O `bev_prey`: a caca normal pula quem esta no chao (e tem que pular),
	/// entao sem o alvo imposto o Cell nunca chegaria perto. Ver `PapelDeNpc.PresaDoRoteiro`.
	/// ====================================================================================================
	///
	/// FICA DE FORA a fuga da tela (`cell_absorb`, :710): o Cell ferido que some do mundo e volta dias
	/// depois ja evoluido. E um SEGUNDO caminho pro mesmo resultado, e o que ele acrescenta -- o susto
	/// do desaparecimento -- nao paga o estado a mais. O Cell ferido aqui luta ate o fim no degrau em
	/// que esta, que e o que o proprio original faz quando nao ha androide vivo pra absorver.
	///
	/// (2026-10-20) E ELE CACA OS ANDROIDES -- o dono: *"faça ele atacar os androides como prioridade maxima dele"*. Sem androide caido, o
	/// alvo imposto e o androide DE PE mais perto, na mesma zona: ele larga a luta com o jogador e vai bater nele. O golpe do chefe de saga e
	/// letal, mas o androide que ele caca nao morre pelas maos dele (`NegarAMorteDoAndroideDoCell`): cai, e e absorvido aqui. DIVERGENCIA
	/// DECLARADA: no DM o Cell so absorve o androide que outro derrubou (*"AI nao ataca AI"*).
	/// </summary>
	private void AbsorverCompanheiroCaido(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec, ServerPlayer corpo)
	{
		ChefeDaSaga? ficha = Array.Find(elo.Chefes, c => c.Molde == ec.Molde);
		if (ficha is not { Absorve: true } || corpo.Papel == null) return;
		// (2026-10-20) NO TORNEIO DO CELL QUEM MANDA NO ALVO DELE E O JUIZ -- o desafiante do x1 (`ComecarALutaDoCell`). Este monitor, uma vez
		// por segundo, apagava esse alvo, e o Cell do x1 ia atras de quem estivesse mais perto -- ate de quem assiste.
		if (ec.NoTorneio && !AbsorcaoMexeNoTorneioDeTeste) return;
		// (2026-10-20) ...e na cena da propria transformacao ele nao absorve ninguem: ali ele nao age (`ChefeParadoNaCena`) -- sem isto, com os dois
		// androides caidos perto, ele engoliria o segundo no meio da cena do primeiro
		if (corpo.Ficha.KO || ChefeParadoNaCena(corpo) || corpo.Papel.Proximo == null) return;   // caido nao absorve; no ultimo degrau nao ha pra onde subir

		// A VITIMA: outro chefe DESTE elo, no mundo, nocauteado e na mesma zona. (2026-10-20) E, sem nenhum caido, o DE PE mais perto: a caca.
		EstadoDoChefe? presa = null;
		ServerPlayer? corpoDaPresa = null, deEmPe = null;
		float perto = float.MaxValue;
		foreach (EstadoDoChefe outro in est.Chefes)
		{
			if (outro == ec || outro.Fase != FaseDoChefe.NoMundo) continue;
			if (!_players.TryGetValue(outro.Corpo, out ServerPlayer? c2)) continue;
			if (c2.Ficha.dead || c2.Zone.Hash != corpo.Zone.Hash) continue;
			if (c2.Ficha.KO) { presa = outro; corpoDaPresa = c2; break; }
			float d2 = (c2.Pos - corpo.Pos).LengthSquared;
			if (d2 < perto) { perto = d2; deEmPe = c2; }
		}

		// (2026-10-20) A CACA: sem caido, o alvo imposto e o androide de pe -- o mesmo canal do `bev_prey`, entao ele larga o jogador e vai nele
		if (presa == null || corpoDaPresa == null)
		{
			corpo.Papel.PresaDoRoteiro = deEmPe != null && !CellNaoCacaOsAndroidesDeTeste ? deEmPe.Id : 0;
			return;
		}

		// PRIORIDADE ABSOLUTA: larga a luta atual e vai. O canal e o mesmo que o `PresaDoNpc` consulta.
		corpo.Papel.PresaDoRoteiro = corpoDaPresa.Id;

		// UM TILE E MEIO -- o `get_dist(cell, koed) <= 1` do original, em pixels. Folga de meio tile
		// porque aqui a posicao e continua e nao uma grade: exigir a distancia exata de um tile faria
		// o Cell orbitar a vitima sem nunca "encostar".
		const float Contato = 48f;
		float aoCaido = (corpoDaPresa.Pos - corpo.Pos).LengthSquared;
		// (2026-10-20) O BOTE: perto do caido (ate `TilesDoBote`), ele avanca sobre ele e o absorve ja. A caca de verdade (o robo da rodada g6)
		// mostrou o Cell derrubando os androides de longe, com o raio, e nunca encostando: cada golpe que mataria o caido so o mantinha no chao, e
		// a absorcao nao vinha. Longe, ele segue indo atras (o alvo imposto, acima).
		bool bote = !CellSemBoteDeTeste && aoCaido <= TilesDoBote * TilesDoBote * ZoneCollision.TileSize * ZoneCollision.TileSize;
		if (aoCaido > Contato * Contato && !bote) return;
		if (aoCaido > Contato * Contato) Transportar(corpo, corpoDaPresa.Zone, corpoDaPresa.Pos + new Vec2(ZoneCollision.TileSize, 0));

		string nome = corpoDaPresa.Name;
		presa.Fase = FaseDoChefe.Consumido;
		presa.Corpo = 0;
		RemoverNpc(corpoDaPresa);

		corpo.Papel.PresaDoRoteiro = 0;
		AvancarEstagio(corpo);
		ec.Degrau = corpo.Papel.Estagio;

		AnunciarNoMundo($"{corpo.Name.ToUpperInvariant()} ABSORVEU {nome.ToUpperInvariant()}!! "
					  + $"Um poder muito maior emana dele. (Forma {corpo.Papel.Estagio + 1})");
		GD.Print($"[server] SAGA '{elo.Id}': {corpo.Name} absorveu {nome} -> degrau "
			   + $"{corpo.Papel.Estagio + 1} | BP {corpo.Ficha.BP:N0}");
		SalvarSagas();
	}

	/// <summary>DEFEITO INJETADO (`--torneiocellteste`, familia M): o Cell nao caca os androides de pe -- so vai no que outro derrubou (o jogo de antes).</summary>
	internal static bool CellNaoCacaOsAndroidesDeTeste;

	/// <summary>DEFEITO INJETADO (`--torneiocellteste`, familia M): o golpe do Cell que mataria o androide cacado mata (`NegarAMorteDoAndroideDoCell`).</summary>
	internal static bool CellMataOAndroideDeTeste;

	/// <summary>DEFEITO INJETADO (`--torneiocellteste`, familia D): a absorcao mexe no alvo do Cell do torneio -- o monitor apaga o desafiante do x1.</summary>
	internal static bool AbsorcaoMexeNoTorneioDeTeste;

	/// <summary>DEFEITO INJETADO (`--torneiocellteste`, familia M): sem o bote -- o Cell so absorve o caido encostando (o jogo da rodada g6).</summary>
	internal static bool CellSemBoteDeTeste;

	/// <summary>Ate quantos tiles do androide caido o Cell da o bote (avanca e absorve). O arranque de todo corpo vai ate quinze; este e o do Cell.</summary>
	private const int TilesDoBote = 10;

	/// <summary>Quanto tempo o androide que o Cell derrubou fica no chao: folga pro monitor (uma vez por segundo) ver o Cell encostado.</summary>
	private const double SegundosDoAndroideNoChao = 60;

	/// <summary>
	/// (2026-10-20) O ANDROIDE QUE O CELL CACA NAO MORRE PELAS MAOS DELE: o golpe que o mataria o deixa CAIDO, por um fio -- a caca e pra
	/// absorver (`AbsorverCompanheiroCaido`), e o golpe do chefe de saga e letal (e o letal finaliza quem cai, `Cerebro.Finaliza`). Pendurado no
	/// `NegarMorte`, pelo `NegarMorteDoChefe`. Quem mata o androide continua sendo qualquer outro: o jogador, o admin.
	/// </summary>
	private bool NegarAMorteDoAndroideDoCell(ServerPlayer npc)
	{
		if (CellMataOAndroideDeTeste || npc.Papel == null || !_players.TryGetValue(npc.UltimoAgressor, out ServerPlayer? cell)
			|| cell.Papel?.Proximo == null || cell.Ficha.dead) return false;
		foreach (EloDaSaga elo in _cadeia)
		{
			if (_sagas.Do(elo.Id) is not { Fase: FaseDaSaga.EmCurso } est) continue;
			EstadoDoChefe? doCell = est.Chefes.Find(c => c.Corpo == cell.Id && c.Fase == FaseDoChefe.NoMundo && !c.NoTorneio);
			if (doCell == null || Array.Find(elo.Chefes, c => c.Molde == doCell.Molde) is not { Absorve: true }) continue;
			if (!est.Chefes.Exists(c => c.Corpo == npc.Id && c.Fase == FaseDoChefe.NoMundo)) return false;
			// CAIDO, POR UM FIO: o membro vital arrancado volta, cada nucleo fica com o minimo de vida -- e ele cai
			foreach (Jandirus.Core.Combat.BodyPart p in npc.Combate.Corpo.Partes
						 .Where(q => q.Decepado && q.Papel == Jandirus.Core.Combat.Vitalidade.Nucleo).ToList())
				npc.Combate.Corpo.Regenerar(p);
			foreach (Jandirus.Core.Combat.BodyPart p in npc.Combate.Corpo.Partes)
				if (!p.Decepado && p.Papel == Jandirus.Core.Combat.Vitalidade.Nucleo && p.Vida < p.VidaMax * 0.05) p.Vida = p.VidaMax * 0.05;
			npc.Combate.SincronizarVida();
			npc.Combate.Nocautear(SegundosDoAndroideNoChao);
			GD.Print($"[server] SAGA '{elo.Id}': o golpe de {cell.Name} que mataria {npc.Name} o derrubou -- pra ser absorvido");
			return true;
		}
		return false;
	}

	// =====================================================================
	// O CHEFE DA CADEIA COM FORMA POR VIR NAO SE ABSORVE (dono, 2026-11-13, os pedidos 232j e 232k)
	// =====================================================================
	/// <summary>
	/// Perguntado se a absorcao do Boo da saga antes do Kid Boo devia ser recusada, o dono: *"Sim, recusar"* (232j); perguntado se a recusa
	/// devia valer pro Freeza de Namek e pro Cell antes da ultima forma: *"Sim, estender"* (232k). A absorcao do Majin (`DevorarPeloMajin`) e a
	/// execucao do bio-androide (`ConsumirPelaExecucao`) matam pela porta que PULA o seguro (`Morrer(ignorarSeguro: true)`, o `buudead` do DM:
	/// consumido ate a ultima celula) -- e o seguro e justamente o <see cref="NegarMorteDoChefe"/>: o Boo que se divide e vira o Kid, o Freeza
	/// que se transforma em vez de morrer antes da hora (o dono, 2026-10-18). Nocauteado (o Boo, em pedacos) e absorvido, o chefe morria de
	/// verdade, o corpo saia do mundo sem cadaver, e a cadeia fechava o elo como vencido ali -- sem as formas seguintes, e no Cell sem a volta
	/// do Perfeito.
	///
	/// A REGRA E DO DADO: o chefe que a CADEIA pos no mundo (o corpo de saga registrado num elo em curso) e que ainda tem um degrau por vir na
	/// ficha (<see cref="PapelDeNpc.Proximo"/>). Hoje sao tres: o Boo (gordo e super), o Freeza de Namek (as quatro primeiras formas) e o Cell
	/// (ate o Perfeito). Quem pergunta sao os dois verbos (`AbsorverMajin`, `AbsorverBio`), NO CRIVO DO ALVO: o chefe fica de fora como a copia
	/// do Split Form (o verbo absorve outro caido que esteja ao lado), e quem tinha ele ali sem mais ninguem pra absorver ouve a recusa dele
	/// (<see cref="RecusaDaAbsorcaoDe"/>).
	///
	/// NA ULTIMA FORMA ELE SE ABSORVE, e a saga acaba nele -- pelo ramo do corpo que SUMIU (<see cref="MonitorarChefe"/>): o absorvido sai do
	/// mundo no fim do tique de combate, antes de a cadeia olhar pra ele, e o elo fecha com a frase da vitoria, sem a fala da queda e sem o
	/// heroi (e assim com todo chefe absorvido). O chefe de um degrau so (o Raditz, os capangas) e o corpo de saga que NAO e da cadeia (o que
	/// volta no Inferno, o vilao solto, a lembranca da mente) continuam se absorvendo: a regra e da cadeia, e nao do molde nem do corpo de saga.
	/// </summary>
	private bool ChefeQueNaoSeAbsorve(ServerPlayer o)
	{
		if (EhOBrolyDeVampa(o) && o.Papel!.Proximo != null) return true;   // (2026-12-15, o pedido 394) a absorcao nao pula as fases
		if (o.Papel is not { DaSaga: true, Proximo: not null }) return false;
		foreach (EloDaSaga elo in _cadeia)
			if (_sagas.Do(elo.Id) is { Fase: FaseDaSaga.EmCurso } est && est.Chefes.Exists(c => c.Corpo == o.Id && c.Fase == FaseDoChefe.NoMundo))
				return true;
		return false;
	}

	/// <summary>
	/// O que ouve quem so tinha este chefe pra absorver: o Boo tem a frase dele (a carne que se refaz); os outros, a de todo chefe com forma
	/// por vir, com o nome dele na tela.
	/// </summary>
	private string RecusaDaAbsorcaoDe(ServerPlayer chefe) =>
		EhCorpoDoBoo(chefe) ? SagaDoBuu.RecusaDaAbsorcao : string.Format(Sagas.RecusaDaAbsorcaoDoChefe, NomeVisivel(chefe));

	// =====================================================================
	// A MORTE DE UM CHEFE
	// =====================================================================
	private void MorreuOChefe(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec, ServerPlayer corpo)
	{
		ec.Fase = FaseDoChefe.Derrotado;
		ec.Carregando = false;
		ec.UltimatoEm = 0;
		ec.Corpo = 0;

		ChefeDaSaga? ficha = Array.Find(elo.Chefes, c => c.Molde == ec.Molde);
		MoldeDeNpc? molde = _moldes?.Get(ec.Molde);

		// ============================ MORRER NESTE DEGRAU NAO E MORRER ============================
		// O Cell morto na forma perfeita volta Super Perfeito um minuto depois (BossEvents.dm:760). O
		// campo e 1-based porque e assim que o dono conta degrau no `npcs.json`; `ec.Degrau` e 0-based.
		// A conferencia do degrau seguinte existir e obrigatoria: sem ela um dado errado marcaria o
		// chefe pra voltar num degrau que nao existe e o elo nunca fecharia.
		// (2026-10-19) ...MENOS O CELL QUE PERDEU O KAMEHAMEHA NUMA DISPUTA DE KI: essa morte e a do anime, de vez (`KamehamehaDoCellPerdeu`).
		// =====================================================================================
		if (!MorreuSemVolta(corpo.Id) && ficha is { RessurgeNoDegrau: > 0 } && molde != null
			&& ec.Degrau + 1 == ficha.RessurgeNoDegrau
			&& ec.Degrau + 1 < molde.Estagios.Length)
		{
			ec.Degrau++;
			ec.RessurgeEm = _relogioDoMundo + ficha.RessurgeEmSegundos;
			// (2026-10-28) E QUEM O MATOU AQUI fica anotado: ele volta ao lado dessa pessoa, pela Transmissao (o pedido 147) -- ver
			// `ChegarAoLadoDoMatador`. So jogador: quem morre de queda ou pelas maos de outro NPC volta no lugar de sempre.
			if (_players.TryGetValue(corpo.UltimoAgressor, out ServerPlayer? matador) && EhJogador(matador)) _matadorDoDegrau[ec] = matador;
			else _matadorDoDegrau.Remove(ec);
			AnunciarNoMundo($"{corpo.Name} foi morto... mas algo está errado. "
						  + "Uma única célula sobreviveu à explosão...");
			GD.Print($"[server] SAGA '{elo.Id}': {corpo.Name} caiu no degrau {ec.Degrau} e volta em "
				   + $"{ficha.RessurgeEmSegundos:0}s no degrau {ec.Degrau + 1}");
			SalvarSagas();
			return;
		}

		if (ficha is { AnuncioDaQueda.Length: > 0 }) AnunciarNoMundo(ficha.AnuncioDaQueda);
		// (2026-11-01, o pedido 210) ...e quem so observava este chefe (o Vegeta, o Nappa) entra na luta agora -- ver `GameServer.SagaSaiyajin.cs`
		AcordarOsQueObservavam(est, ec.Molde);

		// (2026-11-01, o pedido 214) quem foi PLANTADO (os Saibamen do Nappa) paga so a reputacao dele -- ver `PagarOHeroi`
		PagarOHeroi(elo, ec, corpo, ficha?.Recompensa ?? Reputacao.HeroiPorChefe, soAFama: ficha is { PlantadoPor.Length: > 0 });
		SalvarSagas();
		// (2026-12-17, o pedido 422) So o elo global retorna o grupo. O replay e um combate separado.
		if (elo.Id == "boo" && (ec.Molde is "pui_pui" or "yakon") && Arenas422.Eh(corpo.Zone)) EncerrarDuelo422();
	}

	/// <summary>
	/// ============================ QUEM DERRUBOU O CHEFE VIRA HEROI DO POVO ============================
	/// A recompensa da cadeia inteira: **reputacao de heroi, +100** (`BEV_HERO_REP`, BossEvents.dm:92;
	/// o androide vale 50 pelo `BEV_HERO_REP_ANDROID`, e por isso o numero e do DADO e nao daqui).
	///
	/// O MATADOR E O `UltimoAgressor`, que e o funil unico de agressao deste port (`MarcarAgressao`).
	/// O original faz a mesma pergunta pelo `lastDamager` e tem um plano B -- o jogador em combate mais
	/// perto (`bev_resolve_killer`, :245) -- pra o caso de o golpe final ter vindo por um caminho que
	/// nao registra autor. Aqui esse plano B seria remendo: o caminho que nao registra autor e defeito, e o
	/// conserto e no funil, nao numa heuristica de proximidade que acertaria a pessoa errada em silencio --
	/// como foi com o dano por PROJETIL de ki, que escrevia o `UltimoAgressor` por fora do funil e passou por ele
	/// (2026-12-10, o pedido 379). O de ARMA continua escrevendo por fora -- (2026-12-11, o pedido 380) o dono
	/// quis so o ki --, e escreve o autor, que e o que se le aqui.
	/// ==============================================================================================
	///
	/// SEM MATADOR, NINGUEM RECEBE -- e o console diz. Um chefe que morre de queda, de sol ou nas maos
	/// de outro NPC nao fez ninguem heroi, e inventar um beneficiario seria pior que nao pagar.
	/// </summary>
	/// <param name="soAFama">
	/// (2026-11-01, o pedido 214) SO A REPUTACAO, CALADO: o Saibaman que o Nappa plantou e semente, e nao vilao -- seis seguidas dariam seis
	/// aclamacoes de heroi no chat, seis noticias e seis vezes o karma de derrubar um chefe. A reputacao pequena da ficha dele fica.
	/// </param>
	private void PagarOHeroi(EloDaSaga elo, EstadoDoChefe ec, ServerPlayer corpo, double quanto, bool soAFama = false)
	{
		if (!_players.TryGetValue(corpo.UltimoAgressor, out ServerPlayer? matador) || !EhJogador(matador))
		{
			GD.Print($"[server] SAGA '{elo.Id}': '{ec.Molde}' caiu sem um matador identificavel "
				   + "-- ninguem ganhou reputacao");
			return;
		}

		SomarReputacao(elo.Planeta, matador, quanto, "chefe-de-saga-derrotado");
		if (soAFama) return;

		// ============================ E A ALMA DELE MUDA, NAO SO A FAMA ============================
		// `gain_boss_kill_karma` (`SkyNPCs.dm:145-147`), que no original pendura no MESMO
		// `bev_hero_credit` de onde sai a reputacao. **E ele e o unico caminho LIMPO de karma no
		// jogo**: sem esta linha, subir karma exigiria assassinar gente de karma negativo -- ou seja,
		// a porta do Eremita Tartaruga ("a escola que forma protetores", karma 25+) so abriria
		// matando. Ver `GameServer.Karma.cs`.
		//
		// O VALOR NAO SEGUE O `quanto` da reputacao (que varia por chefe -- o androide vale metade):
		// o DM paga karma por CHEFE DERRUBADO, um numero so (`KARMA_BOSS_GAIN`), e a distincao existe
		// porque fama e sobre quem eram os mortos e alma e sobre o que voce fez.
		KarmaPorDerrotarChefe(matador);

		AnunciarNoMundo($"{matador.NomeVisto} é aclamado(a) como HERÓI pelo povo de {NomeDoPlaneta(elo.Planeta)}!");
		// (2026-10-31, o pedido 198) ...e o JORNAL GALACTICO conta quem derrotou o vilao de saga -- ver `GameServer.JornalGalactico.cs`.
		string planeta = Arenas422.Eh(corpo.Zone) ? corpo.Zone.Name : elo.Planeta;
		Noticiar(TipoDeNoticia.VilaoDerrotado, $"{matador.NomeVisto} derrotou {corpo.Name} em {NomeDoPlaneta(planeta)} e foi aclamado(a) como herói.");
	}

	// =====================================================================
	// O ULTIMATO E O GANCHO DA DESTRUICAO
	// =====================================================================
	/// <summary>
	/// DEFEITO INJETADO (`--chefesteste`, familia N): o prazo que vence com o chefe CAIDO ergue a esfera assim mesmo -- o jogo de antes de
	/// 2026-10-19. Falso em jogo, sempre.
	/// </summary>
	internal static bool EsferaSobeNoChaoDeTeste;

	/// <summary>
	/// (2026-10-29, o pedido 167) O DEGRAU (contado de 1) a partir do qual o ultimato corre: o do dado (`ultimatoDesdeODegrau`), o ultimo da
	/// ficha pelo dado antigo (`ultimatoSoNoUltimoDegrau`), ou 0 = desde a chegada.
	/// </summary>
	private static int DegrauDoPrazo(EloDaSaga elo, MoldeDeNpc? molde) =>
		elo.UltimatoDesdeODegrau > 0 ? elo.UltimatoDesdeODegrau
		: elo.UltimatoSoNoUltimoDegrau && molde != null ? molde.Estagios.Length
		: 0;

	/// <summary>O chefe ainda nao chegou ao degrau do prazo: os minutos do ultimato nao correm.</summary>
	private static bool PrazoAindaNaoCorre(EloDaSaga elo, EstadoDoChefe ec, MoldeDeNpc? molde) =>
		DegrauDoPrazo(elo, molde) is var d && d > 0 && ec.Degrau + 1 < d;

	/// <summary>O degrau do prazo pras frases, como o dono conta as formas: "forma 4/5".</summary>
	private static string NomeDoDegrauDoPrazo(EloDaSaga elo, MoldeDeNpc? molde) =>
		DegrauDoPrazo(elo, molde) is var d && molde != null && d >= 1 && d <= molde.Estagios.Length ? $"forma {d}/{molde.Estagios.Length}" : "forma final";

	private void CorrerOUltimato(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec, ServerPlayer corpo)
	{
		MoldeDeNpc? molde = _moldes?.Get(ec.Molde);

		// ============================ A SAGA 2 SO ARMA O PRAZO NA FORMA FINAL ============================
		// No original o `s2_deadline` e escrito DENTRO do `freeza_transform`, no ramo da ultima forma
		// (BossEvents.dm:672). Aqui isso e uma linha de dado (`ultimatoSoNoUltimoDegrau`) porque a
		// pergunta "ele esta no ultimo degrau?" a ficha ja responde. (2026-10-29, o pedido 167) E o degrau e do dado: o Freeza de Namek
		// corre o prazo desde a Forma Final (4/5), e nao so na 100% -- ver `DegrauDoPrazo`.
		// ==========================================================================================
		if (PrazoAindaNaoCorre(elo, ec, molde))
		{
			ec.UltimatoEm = 0;
			return;
		}
		if (ec.UltimatoEm <= 0)
		{
			ec.UltimatoEm = _relogioDoMundo + (ec.Engajou ? elo.MinutosDeLuta : elo.MinutosDeOcio) * 60;
			// (2026-10-29, o pedido 167) O PRAZO QUE ESPERAVA UM DEGRAU AVISA QUANDO COMECA: e so daqui que os minutos valem
			if (DegrauDoPrazo(elo, molde) > 0)
				AnunciarNoMundo($"{corpo.Name} chegou à {NomeDoDegrauDoPrazo(elo, molde)}! O planeta {NomeDoPlaneta(elo.Planeta)} será destruído em "
							  + $"~{(ec.Engajou ? elo.MinutosDeLuta : elo.MinutosDeOcio):0} min se ele não for derrotado.");
		}

		// ============================ SERVIDOR VAZIO: O ULTIMATO ESPERA ============================
		// **LITERAL** e pela mesma razao escrita no original: sem ninguem online pra reagir, o planeta
		// "explodiria sozinho" de madrugada (BossEvents.dm:562, :592). Empurrar o prazo (em vez de
		// deixa-lo vencer) e o que faz o evento ser sobre os jogadores e nao sobre o relogio.
		// ====================================================================================
		// "NINGUEM ONLINE" E `EhJogador` E NAO `Peer != null`: os 40 cidadaos de Vegeta nao sao
		// alguem "pra reagir", e o boneco de quem esta meditando tambem nao -- o dono dele ja conta
		// uma vez, pelo proprio corpo.
		if (!_players.Values.Any(p => EhJogador(p) && !p.Ficha.dead))
		{
			// (v0.3.0) SE A SUPERNOVA JA ESTAVA NO AR, ela se desfaz -- e volta inteira quando houver gente pra ve-la.
			if (ec.Carregando)
			{
				ec.Carregando = false;
				AcabarASupernova(corpo);
			}
			ec.UltimatoEm = _relogioDoMundo + (ec.Engajou ? elo.MinutosDeLuta : elo.MinutosDeOcio) * 60;
			return;
		}

		if (_relogioDoMundo < ec.UltimatoEm) return;

		// ============================ (2026-10-19) DERRUBADO ANTES DA ESFERA, O PLANETA FICA ============================
		// O dono: *"freeza quando é derrotado em namek ele explode o planeta de qualquer forma aparentemente, ele se for derrotado antes de usar
		// a deathball pra explodir o planeta, o planeta deveria ser salvo"*. O prazo vencia com o chefe CAIDO -- a janela de finaliza-lo -- e a
		// esfera subia assim mesmo: ela o deixa intocavel (`ComecarASupernova`), entao ninguem mais o finalizava ali no chao, e se ele levantasse
		// antes da queda o planeta explodia. Caido na hora da carga e o mesmo nocaute que interrompe a carga (logo abaixo): a esfera nao sobe, o
		// prazo anda os 2 min do `BEV_PD_RETRY` e a janela continua aberta -- morto nela, o elo fecha vencido e o planeta fica. Vale pras duas
		// sagas que destroem (a Supernova de Vegeta tambem).
		// =========================================================================================================
		if (!ec.Carregando && corpo.Ficha.KO && !EsferaSobeNoChaoDeTeste)
		{
			ec.UltimatoEm = _relogioDoMundo + 120;
			return;
		}

		// ============================ A SUPERNOVA (v0.3.0): A CARGA COM CORPO NA TELA ============================
		// No DM era a carga de 30 s com a bola do `15.dmi` sobre o chefe (`BEV_PD_CHARGE`, BossEvents.dm:29) -- e a JANELA
		// pra nocautea-lo. O dono (2026-10-15): *"ele deveria fazer uma animacao parecida com a da genkidama e carregar a
		// super nova [...] nesse momento ele fica imune aos ataques e joga a esfera na direcao do planeta"*. O chefe ergue o
		// sol (`ComecarASupernova`: parado e intocavel), o prazo vai ate a EXPLOSAO (a carga e a queda de `Core.Npc.Supernova`)
		// e so entao a destruicao comeca (`GanchoDeDestruicao`, que tira o chefe do mundo -- e e isso que a tela le como "o
		// sol bateu no chao").
		// =========================================================================================================
		if (!ec.Carregando)
		{
			ec.Carregando = true;
			ec.UltimatoEm = _relogioDoMundo + Jandirus.Core.Npc.Supernova.SegundosAteAExplosao;
			// (2026-10-17) A ESFERA E DA SAGA: Vegeta ergue a Supernova, Namek a Death Ball (`"ataqueDoUltimato"` do `npcs.json`).
			Jandirus.Core.Npc.AtaqueDoUltimato ataque = elo.AtaqueDoUltimato ?? Jandirus.Core.Npc.AtaqueDoUltimato.Supernova;
			ComecarASupernova(corpo, ataque);
			AnunciarNoMundo(elo.AnuncioDoUltimato.Length > 0
				? elo.AnuncioDoUltimato.Replace("{planeta}", NomeDoPlaneta(elo.Planeta))
				: $"{corpo.Name} ergue uma {(ataque == Jandirus.Core.Npc.AtaqueDoUltimato.DeathBall ? "DEATH BALL" : "SUPERNOVA")} sobre {NomeDoPlaneta(elo.Planeta)}! Nada o atinge enquanto ela cresce...");
			return;
		}

		// UM NOCAUTE QUE O ALCANCE INTERROMPE, e ele tenta de novo em 2 min (`BEV_PD_RETRY`, :30). A Supernova o deixa
		// intocavel, entao golpe nenhum chega aqui -- sobra o verb de admin, e a Supernova se desfaz com ele.
		if (corpo.Ficha.KO || corpo.Ficha.dead)
		{
			ec.Carregando = false;
			ec.UltimatoEm = _relogioDoMundo + 120;
			AcabarASupernova(corpo);
			AnunciarNoMundo($"O ataque de {corpo.Name} foi INTERROMPIDO! "
						  + "Ele foi nocauteado antes de liberar a energia!");
			return;
		}

		GanchoDeDestruicao(elo, est, ec, corpo);
	}

	/// <summary>
	/// ============================ O GANCHO DA DESTRUICAO DE PLANETA -- AGORA ELE MORDE ============================
	/// Este metodo era **inerte de proposito**, e o comentario que estava aqui prometia: *"quando a
	/// destruicao existir, o que muda e o CORPO deste metodo -- nem a cadeia, nem o relogio, nem o
	/// save"*. Foi exatamente isso que aconteceu: a cadeia, o prazo em dias in-game, o ultimato que
	/// espera o servidor encher, os 30 s de janela e o KO que interrompe **nao mudaram uma linha**. (A janela de 30 s
	/// virou a SUPERNOVA na v0.3.0 -- ver `CorrerOUltimato`; este gancho continuou o mesmo.)
	///
	/// O que ele faz agora, na ordem:
	///   1. fecha o elo como **consumado** (o vilao venceu -- o `s1_state = 4` do original), o que
	///      destrava a saga seguinte;
	///   2. marca o planeta como condenado no `sagas.json` (isto ja existia, e continua sendo a
	///      resposta da CADEIA -- a destruicao tem livro proprio);
	///   3. **acende a destruicao de verdade** (`GameServer.Destruicao.ComecarDestruicao`), com o BP
	///      EXPRESSO do chefe como `mexpressedBP`. E o mesmo numero que o `Planet_Destroy` fixa
	///      (`Planets.dm:342`), e ele decide quem sobrevive ao commit cinco minutos depois.
	///
	/// ============================ E O CHEFE SAI **DEPOIS** DE ACENDER ============================
	/// A ordem importa e ja mordeu uma vez: `RemoverNpc(corpo)` tira o corpo de `_players`, e o
	/// commit resolve o algoz pelo `IdDoAlgoz`. Removendo antes, o id ja nao existiria e a explosao
	/// teria dono nulo -- que funciona (o dano entra sem autor), mas seria por acidente. O BP e lido
	/// antes de tudo, pelo mesmo motivo: e um numero, e ele nao pode depender de o corpo ainda estar
	/// no mundo.
	///
	/// **NAO HA PERDA DE RANK** por destruir um planeta -- confirmado no original: nenhuma leitura
	/// de karma ou de cargo no caminho do `DestroyPlanet`.
	/// ======================================================================================
	/// </summary>
	private void GanchoDeDestruicao(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe ec, ServerPlayer corpo)
	{
		est.Condenado = true;
		est.Fase = FaseDaSaga.Consumada;
		ec.Fase = FaseDoChefe.Consumido;
		ec.Carregando = false;
		ec.UltimatoEm = 0;
		ec.Corpo = 0;

		AnunciarNoMundo($"A energia de {corpo.Name} varre {NomeDoPlaneta(elo.Planeta)}... "
					  + "e ninguém pôde impedi-lo.");

		// O `mexpressedBP` (`Planets.dm:342`) e o id do algoz, LIDOS ANTES de o corpo sair de cena.
		double bpDoChefe = corpo.Ficha.expressedBP;
		int idDoChefe = corpo.Id;

		// O PLANETA DA SAGA E UM PRE-FEITO por construcao (`elo.Planeta` e nome de zona do
		// manifesto: Vegeta, Namek, Earth). Nao ha caso procedural aqui.
		// (2026-10-31, o pedido 198g) O CHEFE QUE VENCEU FICA SOLTO (o Freeza de Namek, o Cell, o Boo) -- lido aqui, antes de o corpo sair de
		// cena: o degrau e o BP pinado sao os dele agora. Ver `GameServer.ViloesSoltos.cs`.
		SoltarOVilao(elo, ec, corpo);

		if (!ComecarDestruicao(ZoneKey.Premade(elo.Planeta), bpDoChefe,
							   $"saga '{elo.Id}': {corpo.Name}", idDoChefe))
			GD.PushWarning($"[server] a saga '{elo.Id}' consumou sobre '{elo.Planeta}', mas a "
						 + "destruicao nao pegou (o planeta ja estava condenado ou nao e um planeta)");

		RemoverNpc(corpo);
		SalvarSagas();
	}

	// =====================================================================
	// O ANUNCIO
	// =====================================================================
	/// <summary>
	/// UMA LINHA PRA TODO MUNDO, em qualquer planeta. E o `bev_announce` (BossEvents.dm:102), menos o
	/// letreiro de tela e o trovao -- os dois sao do cliente e nao ha canal pra eles hoje. A licao que
	/// o original registra ali (*"uma linha de chat se afoga no spam de combate"*) continua valendo e
	/// fica anotada: o letreiro e uma divida do lado do cliente, nao uma decisao.
	///
	/// SO QUEM TEM `Peer`. Mandar aviso de saga pros 148 habitantes seriam 148 `Send` no-op por linha.
	/// </summary>
	private void AnunciarNoMundo(string texto)
	{
		if (texto.Length == 0) return;
		foreach (ServerPlayer p in _players.Values) if (p.Peer != null) Avisar(p, texto);
		EscutaDasSagas?.Add(texto);
		GD.Print($"[saga] {texto}{DeQuemFala(texto)}");
	}

	/// <summary>
	/// (2026-12-24, o pedido 484) PRO LOG: o anuncio diz o nome que se ve, e quem administra precisa saber de quem ele e -- " [Goku = Kuririn]" pra cada
	/// corpo tomado, fundido ou disfarcado que a frase cita.
	/// </summary>
	private string DeQuemFala(string texto) =>
		string.Concat(_players.Values.Where(o => EhPessoa(o) && o.NomeVisto.Length > 0 && o.NomeVisto != o.Name && texto.Contains(o.NomeVisto, StringComparison.Ordinal))
			.Select(o => $" [{o.NomeVisto} = {o.Name}]"));
}
