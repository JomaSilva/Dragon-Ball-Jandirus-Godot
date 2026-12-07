using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DO TIRO DA IA (`--tiroiateste`) -- roda no BOOT, sem ninguem em jogo.
///
///     Godot --headless --path . --server --port 7961 --tiroiateste
///
/// ============================ POR QUE ELA EXISTE, SE JA HA DUAS QUE MEDEM A IA ATIRANDO ============================
/// A `--iateste` mede a DECISAO com um <c>Tiro</c> sintetico (ela mesma explica por que: registrar
/// uma tecnica de teste em `TecnicasDeLonge` valeria pro processo inteiro). A `--embatekiteste` mede
/// o ARSENAL num corpo forjado a que a bancada DEU a skill na mao (`DarSkillDoRaio`). As duas estao
/// certas no que afirmam -- e nenhuma das duas responde a pergunta que esta camada faz:
///
///     **um NPC nascido pelo caminho de producao chega a atirar em alguem?**
///
/// Entre o `Tiro` sintetico e o tiro de verdade ha uma cadeia inteira que nenhuma delas atravessa:
/// o molde do `npcs.json`, o `SorteioDeNpc` que compra as skills dele, o `NivelDasSkills` que crava
/// o degrau, o `VerbosAtivos` que traduz degrau em verb, o `SabeTecnica`, o `ArsenalDeLonge`, o
/// cerebro, o `AplicarComando` e finalmente o `UsarHabilidade`. Um elo frouxo em qualquer ponto
/// dessa fila produz o MESMO sintoma -- um NPC que nunca atira -- e nenhuma bancada fica vermelha.
///
/// Foi exatamente o que ela achou na primeira rodada. Ver a familia 1.
/// ==============================================================================================================
///
/// ============================ O QUE ELA AFIRMA ============================
///  1. QUEM ATIRA, POR MOLDE: quantos dos corpos que o `npcs.json` descreve saem do sorteio de
///     producao com arsenal, e com QUAIS verbs -- os tres degraus (25/30/35) medidos contra o
///     `nivelDasSkills` de cada molde.
///  2. DE PONTA A PONTA: um NPC de molde, alvo na frente, tique de producao -- e um projetil de
///     verdade na zona, com o Ki pago pela formula do jogador.
///  3. QUANDO ele atira: as cinco recusas do `EscolherTiro` medidas uma a uma, no tique.
///  4. O CANAL DO RAIO: o pulso abre, o relogio fecha, e o corpo fica plantado enquanto isso.
///  5. DOIS NPCs: os feixes de dois corpos dirigidos se encontram e a disputa roda sozinha, sem
///     teclado nenhum, e ela ACABA.
///  6. O CUSTO, MEDIDO: uma zona de NPCs armados contra a mesma zona de NPCs sem arsenal.
///  8. A ESFERA E O TIRO DE TODO DIA (pedido 291): todo molde que atira o raio atira a esfera, e na luta de longe
///     saem pelo menos duas esferas por raio -- com o dado e o relogio da bancada fixos.
///  9. O NOME DA ESFERA (pedido 292): o `Basic_Blast` se chama "Esfera de Ki" ("Ki Blast" em ingles) na ficha e no projetil.
/// =========================================================================
/// </summary>
public partial class GameServer
{
	private int _tiOk, _tiFalhou;

