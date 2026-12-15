using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// ============================ A BANCADA DO CADAVER (`--cadaverteste`) ============================
/// *"ao morrer o corpo deve FICAR NO CHAO ate alguem ENTERRAR ele (...) o corpo mesmo morto TEM TODAS
/// AS INTERACOES DE UM CORPO VIVO"* -- o pedido, medido em execucao.
///
/// ============================ O QUE ELA MEDE, E O QUE ELA SE RECUSA A MEDIR ============================
/// **Ela nao mede tabela.** A licao que o arquivo `dbclimax-port-bancada-mede-intencao` deste projeto
/// registra e que uma bancada que confere a INTENCAO fecha verde por cima do defeito -- quatro bugs
/// visuais passaram por quatro mil checagens assim. Entao aqui:
///
///   * nao se pergunta se `Interacoes.DoCadaver()` tem uma linha (isso e a tabela);
///   * nao se chama `DeixarOCadaver` pra provar que ele funciona -- **mata-se o host de verdade** e
///     deixa-se o TIQUE do servidor fazer a triagem, a viagem e o cadaver, como em jogo;
///   * nao se afirma "o cadaver e agarravel" olhando o `CorpoNaFrente`. Prende-se, **roda-se o tique**,
///     e pergunta-se se ele AINDA esta preso -- porque o defeito que este trabalho consertou vivia
///     exatamente ai: o `Prender` funcionava e o tique seguinte desfazia tudo, calado.
///
/// ============================ AS OITO FAMILIAS ============================
///   1. **A VIAGEM NAO QUEBROU** -- o host morre, o prazo vence, ele CHEGA no Outro Mundo com auréola,
///      e o cadaver fica no lugar exato, **sem** auréola. As duas coisas no mesmo teste, porque a
///      pergunta da tarefa era se elas brigavam.
///   2. **NAO VAZA NADA** -- o cadaver nao carrega BP nem vida do morto, e nao esta no `_players`.
///   3. **AGARRAR** -- e o aperto SOBREVIVE ao tique. E a familia que reprova o defeito antigo.
///   4. **CARREGAR** -- altitude e nado herdados de quem carrega, sem campo novo.
///   5. **ARREMESSAR** -- o corpo jogado ANDA. Reprova se o tique do arremesso voltar ao `_players`.
///   6. **ENTERRAR** -- nasce lapide com epitafio, o corpo some, e a lapide fica no mundo.
///   7. **O TETO DA ZONA** -- ele dispara de verdade e leva o MAIS ANTIGO.
///   8. **O BONECO TAMBEM** -- o conserto do agarrao vale pro corpo de quem esta meditando, que era o
///      caso que ja estava quebrado antes do cadaver existir.
/// ==========================================================
///
///     Godot --headless --path . --host --rede 7977 --cadaverteste --raca Saiyan
///                      --conta bancada_cadaver --nome Defunto
///
/// TUDO O QUE ELA TOCA DO HOST E DEVOLVIDO no `finally` -- zona, posicao, morte, relogio, auréola,
/// altitude, agarrao e BP --, e todo cadaver forjado sai do mundo. As lapides que ela ergueu tambem: uma
/// bancada que deixasse tumulos no `mundo.json` sujaria o disco do dono a cada rodada.
/// </summary>
public partial class GameServer
{
	private bool _cadaverDeTeste;
	private int _cadOk, _cadFalhou;

	/// <summary>
	/// O BP que a bancada da ao host ANTES de mata-lo (ver `RodarBancadaDoCadaver`). E o de um Saiyajin
	/// Normal recem-nascido -- `Starting BP` 100 (`statsaiyan.dm:119`) no `assign_starting_BP` da 10 a 210
	/// (`Genetic_Datum.dm:308-311`) --, que e o host de toda rodada verde registrada. NAO e um valor de
	/// Lendario de proposito: a familia 9 soca e dispara no cadaver com ESTE BP, e um numero enorme
	/// mudaria o tamanho do estrago que ela mede.
	/// </summary>
	private const double BpDoHostDoCadaver = 200;

	private void AfirmarCad(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _cadOk++; GD.Print($"[cadaver]   OK    {oque}"); return; }
		_cadFalhou++;
		GD.PrintErr($"[cadaver]   FALHA {oque}   {detalhe}");
	}

	private void RodarBancadaDoCadaver(ServerPlayer pl)
	{
		_cadOk = _cadFalhou = 0;
		GD.Print("[cadaver] ================ O CORPO QUE FICA ================");

		ZoneKey zonaGuardada = pl.Zone;
		Vec2 posGuardada = pl.Pos;
		bool mortoGuardado = pl.Ficha.dead, koGuardado = pl.Ficha.KO;
		long relogioGuardado = pl.RelogioDaMorte;
		bool viajouGuardado = pl.MorteJaViajou, aureolaGuardada = pl.EnvAureola;
		float alturaGuardada = pl.Altitude;
		bool voandoGuardado = pl.Voando, nadandoGuardado = pl.Nadando;
		double bpGuardado = pl.Ficha.BP;   // o SORTEADO no `Nascer` -- volta no `finally`
		int obrasAntes = _noChao.Count;

		var forjados = new List<ServerPlayer>();

		try
		{
			AfirmarCad("PRECONDICAO: o host tem dono na tela (sem `Peer` a triagem nunca chega a viagem)",
					   EhJogador(pl));

			// ============================ A CENA DA FAMILIA 2: O HOST FORTE, E ANTES DA MORTE ============================
			// A familia 2 so separa "o cadaver herdou o BP" de "o cadaver nasceu com o de `new Fighter()`" (1)
			// com o host bem acima disso. E o host desta bancada e um personagem RECEM-CRIADO, com classe e BP
			// sorteados pelo `_rng` SEM semente do servidor (`GameServer.Nascer` -> `Birth.Nascer`): o Saiyajin
			// sai Low-Class em 45% das rodadas (`statsaiyan.dm:29-33`), com `Starting BP` 10 (`statsaiyan.dm:139`),
			// e o `assign_starting_BP` do DM -- `sbp/10 + rand(100/sbp, 200*sbp)/100`, `Genetic_Datum.dm:308-311`
			// -- da a ele BP de 1,1 a 21, abaixo de 10 em 45% dos casos. A precondicao da familia 2 caia em ~1
			// rodada de cada 5 ("BP 1", "BP 3") sem defeito nenhum: era o jogo nascendo fraco como o DM manda.
			//
			// O BP E DADO DE CENA, e nao a regra medida. A regra e o `DeixarOCadaver` nao copiar numero do
			// morto, e ela continua exercida pelo funil de morte de producao, sem atalho. Mesmo padrao do
			// `--alemteste` (o debuff do Enma) e da bancada da conquista: grava-se o campo que o save persiste,
			// `Statify` + `PowerLevel` pra o `expressedBP` acompanhar, e o `finally` devolve o sorteado.
			//
			// **ANTES DA MORTE, NUNCA NA FAMILIA 2.** Um cadaver que COPIASSE `morto.Ficha.BP` por valor ao
			// nascer guardaria o numero da hora da morte; subir o BP do host so depois deixaria "o cadaver NAO
			// herdou o BP do morto" verde por cima exatamente desse defeito.
			// =====================================================================================================
			pl.Ficha.BP = BpDoHostDoCadaver;
			pl.Ficha.Statify();
			pl.Ficha.PowerLevel(agoraMs: NowMs());

			ServerPlayer? cadaver = AViagemDeixaOCorpo(pl);
			if (cadaver == null)
			{
				AfirmarCad("sem cadaver nao ha o que medir -- o resto da bancada fica de fora", false);
				return;
			}
			forjados.Add(cadaver);

			OCadaverNaoCarregaNumeroDeNinguem(pl, cadaver);
			OCadaverEAgarravelEContinuaPreso(pl, cadaver);
			OCadaverVaiNoColoComAAltitude(pl, cadaver);
			OCadaverArremessadoAnda(cadaver);
			OCorpoApanhaENaoRegenera(pl, cadaver, forjados);
			EnterrarErgueALapide(pl, cadaver, forjados);
			OTetoDaZonaLevaOMaisAntigo(pl, forjados);
			OBonecoTambemFoiConsertado(pl, forjados);
			OChefeMortoNoAlemNaoViraFantasma(forjados);   // (2026-12-10, o pedido 374)

			AfirmarCad("a bancada chegou ao fim (sem esta linha, abortar no meio reportaria '0 falhas')",
					   true);
		}
		catch (Exception e)
		{
			AfirmarCad($"a bancada rodou inteira (estourou: {e.Message})", false, e.StackTrace ?? "");
		}
		finally
		{
			// OS CORPOS FORJADOS SAEM -- inclusive os que ja tinham sido desfeitos (o `Remove` de lista
			// e de dicionario nao reclama de quem nao esta la).
			foreach (ServerPlayer f in forjados)
			{
				if (f.AgarradoPorId != 0) LimparPreso(f);
				_npcsPraTirar.Remove(f);
				_players.Remove(f.Id);
				ZoneList(f.Zone.Hash).Remove(f);
				f.Peer = null;
			}

			// AS LAPIDES QUE ELA ERGUEU TAMBEM. Elas vao pro `mundo.json` de verdade (e esse e o ponto
			// da familia 6) -- e uma bancada que as deixasse la encheria o disco do dono de tumulos de
			// teste, um por rodada.
			if (_noChao.Count > obrasAntes)
			{
				_noChao.RemoveRange(obrasAntes, _noChao.Count - obrasAntes);
				GravarMundo();
				MandarObras(zonaGuardada);
			}

			// O HOST VOLTA VIVO E NO LUGAR -- mesma disciplina do `--alemteste`.
			if (pl.AgarrandoId != 0) Soltar(pl, MotivoDaSoltura.Tecla);
			pl.Combate.Reviver();
			pl.Ficha.dead = mortoGuardado;
			pl.Ficha.KO = koGuardado;
			pl.RelogioDaMorte = relogioGuardado;
			pl.MorteJaViajou = viajouGuardado;
			pl.EnvAureola = aureolaGuardada;
			pl.Altitude = alturaGuardada;
			pl.Voando = voandoGuardado;
			pl.Nadando = nadandoGuardado;
			// O BP SORTEADO VOLTA, com o `expressedBP` recalculado junto -- as bancadas que rodam depois desta
			// no mesmo login (a dos dois corpos, a do tique da morte) recebem o host que o `Nascer` fez, e nao
			// o da cena daqui. Antes do `MoveToZone`, que ja manda a ficha pro fio.
			pl.Ficha.BP = bpGuardado;
			pl.Ficha.Statify();
			pl.Ficha.PowerLevel(agoraMs: NowMs());
			if (!pl.Zone.Equals(zonaGuardada)) MoveToZone(pl.Id, zonaGuardada, posGuardada);
			else pl.Pos = posGuardada;
			pl.Combate.SincronizarVida();
			MandarAureola(pl);
		}

		GD.Print($"[cadaver] ================ {_cadOk} passaram, {_cadFalhou} falharam ================");
	}

	// =====================================================================
	// 1) A VIAGEM NAO QUEBROU -- e o corpo ficou
	// =====================================================================
	/// <summary>
	/// ============================ A PERGUNTA DA TAREFA, MEDIDA ============================
	/// *"NAO quebre a viagem pro Outro Mundo (...) se as duas coisas brigarem, pare e explique"*. Elas
	/// nao brigam, e esta familia e a prova: o MESMO caminho de producao produz as duas coisas, porque
	/// e o que o `Death()` do DM faz numa funcao so -- `GenerateCorpse()` no passo 5, `loc = locate(...)`
	/// no passo 11.
	///
	/// **MATA O HOST PELO FUNIL DE PRODUCAO** (`CombatState.Morrer`, o mesmo do soco e do Kamehameha) e
	/// **vence o prazo empurrando o relogio pro passado**, deixando a triagem do servidor decidir. Uma
	/// bancada que chamasse `IrProAlem` na mao provaria que a funcao funciona e nao provaria que alguem
	/// a chama -- que e a regra que o `--velorio` ja escreveu.
	///
	/// **E A TRIAGEM E CHAMADA DE DENTRO DA VARREDURA DE `_players.Values`**, que e de onde o
	/// `TickCombate` a chama. Essa linha nao e enfeite: enquanto ela nao existia, esta bancada fechava
	/// com 54 verdes com o tique do servidor CAINDO a cada morte de jogador. Ver o comentario no lugar.
	/// ====================================================================================
	/// </summary>
	private ServerPlayer? AViagemDeixaOCorpo(ServerPlayer pl)
	{
		GD.Print("[cadaver] -- 1) a viagem levou a pessoa, e o corpo ficou --");

		ZoneKey ondeMorreu = pl.Zone;
		Vec2 ondeCaiu = pl.Pos;
		int corposAntes = ZoneList(ondeMorreu.Hash).Count;

		pl.Combate.Reviver();
		AfirmarCad("o host morre pelo funil de producao (`CombatState.Morrer`)",
				   pl.Combate.Morrer(ignorarSeguro: true) && pl.Ficha.dead);

		// AINDA NAO HA CADAVER: durante os 2 s do `Alem.MsNoChao` o corpo no chao E a pessoa. Sem esta
		// linha, "apareceu um cadaver" fecharia verde com DOIS corpos no lugar da morte.
		AfirmarCad($"...e nos {Alem.MsNoChao / 1000} s de `Alem.MsNoChao` NAO nasce um segundo corpo "
				 + "(o corpo no chao ainda e a PESSOA)",
				   ZoneList(ondeMorreu.Hash).Count == corposAntes,
				   $"{ZoneList(ondeMorreu.Hash).Count} x {corposAntes}");

		pl.RelogioDaMorte = NowMs() - 1;

		// ============================ E A TRIAGEM E CHAMADA **DE DENTRO DA VARREDURA** ============================
		// Aqui morava um `VenceuOPrazoDaMorte(pl);` seco, e ele deixou passar o pior defeito que este
		// caminho ja teve. A chamada na mao exercitava a triagem, a viagem e o cadaver -- tudo menos o
		// LUGAR de onde o servidor a chama. E o lugar era o defeito: o `TickCombate` roda essa mesma
		// linha de DENTRO de um `foreach (ServerPlayer pl in _players.Values)`, e o cadaver nascia com
		// `_players[id] = corpo`, o que invalida o enumerador (insercao de chave nova e a UNICA operacao
		// de `Dictionary` que invalida -- `Remove` nao). Toda morte de jogador matava o tique inteiro:
		//
		//     InvalidOperationException: Collection was modified; enumeration operation may not execute.
		//        at Dictionary`2.ValueCollection.Enumerator.MoveNext()
		//        at GameServer.TickCombate(Double dt) in Server\GameServer.Combat.cs:line 1203
		//
		// E esta bancada dava 54 verdes por cima disso. E o cego que o `dbclimax-port-bancada-nasce-no-
		// lugar-errado` ja registra: **chamar o passo direto nunca testa a ENTRADA nele.**
		//
		// Entao a chamada passou a sair de onde ela sai em jogo -- as duas linhas de dentro sao copia
		// literal do `TickCombate`. E a prova nao e "nao estourou": e a CONTAGEM. Um laco que morre no
		// meio some com os corpos que viriam depois do morto, e sem contar, um `catch` calado deixaria
		// verde de novo.
		// ======================================================================================================
		int varridos = 0, haviam = _players.Count;
		bool varreuInteiro = false;
		try
		{
			long agora = NowMs();
			foreach (ServerPlayer corpo in _players.Values)
			{
				varridos++;
				if (corpo.Ficha.dead && agora >= corpo.RelogioDaMorte) VenceuOPrazoDaMorte(corpo);
			}
			varreuInteiro = true;
		}
		catch (InvalidOperationException e)
		{
			AfirmarCad("a varredura de `_players.Values` nao pode ser invalidada pela morte", false,
					   e.Message);
		}

		AfirmarCad("A MORTE ACONTECEU DE DENTRO DO `foreach (... in _players.Values)`, e a varredura "
				 + "CHEGOU AO FIM (o cadaver nao entra no `_players`)",
				   varreuInteiro && varridos == haviam, $"{varridos} de {haviam} corpos varridos");

		AfirmarCad("A VIAGEM ACONTECEU: o host esta no Outro Mundo", Alem.EhOAlem(pl.Zone),
				   pl.Zone.Name);
		AfirmarCad("...ainda morto, e agora COM auréola (`TemAureola` = morto && ja viajou)",
				   pl.Ficha.dead && Alem.TemAureola(pl.Ficha.dead, pl.MorteJaViajou));
		AfirmarCad("...e o relogio da segunda etapa foi rearmado (o defeito que o `--alemteste` achou)",
				   pl.RelogioDaMorte > NowMs());

		ServerPlayer? c = null;
		foreach (ServerPlayer o in ZoneList(ondeMorreu.Hash)) if (o.ECadaver) c = o;

		AfirmarCad("E O CORPO FICOU: ha um cadaver na zona onde ele morreu", c != null);
		if (c == null) return null;

		AfirmarCad("...no ponto EXATO onde ele caiu",
				   Math.Abs(c.Pos.X - ondeCaiu.X) < 0.01f && Math.Abs(c.Pos.Y - ondeCaiu.Y) < 0.01f,
				   $"({c.Pos.X:0.0},{c.Pos.Y:0.0}) x ({ondeCaiu.X:0.0},{ondeCaiu.Y:0.0})");
		AfirmarCad("...com a APARENCIA dele (`A.icon = icon` + `A.overlays += overlays`, `Corpse.dm:79-82`)",
				   c.Visual.Corpo == pl.Visual.Corpo && c.Visual.Cabelo == pl.Visual.Cabelo
				   && c.Race == pl.Race);
		AfirmarCad("...e a lista de aparencia e uma COPIA, e nao a instancia do morto",
				   !ReferenceEquals(c.Visual, pl.Visual));

		// ============================ A AUREOLA E O BUG QUE O DONO FOTOGRAFOU ============================
		// *"o corpo q fica no MAPA DOS VIVOS deveria ser o EXATO CORPO DELE QUANDO MORRE, sem a aureola"*.
		// No DM isso sai por ORDEM (o cadaver e fotografado antes do `overlayList += 'Halo.dmi'`); aqui
		// sai por CONSTRUCAO -- a ficha do cadaver e nova, entao `MorteJaViajou` e falso nele.
		AfirmarCad("...e o cadaver NAO tem auréola, com a do host acesa ao mesmo tempo",
				   !Alem.TemAureola(c.Ficha.dead, c.MorteJaViajou)
				   && Alem.TemAureola(pl.Ficha.dead, pl.MorteJaViajou));

		AfirmarCad("...e ele esta DEITADO (a pose de cadaver sai dos mesmos campos de sempre)",
				   c.Deitado && c.Pose(NowMs(), false) == Protocol.Pose.Nocauteado);
		return c;
	}

	// =====================================================================
	// 2) NAO VAZA NADA -- o item 6 da tarefa
	// =====================================================================
	/// <summary>
	/// *"o cadaver nao pode carregar numero de vida ou BP -- o dono acabou de mandar tirar a vida alheia
	/// do fio"*.
	///
	/// A prova nao e um corte: e a CONSTRUCAO. A ficha do cadaver e um `Fighter` novo, e por isso ele
	/// nao sabe quem foi forte. Pra a linha significar alguma coisa, o host tem que estar com um BP
	/// diferente do padrao -- senao "igual ao do morto" e "zerado" dariam a mesma resposta.
	/// Quem garante isso e a CENA, e nao a sorte: o host recem-criado pode nascer Low-Class com BP 1,1, e
	/// por isso o `RodarBancadaDoCadaver` lhe da o `BpDoHostDoCadaver` ANTES da morte. A precondicao abaixo
	/// continua aqui pra acusar se o caminho da morte mexer no BP do host.
	/// </summary>
	private void OCadaverNaoCarregaNumeroDeNinguem(ServerPlayer pl, ServerPlayer c)
	{
		GD.Print("[cadaver] -- 2) o corpo nao carrega numero de ninguem --");

		AfirmarCad("PRECONDICAO: o host tem BP acima do padrao (senao a linha abaixo nao separa nada)",
				   pl.Ficha.BP > 10, $"BP {pl.Ficha.BP:N0}");
		AfirmarCad("o cadaver NAO herdou o BP do morto",
				   c.Ficha.BP < pl.Ficha.BP, $"{c.Ficha.BP:N0} x {pl.Ficha.BP:N0}");
		AfirmarCad("...nem o BP expresso (o que o Sense leria)",
				   c.Ficha.expressedBP < pl.Ficha.expressedBP,
				   $"{c.Ficha.expressedBP:N0} x {pl.Ficha.expressedBP:N0}");
		AfirmarCad("...e a ficha dele nao e a mesma instancia", !ReferenceEquals(c.Ficha, pl.Ficha));
		AfirmarCad("...nem o corpo (bater no cadaver nao fere quem morreu)",
				   !ReferenceEquals(c.Combate, pl.Combate));

		// ELE E O TERCEIRO GRUPO DO `Gente` -- nem jogador, nem NPC do mundo. Sem isto ele contaria pra
		// lotacao do planeta, entraria na reposicao de habitante e a media do servidor o somaria.
		AfirmarCad("`Gente.EhJogador` diz NAO (nao ha dono na tela)", !EhJogador(c));
		AfirmarCad("`Gente.EhNpcDoMundo` diz NAO (nao saiu de molde nenhum)", !EhNpcDoMundo(c));

		AfirmarCad("...e ele NAO esta no `_players` (nao e um corpo simulado -- veja o `TickDoEstomago`)",
				   !_players.ContainsKey(c.Id));
		AfirmarCad("...mas ESTA na `ZoneList` (e onde mora o que existe num lugar)",
				   ZoneList(c.Zone.Hash).Contains(c));
	}

	// =====================================================================
	// 3) AGARRAR -- e o aperto sobrevive ao tique
	// =====================================================================
	/// <summary>
	/// ============================ A FAMILIA QUE REPROVA O DEFEITO ANTIGO ============================
	/// **A segunda linha desta funcao e a bancada inteira.** `Prender` sempre funcionou; o que estava
	/// quebrado era o TIQUE seguinte, que resolvia o preso por `_players.TryGetValue` -- e nem o cadaver
	/// nem o boneco do corpo largado estao no `_players`. O aperto era desfeito 33 ms depois, sem
	/// mensagem nenhuma: agarrar quem esta meditando "nao fazia nada".
	///
	/// Por isso aqui se roda o `TickDoAgarrao` de verdade e se pergunta DEPOIS. Uma bancada que
	/// conferisse so o `Prender` fecharia verde com o defeito de pe.
	/// ============================================================================================
	/// </summary>
	private void OCadaverEAgarravelEContinuaPreso(ServerPlayer pl, ServerPlayer c)
	{
		GD.Print("[cadaver] -- 3) o corpo e agarravel, e o aperto dura --");

		// O host precisa estar VIVO e ao lado do corpo pra agarrar -- ele acabou de viajar pro alem.
		pl.Combate.Reviver();
		pl.Ficha.dead = false;
		pl.MorteJaViajou = false;
		if (!pl.Zone.Equals(c.Zone)) MoveToZone(pl.Id, c.Zone, c.Pos);
		pl.Pos = c.Pos + new Vec2(8, 0);
		pl.Facing = Facing.West;
		pl.Altitude = 0;

		AfirmarCad("o `CorpoNaFrente` acha o CADAVER (ele nao pergunta `Ficha.dead`, e o soco pergunta)",
				   CorpoNaFrente(pl) == c);
		AfirmarCad("...e o `AlvoNaFrente` do SOCO tambem acha (dono, 2026-09-05: 'corpos mortos ainda sao corpos de personagem')",
				   AlvoNaFrente(pl) == c);

		Prender(pl, c);
		AfirmarCad("PEGOU: os dois lados apontam um pro outro",
				   pl.AgarrandoId == c.Id && c.AgarradoPorId == pl.Id);

		// **A LINHA QUE IMPORTA.** Tres tiques cheios, que e mais do que o suficiente pra a passada 1 e
		// a varredura orfa terem rodado.
		for (int i = 0; i < 3; i++) TickDoAgarrao(Protocol.TickSeconds);

		AfirmarCad("...E CONTINUA PRESO DEPOIS DO TIQUE (o `_players.TryGetValue` soltava aqui, calado)",
				   pl.AgarrandoId == c.Id && c.AgarradoPorId == pl.Id,
				   $"agarrando={pl.AgarrandoId} agarradoPor={c.AgarradoPorId}");

		// E O `CorpoNaFrente` PASSA A RECUSA-LO -- a regra do DM (`!M.grabber`, `Grabbing.dm:170`).
		// Ela e a que transformaria um `AgarradoPorId` orfao num corpo impossivel de agarrar pra sempre,
		// que e o motivo de a varredura orfa ter passado a varrer todo corpo do mundo.
		AfirmarCad("...e agora ele esta fora da busca de quem quiser agarrar (`!M.grabber`)",
				   CorpoNaFrente(pl) != c);
	}

	// =====================================================================
	// 4) CARREGAR -- a altitude e o nado
	// =====================================================================
	/// <summary>
	/// *"pessoas podem agarrar o corpo e SAIR VOANDO com ele, e ele tb vai estar considerado como
	/// VOANDO"*.
	///
	/// **NAO HA UMA LINHA DE CODIGO SOBRE CADAVER NESTE CAMINHO** -- o `LevarNoColo` escreve `Altitude`
	/// e `Nadando` e nao pergunta nada sobre quem e o carregado. O que esta bancada mede e que o
	/// caminho ALCANCA o cadaver, e que o resto se deriva: o andar de voo e o bit que o cliente le pra
	/// desenhar a pose e a sombra.
	/// </summary>
	private void OCadaverVaiNoColoComAAltitude(ServerPlayer pl, ServerPlayer c)
	{
		GD.Print("[cadaver] -- 4) carregado, ele voa junto --");

		pl.ModoDoAgarrao = ModoDeAgarrao.Carregando;
		pl.Altitude = 5 * ZoneCollision.TileSize;
		pl.Nadando = false;
		pl.Moving = false;

		TickDoAgarrao(Protocol.TickSeconds);

		AfirmarCad("o corpo esta na MESMA altitude de quem o carrega",
				   Math.Abs(c.Altitude - pl.Altitude) < 0.01f, $"{c.Altitude} x {pl.Altitude}");
		AfirmarCad("...e no mesmo ponto", (c.Pos - pl.Pos).LengthSquared < 0.01f);
		AfirmarCad("...e por isso ele esta no MESMO ANDAR (o alcance de soco e a vista saem daqui)",
				   Voo.Andar(c.Altitude) == Voo.Andar(pl.Altitude));

		// O BIT QUE VAI NO FIO E DERIVADO DA ALTURA, e nao do campo `Voando` -- ver `EstadoDe`. E por
		// isso o corpo no colo aparece voando pra todo mundo sem um bit novo no protocolo.
		AfirmarCad("...e o `EntityState.Voando` dele e VERDADE (ele e derivado da ALTURA)",
				   EstadoDe(c, NowMs()).Voando);
		AfirmarCad("...sem que ele pague Ki de voo (o `Voando` dele continua falso -- quem voa e o outro)",
				   !c.Voando);

		// O NADO E O UNICO ESTADO COPIADO, porque nadar nao se deriva de altura.
		pl.Altitude = 0;
		pl.Nadando = true;
		TickDoAgarrao(Protocol.TickSeconds);
		AfirmarCad("...e o modo de travessia acompanha: com o carregador nadando, o corpo nada",
				   c.Nadando);

		// ============================ E LARGADO NO AR, ELE CAI ============================
		// O caso e o do pedido levado ao fim: *"pessoas podem agarrar o corpo e SAIR VOANDO com ele"* --
		// e depois soltar. Sem o relogio de voo alcancando o cadaver (ele nao esta no `_players`), o
		// corpo ficaria **pairando pra sempre** a vinte tiles do chao, que e o unico corpo do jogo a nao
		// obedecer a gravidade. Ver `TickDosRelogiosDoCorpo`.
		pl.Nadando = false;
		pl.Altitude = 5 * ZoneCollision.TileSize;
		TickDoAgarrao(Protocol.TickSeconds);

		float laEmCima = c.Altitude;
		AfirmarCad("PRECONDICAO: o corpo esta no ar, no colo", laEmCima > ZoneCollision.TileSize);

		Soltar(pl, MotivoDaSoltura.Tecla);
		pl.Altitude = 0;
		for (int i = 0; i < 5; i++) TickDosRelogiosDoCorpo(Protocol.TickSeconds);

		AfirmarCad("...e LARGADO no ar ele CAI (o relogio de voo alcanca corpo fora do `_players`)",
				   c.Altitude < laEmCima, $"{c.Altitude} x {laEmCima}");

		for (int i = 0; i < 200; i++) TickDosRelogiosDoCorpo(Protocol.TickSeconds);
		AfirmarCad("...ate o chao", c.Altitude <= 0f, $"{c.Altitude}");
	}

	// =====================================================================
	// 5) ARREMESSAR -- o corpo jogado ANDA
	// =====================================================================
	/// <summary>
	/// ============================ A OUTRA FAMILIA QUE REPROVA UM DEFEITO ANTIGO ============================
	/// O `TickDoEmpurrao` varria `_players.Values`. Um corpo fora daquele dicionario recebia
	/// `TiquesDeVoo` do `Arremessar` e ficava com eles **pra sempre**: nunca andava, e (por `Deitado`)
	/// ficava desenhado deitado. Isso ja acontecia com o boneco de quem esta meditando, contra o que o
	/// proprio `GameServer.CorpoLargado.cs` afirma por escrito.
	///
	/// A prova e a POSICAO, e nao o campo: um corpo com `TiquesDeVoo > 0` que nao anda e exatamente o
	/// defeito. Por isso a linha compara onde ele estava com onde ele foi parar.
	/// ====================================================================================================
	/// </summary>
	private void OCadaverArremessadoAnda(ServerPlayer c)
	{
		GD.Print("[cadaver] -- 5) arremessado, o corpo voa mesmo --");

		// SOLTA SE AINDA ESTIVER PRESO, e o `if` nao e enfeite: se a familia 3 reprovar (o aperto nao
		// sobreviveu ao tique), `AgarradoPorId` e ZERO -- e um `_players[0]` derrubaria a bancada no
		// meio, transformando UMA falha legivel em "a bancada estourou". Toda familia daqui pra frente
		// tem que continuar medindo mesmo com a anterior vermelha.
		if (c.AgarradoPorId != 0 && _players.TryGetValue(c.AgarradoPorId, out ServerPlayer? quemSegura))
			Soltar(quemSegura, MotivoDaSoltura.Tecla);

		Vec2 antes = c.Pos;
		Arremessar(c, new Vec2(1, 0), Empurrao.ResistenciaPadrao, 3);
		AfirmarCad("o arremesso armou o voo do cadaver", c.TiquesDeVoo > 0);

		for (int i = 0; i < 6; i++) TickDoEmpurrao();

		AfirmarCad("...E ELE ANDOU (o laco do arremesso alcanca corpo fora do `_players`)",
				   (c.Pos - antes).Length > ZoneCollision.TileSize,
				   $"andou {(c.Pos - antes).Length:0.0} px");

		for (int i = 0; i < 40; i++) TickDoEmpurrao();
		AfirmarCad("...e o voo TERMINA (ele nao fica com `TiquesDeVoo` preso, que era o sintoma antigo)",
				   c.TiquesDeVoo <= 0);
	}

	// =====================================================================
	// 6) ENTERRAR
	// =====================================================================
	/// <summary>
	/// `verb/Bury()` -- `Corpse.dm:16-21`. Os tres passos do original, e o quarto que e do port: a
	/// lapide vai pro `mundo.json`, porque um tumulo que some no reinicio nao e um tumulo.
	/// </summary>
	/// <summary>
	/// 9 -- O CORPO APANHA (dono, 2026-09-05): *"corpos mortos ainda sao corpos de personagem, entao deveria
	/// dar pra atacar e ferir mais (e claramente eles nao regeneram pq ja estao mortos)"*. O soco pelo
	/// `Atacar` de producao com o corpo MARCADO, um raio de Ki pelo `TickDosProjeteis`, a regeneracao
	/// passiva chamada na mao, e a preferencia pelo vivo quando os dois estao no cone.
	/// </summary>
	private void OCorpoApanhaENaoRegenera(ServerPlayer pl, ServerPlayer c, List<ServerPlayer> forjados)
	{
		GD.Print("[cadaver] -- 9) o corpo apanha, fere mais, e nao regenera --");
		pl.Combate.Reviver();
		pl.Ficha.dead = false;
		pl.MorteJaViajou = false;
		if (!pl.Zone.Equals(c.Zone)) MoveToZone(pl.Id, c.Zone, c.Pos);
		if (pl.AgarrandoId != 0) Soltar(pl, MotivoDaSoltura.Tecla);
		c.TiquesDeVoo = 0;
		c.Altitude = 0;
		pl.Altitude = 0;
		pl.Voando = false;
		pl.Nadando = false;
		pl.Facing = Facing.East;
		c.Pos = pl.Pos + new Vec2(28, 0);
		pl.Combate.Recarga = 0;
		pl.Combate.Stun = 0;
		pl.AtaqueAte = 0;
		pl.DashLivreEm = 0;
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		pl.AlvoId = c.Id;
		AfirmarCad("o corpo MARCADO continua marcado (antes a marca caia sozinha: 'alvo morto nao fica preso na mira')",
				   Marcado(pl) == c);

		double vidaAntes = c.Combate.Corpo.Partes.Sum(p => p.Vida);
		EscutaDeGolpes = [];
		Atacar(pl, Protocol.Golpe.Leve);
		bool acertou = EscutaDeGolpes.Count > 0;
		EscutaDeGolpes = null;
		double vidaDepois = c.Combate.Corpo.Partes.Sum(p => p.Vida);
		AfirmarCad("o soco ENCOSTA no cadaver (um relato de golpe saiu pro fio)", acertou);
		AfirmarCad("...e o corpo FERE MAIS: a vida dos membros caiu", vidaDepois < vidaAntes, $"{vidaAntes:0} -> {vidaDepois:0}");
		AfirmarCad("...sem 'morrer de novo' nem levantar: continua morto e cadaver", c.Ficha.dead && EhCadaver(c));

		for (int i = 0; i < 50; i++) RegenerarPassivo(c, 1.0);
		double semRegen = c.Combate.Corpo.Partes.Sum(p => p.Vida);
		AfirmarCad("...e NAO REGENERA: cinquenta segundos de regeneracao passiva nao devolvem um ponto",
				   Math.Abs(semRegen - vidaDepois) < 1e-9, $"{vidaDepois:0.##} -> {semRegen:0.##}");

		// UM RAIO DE KI TAMBEM FERE O CORPO: o feixe da bancada de projeteis, pelo tique de producao.
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		Projetil raio = RaioDaBancada(pl, 40);
		for (int i = 0; i < 12 && raio.Vivo; i++) TickDosProjeteis(Protocol.TickSeconds);
		double comRaio = c.Combate.Corpo.Partes.Sum(p => p.Vida);
		AfirmarCad("um raio de Ki tambem FERE o corpo (antes o `Colidiu` pulava `Ficha.dead`)", comRaio < semRegen, $"{semRegen:0} -> {comRaio:0}");
		SoltarDoRaio(pl.Id);
		for (int i = 0; i < 30 && raio.Vivo; i++) TickDosProjeteis(Protocol.TickSeconds);

		// O VIVO TEM PREFERENCIA: com alguem de pe no MESMO ponto do corpo, o soco vai no vivo.
		var vivo = new ServerPlayer
		{
			Id = IdDoVivoDoCadaverDeTeste, Peer = null, Name = "bancada: o vivo ao lado", Race = "Human", Genero = "Male", Idade = 25,
			Zone = pl.Zone, Pos = c.Pos, Conta = "bancada_cadaver_vivo", Slot = 0,
			Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 1000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		vivo.Ficha.Class = "Normal";
		PorNoMundo(vivo);
		forjados.Add(vivo);
		pl.AlvoId = 0;
		AfirmarCad("com um VIVO no mesmo ponto do cadaver, o soco prefere o vivo (o corpo so leva quando nao ha ninguem de pe)",
				   AlvoNaFrente(pl) == vivo, AlvoNaFrente(pl)?.Name ?? "ninguem");
		vivo.Pos = pl.Pos + new Vec2(-30 * ZoneCollision.TileSize, 0);
		AfirmarCad("...e sem vivo na frente, o cadaver volta a ser o alvo", AlvoNaFrente(pl) == c, AlvoNaFrente(pl)?.Name ?? "ninguem");
	}

	/// <summary>O id do corpo vivo forjado na familia 9 -- fora de toda faixa das outras bancadas.</summary>
	private const int IdDoVivoDoCadaverDeTeste = 93_200;

	private void EnterrarErgueALapide(ServerPlayer pl, ServerPlayer c, List<ServerPlayer> forjados)
	{
		GD.Print("[cadaver] -- 6) enterrar ergue a lapide --");

		string quemJaz = c.NomeDeQuemMorreu;
		ZoneKey zona = c.Zone;
		Vec2 onde = c.Pos;

		// LONGE: a recusa por alcance tem que existir, senao "enterrar funciona" e uma frase sem
		// conteudo -- e o menu do cliente e uma tela, nao uma permissao.
		pl.Pos = onde + new Vec2(400, 0);
		int obras = _noChao.Count;
		Enterrar(pl, "");
		AfirmarCad("LONGE: nao enterra nada (o servidor recusa, e nao o menu)", _noChao.Count == obras);
		AfirmarCad("...e o corpo continua no mundo", ZoneList(zona.Hash).Contains(c));

		// O TEXTO DIGITADO NA CAIXA viaja como argumento do verbo (`Forma.Texto`, o `input() as text` do
		// DM) -- com as sujeiras que um campo de texto traz, pra provar que a limpeza e do servidor.
		const string digitado = "  Aqui descansa quem\n  mexeu com a pessoa errada  ";
		// LEVADO NO COLO E ENTERRADO ONDE O CARREGADOR QUIS (dono, 2026-09-05: "agarrar eles e assim podendo
		// levar pra qualquer lugar e enterrar onde achar melhor"). O corpo e preso, carregado dez tiles, e o
		// enterro acontece ALI -- e solta quem carregava, que fica de maos vazias.
		pl.Pos = onde + new Vec2(8, 0);
		pl.Facing = Facing.West;
		pl.Altitude = 0;
		Prender(pl, c);
		pl.ModoDoAgarrao = ModoDeAgarrao.Carregando;
		Vec2 destino = onde + new Vec2(10 * ZoneCollision.TileSize, 0);
		pl.Pos = destino;
		TickDoAgarrao(Protocol.TickSeconds);
		AfirmarCad("LEVADO: preso e carregado, o corpo esta onde o carregador parou (dez tiles de onde caiu)",
				   pl.AgarrandoId == c.Id && (c.Pos - destino).LengthSquared < 0.01f, $"({c.Pos.X:0},{c.Pos.Y:0}) x ({destino.X:0},{destino.Y:0})");
		Enterrar(pl, digitado);

		Obra? lapide = _noChao.LastOrDefault(o => o.Tipo.StartsWith("Grave_", StringComparison.Ordinal));
		AfirmarCad("PERTO: nasceu uma lapide", lapide != null);
		AfirmarCad("...com um dos CINCO sprites do `pick(1,2,3,4,5)` (`Corpse.dm:57`)",
				   lapide != null && _obras?.Get(lapide.Tipo) != null, lapide?.Tipo ?? "");
		AfirmarCad("...no ponto onde o corpo foi LARGADO (dez tiles de onde ele caiu), e nao onde morreu",
				   lapide != null && Math.Abs(lapide.X - destino.X) < 1 && Math.Abs(lapide.Y - destino.Y) < 1
				   && Math.Abs(lapide.X - onde.X) > ZoneCollision.TileSize);
		AfirmarCad("...e quem carregava fica de maos vazias (o enterro solta o agarrao)", pl.AgarrandoId == 0, $"{pl.AgarrandoId}");
		AfirmarCad("...com o EPITAFIO que foi DIGITADO (`A.desc = \"[text]\"`, `Corpse.dm:53`), aparado e numa linha so",
				   lapide != null && lapide.Epitafio == "Aqui descansa quem mexeu com a pessoa errada",
				   lapide?.Epitafio ?? "");
		AfirmarCad("...e ela nasce APARAFUSADA: sem o quadrado dourado de obra solta em volta (o dono: 'so a lapide sem esse quadrado')",
				   lapide is { Aparafusada: true });
		AfirmarCad("VAZIO vira o padrao do DM (`input(..., \"Here lies [name]\")` confirmado sem mexer)",
				   Jandirus.Core.World.Cadaver.EpitafioLimpo("   ", quemJaz) == Jandirus.Core.World.Cadaver.EpitafioPadrao(quemJaz));
		AfirmarCad("...e o que passa do teto e cortado nele (o fio aceita 256; a lapide, `MaxEpitafio`)",
				   Jandirus.Core.World.Cadaver.EpitafioLimpo(new string('a', 500), quemJaz).Length == Jandirus.Core.World.Cadaver.MaxEpitafio);
		AfirmarCad("...e o nome de quem jaz sai do titulo do menu (`QuemJazEm` e o avesso de `NomeDo`)",
				   Jandirus.Core.World.Cadaver.QuemJazEm(Jandirus.Core.World.Cadaver.NomeDo(quemJaz)) == quemJaz
				   && Jandirus.Core.Tech.Interacoes.TextoInicial(Jandirus.Core.Tech.Interacoes.DoCadaver()[0], Jandirus.Core.World.Cadaver.NomeDo(quemJaz))
					  == Jandirus.Core.World.Cadaver.EpitafioPadrao(quemJaz));
		AfirmarCad("...e ela conhece o proprio verbo de leitura (a mesma tabela que o menu le)",
				   lapide != null && Jandirus.Core.Tech.Interacoes.Aceita(lapide.Tipo, "lapide_ler"));

		AfirmarCad("E O CORPO SUMIU do mundo", !ZoneList(zona.Hash).Contains(c));
		forjados.Remove(c);
	}

	// =====================================================================
	// 7) O TETO DA ZONA
	// =====================================================================
	/// <summary>
	/// ============================ UM TETO QUE NUNCA DISPARA E TETO NENHUM ============================
	/// Corolario 0.7, que o `Povoamento.MaxPorZona` ja cita. Entao aqui se enche a zona com um corpo a
	/// mais que o teto e se roda o TIQUE de producao -- e se cobra que quem saiu foi **o mais antigo**,
	/// que e a metade da regra que erraria calada.
	/// ============================================================================================
	/// </summary>
	private void OTetoDaZonaLevaOMaisAntigo(ServerPlayer pl, List<ServerPlayer> forjados)
	{
		GD.Print("[cadaver] -- 7) o teto da zona leva o mais antigo --");

		int teto = Jandirus.Core.World.Cadaver.TetoPorZona;
		var meus = new List<ServerPlayer>();
		for (int i = 0; i <= teto; i++)
		{
			pl.Pos = new Vec2(200 + i * 40, 200);
			ServerPlayer c = DeixarOCadaver(pl);
			c.CaiuEm = NowMs() - (teto - i) * 1000;   // o primeiro e o mais VELHO
			meus.Add(c);
			forjados.Add(c);
		}

		ServerPlayer maisVelho = meus[0];
		AfirmarCad($"PRECONDICAO: a zona passou do teto ({teto + 1} > {teto})",
				   ZoneList(pl.Zone.Hash).Count(o => o.ECadaver) > teto);

		TickDosCadaveres();

		AfirmarCad("o MAIS ANTIGO se desfez", !ZoneList(pl.Zone.Hash).Contains(maisVelho));
		AfirmarCad("...e o mais RECENTE ficou (quem sai e o velho, e nao o que alguem veio buscar)",
				   ZoneList(pl.Zone.Hash).Contains(meus[^1]));
		AfirmarCad("...e a zona voltou pro teto",
				   ZoneList(pl.Zone.Hash).Count(o => o.ECadaver) <= teto,
				   $"{ZoneList(pl.Zone.Hash).Count(o => o.ECadaver)}");

		// E ABAIXO DO TETO NADA SE DESFAZ -- **nao ha prazo**. Sem esta linha, um teto de zero passaria
		// nas tres de cima e apagaria o pedido do dono inteiro.
		int quantos = ZoneList(pl.Zone.Hash).Count(o => o.ECadaver);
		for (int i = 0; i < 5; i++) TickDosCadaveres();
		AfirmarCad("...e ABAIXO do teto nenhum corpo se desfaz sozinho (nao ha prazo, so lotacao)",
				   ZoneList(pl.Zone.Hash).Count(o => o.ECadaver) == quantos,
				   $"{ZoneList(pl.Zone.Hash).Count(o => o.ECadaver)} x {quantos}");
	}

	// =====================================================================
	// 8) O BONECO TAMBEM
	// =====================================================================
	/// <summary>
	/// ============================ O CONSERTO NAO E SO DO CADAVER ============================
	/// O `GameServer.Agarrao.cs` afirma, num bloco proprio, que o boneco do corpo largado **PODE** ser
	/// agarrado -- *"entrar em transe passa a ter risco"*. Nao podia: era o mesmo `_players.TryGetValue`.
	/// Esta familia existe pra que o dia em que alguem desfizer o conserto reprove **nos dois** lugares,
	/// e nao so no que estava sendo escrito hoje.
	///
	/// O boneco e forjado a mao (e nao pelo `LargarOCorpo`) de proposito: aquele caminho MOVE o host
	/// pra outra zona, e esta bancada ja tem uma familia inteira mexendo na zona dele. O que se mede
	/// aqui e o agarrao, e pra isso basta um corpo com `DonoDoCorpoLargado` que viva so na `ZoneList`
	/// -- que e exatamente o que o boneco e.
	/// =======================================================================================
	/// </summary>
	private void OBonecoTambemFoiConsertado(ServerPlayer pl, List<ServerPlayer> forjados)
	{
		GD.Print("[cadaver] -- 8) e o boneco do corpo largado tambem --");

		var boneco = new ServerPlayer
		{
			Id = _nextId++,
			Peer = null,
			DonoDoCorpoLargado = pl.Id,
			Name = pl.Name,
			Zone = pl.Zone,
			Pos = pl.Pos + new Vec2(300, 300),
			Race = pl.Race,
			Ficha = pl.Ficha,
			Combate = pl.Combate,
			Forma = pl.Forma,
			Livro = pl.Livro,
			Niveis = pl.Niveis,
			Visual = pl.Visual.Copiar(),
			LastInputMs = NowMs(),
		};
		ZoneList(boneco.Zone.Hash).Add(boneco);
		forjados.Add(boneco);

		pl.Pos = boneco.Pos + new Vec2(8, 0);
		pl.Facing = Facing.West;
		pl.Altitude = 0;
		if (pl.AgarrandoId != 0) Soltar(pl, MotivoDaSoltura.Tecla);

		AfirmarCad("o boneco esta na `ZoneList` e FORA do `_players` (e o que ele sempre foi)",
				   ZoneList(boneco.Zone.Hash).Contains(boneco) && !_players.ContainsKey(boneco.Id));

		Prender(pl, boneco);
		for (int i = 0; i < 3; i++) TickDoAgarrao(Protocol.TickSeconds);

		AfirmarCad("...e agarrar o corpo de quem esta em transe SOBREVIVE ao tique",
				   pl.AgarrandoId == boneco.Id && boneco.AgarradoPorId == pl.Id,
				   $"agarrando={pl.AgarrandoId}");

		Soltar(pl, MotivoDaSoltura.Tecla);
		ZoneList(boneco.Zone.Hash).Remove(boneco);
	}

	// =====================================================================
	// 10) O CHEFE MORTO NO ALEM NAO VIRA FANTASMA -- e nenhum corpo morto de Majin se desfaz (2026-12-10, o pedido 374)
	// =====================================================================
	/// <summary>
	/// ============================ O KID BOO INVENCIVEL DO CEU ============================
	/// (2026-12-10, o pedido 374) Um jogador matou o Kid Boo no Ceu, e o corpo ficou de pe e de aureola: *"Hes literally invincible
	/// since he has a halo"* (o print do Discord). Eram tres defeitos juntos: o chefe morto no alem ficava de pe (o `MortoDePe` le so o
	/// lugar) e o golpe letal seguinte o curava inteiro (o `MorrerDeNovoNoAlem` do fantasma); o CADAVER dele nascia de aureola (o
	/// `JaViajouAoEntrar`, tambem pelo lugar); e o cadaver Majin, no soco, se desfazia em pedacos que nunca se refazem -- como o corpo
	/// morto deitado dos 2 s antes do dreno, que tambem apanha.
	///
	/// O dono: *"n digo pra n poder ter boss morto no outro mundo ou ceu, digo de vc matar um boss nesses locais e o jogo n reviver eles
	/// automaticamente"*, e *"Todo corpo Majin"* (nenhum corpo morto se desfaz no soco: o cadaver deixado e o corpo deitado dos 2 s) --
	/// *"Fantasma pode manter, me referi ao corpo quando falei morto"*. As reguas:
	///   C10a. o chefe morto no Ceu cai DEITADO, sem aureola, e o golpe letal de ki seguinte nao o cura nem o leva pro Enma;
	///   C10b/c. o cadaver dele nasce deitado e sem aureola (com o relogio de cadaver, e nao o trancado de quem ja viajou);
	///   C10d/e. o soco letal nao o desfaz, e soco e ki o moem ate o `TickDosCadaveres` o tirar;
	///   C10f. o mesmo com o cadaver de um chefe que nao refaz membro (o Raditz): e nele que a cura do Enma apareceria;
	///   C10g. o cadaver de um Majin que NAO e chefe, na Terra: o soco nao o desfaz, e ele se destroi;
	///   C10k. o corpo morto DEITADO dos 2 s, antes do dreno ou da viagem (um Majin morto na Terra): ele apanha, e o soco letal nao o
	///   desfaz -- no Ceu e o mesmo corte que pega o Kid Boo recem-morto, o que a C10a deita;
	///   C10l. o cadaver DE PE de um Majin que nao e chefe, no Ceu (a checagem do alem segue pra ele): o soco letal nao o desfaz;
	///   C10h/i/j. os controles: o cidadao morto no Ceu segue de pe, o vilao que ja nasce morto no Inferno segue de pe e de aureola,
	///   e o fantasma Majin segue se desfazendo no soco e se refazendo no relogio de 30 s.
	///
	/// PELOS CAMINHOS DE PRODUCAO: o `NascerNpc` com os moldes de verdade (`majin_boo` e `raditz`, com estagios; `supremo_kaioh`,
	/// cidadao), a morte pelo `CombatState.Morrer`, o prazo e o dreno de todo NPC morto (`VenceuOPrazoDaMorte` + `TirarOsNpcsMortos`,
	/// que chamam o `DeixarOCadaver`), o dano pronto do soco e do ki (`MeleeResolver.AplicarDanoPronto`, o par da `--infernoteste`), o
	/// `CombatState.Tick` do relogio do Majin desfeito e o `TickDosCadaveres`. A morte passa por cima do seguro (`ignorarSeguro`): o
	/// chefe com forma por vir nao morre (o golpe vira a transformacao, `NegarMorteDoChefe`), e a regra medida le so o `Papel` -- o
	/// degrau nao entra nela. Os Majins que nao sao chefe (o da Terra, o recem-morto, o do Ceu e o fantasma) sao forjados (o unico molde
	/// de raca Majin e o do chefe); o recem-morto morre pelo `CombatState.Morrer`, e o fantasma pelo `FazerMortoDoAlem` de producao, o
	/// mesmo das almas e dos viloes do Inferno.
	///
	/// OS CAMPOS NOVOS ENTRAM NAS REGUAS SO COMO CONDICAO A MAIS (o `CadaverDeChefe` nas C10b/c/f, o `ChefeQueNaoViraFantasma` nas
	/// C10h/i): o que elas medem e a pose, a aureola, a cura, o desfazer e o corpo que sai -- e a falha diz qual metade do conserto
	/// caiu. Os mutantes de cada linha moram no `pedido/374/mutantes_374.py`.
	/// ====================================================================================
	/// </summary>
	private void OChefeMortoNoAlemNaoViraFantasma(List<ServerPlayer> forjados)
	{
		GD.Print("[cadaver] -- 10) o chefe morto no alem nao vira fantasma, e nenhum corpo morto de Majin se desfaz (o pedido 374) --");

		ZoneKey ceu = ZoneKey.Premade(Alem.ZonaDoCeu), inferno = ZoneKey.Premade(Alem.ZonaDoInferno), terra = ZoneKey.Premade("Earth");
		var sorte = new Random(374);
		var nascidos = new List<ServerPlayer>();
		ulong lugar = 0;

		ServerPlayer? NascerDaBancada(string molde, ZoneKey z)
		{
			lugar++;
			ServerPlayer? npc = NascerNpc(molde, z, PontoDeHabitante(z, lugar), 0x7374_0000UL + lugar);
			if (npc != null) { forjados.Add(npc); nascidos.Add(npc); }
			return npc;
		}

		ServerPlayer ForjarMajin(string nome, ZoneKey z)
		{
			var f = new ServerPlayer
			{
				Id = _nextId++, Peer = null, Name = nome, Race = "Majin", Genero = "Male", Idade = 25,
				Zone = z, Pos = PontoDeNascimento(z), LastInputMs = NowMs(), Conta = "bancada_cadaver_majin", Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Majin", BP = 1000 }, Livro = new Jandirus.Core.Skills.SkillBook(),
			};
			f.Ficha.Class = "Normal";
			PorNoMundo(f);
			forjados.Add(f);
			return f;
		}

		// O GOLPE LETAL NUM NUCLEO, pelo dano pronto de producao. So durante o golpe, os membros de fora do nucleo saem do sorteio:
		// marcados `Aninhado`, que o `Body.Sortear` pula e que o resto do golpe so pergunta do membro ATINGIDO (a propagacao segue o
		// `Dono`) -- e voltam no `finally`. Com a chance zerada (o jeito da `--infernoteste`) sobrava o piso de 0,01 no sorteio: um
		// golpe em ~1.400 caia num braco, e o binario de mutantes que caisse nele deixaria de ser exato.
		GolpeResultado GolpeNoNucleo(ServerPlayer v, bool porKi)
		{
			var fora = new List<BodyPart>();
			foreach (BodyPart parte in v.Combate.Corpo.Partes)
				if (parte.Papel != Vitalidade.Nucleo && !parte.Aninhado) { parte.Aninhado = true; fora.Add(parte); }
			try { return MeleeResolver.AplicarDanoPronto(v.Combate, 1e9, letal: true, sorte, "cabeca", porKi); }
			finally { foreach (BodyPart membro in fora) membro.Aninhado = false; }
		}

		// O PRAZO DOS 2 s ADIANTADO E O DRENO DO FIM DO TIQUE (a linha do `TickCombate` e o `TirarOsNpcsMortos`, como na
		// `--infernoteste`): devolve o cadaver que o `DeixarOCadaver` deixou deste morto, ou nulo
		ServerPlayer? Drenar(ServerPlayer morto)
		{
			int idAntes = _nextId;
			morto.RelogioDaMorte = NowMs() - 1;
			if (morto.Ficha.dead && NowMs() >= morto.RelogioDaMorte) VenceuOPrazoDaMorte(morto);
			TirarOsNpcsMortos();
			ServerPlayer? deixado = null;
			foreach (ServerPlayer o in ZoneList(morto.Zone.Hash))
				if (o.ECadaver && o.Id >= idAntes && o.NomeDeQuemMorreu == morto.Name) deixado = o;
			if (deixado != null) forjados.Add(deixado);
			return deixado;
		}

		// O MOEDOR: golpes letais (soco e ki alternados, o membro sorteado como em jogo) ate o corpo inteiro chegar a zero, e depois o
		// `TickDosCadaveres` de producao. Conta o que um cadaver nao pode fazer: SARAR (a soma dos membros subir) e SE DESFAZER
		(bool Curou, bool Desfez, bool Destrocado, bool Saiu) Moer(ServerPlayer corpo)
		{
			bool curou = false, desfez = false;
			double antes = corpo.Combate.Corpo.Partes.Sum(p => p.Vida);
			for (int i = 0; i < 400 && !EstaDestrocado(corpo); i++)
			{
				GolpeResultado r = MeleeResolver.AplicarDanoPronto(corpo.Combate, 1e9, letal: true, sorte, null, porKi: i % 2 == 1);
				double agora = corpo.Combate.Corpo.Partes.Sum(p => p.Vida);
				if (agora > antes + 1e-6) curou = true;
				antes = agora;
				if (r.Desfez || corpo.Combate.Desfeito || corpo.Combate.Intocavel) desfez = true;
			}
			bool destrocado = EstaDestrocado(corpo);
			TickDosCadaveres();
			return (curou, desfez, destrocado, !ZoneList(corpo.Zone.Hash).Contains(corpo));
		}

		try
		{
			// ---------------- C10a: o chefe morto no Ceu cai deitado, e o golpe letal seguinte nao o cura ----------------
			ServerPlayer? vivo = NascerDaBancada("majin_boo", ceu);
			AfirmarCad("C10. (374) (montagem) um Majin Boo de producao nasceu VIVO no Ceu, e e chefe (o molde tem estagios)",
					   vivo != null && vivo.Papel is { EhChefe: true } && !vivo.Ficha.dead && vivo.Zone.Equals(ceu), vivo?.Name ?? "ninguem");
			if (vivo != null)
			{
				bool morreu = vivo.Combate.Morrer(ignorarSeguro: true);
				bool deitado = morreu && vivo.Ficha.dead && vivo.Deitado && !vivo.MortoDePe && EhCadaver(vivo)
							   && vivo.Pose(NowMs(), false) == Protocol.Pose.Nocauteado && !Alem.TemAureola(vivo.Ficha.dead, vivo.MorteJaViajou);
				string antesDoRaio = $"morreu {morreu}; deitado {vivo.Deitado}; de pe {vivo.MortoDePe}; pose {vivo.Pose(NowMs(), false)}; "
								   + $"aureola {Alem.TemAureola(vivo.Ficha.dead, vivo.MorteJaViajou)}";
				GolpeResultado raio = GolpeNoNucleo(vivo, porKi: true);
				bool naoCurou = raio.Dano > 0 && vivo.Ficha.dead && vivo.Combate.Corpo.DeveMorrer() && vivo.Zone.Equals(ceu);
				AfirmarCad("C10a. (374) **O CHEFE MORTO NO CEU CAI DEITADO**, sem aureola, e o golpe letal de ki seguinte NAO o cura nem o "
						 + "leva pra mesa do Enma (o dono: 'de vc matar um boss nesses locais e o jogo n reviver eles automaticamente')",
						   deitado && naoCurou,
						   $"{antesDoRaio}; raio {raio.Dano:0} ({raio.Membro}); nucleo cedido {vivo.Combate.Corpo.DeveMorrer()}; "
						 + $"zona {vivo.Zone.Name}");
				RemoverNpc(vivo);
			}

			// ---------------- C10b a C10e: o cadaver do chefe, no Ceu ----------------
			ServerPlayer? boo = NascerDaBancada("majin_boo", ceu);
			ServerPlayer? cadaver = boo != null && boo.Combate.Morrer(ignorarSeguro: true) ? Drenar(boo) : null;
			AfirmarCad("C10. (374) (montagem) um segundo Majin Boo morreu no Ceu, saiu do mundo pelo dreno de todo NPC morto e deixou ali o "
					 + "CADAVER (o `DeixarOCadaver` de producao)",
					   boo != null && cadaver != null && !_players.ContainsKey(boo.Id) && cadaver.Zone.Equals(ceu), boo?.Name ?? "ninguem");
			if (cadaver != null)
			{
				AfirmarCad("C10b. (374) **O CADAVER DO CHEFE NASCE DEITADO** no Ceu: ele guarda que era de chefe (`CadaverDeChefe`, a foto "
						 + "do `Papel` do morto) e nao fica de pe",
						   cadaver.CadaverDeChefe && cadaver.Deitado && !cadaver.MortoDePe && EhCadaver(cadaver)
						   && cadaver.Pose(NowMs(), false) == Protocol.Pose.Nocauteado,
						   $"de chefe {cadaver.CadaverDeChefe}; deitado {cadaver.Deitado}; de pe {cadaver.MortoDePe}; "
						 + $"pose {cadaver.Pose(NowMs(), false)}");
				AfirmarCad("C10c. (374) **...E SEM AUREOLA**: o login do morto (`JaViajouAoEntrar`) nao o trata como quem ja viajou -- nem "
						 + "a aureola, nem a que vai pro fio, nem o relogio trancado",
						   cadaver.CadaverDeChefe && !cadaver.MorteJaViajou && !Alem.TemAureola(cadaver.Ficha.dead, cadaver.MorteJaViajou)
						   && !cadaver.EnvAureola && cadaver.RelogioDaMorte != long.MaxValue,
						   $"de chefe {cadaver.CadaverDeChefe}; ja viajou {cadaver.MorteJaViajou}; no fio {cadaver.EnvAureola}; "
						 + $"relogio trancado {cadaver.RelogioDaMorte == long.MaxValue}");

				GolpeResultado soco = GolpeNoNucleo(cadaver, porKi: false);
				AfirmarCad("C10d. (374) **O SOCO LETAL NAO DESFAZ O CADAVER MAJIN** (o dono: 'Todo corpo Majin'): o nucleo cede e ele nao "
						 + "vira pedacos intocaveis",
						   soco.Dano > 0 && !soco.Desfez && !cadaver.Combate.Desfeito && !cadaver.Combate.Intocavel,
						   $"dano {soco.Dano:0} ({soco.Membro}); desfez {soco.Desfez}; desfeito {cadaver.Combate.Desfeito}; "
						 + $"intocavel {cadaver.Combate.Intocavel}");

				var moido = Moer(cadaver);
				AfirmarCad("C10e. (374) **...E SOCO E KI O MOEM ATE O FIM**: sem sarar e sem se desfazer, o corpo inteiro chega a zero e o "
						 + "`TickDosCadaveres` o tira do Ceu",
						   !moido.Curou && !moido.Desfez && moido.Destrocado && moido.Saiu,
						   $"sarou {moido.Curou}; desfez {moido.Desfez}; destrocado {moido.Destrocado}; saiu {moido.Saiu}");
			}

			// ---------------- C10f: o cadaver de um chefe que NAO refaz membro (e nele que a cura do Enma apareceria) ----------------
			ServerPlayer? raditz = NascerDaBancada("raditz", ceu);
			ServerPlayer? doRaditz = raditz != null && raditz.Combate.Morrer(ignorarSeguro: true) ? Drenar(raditz) : null;
			AfirmarCad("C10. (374) (montagem) um Raditz (chefe Saiyajin, que nao refaz membro) morreu no Ceu e deixou o cadaver ali",
					   doRaditz != null && doRaditz.Zone.Equals(ceu) && !doRaditz.Combate.Corpo.RegeneraDecepado, raditz?.Name ?? "ninguem");
			if (doRaditz != null)
			{
				bool dePe = doRaditz.MortoDePe;
				var moidoR = Moer(doRaditz);
				AfirmarCad("C10f. (374) **O CADAVER DE UM CHEFE QUE NAO REFAZ MEMBRO TAMBEM SE DESTROI** no Ceu: deitado, e o golpe que "
						 + "zera o nucleo nao chama a 'morte de novo' do fantasma, que o curava inteiro",
						   doRaditz.CadaverDeChefe && !dePe && !moidoR.Curou && !moidoR.Desfez && moidoR.Destrocado && moidoR.Saiu,
						   $"de chefe {doRaditz.CadaverDeChefe}; de pe {dePe}; sarou {moidoR.Curou}; desfez {moidoR.Desfez}; "
						 + $"destrocado {moidoR.Destrocado}; saiu {moidoR.Saiu}");
			}

			// ---------------- C10g: o cadaver do Majin que NAO e chefe, na Terra ----------------
			ServerPlayer daTerra = ForjarMajin("bancada: Majin da Terra", terra);
			ServerPlayer doMajin = DeixarOCadaver(daTerra);
			forjados.Add(doMajin);
			AfirmarCad("C10. (374) (montagem) o cadaver de um Majin que NAO e chefe nasceu na Terra: corpo de Majin, que refaz membro",
					   doMajin.ECadaver && doMajin.Zone.Equals(terra) && CorpoDeMajin(doMajin) && doMajin.Combate.Corpo.RegeneraDecepado
					   && !doMajin.CadaverDeChefe);
			var moidoM = Moer(doMajin);
			AfirmarCad("C10g. (374) **O CADAVER DO MAJIN QUE NAO E CHEFE, NA TERRA, NAO SE DESFAZ** (o dono: 'Todo corpo Majin'): soco e ki "
					 + "o moem ate o `TickDosCadaveres` o tirar, sem pedacos intocaveis",
					   !moidoM.Curou && !moidoM.Desfez && moidoM.Destrocado && moidoM.Saiu,
					   $"sarou {moidoM.Curou}; desfez {moidoM.Desfez}; destrocado {moidoM.Destrocado}; saiu {moidoM.Saiu}");

			// ---------------- C10k: o corpo morto DEITADO dos 2 s, antes do dreno -- na Terra ----------------
			// E o corpo que o `AlvoNaFrente` devolve depois da morte (o marcado, ou o corpo quando nao ha vivo no cone). NA TERRA a pose nao
			// depende da guarda do chefe (ali o `MortoDePe` deste morto e falso com ou sem ela), entao a regua mede so o corte do corpo
			// deitado no `SeDesfazAoMorrer` -- no Ceu os mutantes do `MortoDePe` a derrubariam junto. E o mesmo corte que pega o Kid Boo
			// recem-morto no Ceu (o da C10a).
			ServerPlayer recemMorto = ForjarMajin("bancada: Majin morto", terra);
			bool morreuNaTerra = recemMorto.Combate.Morrer(ignorarSeguro: true);
			AfirmarCad("C10. (374) (montagem) um Majin morreu na Terra e esta no chao dos 2 s: morto, DEITADO, e nao e o cadaver deixado "
					 + "(`ECadaver`) -- corpo de Majin, que refaz membro",
					   morreuNaTerra && EhCadaver(recemMorto) && !recemMorto.ECadaver && CorpoDeMajin(recemMorto)
					   && recemMorto.Combate.Corpo.RegeneraDecepado && !recemMorto.Combate.Desfeito);
			GolpeResultado socoNoMorto = GolpeNoNucleo(recemMorto, porKi: false);
			AfirmarCad("C10k. (374) **O CORPO MORTO DOS 2 s NAO SE DESFAZ NO SOCO** (o dono: 'me referi ao corpo quando falei morto'): o Majin "
					 + "recem-morto, deitado antes do dreno, leva o soco letal no nucleo e continua corpo, sem pedacos intocaveis",
					   socoNoMorto.Dano > 0 && !socoNoMorto.Desfez && !recemMorto.Combate.Desfeito && !recemMorto.Combate.Intocavel
					   && EhCadaver(recemMorto),
					   $"dano {socoNoMorto.Dano:0} ({socoNoMorto.Membro}); desfez {socoNoMorto.Desfez}; desfeito {recemMorto.Combate.Desfeito}; "
					 + $"intocavel {recemMorto.Combate.Intocavel}; morto deitado {EhCadaver(recemMorto)}");

			// ---------------- C10l: o cadaver DE PE de um Majin que NAO e chefe, no Ceu ----------------
			// O cadaver de quem nao e chefe nasce de pe no alem (a checagem do alem segue pra ele): o corte do corpo deitado nao o pega,
			// so o do cadaver deixado (`ECadaver`).
			ServerPlayer doCeu = ForjarMajin("bancada: Majin do Ceu", ceu);
			ServerPlayer cadaverDePe = DeixarOCadaver(doCeu);
			forjados.Add(cadaverDePe);
			AfirmarCad("C10. (374) (montagem) o cadaver de um Majin que NAO e chefe nasceu no Ceu DE PE (a checagem do alem vale pra ele): corpo "
					 + "de Majin, que refaz membro",
					   cadaverDePe.ECadaver && cadaverDePe.Zone.Equals(ceu) && !cadaverDePe.CadaverDeChefe && cadaverDePe.MortoDePe
					   && !EhCadaver(cadaverDePe) && CorpoDeMajin(cadaverDePe) && cadaverDePe.Combate.Corpo.RegeneraDecepado);
			GolpeResultado socoDePe = GolpeNoNucleo(cadaverDePe, porKi: false);
			AfirmarCad("C10l. (374) **O CADAVER DE PE TAMBEM NAO SE DESFAZ** (o dono: 'Todo corpo Majin'): o cadaver do Majin que nao e chefe, "
					 + "de pe no Ceu, leva o soco letal no nucleo e nao vira pedacos intocaveis",
					   socoDePe.Dano > 0 && !socoDePe.Desfez && !cadaverDePe.Combate.Desfeito && !cadaverDePe.Combate.Intocavel,
					   $"dano {socoDePe.Dano:0} ({socoDePe.Membro}); desfez {socoDePe.Desfez}; desfeito {cadaverDePe.Combate.Desfeito}; "
					 + $"intocavel {cadaverDePe.Combate.Intocavel}; de pe {cadaverDePe.MortoDePe}");

			// ---------------- C10h, C10i, C10j: os controles (o que NAO mudou) ----------------
			ServerPlayer? kaioh = NascerDaBancada("supremo_kaioh", ceu);
			AfirmarCad("C10. (374) (montagem) um Supremo Kaioh (cidadao, nao chefe) nasceu vivo no Ceu",
					   kaioh != null && kaioh.Papel is { EhChefe: false } && !kaioh.Ficha.dead, kaioh?.Name ?? "ninguem");
			if (kaioh != null)
			{
				bool kaiohMorreu = kaioh.Combate.Morrer(ignorarSeguro: true);
				AfirmarCad("C10h. (374) (controle) **QUEM NAO E CHEFE SEGUE COMO ANTES**: o Supremo Kaioh morto no Ceu fica DE PE -- a "
						 + "checagem do alem vale pra ele (o `ChefeQueNaoViraFantasma` nao o pega)",
						   kaiohMorreu && kaioh.Ficha.dead && !kaioh.ChefeQueNaoViraFantasma && kaioh.MortoDePe && !kaioh.Deitado
						   && !EhCadaver(kaioh),
						   $"morreu {kaiohMorreu}; chefe sem fantasma {kaioh.ChefeQueNaoViraFantasma}; de pe {kaioh.MortoDePe}; "
						 + $"deitado {kaioh.Deitado}");
			}

			ServerPlayer? vilao = NascerDaBancada("majin_boo", inferno);
			if (vilao != null) FazerMortoDoAlem(vilao);
			AfirmarCad("C10. (374) (montagem) um Majin Boo nasceu no Inferno e virou morto do alem pelo `FazerMortoDoAlem` (o vilao que "
					 + "volta no Inferno): chefe, morto e com a viagem feita",
					   vilao != null && vilao.Papel is { EhChefe: true } && vilao.Ficha.dead && vilao.MorteJaViajou, vilao?.Name ?? "ninguem");
			if (vilao != null)
				AfirmarCad("C10i. (374) (controle) **O CHEFE QUE JA NASCE MORTO LA SEGUE COMO E**: o vilao do Inferno continua de pe e "
						 + "de aureola (o `MorteJaViajou` aceso o separa do chefe que acabou de morrer)",
						   !vilao.ChefeQueNaoViraFantasma && vilao.MortoDePe && !vilao.Deitado
						   && Alem.TemAureola(vilao.Ficha.dead, vilao.MorteJaViajou) && !EhCadaver(vilao),
						   $"chefe sem fantasma {vilao.ChefeQueNaoViraFantasma}; de pe {vilao.MortoDePe}; deitado {vilao.Deitado}");

			ServerPlayer fantasma = ForjarMajin("bancada: fantasma Majin", ceu);
			FazerMortoDoAlem(fantasma);
			bool fantasmaDePe = !fantasma.ECadaver && fantasma.MortoDePe && Alem.TemAureola(fantasma.Ficha.dead, fantasma.MorteJaViajou);
			GolpeResultado socoNoFantasma = GolpeNoNucleo(fantasma, porKi: false);
			bool desfeito = fantasma.Combate.Desfeito, intocavel = fantasma.Combate.Intocavel;
			// ...E SE REFAZ: o relogio dos 30 s (`CombatState.SegundosDesfeito`) anda no `CombatState.Tick`, o que o `TickCombate` roda em
			// todo corpo do `_players` -- e o fantasma esta la; o cadaver nao (era por isso que ele ficava em pedacos pra sempre)
			int segundos = 0;
			for (; segundos < 600 && fantasma.Combate.Desfeito; segundos++) fantasma.Combate.Tick(1.0);
			bool refez = !fantasma.Combate.Desfeito && !fantasma.Ficha.KO && !fantasma.Combate.Corpo.DeveMorrer() && fantasma.MortoDePe;
			AfirmarCad("C10j. (374) (controle) **O FANTASMA MAJIN SEGUE SE DESFAZENDO, E SE REFAZ** (o dono: 'Fantasma pode manter, me "
					 + "referi ao corpo quando falei morto'): de pe e de aureola no Ceu, o soco letal o desfaz em pedacos e o relogio de "
					 + "30 s o refaz inteiro -- so o CORPO MORTO (o cadaver e o deitado dos 2 s) deixou de se desfazer",
					   fantasmaDePe && socoNoFantasma.Desfez && desfeito && intocavel && refez,
					   $"de pe e de aureola {fantasmaDePe}; desfez {socoNoFantasma.Desfez}; desfeito {desfeito}; intocavel {intocavel}; "
					 + $"refez {refez} ({segundos} s)");
		}
		finally
		{
			// OS NPCS QUE AINDA ESTAO NO MUNDO SAEM PELA PORTA DE PRODUCAO (com o `PeerLeft` pra zona); o resto sai no `finally` da bancada
			foreach (ServerPlayer nascido in nascidos)
				if (_players.ContainsKey(nascido.Id)) RemoverNpc(nascido);
		}
	}
}