	private void AfirmarTi(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _tiOk++; GD.Print($"[tiroia]   OK    {oque}"); return; }
		_tiFalhou++;
		GD.PrintErr($"[tiroia]   FALHA {oque}   {detalhe}");
	}

	public void RodarBancadaDoTiroDaIa()
	{
		_tiOk = _tiFalhou = 0;
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[tiroia] ================ O TIRO DA IA ================");
		AfirmarTi("a zona da bancada tem colisao carregada", _pjMapa != null);

		long relogioDeAntes = AdiantoDoRelogioDeTeste;   // (2026-12-06) a familia 6 adianta o relogio da bancada; o fim dela o devolve
		try
		{
			QuemAtiraPorMolde();
			DePontaAPonta();
			QuandoEleAtira();
			OCanalDoRaio();
			// (2026-12-06, o pedido 291) na familia 5 o raio nao espera as esferas -- o porque esta no cabecalho dela
			Cerebro.SemPreferenciaPelaEsferaDeTeste = true;
			try { DoisNpcsSeCruzando(); }
			finally { Cerebro.SemPreferenciaPelaEsferaDeTeste = false; }
			ACalibragem();
			OCustoDoArsenal();
			AEsferaEOTiroDeTodoDia();
			ONomeDaEsfera();
		}
		finally
		{
			EscutaDeTecnicasDaIa = null;
			AdiantoDoRelogioDeTeste = relogioDeAntes;
			LimparEmbatesDaBancada();
		}

		GD.Print($"[tiroia] ================ {_tiOk} passaram, {_tiFalhou} falharam ================");
	}

	// =====================================================================
	// 1) QUEM ATIRA, POR MOLDE
	// =====================================================================
	/// <summary>
	/// O SORTEIO DE PRODUCAO, molde por molde, e o arsenal que sai dele.
	///
	/// ============================ ISTO ACHOU O ELO FROUXO ============================
	/// Os tres verbs que voam sao concedidos por DEGRAU DE NIVEL, e nao por compra:
	/// `Basic_Ki_Effusion` 25 -> `Ki_Wave`, `Basic_Ki_Control` 30 -> `Guided_Ball`,
	/// `Ki_Unlocked` 35 -> `Basic_Blast` (`niveis.json`; ver o bloco do `SabeTecnica`).
	///
	/// O molde do NPC crava UM nivel pra TODAS as skills dele (`nivelDasSkills`) -- e o do cidadao
	/// era **20**, tres degraus abaixo do primeiro. Como o cidadao e o unico tipo que nasce hoje
	/// (o recorte do dono barra inimigo comum), o sistema inteiro de ataque de ki era invisivel em
	/// jogo: a tabela preenchida, o gancho aceso, a decisao escrita, e nenhum corpo no mundo com
	/// uma unica linha de arsenal.
	///
	/// A conferencia e por MOLDE e nao "existe algum NPC que atira", de proposito: a resposta util
	/// pra quem edita o `npcs.json` e *qual* molde atira e com o que.
	/// ============================================================================
	/// </summary>
	private void QuemAtiraPorMolde()
	{
		GD.Print("[tiroia] -- 1) QUEM ATIRA, POR MOLDE (sorteio de producao, 24 sementes cada)");

		if (_moldes == null || _racas == null || _skills == null)
		{
			AfirmarTi("os catalogos de molde/raca/skill estao carregados", false);
			return;
		}

		int moldesQueAtiram = 0;
		foreach (MoldeDeNpc molde in _moldes.Todos)
		{
			int comArsenal = 0;
			var verbos = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

			for (ulong i = 0; i < 24; i++)
			{
				ServerPlayer sorteado = CorpoDeMolde(molde, i);
				Arsenal a = ArsenalDeLonge(sorteado);
				if (!a.TemAlguma) continue;
				comArsenal++;
				for (int k = 0; k < a.Quantas; k++) verbos.Add(a[k].Id);
			}

			if (comArsenal > 0) moldesQueAtiram++;
			GD.Print($"[tiroia]     {molde.Id,-24} nivel {molde.NivelDasSkills,3:0}  "
				   + $"{comArsenal,2}/24 com arsenal  [{string.Join(", ", verbos)}]");
		}

		AfirmarTi("ALGUM molde do `npcs.json` produz um corpo que sabe atirar",
				  moldesQueAtiram > 0,
				  "nenhum dos moldes chega aos degraus 25/30/35 -- o sistema de ki nao aparece em jogo");

		// ============================ O QUE NASCE HOJE, E NAO O QUE PODERIA NASCER ============================
		// O recorte do dono (`Povoamento.PodeNascer`) barra inimigo comum. Entao a pergunta que
		// importa pro jogo de hoje nao e "algum molde atira", e sim "algum molde que PODE NASCER
		// atira" -- e essas sao respostas diferentes enquanto o recorte estiver de pe.
		// ================================================================================================
		int nascemEAtiram = 0;
		foreach (MoldeDeNpc molde in _moldes.Todos)
		{
			if (!Povoamento.PodeNascer(molde.Tipo)) continue;
			for (ulong i = 0; i < 24; i++)
				if (ArsenalDeLonge(CorpoDeMolde(molde, i)).TemAlguma) { nascemEAtiram++; break; }
		}
		AfirmarTi("...e ele NASCE hoje (o recorte do dono nao deixa o unico atirador de fora)",
				  nascemEAtiram > 0, "so moldes barrados pelo `PodeNascer` atiram");

		// ============================ O DEGRAU E A REGRA, E ELE E MEDIDO UM A UM ============================
		// A tabela acima diz o que os moldes de HOJE produzem; isto aqui diz POR QUE. Cada verb entra
		// no seu degrau e nao um antes -- e a cadeia medida e a de producao inteira
		// (`NiveisDeSkill.Por` -> `DestravaOVerbo` -> `SabeTecnica` -> `ArsenalDeLonge`), a mesma que o
		// `SorteioDeNpc` percorre quando crava o `nivelDasSkills`.
		//
		// A primeira versao disto pedia o degrau a um corpo de MOLDE, e reprovou tres vezes por um
		// defeito da bancada e nao do jogo: subir o nivel de todas as skills de um cidadao nao lhe da
		// `Basic_Ki_Effusion` se ele nunca comprou essa skill. Nivel e degrau de uma skill que se TEM.
		// ================================================================================================
		foreach ((string path, int degrau, string verbo) in new[]
		{
			("/datum/skill/mind/Basic_Ki_Effusion", 25, "Ki_Wave"),
			("/datum/skill/mind/Basic_Ki_Control", 30, "Guided_Ball"),
			("/datum/skill/mind/Ki_Unlocked", 35, "Basic_Blast"),
		})
		{
			ServerPlayer antes = Forjar($"Degrau{degrau}-", CorredorLivre(4), bp: 50_000);
			antes.Livro.Dar(path);
			antes.Niveis.Por(path, degrau - 1);
			AfirmarTi($"um degrau ABAIXO ({degrau - 1}) de `{path.Split('/')[^1]}` nao da `{verbo}`",
					  !ArsenalTem(antes, verbo));

			ServerPlayer no = Forjar($"Degrau{degrau}", CorredorLivre(4), bp: 50_000);
			no.Livro.Dar(path);
			no.Niveis.Por(path, degrau);
			AfirmarTi($"...e no degrau {degrau} ele passa a ter `{verbo}`", ArsenalTem(no, verbo));
		}

		// ============================ E O QUE ELE SABE SEM DEGRAU NENHUM: O `dadas` ============================
		// O DM decide quem atira por uma FLAG do mob (`isBlaster`, NPCAI.dm:39) -- la o NPC nao aprende
		// nada, ele simplesmente atira. Aqui ele passa pelo funil do jogador, entao a flag virou a
		// skill DADA do molde. Esta afirmacao e a que liga as duas pontas: sem ela, "arrumei o
		// `npcs.json`" seria uma frase e nao uma medida.
		// =================================================================================================
		MoldeDeNpc? lutador = _moldes.Get("rival_do_mundo");
		if (lutador != null)
			AfirmarTi("o `dadas` do molde de luta entrega o RAIO -- e e ele o `isBlaster` do DM",
					  ArsenalTem(CorpoDeMolde(lutador, 3), "Ki_Wave"),
					  "sem isto o contra-feixe e a colisao de ki entre NPCs nunca acontecem em jogo");

		MoldeDeNpc? povo = _moldes.Get("cidadao");
		if (povo != null)
		{
			// (2026-10-12) O HABITANTE PODE SORTEAR UM TALENTO DE LONGE (`MoldeDeNpc.Talentos`: o raio, a bola), e a
			// semente dele sai da do universo da pasta de save em que a bancada roda -- numa pasta sim, noutra nao. O
			// que se mede aqui e o `dadas`, o kit que o MOLDE entrega: com os talentos desligados.
			SorteioDeNpc.TalentosDesligadosDeTeste = true;
			try
			{
				AfirmarTi("...e o `dadas` do HABITANTE continua sem nenhum (pacifico nao ganha raio de brinde -- o que ele sorteia a mais e TALENTO, medido na `--v020teste`)",
						  !ArsenalDeLonge(CorpoDeMolde(povo, 3)).TemAlguma);
			}
			finally { SorteioDeNpc.TalentosDesligadosDeTeste = false; }
		}

		LimparEmbatesDaBancada();
	}

	/// <summary>
	/// UM CORPO PELO SORTEIO DE PRODUCAO -- `SorteioDeNpc.Sortear`, o mesmo que o `NascerNpc` chama.
	///
	/// Ele NAO entra no mundo: esta familia pergunta o que o molde PRODUZ, e por um corpo por molde
	/// por semente o `PorNoMundo`/`RemoverDoMundo` seria trabalho que nao muda a resposta. As
	/// familias que precisam de corpo no mundo usam o `Forjar` das outras bancadas.
	///
	/// `nivel` maior que zero substitui o `NivelDasSkills` do molde -- e como se le o degrau de um
	/// molde hipotetico sem editar o `npcs.json`.
	/// </summary>
	private ServerPlayer CorpoDeMolde(MoldeDeNpc molde, ulong lugar, double nivel = -1)
	{
		ulong semente = SorteioDeNpc.SementeDe(SeedDoUniverso, molde.Id, lugar);
		double guardado = molde.NivelDasSkills;
		if (nivel >= 0) molde.NivelDasSkills = nivel;
		FichaSorteada s = SorteioDeNpc.Sortear(molde, semente, _racas!, _skills, "Earth", MediaDoServidor());
		molde.NivelDasSkills = guardado;

		return new ServerPlayer
		{
			Id = 0, Peer = null, Name = s.Nome, Race = s.Raca, Class = s.Classe,
			Zone = ZonaDaBancadaDeProjetil, Ficha = s.Ficha, Livro = s.Livro, Niveis = s.Niveis,
			// (2026-12-05, o pedido 291) O PAPEL, como o `NascerNpc`: e ele que faz o corpo ser um NPC do mundo, e o NPC do
			// mundo que sabe o raio sabe a esfera (`SabeTecnica`). Sem ele a tabela desta familia mostraria o kit de um corpo
			// que nenhum molde produz em jogo.
			Papel = s.Papel,
		};
	}

	private bool ArsenalTem(ServerPlayer pl, string verb)
	{
		Arsenal a = ArsenalDeLonge(pl);
		for (int i = 0; i < a.Quantas; i++)
			if (string.Equals(a[i].Id, verb, StringComparison.OrdinalIgnoreCase)) return true;
		return false;
	}

	// =====================================================================
	// 2) DE PONTA A PONTA
	// =====================================================================
	/// <summary>
	/// UM NPC DE MOLDE, UM ALVO NA FRENTE, E O TIQUE DE PRODUCAO. Nada e chamado na mao aqui a nao
	/// ser o proprio `TickDosCorposSemDono` -- se a decisao, o atuador, o verb ou a cobranca
	/// quebrarem, nao aparece projetil nenhum na zona.
	/// </summary>
	private void DePontaAPonta()
	{
		GD.Print("[tiroia] -- 2) DE PONTA A PONTA: DO MOLDE AO PROJETIL NA ZONA");

		(ServerPlayer atirador, ServerPlayer alvo) = DuelistasDeBancada(tiles: 9);
		AfirmarTi("o atirador nasceu com arsenal (senao o resto desta familia nao mede nada)",
				  ArsenalDeLonge(atirador).TemAlguma);
		// O RAMO DA CENA, TRAVADO: sem `Papel` o corpo cai no ramo da FERA e a bancada inteira mede a
		// furia sem dizer (foi o 27/3 de 2026-09-25 -- ver `ArmarComoNpcDeMolde`).
		AfirmarTi("(preparo) ele e um NPC do mundo e a presa sai do funil do NPC (`PresaDoNpc`), nao do da fera",
				  EhNpcDoMundo(atirador) && PresaDoNpc(atirador) == alvo,
				  $"NPC do mundo {EhNpcDoMundo(atirador)}, presa {PresaDoNpc(atirador)?.Name ?? "nenhuma"}");

		double kiAntes = atirador.Ficha.Ki;
		Projetil? tiro = AteAlguemAtirar(atirador, segundos: 12);

		AfirmarTi("o NPC atirou -- e o projetil e dele", tiro != null && tiro.Dono == atirador.Id);
		if (tiro != null)
		{
			AfirmarTi("...e o tiro saiu na direcao do alvo",
					  (alvo.Pos - atirador.Pos).Normalized().X * tiro.Rumo.X
					  + (alvo.Pos - atirador.Pos).Normalized().Y * tiro.Rumo.Y > 0.7f,
					  $"rumo {tiro.Rumo}");
			AfirmarTi("...e ele PAGOU o Ki da formula do jogador (`10*BaseDrain`)",
					  kiAntes - atirador.Ficha.Ki >= 10 * atirador.Ficha.BaseDrain() * 0.98,
					  $"pagou {kiAntes - atirador.Ficha.Ki:0.#}, devia {10 * atirador.Ficha.BaseDrain():0.#}");
		}

		// E O TIRO ACERTA. O funil de dano e o de sempre (`Acertar` -> `DanoDeKi` -> `AplicarDanoPronto`).
		//
		// ============================ SEM O DADO DA DEFLEXAO, PELO MESMO MOTIVO DE SEMPRE ============================
		// O `Acertar` sorteia deflexao em todo impacto contra quem esta de pe e nao e parede pro tiro
		// (os passos 3a-bis e 3 dele; ate 2026-10-12, em todo impacto acima do corte dos fracos), e a
		// chance e a razao entre as duas forcas (`DanoDeKi.ChanceDeDeflexao`, `objects.dm:333`). MEDIDO
		// com os corpos daqui -- dois de 50.000 e o feixe do `Ki_Wave` de `base_damage` 1 --: **1% por
		// impacto**. E uma medicao de "o funil chegou ao fim" que as vezes mede o dado, que e o defeito
		// que derrubou a `--tecnicateste` em 2026-09-02 (la a bola dava 0,0999%). (Entre estes dois
		// iguais hoje so sobra o raspao, a metade dessa chance: defletir de vez pede o dobro do poder do
		// tiro -- `KiContraCorpo.PodeDefletir`. O motivo de tirar o dado e o mesmo.)
		//
		// AQUI O KNOB NAO CABE NA RECEITA: quem monta o tiro e o ARSENAL de producao, dentro da decisao
		// da IA -- escrever `Deflectivel = false` la seria dar a todo NPC do jogo um raio que ninguem
		// deflete. Entao a bancada desarma o que ja esta no ar, a cada tique: e o mesmo campo, pelo
		// mesmo motivo do `RaioDaBancada` da `--projetilteste`, no unico lugar que ela alcanca. Vale
		// pra QUALQUER tiro da zona porque a IA pode atirar mais de uma vez nos 8 s.
		//
		// E nao da pra desligar pelo corpo do alvo: `Fighter.Statify` calcula o `Rkidef` com piso
		// (`max(kidef, 0.1)`, `Core/Stats/Fighter.Statify.cs:88`), entao `Ekidef` de um corpo vivo e
		// sempre maior que zero -- a chance nunca e nula.
		// ============================================================================================================
		double vidaAntes = alvo.Combate.Corpo.Vida();
		// O QUE FOI FEITO DE CADA TIRO, pra a reprovacao dizer DE QUE ele morreu e pra onde ia -- sem isso "vida 100
		// contra 100" manda quem le adivinhar entre errar, bater no cenario e nao ferir.
		//
		// ============================ O DANO ERGUIDO PRA 12: PREPARO DO TEMPO DO CORTE POR DANO ============================
		// DE 2026-10-08 A 2026-10-12 o tiro de dano final abaixo de `DanoDeKi.CorteDoFraco` BATIA SEM FERIR. MEDIDO com
		// os corpos daqui (2026-10-09): o `Ki_Wave` do NPC de 50.000 contra o alvo de 50.000 da dano final 6,00 --
		// abaixo do corte de 10. O raio chegava ao alvo, plantava a cabeca na frente dele e nao tirava vida nenhuma;
		// esta linha so passava nas rodadas em que a IA sorteava outra tecnica nos 8 s (reprovou em 8 de 11 rodadas com
		// a mira no marcado e em 1 de 2 sem ela, `--semmiradeki`, sempre com esta assinatura: nao e a direcao do tiro;
		// e ja reprovava 2 em 4 na noite em que o corte nasceu). Aqui se mede "o funil chegou ao fim", entao o tiro
		// que ja esta no ar foi erguido acima do corte pelo ajudante da `--projetilteste` (`CravarDanoFinal`, que so
		// escala o `ModsBase` do tiro).
		//
		// HOJE (dono, 2026-10-12 -- `KiContraCorpo`) O CORTE POR DANO NAO DECIDE MAIS NADA EM JOGO: quem o tiro nao
		// fere e quem e parede pra ele (quatro vezes o poder do tiro), e o tiro fraco de um igual e golpe (medido na
		// `--projetilteste`, familia 16). Pela regra, o `Ki_Wave` de 6,00 entre estes dois iguais ja fere sem ajuda.
		// O PREPARO FICOU COMO ESTAVA -- a condicao ainda le o `FracoDemais`, e o tiro de 6 ainda sobe pra 12 --, e
		// ninguem mediu esta cena sem ele depois da escada.
		// ====================================================================================================================
		var vistos = new Dictionary<int, Projetil>();
		for (int i = 0; i < 30 * 8 && alvo.Combate.Corpo.Vida() >= vidaAntes; i++)
		{
			foreach (Projetil no in ProjeteisDaZona(atirador.Zone.Hash))
			{
				no.Deflectivel = false;
				if (no.Dono == atirador.Id && DanoDeKi.FracoDemais(DanoFinalDe(no, alvo))) CravarDanoFinal(no, alvo, DanoQueFereDoCorte);
				vistos[no.Id] = no;
			}
			TiqueDeMundo();
		}
		string tiros = string.Join("; ", vistos.Values.Select(v =>
			$"{v.Tipo} rumo ({v.Rumo.X:0.00},{v.Rumo.Y:0.00}) fim {v.Fim}{(v.Vivo ? " (vivo)" : "")} a "
			+ $"{Vec2.Distance(v.Pos, alvo.Pos) / ZoneCollision.TileSize:0.0} tiles do alvo, andou {v.AndouTiles:0.0}, "
			+ $"dano final {DanoFinalDe(v, alvo):0.00} (o corte dos fracos e {DanoDeKi.CorteDoFraco:0})"));
		AfirmarTi("...e alguem levou dano no fim da linha (o funil de ki de producao)",
				  alvo.Combate.Corpo.Vida() < vidaAntes,
				  $"vida {alvo.Combate.Corpo.Vida():0.###} contra {vidaAntes:0.###} | atirador em {atirador.Pos} olhando "
				  + $"{atirador.Facing}, alvo em {alvo.Pos} | {vistos.Count} tiro(s): {tiros}");

		LimparEmbatesDaBancada();
	}

	// =====================================================================
	// 3) QUANDO ELE ATIRA
	// =====================================================================
	/// <summary>
	/// AS RECUSAS DO `EscolherTiro`, medidas NO TIQUE e nao na tabela. A `--iateste` ja mede as
	/// mesmas cinco com `Tiro` sintetico; o que muda aqui e que o dado vem do molde e o gesto passa
	/// pelo atuador -- ou seja, mede-se tambem que nada no meio do caminho reintroduz a permissao.
	/// </summary>
	private void QuandoEleAtira()
	{
		GD.Print("[tiroia] -- 3) QUANDO: AS RECUSAS, NO TIQUE");

		// (a) COLADO: quem esta a um tile soca, nao atira. `AlcanceMin` do `Ki_Wave` = 4 tiles.
		(ServerPlayer perto, ServerPlayer _) = DuelistasDeBancada(tiles: 1);
		AfirmarTi("colado (1 tile) ele NAO atira -- soca", AteAlguemAtirar(perto, 6) == null);
		LimparEmbatesDaBancada();

		// ============================ (b) LONGE DEMAIS: ELE ANDA, E SO ENTAO ATIRA ============================
		// A primeira versao afirmava "a 26 tiles ele NAO atira" e reprovou -- com razao, e o defeito
		// era da afirmacao. Um NPC nao fica parado esperando o alcance: ele avanca (`Plano.Pressionar`)
		// e atira quando entra na janela. Medir "nao atirou em 6 s" mediria a velocidade de caminhada.
		//
		// O que a regra promete e outra coisa, e e esta que da pra medir: **quando o tiro sai, o alvo
		// esta DENTRO da janela** -- ninguem atira de 26 tiles. O teto e o maior `AlcanceMax` da tabela
		// (o raio, 18 tiles), lido da propria tabela e nao digitado aqui.
		// =================================================================================================
		(ServerPlayer longe, ServerPlayer alvoLonge) = DuelistasDeBancada(tiles: 26);
		float noDisparo = -1;
		for (int i = 0; i < 30 * 20 && noDisparo < 0; i++)
		{
			TiqueDeMundo();
			foreach (Projetil p in ProjeteisDaZona(longe.Zone.Hash))
				if (p.Dono == longe.Id && p.Vivo) { noDisparo = (alvoLonge.Pos - longe.Pos).Length; break; }
		}
		double janela = 0;
		foreach (TecnicasDeLonge.Linha l in TecnicasDeLonge.Todas)
			janela = Math.Max(janela, l.AlcanceMaxTiles * ZoneCollision.TileSize);
		AfirmarTi("comecando a 26 tiles, o tiro so sai depois de ele entrar na janela",
				  noDisparo > 0 && noDisparo <= janela,
				  $"disparou a {noDisparo / ZoneCollision.TileSize:0.#} tiles, janela {janela / ZoneCollision.TileSize:0.#}");
		LimparEmbatesDaBancada();

		// (c) SEM KI: o piso e o custo da propria tecnica.
		(ServerPlayer seco, ServerPlayer _) = DuelistasDeBancada(tiles: 9);
		seco.Ficha.Ki = 5 * seco.Ficha.BaseDrain();
		AfirmarTi("sem Ki pra pagar a tecnica ele NAO atira", AteAlguemAtirar(seco, 6) == null);
		LimparEmbatesDaBancada();

		// (d) ALVO CAIDO: o cerebro recusa alvo no chao -- nao se gasta raio em quem ja caiu. Quem segura
		// primeiro e o `Escolher` (`Plano.Nada`, o fim de luta de `NPCAI.dm:547-549`); o `EscolherTiro`
		// repete a recusa por baixo. A presa IMPOSTA nao pula caido (e o Cell atras do androide), entao
		// aqui o cerebro RECEBE o corpo no chao e e ele quem recusa -- com a presa da fera, que pula caido,
		// esta linha passava sem pergunta nenhuma. MEDIDO: as duas recusas desligadas -> vermelha.
		(ServerPlayer contraCaido, ServerPlayer caido) = DuelistasDeBancada(tiles: 9);
		caido.Ficha.KO = true;
		AfirmarTi("contra alvo CAIDO ele NAO atira", AteAlguemAtirar(contraCaido, 6) == null);
		LimparEmbatesDaBancada();

		// (e) CONTROLE: o MESMO corpo, na MESMA janela, com Ki e alvo de pe, atira. Sem esta linha
		// as quatro de cima seriam compativeis com "esta bancada nunca ve tiro nenhum".
		(ServerPlayer controle, ServerPlayer _) = DuelistasDeBancada(tiles: 9);
		AfirmarTi("(controle) na janela, com Ki e alvo de pe, ele atira", AteAlguemAtirar(controle, 12) != null);
		LimparEmbatesDaBancada();
	}

	// =====================================================================
	// 4) O CANAL DO RAIO
	// =====================================================================
	/// <summary>
	/// O raio e um estado sustentado e o cerebro solta um PULSO -- quem fecha e o relogio
	/// (`TickDoPrazoDeRaioDaIa`, o `npc_beam_loop` do DM). Aqui isso e medido com o corpo dirigido
	/// de verdade, e junto vai a consequencia que o jogador ve: enquanto o raio esta na mao, o
	/// NPC nao anda (`PodeMexerOCorpo` -> `EnraizadoPorKi`).
	/// </summary>
	private void OCanalDoRaio()
	{
		GD.Print("[tiroia] -- 4) O CANAL: O PULSO ABRE, O RELOGIO FECHA");

		(ServerPlayer npc, ServerPlayer _) = DuelistasDeBancada(tiles: 9);
		// (2026-12-05, o pedido 291) ESPERA O RAIO, e nao o primeiro tiro: o NPC do mundo abre a luta com esferas
		// (`Cerebro.EsferasPorRaio`), entao o primeiro tiro dele quase nunca e o raio. Antes eram 12 s pelo primeiro tiro qualquer.
		Projetil? tiro = AteAlguemAtirar(npc, SegundosAteORaio, TipoDeProjetil.Beam);
		AfirmarTi("(preparo) ele atirou", tiro != null);

		if (tiro is { Tipo: TipoDeProjetil.Beam })
		{
			AfirmarTi("com o raio na mao o canal esta aberto", _canais.ContainsKey(npc.Id));
			AfirmarTi("...e o corpo esta PLANTADO pelo mesmo funil do jogador", !PodeMexerOCorpo(npc));

			double segundos = 0;
			for (int i = 0; i < 30 * 30 && _canais.ContainsKey(npc.Id); i++)
			{
				TiqueDeMundo();
				segundos += Protocol.TickSeconds;
			}
			AfirmarTi($"o canal se fecha sozinho no prazo do DM ({EmbateDeKi.SegundosDeFeixeDeNpc}s)",
					  !_canais.ContainsKey(npc.Id) && segundos <= EmbateDeKi.SegundosDeFeixeDeNpc + 1,
					  $"durou {segundos:0.##}s");
			AfirmarTi("...e o corpo volta a andar depois", PodeMexerOCorpo(npc));
		}
		else AfirmarTi("o tiro escolhido foi um raio (senao esta familia nao se aplica)",
					   tiro != null, $"tipo {tiro?.Tipo}");

		LimparEmbatesDaBancada();
	}

	// =====================================================================
	// 5) DOIS NPCs SE CRUZANDO
	// =====================================================================
	/// <summary>
	/// A PERGUNTA DO DONO: *"se dois NPCs se cruzarem, o que acontece?"*
	///
	/// Nada de especial foi escrito pra isto, e e o ponto: os dois entram pelo mesmo gatilho
	/// (`TentarEmbateDeFeixes`), nenhum tem teclado, os dois empurram pela taxa automatica escalada
	/// pela inteligencia (`BeamClash.dm:138`), e o desfecho sai do mesmo `Resolver`. O que a bancada
	/// afirma e que a disputa COMECA sem jogador nenhum e que ela ACABA -- um encontro de NPCs que
	/// nao termina seria dois corpos plantados pra sempre no meio do mapa.
	///
	/// ============================ NESTA FAMILIA O RAIO NAO ESPERA AS ESFERAS (2026-12-06, o pedido 291) ============================
	/// A disputa so nasce de um raio que vem DE LONGE: o reflexo do contra-feixe precisa do tempo de aviso pra carregar a resposta
	/// (`VemFeixeContraMim`). Desde o pedido 291 os dois NPCs abrem a luta com esferas e o raio sai mais tarde (na fita da familia 6:
	/// aos 8 s, a 4 tiles do alvo). MEDIDO na calibragem, com a preferencia ligada: em 20 s a disputa comecou no primeiro par e nao
	/// no segundo (igual a ele), e na `tiroiaantes` foi o contrario -- a cena passou a depender de qual esfera acerta quem.
	/// Quem chama esta familia (`RodarBancadaDoTiroDaIa`) liga o `Cerebro.SemPreferenciaPelaEsferaDeTeste`: os dois voltam a atirar
	/// o raio de longe, como antes do pedido, e as reguas daqui medem o que sempre mediram -- a DISPUTA. A escolha do tiro e da
	/// familia 8; em jogo, dois NPCs que se cruzam agora trocam esferas antes, e a disputa de raios entre eles ficou mais rara.
	/// ===============================================================================================================================
	/// </summary>
	private void DoisNpcsSeCruzando()
	{
		GD.Print("[tiroia] -- 5) DOIS NPCs: A DISPUTA SEM TECLADO NENHUM");

		(ServerPlayer a, ServerPlayer b) = DoisAtiradoresDeFrente(tiles: 12);
		// Em jogo, dois NPCs so se cacam pelo canal do torneio/roteiro (`NPCAI.dm:439`); sem ele esta
		// familia mediria duas FERAS, que a 12 tiles nao se veem (ver `ArmarComoNpcDeMolde`).
		AfirmarTi("(preparo) cada um e a presa do outro pelo funil do NPC -- o `Engajar` do torneio",
				  PresaDoNpc(a) == b && PresaDoNpc(b) == a,
				  $"presa de {a.Name}: {PresaDoNpc(a)?.Name ?? "nenhuma"}, de {b.Name}: {PresaDoNpc(b)?.Name ?? "nenhuma"}");

		DisputaDeKi? disputa = null;
		for (int i = 0; i < 30 * 20 && disputa == null; i++)
		{
			TiqueDeMundo();
			disputa = _emEmbateDeKi.GetValueOrDefault(a.Id);
		}

		AfirmarTi("dois NPCs atirando um no outro comecam uma colisao de ki, sem ninguem no teclado",
				  disputa != null);
		if (disputa != null)
		{
			AfirmarTi("...e os dois lados sao corpos SEM `Peer` (a taxa automatica do DM)",
					  disputa.A.Quem.Peer == null && disputa.B.Quem.Peer == null);
			AfirmarTi("...e os dois ficam plantados enquanto ela corre",
					  !PodeMexerOCorpo(disputa.A.Quem) && !PodeMexerOCorpo(disputa.B.Quem));

			QuemDisputaNaoSaiDoLugar(disputa, a);

			Vec2 ondeA = a.Pos, ondeB = b.Pos;
			float andouA = 0f, andouB = 0f;
			double segundos = 0;
			for (int i = 0; i < 30 * 40 && _emEmbateDeKi.ContainsKey(a.Id); i++)
			{
				TiqueDeMundo();
				segundos += Protocol.TickSeconds;
				if (!_emEmbateDeKi.ContainsKey(a.Id)) break;   // acabou neste tique: o que vem depois e o feixe vencedor empurrando
				andouA = MathF.Max(andouA, (a.Pos - ondeA).Length);
				andouB = MathF.Max(andouB, (b.Pos - ondeB).Length);
			}
			AfirmarTi("...e ela ACABA (ninguem fica preso pra sempre)",
					  !_emEmbateDeKi.ContainsKey(a.Id), $"passaram {segundos:0.#}s");
			AfirmarTi("...e os dois corpos voltam a se mexer",
					  PodeMexerOCorpo(a) || a.Ficha.KO || a.Ficha.dead);

			// ============================ E ELA ACABA POR DECISAO, E NAO POR DESISTENCIA (2026-10-07) ============================
			// "Acabou" era tudo que esta familia cobrava, e por isso ela ficou verde durante o defeito que o dono
			// viu no trailer (*"parece q eles as vezes se mexem durante a colisao"*): o cerebro re-apertava o
			// verb do proprio raio -- ele nao sabe que o corpo esta disputando --, o segundo pulso FECHAVA o
			// canal, e a disputa acabava em dois segundos, com o medidor no meio, porque um dos dois LARGOU.
			// Verde, e errado: o NPC saia andando com os feixes ainda na tela.
			//
			// A disputa guarda como terminou: o medidor e o relogio dela continuam lidos depois que ela sai da
			// lista. Ver `AcabouPorDecisao`.
			// ====================================================================================================================
			AfirmarTi("...por DECISAO (medidor numa ponta, prazo, ou alguem caiu de verdade) -- nenhum dos dois LARGOU o proprio raio",
					  AcabouPorDecisao(disputa, a, b),
					  $"medidor {disputa.Medidor:0.0}, {disputa.Corridos:0.0}s de disputa, Ki {a.Ficha.Ki:0} e {b.Ficha.Ki:0}");
			AfirmarTi("...e nenhum dos dois saiu do lugar enquanto ela correu",
					  andouA < 0.5f && andouB < 0.5f, $"{a.Name} {andouA:0.0} px, {b.Name} {andouB:0.0} px");
		}

		LimparEmbatesDaBancada();

		// ============================ O DEFEITO INJETADO: a regua acima sabe ficar vermelha ============================
		// Com as maos livres o corpo volta a obedecer o cerebro no meio da disputa -- o comportamento de antes
		// de 2026-10-07. A MESMA cena tem que acabar por desistencia: a pergunta "acabou por decisao?" responde nao.
		// ================================================================================================================
		EmbateDeKi.IaComAsMaosLivresDeTeste = true;
		try
		{
			(ServerPlayer c, ServerPlayer e) = DoisAtiradoresDeFrente(tiles: 12);
			DisputaDeKi? outra = null;
			for (int i = 0; i < 30 * 20 && outra == null; i++)
			{
				TiqueDeMundo();
				outra = _emEmbateDeKi.GetValueOrDefault(c.Id);
			}
			for (int i = 0; i < 30 * 40 && outra != null && _emEmbateDeKi.ContainsKey(c.Id); i++) TiqueDeMundo();
			AfirmarTi("(injetado) com as maos livres, um NPC LARGA o proprio raio no meio da disputa e ela acaba por desistencia",
					  outra != null && !AcabouPorDecisao(outra, c, e),
					  outra == null ? "a disputa nem comecou" : $"medidor {outra.Medidor:0.0}, {outra.Corridos:0.0}s de disputa");
		}
		finally { EmbateDeKi.IaComAsMaosLivresDeTeste = false; }

		LimparEmbatesDaBancada();
	}

	/// <summary>
	/// ESTA DISPUTA ACABOU POR UM MOTIVO DE DISPUTA? O medidor numa das pontas, o prazo de
	/// <see cref="EmbateDeKi.SegundosMaximos"/> estourado, ou um lado que caiu de verdade. O que sobra e o
	/// `LadoOk` reprovando um lado que estava de pe, com Ki, e SEM o raio -- ou seja, que o soltou.
	/// </summary>
	private static bool AcabouPorDecisao(DisputaDeKi d, ServerPlayer a, ServerPlayer b) =>
		d.Medidor >= 100 || d.Medidor <= 0 || d.Corridos >= EmbateDeKi.SegundosMaximos - 0.25
		|| a.Ficha.KO || a.Ficha.dead || b.Ficha.KO || b.Ficha.dead || a.Ficha.Ki <= 1 || b.Ficha.Ki <= 1;

	/// <summary>
	/// ============================ AS OUTRAS DUAS PORTAS POR ONDE O CORPO SAIA DO LUGAR (2026-10-07) ============================
	/// O `PodeMexerOCorpo` planta quem disputa -- no PLANO, e contra o proprio passo. Sobravam a ALTURA (o voo
	/// nunca passou por aquele funil) e o ARREMESSO (um golpe de fora pesava no medidor e MESMO ASSIM jogava o
	/// corpo longe). As duas levavam as maos embora do feixe que elas alimentam.
	///
	/// Cada uma e medida no corpo que esta disputando e, logo depois, num corpo de CONTROLE sem ki na mao: o
	/// mesmo pedido que nao move o primeiro TEM que mover o segundo -- senao a recusa nao provaria nada (o
	/// voo e o arremesso poderiam simplesmente nao funcionar na bancada).
	/// ===========================================================================================================================
	/// </summary>
	private void QuemDisputaNaoSaiDoLugar(DisputaDeKi disputa, ServerPlayer a)
	{
		const int UmSegundo = 30;
		float dt = (float)Protocol.TickSeconds;

		// ---- o controle: um corpo qualquer, sem raio nenhum ----
		ServerPlayer livre = Forjar("Livre", a.Pos + new Vec2(0, ZoneCollision.TileSize * 6), bp: 50_000);
		livre.Ficha.Ki = livre.Ficha.MaxKi;

		// ---- A ALTURA ----
		// O KI E REPOSTO A CADA TIQUE, E DEVOLVIDO NO FIM. Voar custa Ki, e um corpo de bancada (sem pericia de
		// voo nenhuma) paga caro: na primeira versao deste teste o segundo de voo secava o tanque dos dois -- o
		// controle "caia" por exaustao em vez de subir, e a disputa de verdade acabava ali mesmo, em 0,1 s, por
		// falta de Ki de quem estava sendo medido. O que se mede aqui e a ALTURA, e nao o preco dela.
		(bool voava, float altura, bool subia, double ki) = (a.Voando, a.Altitude, a.QuerSubir, a.Ficha.Ki);
		a.Voando = true; a.Altitude = Voo.AlturaDePairar; a.QuerSubir = true;
		livre.Voando = true; livre.Altitude = Voo.AlturaDePairar; livre.QuerSubir = true;
		for (int i = 0; i < UmSegundo; i++)
		{
			a.Ficha.Ki = a.Ficha.MaxKi;
			livre.Ficha.Ki = livre.Ficha.MaxKi;
			TickDoVoo(a, dt);
			TickDoVoo(livre, dt);
		}

		AfirmarTi("...e quem disputa NAO SOBE: um segundo pedindo altura, e ela fica onde estava",
				  MathF.Abs(a.Altitude - Voo.AlturaDePairar) < 0.01f, $"altura {a.Altitude:0.0} (era {Voo.AlturaDePairar:0.0})");
		AfirmarTi("(controle) o mesmo pedido SOBE um corpo sem ki na mao -- a recusa de cima e da disputa, nao do voo",
				  livre.Altitude > Voo.AlturaDePairar + 8f, $"altura {livre.Altitude:0.0} (era {Voo.AlturaDePairar:0.0})");

		a.Voando = false; a.QuerSubir = false; a.Altitude = Voo.AlturaDePairar;
		for (int i = 0; i < UmSegundo; i++) TickDoVoo(a, dt);
		AfirmarTi("...nem CAI: perdendo o voo no meio dela, a queda espera a disputa acabar",
				  MathF.Abs(a.Altitude - Voo.AlturaDePairar) < 0.01f, $"altura {a.Altitude:0.0}");
		(a.Voando, a.Altitude, a.QuerSubir, a.Ficha.Ki) = (voava, altura, subia, ki);

		// ---- O ARREMESSO ----
		LadoDeKi oOutro = disputa.A.Quem.Id == a.Id ? disputa.B : disputa.A;
		double apertosAntes = oOutro.ApertosPendentes;
		Arremessar(a, new Vec2(0, 1), a.Ficha.expressedBP, 5);
		Arremessar(livre, new Vec2(0, 1), a.Ficha.expressedBP, 5);

		AfirmarTi("...e um arremesso NAO tira do lugar quem disputa",
				  a.TiquesDeVoo == 0, $"{a.TiquesDeVoo} tiques de voo");
		AfirmarTi("...mas PESA no medidor, como o dono mandou (o outro lado ganha apertos)",
				  oOutro.ApertosPendentes > apertosAntes, $"{apertosAntes:0.0} -> {oOutro.ApertosPendentes:0.0}");
		AfirmarTi("(controle) o mesmo arremesso LEVA um corpo sem ki na mao",
				  livre.TiquesDeVoo > 0, $"{livre.TiquesDeVoo} tiques de voo");

		// o controle fica parado ate o fim da familia: quem o tira do mundo e o `LimparEmbatesDaBancada`
		livre.TiquesDeVoo = 0;
	}

	// =====================================================================
	// 6) A CALIBRAGEM
	// =====================================================================
	/// <summary>
	/// UM MINUTO DE LUTA, CONTADO. Nao ha "certo" nem "errado" aqui -- ha os NUMEROS que respondem a
	/// pergunta do dono (*"um NPC que atira sempre e tao obvio quanto um que nunca atira"*), e uma
	/// unica afirmacao: que ele **nao passa a luta inteira plantado**.
	///
	/// ============================ POR QUE O PLANTADO E O NUMERO QUE IMPORTA ============================
	/// O raio PRENDE quem o segura (`canmove = 0`, `beams.dm:294`) e o canal de um NPC so fecha por
	/// tempo (12 s, `BCL_NPC_BEAM_TIME`). Como o cerebro escolhe o golpe por `(1-risco)*CustoDeKi` e os
	/// dois custam o mesmo `10*BaseDrain`, o desempate e a PRECISAO -- e o raio (0,78) ganha da bola
	/// (0,55) sempre que os dois cabem. Um NPC que so escolhe raio e um NPC que fica de pe, parado,
	/// quase o tempo todo; e isso e calibragem, e calibragem se MEDE antes de se opinar.
	///
	/// O que se faz com o numero, se ele incomodar, e DADO e nao regra: a `Precisao` e o
	/// `TempoDeConjuracao` da linha do raio em `TecnicasDeLonge`. Nada disso e codigo de IA.
	///
	/// (2026-12-05, o pedido 291) O DONO DECIDIU: o NPC do mundo poe o raio atras de tres esferas (`Cerebro.EsferasPorRaio`),
	/// e a precisao da bola ja nao e 0,55 (e 0,70). A proporcao medida com o dado e o relogio fixos e a da familia 8.
	/// ==============================================================================================
	/// </summary>
	private void ACalibragem()
	{
		GD.Print("[tiroia] -- 6) A CALIBRAGEM: UM MINUTO DE LUTA, CONTADO");

		(ServerPlayer npc, ServerPlayer alvo) = DuelistasDeBancada(tiles: 9);

		// O ALVO NAO MORRE NO MEIO: quem esta sendo medido e o atirador, e uma luta que acaba aos 20 s
		// mediria 20 s. Ele e curado a cada volta -- nao ha regra nova, so um alvo que aguenta.
		int tiques = (int)(60 / Protocol.TickSeconds);
		int plantado = 0, atirando = 0;
		var porTecnica = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		var vistos = new HashSet<Projetil>();

		// ============================ O MINUTO E UM MINUTO TAMBEM NO RELOGIO DE PAREDE (2026-12-06, o pedido 291) ============================
		// A recarga da esfera e de parede (`_blastPronto`, lida pelo `NowMs`), e o `TiqueDeMundo` nao espera relogio nenhum: os 1.800
		// tiques daqui rodavam com a parede quase parada. MEDIDO, antes e depois do pedido: `Blast 1` no minuto inteiro -- a linha de
		// baixo contava a recarga, e nao a escolha do cerebro. Agora cada tique adianta o relogio da bancada no passo dele (como o
		// duelo semeado da familia 8), e a linha ganhou a fita dos tiros (segundo, tipo, distancia) e os apertos do cerebro por verb.
		// O adianto so e devolvido no fim da bancada: no meio dela o relogio so anda pra frente, como o de parede.
		// =====================================================================================================================================
		var fita = new List<string>();
		double resto = 0;
		EscutaDeTecnicasDaIa = [];

		for (int i = 0; i < tiques; i++)
		{
			resto += Protocol.TickSeconds * 1000;
			long ms = (long)resto;
			resto -= ms;
			AdiantoDoRelogioDeTeste += ms;

			alvo.Ficha.Ki = alvo.Ficha.MaxKi;
			foreach (BodyPart bp in alvo.Combate.Corpo.Partes) bp.Vida = bp.VidaMax;
			alvo.Ficha.KO = false;

			TiqueDeMundo();

			if (!PodeMexerOCorpo(npc)) plantado++;
			if (npc.Cerebro?.Atual == Plano.Atirar) atirando++;
			foreach (Projetil p in ProjeteisDaZona(npc.Zone.Hash))
			{
				if (p.Dono != npc.Id || !vistos.Add(p)) continue;
				string k = p.Tipo.ToString();
				porTecnica[k] = porTecnica.GetValueOrDefault(k) + 1;
				fita.Add($"{i * Protocol.TickSeconds:0}s {k} {(alvo.Pos - npc.Pos).Length / ZoneCollision.TileSize:0}t");
			}
		}

		var apertos = new Dictionary<string, int>(StringComparer.Ordinal);
		foreach ((int quem, string tecnica) in EscutaDeTecnicasDaIa)
			if (quem == npc.Id) apertos[tecnica] = apertos.GetValueOrDefault(tecnica) + 1;
		EscutaDeTecnicasDaIa = null;

		int total = 0;
		foreach (int n in porTecnica.Values) total += n;
		GD.Print($"[tiroia]     60 s de luta a 9 tiles: {total} tiros "
			   + $"[{string.Join(", ", porTecnica.Select(kv => $"{kv.Key} {kv.Value}"))}]  |  "
			   + $"plantado {100.0 * plantado / tiques:0}% do tempo, plano=Atirar em {100.0 * atirando / tiques:0}%");
		GD.Print($"[tiroia]     ...os apertos do cerebro: {string.Join(", ", apertos.Select(kv => $"{kv.Key} {kv.Value}"))}");
		GD.Print($"[tiroia]     ...a fita (segundo, tipo, distancia em tiles): {string.Join(" | ", fita)}");

		AfirmarTi("ele atirou mais de uma vez no minuto (a rotacao nao trava depois do primeiro)", total > 1,
				  $"{total} tiros");
		AfirmarTi("...e nao passou a luta inteira plantado (sobra corpo pra socar e andar)",
				  plantado < tiques * 0.9, $"{100.0 * plantado / tiques:0}%");

		LimparEmbatesDaBancada();
	}

	// =====================================================================
	// 7) O CUSTO
	// =====================================================================
	/// <summary>
	/// O QUE O ARSENAL COBRA POR TIQUE. A leitura de capacidades varre o livro de skills a 1 Hz e a
	/// linha de visao so e tracada por quem tem o que atirar -- as duas coisas foram escritas pra
	/// ficar fora do caminho de 30 Hz, e isto mede se e verdade com corpos que REALMENTE atiram.
	/// </summary>
	private void OCustoDoArsenal()
	{
		GD.Print("[tiroia] -- 7) O CUSTO, MEDIDO");

		foreach (bool armados in new[] { false, true })
		{
			var corpos = new List<ServerPlayer>();
			Vec2 praca = CorredorLivre(10);
			for (int i = 0; i < 12; i++)
			{
				ServerPlayer p = Forjar($"Bicho{i}", new Vec2(praca.X + i % 4 * 64, praca.Y + i / 4 * 64), bp: 50_000);
				p.Ficha.Ki = p.Ficha.MaxKi;
				p.Cerebro = Temperamento.Montar(_moldes?.Get("saibaman") ?? new MoldeDeNpc(), i / 12.0);
				if (armados) DarOsTresDegraus(p);
				corpos.Add(p);
			}

			for (int i = 0; i < 60; i++) TiqueDeMundo();   // aquece: 1 Hz de capacidades ja rodou

			ulong t0 = Time.GetTicksUsec();
			for (int i = 0; i < 300; i++) TiqueDeMundo();
			double us = (Time.GetTicksUsec() - t0) / 300.0;

			GD.Print($"[tiroia]     12 corpos {(armados ? "COM" : "sem")} arsenal -> {us,7:0.0} us/tique"
				   + $"  ({us / (Protocol.TickSeconds * 1e6) * 100:0.00}% do tique)");

			if (armados)
				AfirmarTi("12 NPCs armados cabem em 1/10 do orcamento do tique",
						  us < Protocol.TickSeconds * 1e6 / 10, $"{us:0.0} us");

			LimparEmbatesDaBancada();
		}
	}

	// =====================================================================
	// AS PECAS DA BANCADA
	// =====================================================================
	/// <summary>
	/// UM TIQUE DE MUNDO -- os mesmos cinco laços que o `_Process` do servidor roda, na mesma ordem.
	///
	/// A bancada chama a CADENCIA na mao (e o unico privilegio dela, o mesmo da `--embatekiteste`);
	/// o que roda dentro e producao inteira.
	/// </summary>
	private void TiqueDeMundo()
	{
		TickDosCorposSemDono(Protocol.TickSeconds);
		TickDosCanaisDeKi(Protocol.TickSeconds);
		TickDosProjeteis(Protocol.TickSeconds);
		TickDosEmbatesDeKi(Protocol.TickSeconds);
		TickDoPrazoDeRaioDaIa(Protocol.TickSeconds);
	}

	/// <summary>
	/// UM ATIRADOR DIRIGIDO E UM ALVO, no corredor livre da Terra.
	///
	/// O atirador vira um NPC de molde pelo <see cref="ArmarComoNpcDeMolde"/> (la esta o porque de
	/// cada peca). O alvo nao tem cerebro: quem esta sendo medido e o atirador, e um alvo que revida
	/// trocaria a medicao por uma briga.
	/// </summary>
	private (ServerPlayer, ServerPlayer) DuelistasDeBancada(int tiles)
	{
		Vec2 chao = CorredorLivre(tiles + 6);
		ServerPlayer npc = Forjar("Atirador", chao, bp: 50_000);
		ServerPlayer alvo = Forjar("Alvo", new Vec2(chao.X + tiles * ZoneCollision.TileSize, chao.Y), bp: 50_000);

		npc.Facing = Facing.East;
		alvo.Facing = Facing.West;
		npc.Ficha.Ki = npc.Ficha.MaxKi;
		alvo.Ficha.Ki = alvo.Ficha.MaxKi;

		ArmarComoNpcDeMolde(npc, presa: alvo, fase: 0);
		return (npc, alvo);
	}

	/// <summary>
	/// Dois corpos dirigidos e armados, de frente um pro outro -- e cada um e a presa do outro, que e
	/// o `Engajar` do torneio (`nA.tourney_engage(B)` e `nB.tourney_engage(A)`, `Tournament.dm:525-528`).
	/// </summary>
	private (ServerPlayer, ServerPlayer) DoisAtiradoresDeFrente(int tiles)
	{
		(ServerPlayer a, ServerPlayer b) = DuelistasDeBancada(tiles);
		ArmarComoNpcDeMolde(b, presa: a, fase: 0.5);
		return (a, b);
	}

	/// <summary>
	/// UM CORPO DA BANCADA VIRA UM NPC DE MOLDE: os tres degraus (os verbs que voam), o cerebro de
	/// PRODUCAO (`Temperamento.Montar` do molde de luta), o <see cref="PapelDeNpc"/> e a presa IMPOSTA.
	///
	/// ============================ SEM O PAPEL, A BANCADA MEDIA A FURIA E NAO O NPC ============================
	/// Quem escolhe o ramo do `TicarUmCorpo` e o PAPEL, e nao o cerebro: corpo com cerebro e sem
	/// `Papel` e o CORPO POSSUIDO (o Oozaru sem controle, a furia lendaria), e a presa dele sai do
	/// `PresaDaFera`. Ate 2026-09-23 esse funil era *o corpo em pe mais proximo da zona*, sem raio, e a
	/// cena funcionava por acaso. Em 2026-09-24 a fera passou a cacar so o que VE, 1:1 com o DM
	/// (`oview(LEGB_RANGE)`, `LEGB_RANGE 10`, `lssjbuff.dm:569`), e a bancada, que nunca tinha medido um
	/// NPC de molde, ficou 27/3: a 26 tiles (3b) e a 12 tiles (5) ninguem ve ninguem, e na calibragem (6)
	/// o empurrao do raio leva o alvo pra fora dos 10 tiles e a fera larga a presa. MEDIDO: devolver ao
	/// `PresaDaFera` a caca sem raio de 09-23 poe a bancada em 34/0 -- a producao estava certa, a CENA
	/// e que estava no ramo errado.
	///
	/// ============================ E A PRESA E IMPOSTA PORQUE O ALVO NAO E JOGADOR ============================
	/// NPC de molde caca pelo `PresaDoNpc`, e o hostil so adota GENTE (`PresaDoHostil`, `EhJogador`): o
	/// alvo daqui nao tem `Peer`. No DM e a mesma regra, e o comentario do autor lista as unicas saidas --
	/// *"AI nao ataca AI -- EXCETO torneio e PRESA de evento (Cell vs androides)"* (`NPCAI.dm:439`). As
	/// duas sao, no port, o MESMO campo: `Papel.PresaDoRoteiro`, que o torneio escreve no `Engajar`
	/// (`GameServer.Torneio.cs`, o `tourney_engage` de `Tournament.dm:91-103`, que poe `target = foe` sem
	/// raio nenhum) e a saga escreve pro Cell. E e por ele que um NPC de molde atira em outro corpo sem
	/// dono em jogo -- o caminho que esta bancada existe pra medir.
	/// ======================================================================================================
	/// </summary>
	private void ArmarComoNpcDeMolde(ServerPlayer corpo, ServerPlayer presa, double fase)
	{
		MoldeDeNpc molde = _moldes?.Get("rival_do_mundo") ?? new MoldeDeNpc();
		DarOsTresDegraus(corpo);
		corpo.Cerebro = Temperamento.Montar(molde, fase);
		corpo.Papel = new PapelDeNpc(molde, (ulong)corpo.Id) { PresaDoRoteiro = presa.Id };
	}

	/// <summary>
	/// OS TRES DEGRAUS QUE DAO OS VERBS QUE VOAM -- pelo caminho de producao: a skill entra no livro
	/// e o NIVEL dela e cravado, que e literalmente o que o `SorteioDeNpc` faz com o
	/// `molde.NivelDasSkills`. Dar o verb na mao mediria o atalho.
	/// </summary>
	private static void DarOsTresDegraus(ServerPlayer pl)
	{
		foreach ((string path, int nivel) in new[]
		{
			("/datum/skill/mind/Basic_Ki_Effusion", 25),
			("/datum/skill/mind/Basic_Ki_Control", 30),
			("/datum/skill/mind/Ki_Unlocked", 35),
		})
		{
			pl.Livro.Dar(path);
			pl.Niveis.Por(path, nivel);
		}
	}

	/// <summary>
	/// RODA O MUNDO ATE ESTE CORPO POR UM TIRO NA ZONA. Devolve o projetil, ou nulo se o prazo
	/// venceu -- e o nulo e uma resposta de verdade: e ele que a familia 3 usa pra medir recusa.
	/// </summary>
	private Projetil? AteAlguemAtirar(ServerPlayer quem, double segundos, TipoDeProjetil? tipo = null)
	{
		int tiques = (int)(segundos / Protocol.TickSeconds);
		for (int i = 0; i < tiques; i++)
		{
			TiqueDeMundo();
			foreach (Projetil p in ProjeteisDaZona(quem.Zone.Hash))
				if (p.Dono == quem.Id && p.Vivo && (tipo == null || p.Tipo == tipo)) return p;
		}
		return null;
	}

	/// <summary>
	/// Quanto a familia 4 espera pelo primeiro RAIO. Desde o pedido 291 o NPC solta antes a teleguiada e as tres esferas
	/// (uma pausa de tiro de 1 s cada, mais a conjuracao: uns 5 a 8 s, NAO MEDIDO); o prazo tem folga, e o laco sai no raio.
	/// </summary>
	private const double SegundosAteORaio = 20;

	// =====================================================================
	// 8) A ESFERA E O TIRO DE TODO DIA (dono, 2026-12-05, o pedido 291)
	// =====================================================================
	/// <summary>A distancia do duelo semeado, a mesma da calibragem (familia 6): dentro da janela do raio (4..18) e da esfera (3..14).</summary>
	private const int TilesDoDueloDeEsferas = 9;

	/// <summary>Um minuto de luta, como na calibragem: da quatro ou cinco raios de doze segundos.</summary>
	private const double SegundosDoDueloDeEsferas = 60;

	/// <summary>O dado do cerebro no duelo. Fixo: a mesma semente da a mesma luta, e a mesma luta com o defeito ligado e a comparacao.</summary>
	private const int SementeDoDueloDeEsferas = 291;

	/// <summary>O que o dono pediu, em numero: pelo menos DUAS esferas por raio (o cerebro solta `Cerebro.EsferasPorRaio`, tres).</summary>
	private const int EsferasPorRaioNoMinimo = 2;

	/// <summary>
	/// *"npcs deveriam usar mais ki blast (bolas de ki/esferas de ki) do q o beam"*. Tres perguntas, cada uma com o seu defeito:
	///
	///   (i)   O CENSO: todo molde do `npcs.json` que sai do sorteio de producao com o raio no arsenal sai tambem com a esfera.
	///         Defeito: `NpcSoComORaioDeTeste` (o `SabeTecnica` de antes).
	///   (ii)  O DUELO: um NPC de molde que so APRENDEU o raio luta um minuto a 9 tiles, com o dado do cerebro e o relogio da
	///         bancada fixos -- e solta pelo menos duas esferas por raio, sem deixar de soltar o raio. Defeitos: os dois.
	///         (2026-12-06) E TODO raio espera as tres esferas dele, nao so o primeiro: sem a linha que zera a conta no raio
	///         (`Cerebro.Apertou`) o minuto dava 14 esferas e 6 raios -- tres antes do primeiro, e depois o um a um de antes -- e
	///         passava na conta das duas por raio. A regua nova le a ORDEM dos apertos: quantas esferas antes de cada raio.
	///   (iii) O QUE NAO MUDOU: o jogador (corpo sem `Papel`) que sabe so o raio continua sem a esfera, o possuido nao poe o
	///         raio atras dela, e a esfera na mao do jogador custa, voa e se chama como a ficha diz.
	///
	/// POR QUE O DUELO NAO USA O `TiqueDeMundo`: o tique de producao passa o `_rng` do servidor (sem semente) pro cerebro, e a
	/// recarga da esfera corre no relogio de PAREDE (`_blastPronto`, `NowMs`) -- a bancada roda um minuto de luta em um ou dois
	/// segundos reais, e a esfera apertada de novo era recusada ("sua mao ainda esta juntando energia"). A medida antiga da
	/// calibragem (`Beam 4, Blast 1`) era em boa parte isso. Aqui o tique e o do `TicarUmCorpo` depois da presa escolhida (o
	/// molde e o da `--iaraciaisteste`, `TiqueIr`), com `new Random(291)` e o `AdiantoDoRelogioDeTeste` andando junto.
	/// </summary>
	private void AEsferaEOTiroDeTodoDia()
	{
		GD.Print("[tiroia] -- 8) A ESFERA E O TIRO DE TODO DIA (pedido 291)");

		// ---- (i) o censo dos moldes ----
		(int comRaio, List<string> semEsfera) = CensoDaEsfera(imprimir: true);
		AfirmarTi($"**TODO MOLDE QUE ATIRA O RAIO ATIRA A ESFERA**: {comRaio} molde(s) com o raio, nenhum sem a esfera",
				  comRaio > 0 && semEsfera.Count == 0, $"sem a esfera: {string.Join(", ", semEsfera)}");
		NpcSoComORaioDeTeste = true;
		try
		{
			(int comRaioAntes, List<string> semEsferaAntes) = CensoDaEsfera(imprimir: false);
			AfirmarTi($"(defeito injetado: o NPC que sabe o raio nao sabe a esfera) a mesma regua REPROVA: {semEsferaAntes.Count} de "
					  + $"{comRaioAntes} molde(s) com o raio ficam sem a esfera",
					  !(comRaioAntes > 0 && semEsferaAntes.Count == 0), $"sem a esfera: {string.Join(", ", semEsferaAntes)}");
		}
		finally { NpcSoComORaioDeTeste = false; }

		// ---- (ii) o duelo semeado ----
		long relogioDeAntes = AdiantoDoRelogioDeTeste;
		EscutaDeTecnicasDaIa = [];
		try
		{
			DueloDeEsferas agora = DueloSemeado();
			Cerebro.SemPreferenciaPelaEsferaDeTeste = true;
			DueloDeEsferas semPreferencia;
			try { semPreferencia = DueloSemeado(); }
			finally { Cerebro.SemPreferenciaPelaEsferaDeTeste = false; }
			NpcSoComORaioDeTeste = true;
			DueloDeEsferas soORaio;
			try { soORaio = DueloSemeado(); }
			finally { NpcSoComORaioDeTeste = false; }

			GD.Print($"[tiroia]     {SegundosDoDueloDeEsferas:0} s a {TilesDoDueloDeEsferas} tiles, semente {SementeDoDueloDeEsferas}: agora {agora}");
			GD.Print($"[tiroia]     ...sem a preferencia (o rodizio de antes): {semPreferencia}");
			GD.Print($"[tiroia]     ...sem a esfera no kit do NPC (o `SabeTecnica` de antes): {soORaio}");

			AfirmarTi($"**PELO MENOS {EsferasPorRaioNoMinimo} ESFERAS POR RAIO** no aperto do cerebro: {agora.ApertosDeEsfera} esfera(s) e "
					  + $"{agora.ApertosDeRaio} raio(s)", agora.PassaNoAperto, agora.ToString());
			AfirmarTi($"...e no que VOOU (os projeteis do NPC na zona): {agora.Esferas} esfera(s) e {agora.Raios} raio(s)",
					  agora.PassaNoQueVoou, agora.ToString());
			AfirmarTi($"**TODO RAIO ESPERA AS ESFERAS DELE, E NAO SO O PRIMEIRO**: antes de cada raio do duelo o cerebro apertou pelo menos "
					  + $"{Cerebro.EsferasPorRaio} esferas (antes de cada um: {agora.AntesDeCadaRaio})", agora.TodoRaioEsperou, agora.ToString());
			AfirmarTi("(defeito injetado: o raio nao espera as esferas) a mesma regua REPROVA: esferas antes de cada raio "
					  + semPreferencia.AntesDeCadaRaio, !semPreferencia.TodoRaioEsperou, semPreferencia.ToString());
			AfirmarTi($"...e ele nao fica parado: atirou {agora.Esferas + agora.Raios} vez(es), nao menos que as "
					  + $"{semPreferencia.Esferas + semPreferencia.Raios} do rodizio de antes",
					  agora.Esferas + agora.Raios >= semPreferencia.Esferas + semPreferencia.Raios && agora.Esferas + agora.Raios > 0);
			AfirmarTi($"(defeito injetado: o raio nao espera as esferas) a mesma regua REPROVA: {semPreferencia.ApertosDeEsfera} esfera(s) e "
					  + $"{semPreferencia.ApertosDeRaio} raio(s) no aperto", !semPreferencia.PassaNoAperto, semPreferencia.ToString());
			AfirmarTi($"(defeito injetado: o NPC que sabe o raio nao sabe a esfera) a mesma regua REPROVA: {soORaio.ApertosDeEsfera} esfera(s) e "
					  + $"{soORaio.ApertosDeRaio} raio(s) no aperto", !soORaio.PassaNoAperto, soORaio.ToString());
		}
		finally
		{
			EscutaDeTecnicasDaIa = null;
			AdiantoDoRelogioDeTeste = relogioDeAntes;
			LimparEmbatesDaBancada();
		}

		// ---- (iii) o que nao mudou ----
		ServerPlayer jogador = Forjar("SoORaio", CorredorLivre(4), bp: 50_000);
		jogador.Livro.Dar("/datum/skill/mind/Basic_Ki_Effusion");
		jogador.Niveis.Por("/datum/skill/mind/Basic_Ki_Effusion", 25);
		AfirmarTi("o corpo SEM `Papel` (o jogador) que sabe so o raio continua sem a esfera -- a regra e do NPC do mundo",
				  SabeTecnica(jogador, Cerebro.VerboDoRaio) && !SabeTecnica(jogador, Cerebro.VerboDaEsfera) && !EhNpcDoMundo(jogador));
		jogador.Cerebro = Temperamento.Montar(_moldes?.Get("rival_do_mundo") ?? new MoldeDeNpc(), 0);
		AfirmarTi("...e com um cerebro em cima (o corpo possuido) o raio dele nao espera esfera nenhuma",
				  !LerCapacidades(jogador).PrefereAEsfera);
		(ServerPlayer deMolde, ServerPlayer _) = DuelistasDeBancada(tiles: 9);
		AfirmarTi("(controle) o NPC de molde ESPERA: as capacidades dele pedem a esfera antes do raio",
				  LerCapacidades(deMolde).PrefereAEsfera);
		LimparEmbatesDaBancada();

		// A ESFERA DO JOGADOR: o mesmo verb, o mesmo preco (`10*BaseDrain`, `blasts.dm:44`) e o mesmo tipo de antes do pedido.
		ServerPlayer atirador = Forjar("EsferaDoJogador", CorredorLivre(6), bp: 50_000);
		atirador.Facing = Facing.East;
		atirador.Livro.Dar("/datum/skill/mind/Ki_Unlocked");
		atirador.Niveis.Por("/datum/skill/mind/Ki_Unlocked", 35);
		double kiAntes = atirador.Ficha.Ki;
		UsarTecnica(atirador, Cerebro.VerboDaEsfera);
		Projetil? esfera = ProjeteisDaZona(atirador.Zone.Hash).Find(x => x.Dono == atirador.Id && x.Vivo);
		double pagou = kiAntes - atirador.Ficha.Ki, preco = 10 * atirador.Ficha.BaseDrain();
		AfirmarTi($"a esfera na mao do jogador sai como antes: uma bola (`Blast`) e o preco da ficha ({pagou:0.#} de {preco:0.#} de Ki)",
				  esfera is { Tipo: TipoDeProjetil.Blast } && Math.Abs(pagou - preco) < preco * 0.02,
				  $"tipo {esfera?.Tipo}, pagou {pagou:0.###}");
		LimparEmbatesDaBancada();
	}

	/// <summary>
	/// O CENSO: por molde, 24 corpos do sorteio de producao (o mesmo da familia 1). Devolve quantos moldes tem o raio no arsenal
	/// e quais deles tem algum corpo com o raio e sem a esfera.
	/// </summary>
	private (int ComRaio, List<string> SemEsfera) CensoDaEsfera(bool imprimir)
	{
		int comRaio = 0;
		var semEsfera = new List<string>();
		if (_moldes == null || _racas == null || _skills == null) return (0, semEsfera);
		foreach (MoldeDeNpc molde in _moldes.Todos)
		{
			int raio = 0, osDois = 0;
			for (ulong i = 0; i < 24; i++)
			{
				ServerPlayer corpo = CorpoDeMolde(molde, i);
				if (!ArsenalTem(corpo, Cerebro.VerboDoRaio)) continue;
				raio++;
				if (ArsenalTem(corpo, Cerebro.VerboDaEsfera)) osDois++;
			}
			if (raio == 0) continue;
			comRaio++;
			if (osDois < raio) semEsfera.Add($"{molde.Id} ({raio - osDois}/{raio})");
			if (imprimir) GD.Print($"[tiroia]     {molde.Id,-24} {raio,2}/24 com o raio, {osDois,2} deles com a esfera");
		}
		return (comRaio, semEsfera);
	}

	/// <summary>
	/// O que um duelo semeado contou: os apertos do cerebro (a escuta de producao), os projeteis do NPC na zona e, pela ORDEM dos apertos,
	/// quantas esferas ele apertou antes de cada raio (desde o raio anterior) -- a lista e a menor delas.
	/// </summary>
	private readonly record struct DueloDeEsferas(int ApertosDeEsfera, int ApertosDeRaio, int Esferas, int Raios, string AntesDeCadaRaio, int MenorEspera)
	{
		public bool PassaNoAperto => ApertosDeRaio >= 1 && ApertosDeEsfera >= EsferasPorRaioNoMinimo * ApertosDeRaio;

		public bool PassaNoQueVoou => Raios >= 1 && Esferas >= EsferasPorRaioNoMinimo * Raios;

		/// <summary>Todo raio saiu depois de `Cerebro.EsferasPorRaio` esferas ou mais -- com dois raios pelo menos, pra medir o que vem depois do primeiro.</summary>
		public bool TodoRaioEsperou => ApertosDeRaio >= 2 && MenorEspera >= Cerebro.EsferasPorRaio;

		public override string ToString() =>
			$"apertos [esfera {ApertosDeEsfera}, raio {ApertosDeRaio}], projeteis [esfera {Esferas}, raio {Raios}], esferas antes de cada raio [{AntesDeCadaRaio}]";
	}

	/// <summary>
	/// UM MINUTO DE LUTA SEMEADO. O NPC e de molde (o `Papel` do `rival_do_mundo`, a presa imposta) e APRENDEU so o raio (o degrau
	/// 25 de `Basic_Ki_Effusion`): a esfera, se ele a tem, e a do pedido 291. O alvo nao luta: e curado, tem o Ki reposto e volta
	/// pro lugar a cada tique (o empurrao do raio o levaria pra fora da janela). O Ki do NPC tambem e reposto -- o que se mede e
	/// QUAL tiro ele escolhe, e nao a economia de Ki (a recusa por tanque baixo e outra regra, medida na `--iateste`).
	/// </summary>
	private DueloDeEsferas DueloSemeado()
	{
		const double dt = Protocol.TickSeconds;
		MoldeDeNpc molde = _moldes?.Get("rival_do_mundo") ?? new MoldeDeNpc();
		Vec2 chao = CorredorLivre(TilesDoDueloDeEsferas + 6);
		ServerPlayer npc = Forjar("Esferas", chao, bp: 50_000);
		ServerPlayer alvo = Forjar("AlvoDasEsferas", new Vec2(chao.X + TilesDoDueloDeEsferas * ZoneCollision.TileSize, chao.Y), bp: 50_000);
		Vec2 ondeOAlvo = alvo.Pos;
		npc.Facing = Facing.East;
		alvo.Facing = Facing.West;
		npc.Livro.Dar("/datum/skill/mind/Basic_Ki_Effusion");
		npc.Niveis.Por("/datum/skill/mind/Basic_Ki_Effusion", 25);
		npc.Cerebro = Temperamento.Montar(molde, 0);
		npc.Papel = new PapelDeNpc(molde, (ulong)npc.Id) { PresaDoRoteiro = alvo.Id };
		npc.Combate.EmCombate = 90;

		var sorte = new Random(SementeDoDueloDeEsferas);
		int daEscuta = EscutaDeTecnicasDaIa?.Count ?? 0;
		var vistos = new HashSet<Projetil>();
		int esferas = 0, raios = 0;
		double resto = 0;
		for (int i = 0; i < (int)(SegundosDoDueloDeEsferas / dt); i++)
		{
			resto += dt * 1000;
			long ms = (long)resto;
			resto -= ms;
			AdiantoDoRelogioDeTeste += ms;
			MontarAsGrades();

			npc.Ficha.Ki = npc.Ficha.MaxKi;
			alvo.Ficha.Ki = alvo.Ficha.MaxKi;
			foreach (BodyPart bp in alvo.Combate.Corpo.Partes) bp.Vida = bp.VidaMax;
			alvo.Ficha.KO = false;
			alvo.TiquesDeVoo = 0;
			alvo.Pos = ondeOAlvo;

			Cerebro cerebro = npc.Cerebro!;
			if (cerebro.PrecisaLerCapacidades(dt)) cerebro.Poderes = npc.Perfil.Filtrar(LerCapacidades(npc));
			Percepcao p = LerPercepcao(npc, alvo, alvo.Pos, cerebro.Poderes.PedeLinha);
			AplicarComando(npc, cerebro.Pensar(p, dt, sorte), dt);
			TickDosCanaisDeKi(dt);
			TickDosProjeteis(dt);
			TickDosEmbatesDeKi(dt);
			TickDoPrazoDeRaioDaIa(dt);

			foreach (Projetil tiro in ProjeteisDaZona(npc.Zone.Hash))
			{
				tiro.Deflectivel = false;   // o dado da deflexao fora, pelo motivo da familia 2
				if (tiro.Dono != npc.Id || !vistos.Add(tiro)) continue;
				if (tiro.Tipo == TipoDeProjetil.Beam) raios++;
				else if (tiro.Tipo == TipoDeProjetil.Blast) esferas++;
			}
		}

		int apertosDeEsfera = 0, apertosDeRaio = 0, desdeORaio = 0;
		var antesDeCadaRaio = new List<int>();   // (2026-12-06) pela ordem dos apertos: as esferas desde o raio anterior, uma conta por raio
		if (EscutaDeTecnicasDaIa != null)
			for (int i = daEscuta; i < EscutaDeTecnicasDaIa.Count; i++)
			{
				(int quem, string tecnica) = EscutaDeTecnicasDaIa[i];
				if (quem != npc.Id) continue;
				if (tecnica == Cerebro.VerboDaEsfera) { apertosDeEsfera++; desdeORaio++; }
				else if (tecnica == Cerebro.VerboDoRaio) { apertosDeRaio++; antesDeCadaRaio.Add(desdeORaio); desdeORaio = 0; }
			}
		LimparEmbatesDaBancada();
		return new DueloDeEsferas(apertosDeEsfera, apertosDeRaio, esferas, raios, string.Join(" ", antesDeCadaRaio),
								  antesDeCadaRaio.Count > 0 ? antesDeCadaRaio.Min() : 0);
	}

	// =====================================================================
	// 9) O NOME DA ESFERA (dono, 2026-12-05, o pedido 292)
	// =====================================================================
	/// <summary>
	/// *"mudar o nome do ataque de ki ball/ bola de ki pra esfera de ki/ki blast"*. O id fica `Basic_Blast` (e a chave do save, do
	/// menu e da tabela da IA); o que muda e o que o jogador le: a ficha, o projetil que nasce e o ingles. O defeito desta familia
	/// e o mutante de bytes das linhas do nome (o catalogo do pedido 292): sem a troca, cada linha abaixo REPROVA.
	/// </summary>
	private void ONomeDaEsfera()
	{
		GD.Print("[tiroia] -- 9) O NOME DA ESFERA (pedido 292)");

		Tecnicas.Tecnica? ficha = Tecnicas.Get(Cerebro.VerboDaEsfera);
		AfirmarTi($"a ficha do `Basic_Blast` se chama \"Esfera de Ki\" (\"{ficha?.Nome}\")", ficha?.Nome == "Esfera de Ki");
		List<string> comONomeVelho = [.. Tecnicas.Todas.Where(t => t.Nome.Contains("Bola de Ki", StringComparison.OrdinalIgnoreCase)
																 || t.Desc.Contains("Bola de Ki", StringComparison.OrdinalIgnoreCase)).Select(t => t.Id)];
		AfirmarTi($"...e NENHUMA tecnica do catalogo ainda diz \"Bola de Ki\" no nome ou na descricao ({comONomeVelho.Count})",
				  comONomeVelho.Count == 0, string.Join(", ", comONomeVelho));

		var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		string nomeEmIngles = ingles.Traduzir("Esfera de Ki");
		string? tiroCarregado = Tecnicas.Get("Charged_Shot")?.Desc;
		string tiroCarregadoEmIngles = tiroCarregado == null ? "" : ingles.Traduzir(tiroCarregado);
		AfirmarTi($"...e em ingles ela e \"Ki Blast\" (\"{nomeEmIngles}\"), e a descricao do Tiro Carregado tambem",
				  nomeEmIngles == "Ki Blast" && tiroCarregadoEmIngles.Contains("Ki Blast", StringComparison.Ordinal),
				  tiroCarregadoEmIngles);

		ServerPlayer atirador = Forjar("NomeDaEsfera", CorredorLivre(6), bp: 50_000);
		atirador.Facing = Facing.East;
		atirador.Livro.Dar("/datum/skill/mind/Ki_Unlocked");
		atirador.Niveis.Por("/datum/skill/mind/Ki_Unlocked", 35);
		UsarTecnica(atirador, Cerebro.VerboDaEsfera);
		Projetil? esfera = ProjeteisDaZona(atirador.Zone.Hash).Find(x => x.Dono == atirador.Id && x.Vivo);
		AfirmarTi($"...e o projetil nasce com o mesmo nome (\"{esfera?.Nome}\")", esfera?.Nome == "Esfera de Ki");
		LimparEmbatesDaBancada();
	}
}
